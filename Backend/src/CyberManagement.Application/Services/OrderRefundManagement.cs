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

namespace CyberManagement.Application.Services;

// Quản trị khoản hoàn của đơn: đọc, duyệt và tạo phương án thay thế cho khoản hoàn ZaloPay Failed.
// Không tự gửi provider và không tự cộng ví; worker gửi sau khi duyệt (mục 7.2/7.4 contract checkout).
// Việc gửi hoàn tới provider thuộc adapter của Minh (S3-M-2); task này chỉ ghi nghĩa vụ và duyệt.
public sealed class OrderRefundManagement(IOrderRepository orders, IRealtimePublisher realtime, TimeProvider clock)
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
        var items = refunds.Select(refund => Map(refund, refunds, order.Version, actor)).ToArray();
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
        return Map(refund, refunds, order.Version, actor);
    }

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

        var result = await orders.ExecuteAsync<RefundDto>(async () =>
        {
            await orders.AuthorizeAsync(actor, "order.view", ct);
            await orders.AuthorizeAsync(actor, "payment.refund", ct);
            var customerId = await orders.FindCustomerIdAsync(orderId, null, ct);
            var replay = await ReplayAsync(actor, Route(orderId), key, hash, ct);
            if (replay is not null) return replay;
            await orders.LockRelatedSessionAsync(orderId, ct);
            var order = await orders.LockAsync(orderId, ct) ?? throw new EntityNotFoundException("Không tìm thấy đơn.");
            if (!order.Version.SequenceEqual(expected)) throw Conflict("OrderVersionConflict", "Đơn đã thay đổi, cần đọc lại.");
            var refund = await orders.LockRefundAsync(orderId, refundId, ct)
                ?? throw new EntityNotFoundException("Không tìm thấy khoản hoàn của đơn này.");
            // Chỉ khoản hoàn ZaloPay Pending chưa duyệt mới được duyệt.
            if (refund.Method != "ZaloPay" || refund.Status != "Pending")
                throw Conflict("InvalidRefundTransition", "Chỉ khoản hoàn ZaloPay đang chờ duyệt mới được duyệt.");
            if (refund.ApprovedByEmployeeId is not null)
                throw Conflict("InvalidRefundTransition", "Khoản hoàn đã được duyệt.");
            var now = clock.GetUtcNow();
            refund.ApprovedByEmployeeId = actor.Id;
            refund.ApprovedAtUtc = now;
            order.LastChangedAtUtc = now.UtcDateTime;
            SaveOperation(actor, Route(orderId), key, hash, orderId, now);
            await orders.SaveAsync(ct);
            var refunds = await orders.RefundsAsync(orderId, ct);
            var saved = refunds.Single(row => row.PaymentId == refundId);
            var dto = Map(saved, refunds, Convert.ToBase64String(order.Version), actor);
            await PublishAsync(orderId, customerId, ct);
            return dto;
        }, ct);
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

        var result = await orders.ExecuteAsync<RefundDto>(async () =>
        {
            await orders.AuthorizeAsync(actor, "order.view", ct);
            await orders.AuthorizeAsync(actor, "payment.refund", ct);
            var customerId = await orders.FindCustomerIdAsync(orderId, null, ct);
            var replay = await ReplayAsync(actor, Route(orderId), key, hash, ct);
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
            if (attempts.Any(attempt => attempt.Status is "Submitted" or "Processing"))
                throw Conflict("RefundReplacementNotAllowed", "Khoản hoàn đang được xử lý, chưa thể tạo phương án thay thế.");
            // Nguồn hủy đã hoàn hoặc đang giữ thì không đủ cho khoản mới.
            var sourceItems = SourceItemsOf(failed);
            var alreadyCovered = refunds.Where(row => row.PaymentId != failedRefundId
                    && row.Status is "Pending" or "Succeeded")
                .SelectMany(row => SourceItemsOf(row)).ToArray();
            var coveredByDetail = alreadyCovered.GroupBy(item => item.OrderDetailId)
                .ToDictionary(group => group.Key, group => group.Sum(item => item.Amount));
            foreach (var source in sourceItems)
            {
                var covered = coveredByDetail.TryGetValue(source.OrderDetailId, out var sum) ? sum : 0m;
                // Nếu nguồn hủy đã được hoàn hoặc đang giữ bởi khoản khác thì không tạo thêm khoản cho nó.
                if (covered > 0m)
                    throw Conflict("RefundReplacementNotAllowed", "Nguồn hủy đã được hoàn hoặc đang giữ, không đủ điều kiện hoàn tiếp.");
            }
            // Không vượt hạn mức khoản thu gốc: khoản thu nằm ngoài danh sách khoản hoàn.
            var original = (await orders.PaymentsAsync(orderId, ct))
                .Where(row => row.Type == "Payment" && row.Status == "Succeeded")
                .OrderBy(row => row.PaymentId).FirstOrDefault()
                ?? throw Conflict("RefundReplacementNotAllowed", "Không tìm thấy khoản thu gốc của đơn.");
            var totalRefunded = refunds.Where(row => row.Status == "Succeeded").Sum(row => row.Amount);
            if (totalRefunded + failed.Amount > original.Amount)
                throw Conflict("RefundReplacementNotAllowed", "Tổng hoàn vượt khoản thu gốc của đơn.");

            var now = clock.GetUtcNow();
            var replacement = new Payment
            {
                OrderId = orderId, RefundOfPaymentId = failed.RefundOfPaymentId ?? original.PaymentId,
                ReplacementOfRefundId = failedRefundId, Type = "Refund", Method = "ZaloPay", Status = "Pending",
                Amount = failed.Amount, OperationKey = $"OrderRefundReplacement:{failedRefundId}",
                Reason = reason, CreatedAt = now,
            };
            orders.AddPayment(replacement);
            order.LastChangedAtUtc = now.UtcDateTime;
            orders.AddAudit(new AuditLog { EntityType = "Payment", EntityId = failedRefundId,
                Action = $"ReplacementCreated:{replacement.PaymentId}", CreatedAt = now.UtcDateTime });
            SaveOperation(actor, Route(orderId), key, hash, orderId, now);
            await orders.SaveAsync(ct);
            var updated = await orders.RefundsAsync(orderId, ct);
            var saved = updated.Single(row => row.PaymentId == replacement.PaymentId);
            var dto = Map(saved, updated, Convert.ToBase64String(order.Version), actor);
            await PublishAsync(orderId, customerId, ct);
            return dto;
        }, ct);
        return result;
    }

    private static RefundSourceItemDto[] SourceItemsOf(Payment refund) =>
        refund.OrderDetailId is int detailId
            ? [new RefundSourceItemDto(detailId, refund.Amount)]
            : [];

    private RefundDto Map(Payment refund, IReadOnlyList<Payment> all, string orderVersion, OrderActor actor)
    {
        var replacedBy = all.FirstOrDefault(row => row.ReplacementOfRefundId == refund.PaymentId)?.PaymentId;
        var canApprove = refund.Method == "ZaloPay" && refund.Status == "Pending" && refund.ApprovedByEmployeeId is null;
        var canReplace = refund.Method == "ZaloPay" && refund.Status == "Failed"
            && refund.ReplacementOfRefundId is null && replacedBy is null;
        return new RefundDto(refund.PaymentId, refund.OrderId ?? 0, refund.RefundOfPaymentId ?? 0,
            refund.OrderDetailId, SourceItemsOf(refund), refund.Amount, refund.Method, refund.Status,
            refund.Reason ?? string.Empty, refund.CreatedAt, refund.ApprovedByEmployeeId, refund.ApprovedAtUtc,
            refund.Status == "Failed" ? "Yêu cầu hoàn thất bại, cần xử lý tiếp." : null,
            refund.ReplacementOfRefundId, replacedBy, canApprove, canReplace, orderVersion);
    }

    private async Task<RefundDto?> ReplayAsync(OrderActor actor, string route, string key, string hash, CancellationToken ct)
    {
        var existing = await orders.FindOperationAsync(actor, route, key, ct);
        if (existing is null) return null;
        if (existing.RequestHash != hash) throw Conflict("IdempotencyConflict", "Khóa đã dùng với nội dung khác.");
        var refunds = await orders.RefundsAsync(existing.OrderId, ct);
        var order = await orders.ReadAsync(existing.OrderId, null, ct);
        var saved = refunds.OrderByDescending(row => row.CreatedAt).ThenByDescending(row => row.PaymentId).FirstOrDefault();
        return saved is null ? null : Map(saved, refunds, order.Version, actor);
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
