using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CyberManagement.Application.DTOs.Orders;
using CyberManagement.Application.DTOs.Realtime;
using CyberManagement.Application.Exceptions;
using CyberManagement.Application.Interfaces.Repositories;
using CyberManagement.Application.Interfaces.Services;
using CyberManagement.Application.Wallets;
using CyberManagement.Domain.Entities;

namespace CyberManagement.Application.Services;

// Luồng hủy của sprint cuối (S3-K-1): khách gửi yêu cầu, nhân viên duyệt/hủy trực tiếp,
// hoàn tiền theo đúng phương thức đã trả và trả tồn/giải phóng lượt voucher đúng một lần.
public sealed class OrderCancellations(IOrderRepository orders, IInventoryRepository products,
    IInventoryService inventory, IVoucherService vouchers, IWalletLedgerWriter wallet,
    IInvoiceService invoices, IRealtimePublisher realtime, TimeProvider clock)
{
    // Kết quả yêu cầu hủy kèm chủ đơn để phát event cho đúng tài khoản.
    public sealed record CancellationRequestResult(OrderCancellationDto Cancellation, int CustomerId);

    // Khách gửi yêu cầu hủy. Chỉ tạo yêu cầu; chưa hủy món, chưa hoàn tiền.
    public async Task<CancellationRequestResult> RequestAsync(OrderActor actor, int orderId,
        CancellationRequest request, string key, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (actor.Type != "Customer") throw new UnauthorizedAccessException("Chỉ khách gửi yêu cầu hủy.");
        Positive(orderId);
        var reason = NormalizeReason(request.Reason);
        var itemIds = NormalizeItemIds(request.ItemIds);
        ValidateKey(key);
        var hash = Hash(new { orderId, itemIds, reason });

        var result = await orders.ExecuteAsync<CancellationRequestResult>(async () =>
        {
            var customerId = await orders.FindCustomerIdAsync(orderId, actor.Id, ct);
            await wallet.LockCustomerAsync(customerId, ct);
            var replay = await ReplayAsync(actor, Route(orderId), key, hash, ct);
            if (replay is not null) return new CancellationRequestResult(replay, customerId);
            await orders.LockRelatedSessionAsync(orderId, ct);
            // Yêu cầu hủy không sửa đơn: đọc dòng dưới khoá mà không gắn entity để ghi.
            var order = await orders.LockLinesAsync(orderId, ct) ?? throw new EntityNotFoundException("Không tìm thấy đơn.");
            var lines = ResolveLines(order, itemIds);
            // Cash đã có khoản thu Succeeded khóa yêu cầu hủy; quản lý xử lý ngoại lệ tại quầy.
            await EnsureNotCashCollectedAsync(orderId, ct);
            if (order.Status is "Cancelled" or "Expired")
                throw Conflict("InvalidOrderTransition", "Đơn đã hủy hoặc hết hạn, không cần yêu cầu hủy.");
            if (lines.Any(line => line.Status != "Pending"))
                throw Conflict("InvalidOrderTransition", "Món đã được nhận hoặc đã hủy, không hủy được nữa.");
            // Một dòng không nằm trong hai yêu cầu Pending.
            var pending = await orders.PendingCancellationRequestsAsync(orderId, ct);
            var claimed = pending.SelectMany(row => row.Items.Select(item => item.OrderDetailId)).ToHashSet();
            if (lines.Any(line => claimed.Contains(line.OrderDetailId)))
                throw Conflict("CancellationConflict", "Món này đã có yêu cầu hủy đang chờ xử lý.");

            var now = clock.GetUtcNow();
            var saved = new OrderCancellationRequest
            {
                OrderId = orderId, ActorType = actor.Type, ActorId = actor.Id, Status = "Pending",
                Reason = reason, RequestedAtUtc = now,
            };
            foreach (var line in lines)
                saved.Items.Add(new OrderCancellationRequestItem { OrderDetailId = line.OrderDetailId });
            orders.AddCancellationRequest(saved);
            await orders.SaveAsync(ct);
            orders.AddOperation(new OrderOperation { ActorType = actor.Type, ActorId = actor.Id,
                Route = Route(orderId), Key = key, RequestHash = hash, OrderId = orderId, CreatedAtUtc = now.UtcDateTime });
            await orders.SaveAsync(ct);
            return new CancellationRequestResult(new OrderCancellationDto(saved.CancellationRequestId, orderId,
                lines.Select(line => line.OrderDetailId).Order().ToArray(), "Pending", reason, null, now, null), customerId);
        }, ct);

        await PublishAsync(orderId, result.CustomerId, ct);
        return result;
    }

    // Nhân viên hủy trực tiếp dòng Pending, hoặc duyệt yêu cầu hủy của khách.
    public async Task<OrderResult> CancelAsync(OrderActor actor, int orderId, CancelOrderRequest request,
        string key, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (actor.Type != "Staff") throw new UnauthorizedAccessException();
        Positive(orderId);
        var reason = NormalizeReason(request.Reason);
        var itemIds = NormalizeItemIds(request.ItemIds);
        ValidateKey(key);
        var expected = ParseVersion(request.ExpectedVersion);
        var hash = Hash(new { orderId, itemIds, reason, request.CancellationRequestId, version = request.ExpectedVersion });

        var (result, walletChanged) = await orders.ExecuteAsync<(OrderResult, bool)>(async () =>
        {
            await orders.AuthorizeAsync(actor, "order.cancel", ct);
            var customerId = await orders.FindCustomerIdAsync(orderId, null, ct);
            await wallet.LockCustomerAsync(customerId, ct);
            var replay = await ReplayOrderAsync(actor, Route(orderId), key, hash, ct);
            if (replay is not null) return (replay, false);
            await orders.LockRelatedSessionAsync(orderId, ct);
            var order = await orders.LockAsync(orderId, ct) ?? throw new EntityNotFoundException("Không tìm thấy đơn.");
            if (!order.Version.SequenceEqual(expected)) throw Conflict("OrderVersionConflict", "Đơn đã thay đổi, cần đọc lại.");
            // Cash đã thu khóa hủy, kể cả dòng còn Pending.
            await EnsureNotCashCollectedAsync(orderId, ct);
            if (order.Status is "Cancelled" or "Expired")
                throw Conflict("InvalidOrderTransition", "Đơn đã hủy hoặc hết hạn.");

            OrderCancellationRequest? pending = null;
            if (request.CancellationRequestId is int requestId)
            {
                pending = await orders.LockCancellationRequestAsync(orderId, requestId, ct)
                    ?? throw new EntityNotFoundException("Không tìm thấy yêu cầu hủy của đơn này.");
                if (pending.Status != "Pending")
                    throw Conflict("InvalidOrderTransition", "Yêu cầu hủy đã được xử lý.");
                // Duyệt yêu cầu phải khớp đúng tập dòng khách đã gửi.
                var requested = pending.Items.Select(item => item.OrderDetailId).Order().ToArray();
                var effective = itemIds ?? requested;
                if (itemIds is not null && !itemIds.Order().SequenceEqual(requested))
                    throw Conflict("CancellationConflict", "Tập món không khớp yêu cầu hủy của khách.");
                itemIds = effective;
            }

            var lines = ResolveLines(order, itemIds);
            if (lines.Length == 0) throw Invalid("Không có món nào để hủy.");
            if (lines.Any(line => line.Status != "Pending"))
                throw Conflict("InvalidOrderTransition", "Món đã được nhận hoặc đã hủy, không hủy được nữa.");
            // Hủy toàn đơn chỉ hợp lệ khi mọi dòng còn hiệu lực đều Pending.
            if (itemIds is null && order.Details.Any(line => line.Status == "Confirmed"))
                throw Conflict("InvalidOrderTransition", "Đơn đã có món được nhận, không hủy toàn đơn được.");

            var now = clock.GetUtcNow();
            var refundedToWallet = await ApplyCancellationAsync(order, lines, actor, reason, now, ct);
            // Duyệt yêu cầu khớp: chuyển sang Approved cùng transaction với lần hủy.
            if (pending is not null)
            {
                pending.Status = "Approved";
                pending.ResolvedAtUtc = now;
                pending.ResolvedByEmployeeId = actor.Id;
                pending.ResolutionReason = reason;
            }
            // Các yêu cầu Pending khác giao nhau dòng bị hủy thì đóng thành Rejected.
            await CloseOverlappingRequestsAsync(order, lines.Select(line => line.OrderDetailId).ToHashSet(),
                actor, reason, now, ct, pending?.CancellationRequestId);
            SaveOperation(actor, Route(orderId), key, hash, orderId, now);
            // Lưu trạng thái đơn trước khi giải phóng lượt voucher: voucher khoá lại chính dòng đơn này.
            await orders.SaveAsync(ct);
            if (order.Status == "Cancelled") await vouchers.ReleaseForCancelledOrderAsync(orderId, ct);
            await invoices.ApplyFinancialChangeAsync(orderId, null, ct);
            return (new OrderResult(await orders.ReadAsync(orderId, null, ct), false), refundedToWallet);
        }, ct);

        if (!result.Replayed)
        {
            await PublishAsync(orderId, result.Order.CustomerId, ct);
            if (walletChanged)
            {
                var customerId = result.Order.CustomerId;
                var message = new RealtimeEvent(Guid.NewGuid(), "WalletChanged", customerId, clock.GetUtcNow());
                await realtime.PublishToPermissionAsync("wallet.view", message, CancellationToken.None);
                await realtime.PublishToAccountAsync(RealtimeAccountType.Customer, customerId, message, CancellationToken.None);
            }
            await realtime.PublishInventoryChangedAsync(0, CancellationToken.None);
        }
        return result;
    }

    // Nhân viên từ chối yêu cầu hủy của khách; không đụng món, tồn hay tiền.
    public async Task<OrderResult> RejectAsync(OrderActor actor, int orderId, int requestId,
        RejectCancellationRequest request, string key, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (actor.Type != "Staff") throw new UnauthorizedAccessException();
        Positive(orderId); Positive(requestId);
        var reason = NormalizeReason(request.Reason);
        ValidateKey(key);
        var expected = ParseVersion(request.ExpectedVersion);
        var hash = Hash(new { orderId, requestId, reason, version = request.ExpectedVersion });

        var result = await orders.ExecuteAsync<OrderResult>(async () =>
        {
            await orders.AuthorizeAsync(actor, "order.cancel", ct);
            var customerId = await orders.FindCustomerIdAsync(orderId, null, ct);
            await wallet.LockCustomerAsync(customerId, ct);
            var replay = await ReplayOrderAsync(actor, Route(orderId), key, hash, ct);
            if (replay is not null) return replay;
            await orders.LockRelatedSessionAsync(orderId, ct);
            // Từ chối không sửa đơn: đọc dưới khoá mà không gắn entity để ghi.
            var order = await orders.LockLinesAsync(orderId, ct) ?? throw new EntityNotFoundException("Không tìm thấy đơn.");
            if (!order.Version.SequenceEqual(expected)) throw Conflict("OrderVersionConflict", "Đơn đã thay đổi, cần đọc lại.");
            var pending = await orders.LockCancellationRequestAsync(orderId, requestId, ct)
                ?? throw new EntityNotFoundException("Không tìm thấy yêu cầu hủy của đơn này.");
            if (pending.Status != "Pending")
                throw Conflict("InvalidOrderTransition", "Yêu cầu hủy đã được xử lý.");
            var now = clock.GetUtcNow();
            pending.Status = "Rejected";
            pending.ResolvedAtUtc = now;
            pending.ResolvedByEmployeeId = actor.Id;
            pending.ResolutionReason = reason;
            orders.AddStatusHistory(new OrderStatusHistory { OrderId = orderId, OldStatus = order.Status, NewStatus = order.Status,
                ChangedBy = actor.Id, ActorType = "Staff", ChangedAt = now.UtcDateTime, Reason = "CancellationRejected" });
            SaveOperation(actor, Route(orderId), key, hash, orderId, now);
            await orders.SaveAsync(ct);
            return new OrderResult(await orders.ReadAsync(orderId, null, ct), false);
        }, ct);

        await PublishAsync(orderId, result.Order.CustomerId, ct);
        return result;
    }

    // Trả về true khi hủy món đã ghi một khoản hoàn mới vào ví.
    private async Task<bool> ApplyCancellationAsync(Order order, IReadOnlyList<OrderDetail> lines, OrderActor actor,
        string reason, DateTimeOffset now, CancellationToken ct)
    {
        var orderId = order.OrderId;
        await products.GetProductsForUpdateAsync(lines.Select(line => line.ProductId).ToArray(), ct);
        foreach (var line in lines.OrderBy(line => line.OrderDetailId))
        {
            if (line.Status != "Pending") throw new BusinessRuleException("Dòng món không còn chờ nhận.");
            line.Status = "Cancelled";
            line.CancelReason = reason;
            await inventory.ApplyReturnAsync(line.OrderDetailId, line.ProductId, line.Quantity,
                actor.EmployeeId, $"OrderReturn:{orderId}:{line.OrderDetailId}", ct);
        }

        // Hoàn tiền theo đúng phương thức đã trả. Cash đã thu bị chặn trước khi tới đây.
        var payments = await orders.PaymentsAsync(orderId, ct);
        var collected = payments.Where(row => row.Type == "Payment" && row.Status == "Succeeded")
            .OrderBy(row => row.PaymentId).ToArray();
        var original = collected.FirstOrDefault();
        var refundedToWallet = false;
        if (original is not null)
        {
            if (original.Method == "Wallet")
            {
                // Hoàn ví từng dòng theo netAmount snapshot; chỉ một lần mỗi nguồn dòng.
                foreach (var line in lines)
                {
                    var amount = line.UnitPrice * line.Quantity - line.DiscountAmount;
                    if (amount == 0) continue;
                    var source = line.OrderDetailId.ToString(CultureInfo.InvariantCulture);
                    var operationKey = $"OrderRefund:{orderId}:{source}";
                    var existing = payments.Where(row => row.Type == "Refund" && row.OrderDetailId == line.OrderDetailId).ToArray();
                    if (existing.Length > 0) continue;
                    var debitId = original.WalletTransactionId
                        ?? throw new BusinessRuleException("Khoản thu ví gốc không có ledger để hoàn.");
                    var credit = await wallet.RecordAsync(new WalletMutation(order.CustomerId, WalletMutationKind.Refund,
                        amount, "OrderRefund", "OrderDetail", source, operationKey,
                        new WalletActor(actor.Type, actor.EmployeeId), now, debitId, reason), ct);
                    if (credit.Replayed) continue;
                    refundedToWallet = true;
                    orders.AddPayment(new Payment
                    {
                        OrderId = orderId, OrderDetailId = line.OrderDetailId, RefundOfPaymentId = original.PaymentId,
                        WalletTransaction = credit.Entry, Type = "Refund", Method = "Wallet", Status = "Succeeded",
                        Amount = amount, OperationKey = operationKey, Reason = reason, CreatedAt = now,
                        ApprovedByEmployeeId = actor.EmployeeId, ApprovedAtUtc = now, PaymentTime = now,
                        ConfirmedAt = now, PaymentTimeBasis = "Confirmation",
                    });
                }
            }
            else if (original.Method == "ZaloPay")
            {
                // Gateway hoàn về phương thức gốc: ghi nghĩa vụ Pending chưa duyệt, không tự gửi provider.
                await RecordGatewayRefundObligationAsync(order, lines, original, actor, reason, now, ct);
            }
            else
            {
                // Cash đã thu bị khóa hủy; quản lý xử lý ngoại lệ tại quầy, không ghi khoản hoàn ở đây.
                throw new BusinessRuleException("CashCancellationLocked: đơn tiền mặt đã thu, quản lý xử lý tại quầy.");
            }
        }

        // Trạng thái đơn tính lại: hết dòng nào thì Cancelled, hết dòng nào thì Confirmed, còn lại Mixed.
        var statuses = order.Details.Select(line => line.Status).ToArray();
        var old = order.Status;
        order.Status = statuses.All(status => status == "Cancelled") ? "Cancelled"
            : statuses.All(status => status == "Confirmed") ? "Confirmed"
            : statuses.All(status => status == "Pending") ? "Pending" : "Mixed";
        order.StatusHistory.Add(new OrderStatusHistory { OldStatus = old, NewStatus = order.Status,
            ChangedBy = actor.Id, ActorType = actor.Type, ChangedAt = now.UtcDateTime, Reason = "OrderCancelled" });
        order.LastChangedAtUtc = now.UtcDateTime;

        return refundedToWallet;
    }

    // ZaloPay: ghi nghĩa vụ hoàn Pending chưa duyệt cho phần hủy chưa được hoàn.
    private async Task RecordGatewayRefundObligationAsync(Order order, IReadOnlyList<OrderDetail> lines,
        Payment original, OrderActor actor, string reason, DateTimeOffset now, CancellationToken ct)
    {
        var orderId = order.OrderId;
        var payments = await orders.PaymentsAsync(orderId, ct);
        // Each cancellation has its own immutable source and stable key. Multiple disjoint
        // partial cancellations must not be silently skipped because another refund is Pending.
        var sources = lines.Where(line => line.UnitPrice * line.Quantity - line.DiscountAmount > 0)
            .OrderBy(line => line.OrderDetailId).ToArray();
        var amount = sources.Sum(line => line.UnitPrice * line.Quantity - line.DiscountAmount);
        if (amount <= 0) return;
        var active = payments.Where(row => row.Type == "Refund" && row.Status is "Pending" or "Succeeded").ToArray();
        var covered = new HashSet<int>();
        foreach (var row in active)
        {
            var saved = RefundSources.ForValidation(order, original, row);
            if (row.RefundOfPaymentId != original.PaymentId || row.Method != "ZaloPay"
                || saved.Length == 0 || !RefundSources.MatchCancelled(order, row, saved)
                || saved.Any(item => !covered.Add(item.OrderDetailId)))
                throw Conflict("RefundSourceUnresolved", "Nguồn hoàn cũ chưa được đối soát.");
        }
        if (sources.Any(line => covered.Contains(line.OrderDetailId)) || active.Sum(row => row.Amount) + amount > original.Amount)
            throw Conflict("RefundSourceConflict", "Nguồn hoàn đã được giữ hoặc vượt khoản thu gốc.");
        var key = lines.Count == order.Details.Count
            ? $"OrderRefund:{orderId}:All" : $"OrderRefund:{orderId}:Items:{sources[0].OrderDetailId}";
        orders.AddPayment(new Payment
        {
            OrderId = orderId, RefundOfPaymentId = original.PaymentId, Type = "Refund", Method = "ZaloPay",
            Status = "Pending", Amount = amount, OperationKey = key,
            RefundSourceSnapshot = RefundSources.Capture(sources),
            Reason = reason, CreatedAt = now,
        });
    }

    // Yêu cầu Pending giao nhau dòng vừa hủy thì đóng thành Rejected cùng transaction.
    private async Task CloseOverlappingRequestsAsync(Order order, HashSet<int> cancelledDetailIds,
        OrderActor actor, string reason, DateTimeOffset now, CancellationToken ct, int? approvedRequestId)
    {
        var pending = await orders.PendingCancellationRequestsAsync(order.OrderId, ct);
        foreach (var request in pending)
        {
            if (approvedRequestId is int approved && request.CancellationRequestId == approved) continue;
            if (!request.Items.Any(item => cancelledDetailIds.Contains(item.OrderDetailId))) continue;
            var locked = await orders.LockCancellationRequestAsync(order.OrderId, request.CancellationRequestId, ct);
            if (locked is null || locked.Status != "Pending") continue;
            locked.Status = "Rejected";
            locked.ResolvedAtUtc = now;
            locked.ResolvedByEmployeeId = actor.Id;
            locked.ResolutionReason = "Dòng món đã được hủy trước khi duyệt yêu cầu.";
        }
    }

    // Chốn tranh chấp hủy/thu: Cash đã có khoản thu Succeeded thì mọi thao tác hủy bị chặn.
    private async Task EnsureNotCashCollectedAsync(int orderId, CancellationToken ct)
    {
        var payments = await orders.PaymentsAsync(orderId, ct);
        if (payments.Any(row => row.Type == "Payment" && row.Status == "Succeeded" && row.Method == "Cash"))
            throw Conflict("CashCancellationLocked", "Đã thu tiền mặt, liên hệ quản lý để xử lý tại quầy.");
    }

    // Chọn dòng cần hủy. itemIds null nghĩa là toàn bộ dòng còn hiệu lực.
    private static OrderLineSnapshotItem[] ResolveLines(OrderLineSnapshot order, int[]? itemIds)
    {
        var details = order.Items.ToArray();
        if (itemIds is null) return details;
        var selected = details.Where(line => itemIds.Contains(line.OrderDetailId)).ToArray();
        if (selected.Length != itemIds.Length)
            throw new EntityNotFoundException("Dòng món không thuộc đơn này.");
        return selected;
    }

    // Chọn dòng cần hủy trên đơn đang gắn để sửa.
    private static OrderDetail[] ResolveLines(Order order, int[]? itemIds)
    {
        var details = order.Details.ToArray();
        if (itemIds is null) return details;
        var selected = details.Where(line => itemIds.Contains(line.OrderDetailId)).ToArray();
        if (selected.Length != itemIds.Length)
            throw new EntityNotFoundException("Dòng món không thuộc đơn này.");
        return selected;
    }

    private async Task<OrderCancellationDto?> ReplayAsync(OrderActor actor, string route, string key, string hash, CancellationToken ct)
    {
        var existing = await orders.FindOperationAsync(actor, route, key, ct);
        if (existing is null) return null;
        if (existing.RequestHash != hash) throw Conflict("IdempotencyConflict", "Khóa đã dùng với nội dung khác.");
        var requests = await orders.CancellationRequestsAsync(existing.OrderId, ct);
        var saved = requests.OrderByDescending(row => row.RequestedAtUtc)
            .ThenByDescending(row => row.CancellationRequestId).FirstOrDefault();
        if (saved is null) return null;
        return new OrderCancellationDto(saved.CancellationRequestId, saved.OrderId,
            saved.Items.Select(item => item.OrderDetailId).Order().ToArray(),
            saved.Status, saved.Reason, saved.ResolutionReason, saved.RequestedAtUtc, saved.ResolvedAtUtc);
    }

    // Replay của thao tác nhân viên trả lại OrderDto hiện tại, không tạo side effect mới.
    private async Task<OrderResult?> ReplayOrderAsync(OrderActor actor, string route, string key, string hash, CancellationToken ct)
    {
        var existing = await orders.FindOperationAsync(actor, route, key, ct);
        if (existing is null) return null;
        if (existing.RequestHash != hash) throw Conflict("IdempotencyConflict", "Khóa đã dùng với nội dung khác.");
        return new OrderResult(await orders.ReadAsync(existing.OrderId, null, ct), true);
    }

    private void SaveOperation(OrderActor actor, string route, string key, string hash, int orderId, DateTimeOffset now) =>
        orders.AddOperation(new OrderOperation { ActorType = actor.Type, ActorId = actor.Id, Route = route,
            Key = key, RequestHash = hash, OrderId = orderId, CreatedAtUtc = now.UtcDateTime });

    private async Task PublishAsync(int orderId, int customerId, CancellationToken ct)
    {
        var message = new RealtimeEvent(Guid.NewGuid(), "OrderChanged", orderId, clock.GetUtcNow());
        await realtime.PublishToPermissionAsync("order.view", message, CancellationToken.None);
        await realtime.PublishToAccountAsync(RealtimeAccountType.Customer, customerId, message, CancellationToken.None);
    }

    private static string Route(int orderId) => $"cancel:{orderId}";
    private static int[]? NormalizeItemIds(List<int>? itemIds)
    {
        if (itemIds is null) return null;
        if (itemIds.Count == 0) throw Invalid("Tập món hủy không được rỗng.");
        if (itemIds.Any(id => id <= 0)) throw Invalid("Mã dòng món không hợp lệ.");
        if (itemIds.Count != itemIds.Distinct().Count()) throw Invalid("Tập món hủy không được trùng.");
        return itemIds.Order().ToArray();
    }
    private static string NormalizeReason(string reason)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw Invalid("Cần nêu lý do hủy.");
        var trimmed = reason.Trim();
        if (trimmed.Length > 250) throw Invalid("Lý do hủy tối đa 250 ký tự.");
        return trimmed;
    }
    private static void Positive(int id) { if (id <= 0) throw Invalid("ID phải là số nguyên dương."); }
    private static void ValidateKey(string key)
    {
        if (key is null || key.Length is < 8 or > 100 || key.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or ':' or '-')))
            throw Invalid("Idempotency-Key cần 8–100 ký tự ASCII chữ, số hoặc ._:-.");
    }
    private static byte[] ParseVersion(string version)
    {
        try { var bytes = Convert.FromBase64String(version ?? ""); if (bytes.Length == 8) return bytes; }
        catch (FormatException) { }
        throw Invalid("expectedVersion phải là rowversion base64 8 byte.");
    }
    private static string Hash<T>(T value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value))));
    private static ValidationException Invalid(string message) => new(message);
    private static OrderRuleException Conflict(string code, string message) => new(code, message);
}
