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
using CyberManagement.Domain.Entities;
using CyberManagement.Application.Wallets;

namespace CyberManagement.Application.Services;

// Quản trị duyệt, đối soát và thay thế khoản hoàn. Worker gọi provider sau khi khoản hoàn được duyệt.
public sealed class OrderRefundManagement(IOrderRepository orders, IRealtimePublisher realtime, TimeProvider clock,
    IWalletLedgerWriter wallet, IInvoiceService invoices)
{
    // Đọc danh sách khoản hoàn của đơn, gồm cả Pending/Succeeded/Failed.
    public async Task<RefundPageDto> ListAsync(OrderActor actor, int orderId, int page, int pageSize,
        CancellationToken ct = default)
    {
        if (actor.Type != "Staff") throw new UnauthorizedAccessException();
        Positive(orderId);
        if (page < 1 || pageSize is < 1 or > 100 || (long)(page - 1) * pageSize > int.MaxValue)
            throw Invalid("Bộ lọc hoặc phân trang không hợp lệ.");
        await orders.AuthorizeAsync(actor, "order.view", ct);
        await orders.AuthorizeAsync(actor, "payment.refund", ct);
        await orders.FindCustomerIdAsync(orderId, null, ct);
        var refunds = await orders.RefundsAsync(orderId, ct);
        var order = await orders.ReadAsync(orderId, null, ct);
        var blocked = await orders.PartialRefundBlockedIdsAsync(orderId, ct);
        var items = refunds.Select(refund => Map(refund, refunds, order.Version, blocked.Contains(refund.PaymentId))).ToArray();
        var pageItems = items.Skip((page - 1) * pageSize).Take(pageSize).ToArray();
        return new RefundPageDto(pageItems, page, pageSize, items.Length);
    }

    // Đọc chi tiết một khoản hoàn; Refund phải thuộc đúng orderId trên route.
    public async Task<RefundDto> GetAsync(OrderActor actor, int orderId, int refundId, CancellationToken ct = default)
    {
        if (actor.Type != "Staff") throw new UnauthorizedAccessException();
        Positive(orderId); Positive(refundId);
        await orders.AuthorizeAsync(actor, "order.view", ct);
        await orders.AuthorizeAsync(actor, "payment.refund", ct);
        await orders.FindCustomerIdAsync(orderId, null, ct);
        var refunds = await orders.RefundsAsync(orderId, ct);
        var refund = refunds.SingleOrDefault(row => row.PaymentId == refundId)
            ?? throw new EntityNotFoundException("Không tìm thấy khoản hoàn của đơn này.");
        var order = await orders.ReadAsync(orderId, null, ct);
        var dto = await MapWithRestrictionsAsync(orderId, refund, refunds, order.Version, ct);
        if (refund.Method != "ZaloPay" || refund.Status != "Pending" || refund.ApprovedAtUtc is null) return dto;
        var attempts = await orders.RefundAttemptsAsync(refundId, ct);
        if (attempts.Count != 1) return dto;
        var attempt = attempts[0];
        return dto with { Reconciliation = new(attempt.RefundAttemptId, attempt.ProviderAppId,
            attempt.MerchantRefundId, attempt.LastQueriedAt, CanCloseUnexecuted(attempt)) };
    }

    // Record a terminal decision supplied by provider support. A QueryRefund NotFound
    // by itself never closes an attempt or authorizes another submission.
    public async Task<RefundDto> CloseUnexecutedAsync(OrderActor actor, int orderId, int refundId,
        CloseUnexecutedRefundRequest request, string key, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (actor.Type != "Staff") throw new UnauthorizedAccessException();
        Positive(orderId); Positive(refundId); Positive(request.AttemptId);
        ValidateKey(key);
        var reference = request.ProviderCaseReference?.Trim();
        if (!request.ProviderConfirmedNotExecuted || reference is null || reference.Length is < 4 or > 100
            || reference.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_' or '.' or '/')))
            throw Invalid("Cần mã hồ sơ ZaloPay xác nhận attempt đã đóng và tiền không được hoàn.");
        var expected = ParseVersion(request.ExpectedVersion);
        var route = $"refund-reconcile:{orderId}";
        var hash = Hash(new { orderId, refundId, request.AttemptId, reference, version = request.ExpectedVersion });
        await orders.AuthorizeAsync(actor, "order.view", ct);
        await orders.AuthorizeAsync(actor, "payment.refund", ct);
        await using var dispatch = await orders.TryAcquireRefundDispatchAsync(refundId, ct);
        if (dispatch is null)
            throw Conflict("RefundReconciliationNotAllowed", "Worker đang gửi lệnh hoàn. Hãy kiểm tra lại kết quả trước khi đối soát.");
        int customerId = 0;
        var changed = false;
        var result = await orders.ExecuteAsync(async () =>
        {
            await orders.AuthorizeAsync(actor, "order.view", ct);
            await orders.AuthorizeAsync(actor, "payment.refund", ct);
            customerId = await orders.FindCustomerIdAsync(orderId, null, ct);
            await wallet.LockCustomerAsync(customerId, ct);
            var replay = await ReplayAsync(actor, route, key, hash, refundId, false, ct);
            if (replay is not null) return replay;
            await orders.LockRelatedSessionAsync(orderId, ct);
            var order = await orders.LockAsync(orderId, ct) ?? throw new EntityNotFoundException("Không tìm thấy đơn.");
            if (!order.Version.SequenceEqual(expected)) throw Conflict("OrderVersionConflict", "Đơn đã thay đổi, cần đọc lại.");
            var refund = await orders.LockRefundAsync(orderId, refundId, ct)
                ?? throw new EntityNotFoundException("Không tìm thấy khoản hoàn của đơn này.");
            var attempts = await orders.RefundAttemptsAsync(refundId, ct);
            if (refund.Method != "ZaloPay" || refund.Status != "Pending" || refund.ApprovedAtUtc is null
                || attempts.Count != 1 || attempts[0].RefundAttemptId != request.AttemptId)
                throw Conflict("RefundReconciliationNotAllowed", "Khoản hoàn hoặc attempt không còn đủ điều kiện đối soát.");
            var attempt = await orders.LockRefundAttemptAsync(refundId, request.AttemptId, ct);
            if (attempt is null || !CanCloseUnexecuted(attempt))
                throw Conflict("RefundReconciliationNotAllowed", "Cần kết quả QueryRefund không tìm thấy và chưa có xác nhận đã gửi.");
            var original = await orders.LockZaloPayPaymentAsync(orderId, ct);
            var sources = RefundSources.ForValidation(order, original, refund);
            if (original.Status != "Succeeded" || original.PaymentId != refund.RefundOfPaymentId
                || !RefundSources.MatchCancelled(order, refund, sources))
                throw Conflict("RefundReconciliationNotAllowed", "Nguồn hoàn chưa được đối soát.");

            var now = clock.GetUtcNow();
            refund.RefundSourceSnapshot ??= JsonSerializer.Serialize(sources);
            attempt.Status = "Failed";
            refund.Status = "Failed";
            order.LastChangedAtUtc = now.UtcDateTime > order.LastChangedAtUtc ? now.UtcDateTime : order.LastChangedAtUtc.AddTicks(1);
            orders.AddAudit(new AuditLog { EmployeeId = actor.Id, EntityType = "Payment", EntityId = refundId,
                Action = "RefundReconciliation:ProviderConfirmedNotExecuted", CreatedAt = now.UtcDateTime,
                ResponseJson = JsonSerializer.Serialize(new { request.AttemptId, ProviderCaseReference = reference }) });
            SaveOperation(actor, route, key, hash, orderId, now);
            await orders.SaveAsync(ct);
            await invoices.ApplyFinancialChangeAsync(orderId, null, ct);
            var refunds = await orders.RefundsAsync(orderId, ct);
            changed = true;
            return await MapWithRestrictionsAsync(orderId, refunds.Single(row => row.PaymentId == refundId),
                refunds, Convert.ToBase64String(order.Version), ct);
        }, ct);
        if (changed) await PublishAsync(orderId, customerId, ct);
        return result;
    }

    private static bool CanCloseUnexecuted(RefundAttempt attempt) => attempt is
    {
        Status: "NotFound", LastApi: "QueryRefund", LastReturnCode: 2, LastSubReturnCode: -101,
        GatewayRefundId: null, LastQueriedAt: not null
    };

    // Duyệt khoản hoàn ZaloPay. Chỉ ghi thông tin duyệt; chưa đồng nghĩa đã hoàn.
    public async Task<RefundDto> ApproveAsync(OrderActor actor, int orderId, int refundId,
        OrderVersionRequest request, string key, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (actor.Type != "Staff") throw new UnauthorizedAccessException();
        Positive(orderId); Positive(refundId);
        ValidateKey(key);
        var expected = ParseVersion(request.ExpectedVersion);
        var hash = Hash(new { orderId, refundId, version = request.ExpectedVersion });

        var changed = false;
        int customerId = 0;
        var result = await orders.ExecuteAsync<RefundDto>(async () =>
        {
            await orders.AuthorizeAsync(actor, "order.view", ct);
            await orders.AuthorizeAsync(actor, "payment.refund", ct);
            customerId = await orders.FindCustomerIdAsync(orderId, null, ct);
            await wallet.LockCustomerAsync(customerId, ct);
            var replay = await ReplayAsync(actor, Route(orderId), key, hash, refundId, false, ct);
            if (replay is not null) return replay;
            await orders.LockRelatedSessionAsync(orderId, ct);
            var order = await orders.LockAsync(orderId, ct) ?? throw new EntityNotFoundException("Không tìm thấy đơn.");
            if (!order.Version.SequenceEqual(expected)) throw Conflict("OrderVersionConflict", "Đơn đã thay đổi, cần đọc lại.");
            var refund = await orders.LockRefundAsync(orderId, refundId, ct)
                ?? throw new EntityNotFoundException("Không tìm thấy khoản hoàn của đơn này.");
            // Chỉ khoản hoàn ZaloPay Pending chưa duyệt mới được duyệt.
            if (refund.Method != "ZaloPay" || refund.Status != "Pending")
                throw Conflict("InvalidRefundTransition", "Chỉ khoản hoàn ZaloPay đang chờ duyệt mới được duyệt.");
            if (refund.ApprovedByEmployeeId is not null || refund.ApprovedAtUtc is not null)
                throw Conflict("InvalidRefundTransition", "Khoản hoàn đã được duyệt.");
            var original = await orders.LockZaloPayPaymentAsync(orderId, ct);
            var active = (await orders.RefundsAsync(orderId, ct)).Where(row => row.Status is "Pending" or "Succeeded").ToArray();
            var covered = new HashSet<int>();
            if (original.Status != "Succeeded" || refund.RefundOfPaymentId != original.PaymentId
                || refund.Amount is < 1 or > 999_999_999 || refund.Amount != decimal.Truncate(refund.Amount)
                || active.Sum(row => row.Amount) > original.Amount)
                throw Conflict("RefundApprovalNotAllowed", "Khoản hoàn vượt hạn mức hoặc không có khoản thu gốc.");
            foreach (var row in active)
            {
                var sources = RefundSources.ForValidation(order, original, row);
                if (row.RefundOfPaymentId != original.PaymentId || row.Method != "ZaloPay"
                    || !RefundSources.MatchCancelled(order, row, sources) || sources.Any(item => !covered.Add(item.OrderDetailId)))
                    throw Conflict("RefundApprovalNotAllowed", "Nguồn hoàn chưa được đối soát hoặc đã giữ trùng.");
            }
            var now = clock.GetUtcNow();
            refund.ApprovedByEmployeeId = actor.Id;
            refund.ApprovedAtUtc = now;
            order.LastChangedAtUtc = now.UtcDateTime > order.LastChangedAtUtc ? now.UtcDateTime : order.LastChangedAtUtc.AddTicks(1);
            orders.AddAudit(new AuditLog { EmployeeId = actor.Id, EntityType = "Payment", EntityId = refundId,
                Action = "RefundApproved", CreatedAt = now.UtcDateTime });
            SaveOperation(actor, Route(orderId), key, hash, orderId, now);
            await orders.SaveAsync(ct);
            var refunds = await orders.RefundsAsync(orderId, ct);
            var saved = refunds.Single(row => row.PaymentId == refundId);
            var dto = Map(saved, refunds, Convert.ToBase64String(order.Version));
            changed = true;
            return dto;
        }, ct);
        if (changed) await PublishAsync(orderId, customerId, ct);
        return result;
    }

    // Tạo phương án thay thế cho khoản hoàn ZaloPay Failed đủ điều kiện. Không hủy lại món.
    public async Task<RefundDto> ReplaceAsync(OrderActor actor, int orderId, int failedRefundId,
        RefundReplacementRequest request, string key, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (actor.Type != "Staff") throw new UnauthorizedAccessException();
        Positive(orderId); Positive(failedRefundId);
        var reason = NormalizeReason(request.Reason);
        ValidateKey(key);
        var expected = ParseVersion(request.ExpectedVersion);
        var hash = Hash(new { orderId, failedRefundId, reason, version = request.ExpectedVersion });

        await orders.AuthorizeAsync(actor, "order.view", ct);
        await orders.AuthorizeAsync(actor, "payment.refund", ct);
        await using var dispatch = await orders.TryAcquireRefundDispatchAsync(failedRefundId, ct);
        if (dispatch is null)
            throw Conflict("RefundReplacementNotAllowed", "Worker đang gửi lệnh hoàn cũ. Hãy kiểm tra lại kết quả trước khi thay thế.");
        var changed = false;
        int customerId = 0;
        var result = await orders.ExecuteAsync<RefundDto>(async () =>
        {
            await orders.AuthorizeAsync(actor, "order.view", ct);
            await orders.AuthorizeAsync(actor, "payment.refund", ct);
            customerId = await orders.FindCustomerIdAsync(orderId, null, ct);
            await wallet.LockCustomerAsync(customerId, ct);
            var replay = await ReplayAsync(actor, Route(orderId), key, hash, failedRefundId, true, ct);
            if (replay is not null) return replay;
            await orders.LockRelatedSessionAsync(orderId, ct);
            var order = await orders.LockAsync(orderId, ct) ?? throw new EntityNotFoundException("Không tìm thấy đơn.");
            if (!order.Version.SequenceEqual(expected)) throw Conflict("OrderVersionConflict", "Đơn đã thay đổi, cần đọc lại.");
            var failed = await orders.LockRefundAsync(orderId, failedRefundId, ct)
                ?? throw new EntityNotFoundException("Không tìm thấy khoản hoàn của đơn này.");
            // Tiền nhiệm phải là Refund ZaloPay Failed của đúng đơn này.
            if (failed.Method != "ZaloPay" || failed.Status != "Failed")
                throw Conflict("RefundReplacementNotAllowed", "Chỉ khoản hoàn ZaloPay đã thất bại mới được thay thế.");
            if (failed.ReplacementOfRefundId is not null)
                throw Conflict("RefundReplacementNotAllowed", "Khoản hoàn này đã là tiền nhiệm của một yêu cầu khác.");
            // Mỗi tiền nhiệm tối đa một yêu cầu thay thế trực tiếp.
            var refunds = await orders.RefundsAsync(orderId, ct);
            if (refunds.Any(row => row.ReplacementOfRefundId == failedRefundId))
                throw Conflict("RefundReplacementConflict", "Khoản hoàn này đã có yêu cầu thay thế.");
            // Mọi attempt cũ phải đã chốt; không còn attempt đang gửi/xử lý/chưa rõ.
            var attempts = await orders.RefundAttemptsAsync(failedRefundId, ct);
            if (attempts.Any(attempt => attempt.Status != "Failed"))
                throw Conflict("RefundReplacementNotAllowed", "Khoản hoàn đang được xử lý, chưa thể tạo phương án thay thế.");
            var original = (await orders.PaymentsAsync(orderId, ct)).SingleOrDefault(row =>
                row.PaymentId == failed.RefundOfPaymentId && row.Type == "Payment" && row.Status == "Succeeded" && row.Method == "ZaloPay")
                ?? throw Conflict("RefundReplacementNotAllowed", "Không tìm thấy khoản thu gốc của đơn.");
            if ((await orders.PartialRefundBlockedIdsAsync(orderId, ct)).Contains(failedRefundId))
                throw Conflict("RefundReplacementNotAllowed", "ZaloPay đã xác nhận giao dịch không hỗ trợ hoàn từng phần.");
            // Replacements must copy the immutable source. A legacy ambiguous aggregate is held for reconciliation.
            var sourceItems = RefundSources.Read(failed);
            if (!RefundSources.MatchCancelled(order, failed, sourceItems))
                throw Conflict("RefundReplacementNotAllowed", "Nguồn hoàn cũ chưa được đối soát.");
            var active = refunds.Where(row => row.Status is "Pending" or "Succeeded").ToArray();
            var covered = new HashSet<int>();
            foreach (var row in active)
            {
                var items = RefundSources.ForValidation(order, original, row);
                if (row.RefundOfPaymentId != original.PaymentId || !RefundSources.MatchCancelled(order, row, items)
                    || items.Any(item => !covered.Add(item.OrderDetailId)))
                    throw Conflict("RefundReplacementNotAllowed", "Nguồn hoàn đang giữ chưa được đối soát.");
            }
            if (sourceItems.Any(item => covered.Contains(item.OrderDetailId)) || active.Sum(row => row.Amount) + failed.Amount > original.Amount)
                throw Conflict("RefundReplacementNotAllowed", "Nguồn đã được giữ hoặc tổng hoàn vượt khoản thu gốc.");

            var now = clock.GetUtcNow();
            var replacement = new Payment
            {
                OrderId = orderId, RefundOfPaymentId = failed.RefundOfPaymentId ?? original.PaymentId,
                ReplacementOfRefundId = failedRefundId, Type = "Refund", Method = "ZaloPay", Status = "Pending",
                Amount = failed.Amount, OrderDetailId = failed.OrderDetailId, RefundSourceSnapshot = failed.RefundSourceSnapshot, OperationKey = $"OrderRefundReplacement:{failedRefundId}",
                Reason = reason, CreatedAt = now,
            };
            orders.AddPayment(replacement);
            order.LastChangedAtUtc = now.UtcDateTime > order.LastChangedAtUtc ? now.UtcDateTime : order.LastChangedAtUtc.AddTicks(1);
            await orders.SaveAsync(ct); // Generate the replacement ID before writing its audit.
            orders.AddAudit(new AuditLog { EntityType = "Payment", EntityId = failedRefundId,
                Action = $"ReplacementCreated:{replacement.PaymentId}", CreatedAt = now.UtcDateTime });
            SaveOperation(actor, Route(orderId), key, hash, orderId, now);
            await orders.SaveAsync(ct);
            var updated = await orders.RefundsAsync(orderId, ct);
            var saved = updated.Single(row => row.PaymentId == replacement.PaymentId);
            var dto = Map(saved, updated, Convert.ToBase64String(order.Version));
            changed = true;
            return dto;
        }, ct);
        if (changed) await PublishAsync(orderId, customerId, ct);
        return result;
    }

    private static RefundSourceItemDto[] SourceItemsOf(Payment refund) => RefundSources.Read(refund);

    private async Task<RefundDto> MapWithRestrictionsAsync(int orderId, Payment refund, IReadOnlyList<Payment> all,
        string orderVersion, CancellationToken ct) =>
        Map(refund, all, orderVersion, refund.Status == "Failed"
            && (await orders.PartialRefundBlockedIdsAsync(orderId, ct)).Contains(refund.PaymentId));

    private static RefundDto Map(Payment refund, IReadOnlyList<Payment> all, string orderVersion, bool partialRefundBlocked = false)
    {
        var replacedBy = all.FirstOrDefault(row => row.ReplacementOfRefundId == refund.PaymentId)?.PaymentId;
        var canApprove = refund.Method == "ZaloPay" && refund.Status == "Pending" && refund.ApprovedByEmployeeId is null;
        var canReplace = refund.Method == "ZaloPay" && refund.Status == "Failed" && !partialRefundBlocked
            && refund.ReplacementOfRefundId is null && replacedBy is null && SourceItemsOf(refund).Length > 0;
        var failureReason = partialRefundBlocked ? "ZaloPay đã xác nhận giao dịch không hỗ trợ hoàn từng phần."
            : refund.Status == "Failed" ? "Yêu cầu hoàn thất bại, cần xử lý tiếp." : null;
        return new RefundDto(refund.PaymentId, refund.OrderId ?? 0, refund.RefundOfPaymentId ?? 0,
            refund.OrderDetailId, SourceItemsOf(refund), refund.Amount, refund.Method, refund.Status,
            refund.Reason ?? string.Empty, refund.CreatedAt, refund.ApprovedByEmployeeId, refund.ApprovedAtUtc,
            failureReason,
            refund.ReplacementOfRefundId, replacedBy, canApprove, canReplace, orderVersion);
    }

    private async Task<RefundDto?> ReplayAsync(OrderActor actor, string route, string key, string hash, int refundId, bool replacement, CancellationToken ct)
    {
        var existing = await orders.FindOperationAsync(actor, route, key, ct);
        if (existing is null) return null;
        if (existing.RequestHash != hash) throw Conflict("IdempotencyConflict", "Khóa đã dùng với nội dung khác.");
        var refunds = await orders.RefundsAsync(existing.OrderId, ct);
        var order = await orders.ReadAsync(existing.OrderId, null, ct);
        var saved = refunds.SingleOrDefault(row => replacement ? row.ReplacementOfRefundId == refundId : row.PaymentId == refundId)
            ?? throw Conflict("RefundReplayUnresolved", "Không tìm thấy khoản hoàn của thao tác đã lưu.");
        return await MapWithRestrictionsAsync(existing.OrderId, saved, refunds, order.Version, ct);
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

    private static string Route(int orderId) => $"refund:{orderId}";
    private static string NormalizeReason(string reason)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw Invalid("Cần nêu lý do hoặc phương án xử lý.");
        var trimmed = reason.Trim();
        if (trimmed.Length > 250) throw Invalid("Lý do tối đa 250 ký tự.");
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
