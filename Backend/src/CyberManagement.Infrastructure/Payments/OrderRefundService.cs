using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using CyberManagement.Application.DTOs.Orders;
using CyberManagement.Application.DTOs.Realtime;
using CyberManagement.Application.Exceptions;
using CyberManagement.Application.Interfaces.Repositories;
using CyberManagement.Application.Interfaces.Services;
using CyberManagement.Application.Wallets;
using CyberManagement.Domain.Entities;
using CyberManagement.Infrastructure.Persistance;
using Microsoft.EntityFrameworkCore;

namespace CyberManagement.Infrastructure.Payments;

// Administrative entry point for existing refund obligations, including late verified payments.
public sealed class OrderRefundService(ApplicationDbContext db, IOrderRepository orders, IWalletLedgerWriter wallet,
    IRealtimePublisher realtime, TimeProvider clock) : IOrderRefundService
{
    public async Task<RefundPageDto> ListAsync(OrderActor actor, int orderId, int page, int pageSize, CancellationToken ct)
    {
        if (page < 1 || pageSize is < 1 or > 100 || (long)(page - 1) * pageSize > int.MaxValue)
            throw new ValidationException("page/pageSize không hợp lệ.");
        await AuthorizeAsync(actor, ct);
        var customerId = await orders.FindCustomerIdAsync(orderId, null, ct);
        return await orders.ExecuteAsync(async () =>
        {
            var order = await LockAsync(orderId, customerId, ct);
            var query = db.Payments.AsNoTracking().Where(p => p.OrderId == orderId && p.Type == "Refund");
            var total = await query.CountAsync(ct);
            var rows = await query.OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.PaymentId)
                .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
            return new RefundPageDto(rows.Select(p => Map(order, p)).ToArray(), page, pageSize, total);
        }, ct);
    }

    public async Task<RefundDto> GetAsync(OrderActor actor, int orderId, int refundId, CancellationToken ct)
    {
        await AuthorizeAsync(actor, ct);
        var customerId = await orders.FindCustomerIdAsync(orderId, null, ct);
        return await orders.ExecuteAsync(async () => Map(await LockAsync(orderId, customerId, ct),
            await FindAsync(orderId, refundId, ct)), ct);
    }

    public async Task<(RefundDto Refund, bool Replayed)> ApproveAsync(OrderActor actor, int orderId, int refundId,
        string expectedVersion, string key, CancellationToken ct)
    {
        await AuthorizeAsync(actor, ct);
        if (key is null || key.Length is < 8 or > 100 || key.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or ':' or '-')))
            throw new ValidationException("Idempotency-Key cần 8–100 ký tự ASCII chữ, số hoặc ._:-.");
        byte[] version;
        try { version = Convert.FromBase64String(expectedVersion ?? ""); }
        catch (FormatException) { throw new ValidationException("expectedVersion không hợp lệ."); }
        if (version.Length != 8) throw new ValidationException("expectedVersion phải là rowversion base64 8 byte.");
        var hash = Convert.ToHexString(SHA256.HashData(version));
        var route = $"refund-approve:{orderId}:{refundId}";
        var customerId = await orders.FindCustomerIdAsync(orderId, null, ct);
        var result = await orders.ExecuteAsync(async () =>
        {
            var order = await LockAsync(orderId, customerId, ct);
            var refund = await FindAsync(orderId, refundId, ct);
            var existing = await orders.FindOperationAsync(actor, route, key, ct);
            if (existing is not null)
            {
                if (existing.RequestHash != hash) throw new OrderRuleException("IdempotencyConflict", "Khóa đã dùng với nội dung khác.");
                return (Map(order, refund), true);
            }
            if (!order.Version.SequenceEqual(version)) throw new OrderRuleException("OrderVersionConflict", "Đơn đã thay đổi, cần đọc lại.");
            if (!CanApprove(refund)) throw new OrderRuleException("RefundApprovalNotAllowed", "Khoản hoàn không đủ điều kiện duyệt.");
            var original = await orders.LockZaloPayPaymentAsync(orderId, ct);
            var reserved = await db.Payments.Where(p => p.RefundOfPaymentId == original.PaymentId
                && (p.Status == "Pending" || p.Status == "Succeeded")).SumAsync(p => p.Amount, ct);
            var cancelled = order.Details.Where(d => d.Status == "Cancelled" || order.Status is "Expired" or "Cancelled")
                .Sum(d => d.UnitPrice * d.Quantity - d.DiscountAmount);
            if (refund.RefundOfPaymentId != original.PaymentId || original.Status != "Succeeded" || reserved > original.Amount
                || reserved > cancelled || refund.Amount <= 0 || refund.Amount != decimal.Truncate(refund.Amount)
                || !await RefundSourceGuard.IsValidAsync(db, order, original, refund, ct))
                throw new OrderRuleException("RefundApprovalNotAllowed", "Khoản hoàn vượt hạn mức hoặc không khớp nguồn hủy.");
            var now = clock.GetUtcNow();
            refund.ApprovedByEmployeeId = actor.Id;
            refund.ApprovedAtUtc = now;
            order.LastChangedAtUtc = now.UtcDateTime;
            db.Entry(order).Property(o => o.LastChangedAtUtc).IsModified = true;
            orders.AddOperation(new OrderOperation { ActorType = actor.Type, ActorId = actor.Id, Route = route,
                Key = key, RequestHash = hash, OrderId = orderId, CreatedAtUtc = now.UtcDateTime });
            orders.AddAudit(new AuditLog { EmployeeId = actor.Id, EntityType = "Payment", EntityId = refundId,
                Action = "RefundApproved", CreatedAt = now.UtcDateTime });
            await orders.SaveAsync(ct);
            return (Map(order, refund), false);
        }, ct);
        if (!result.Item2)
        {
            var message = new RealtimeEvent(Guid.NewGuid(), "OrderChanged", orderId, clock.GetUtcNow());
            await realtime.PublishToPermissionAsync("order.view", message, CancellationToken.None);
            await realtime.PublishToAccountAsync(RealtimeAccountType.Customer, customerId, message, CancellationToken.None);
        }
        return result;
    }

    private async Task AuthorizeAsync(OrderActor actor, CancellationToken ct)
    {
        await orders.AuthorizeAsync(actor, "order.view", ct);
        await orders.AuthorizeAsync(actor, "payment.refund", ct);
    }
    private async Task<Order> LockAsync(int orderId, int customerId, CancellationToken ct)
    {
        await wallet.LockCustomerAsync(customerId, ct);
        await orders.LockRelatedSessionAsync(orderId, ct);
        return await orders.LockAsync(orderId, ct) ?? throw new EntityNotFoundException("Không tìm thấy đơn.");
    }
    private async Task<Payment> FindAsync(int orderId, int refundId, CancellationToken ct) =>
        await db.Payments.SingleOrDefaultAsync(p => p.OrderId == orderId && p.PaymentId == refundId && p.Type == "Refund", ct)
        ?? throw new EntityNotFoundException("RefundNotFound: không tìm thấy khoản hoàn thuộc đơn.");
    private static bool CanApprove(Payment p) => p is { Method: "ZaloPay", Status: "Pending", ApprovedAtUtc: null, ApprovedByEmployeeId: null };
    private static RefundDto Map(Order order, Payment p) => new(p.PaymentId, order.OrderId, p.RefundOfPaymentId!.Value,
        p.OrderDetailId, order.Details.Where(d => p.OrderDetailId == d.OrderDetailId || (p.OrderDetailId == null
            && p.OperationKey.StartsWith("OrderLateRefund:", StringComparison.Ordinal) && d.Status == "Cancelled"))
            .Select(d => new RefundSourceItemDto(d.OrderDetailId, d.UnitPrice * d.Quantity - d.DiscountAmount)).ToArray(),
        p.Amount, p.Method, p.Status, p.Reason, p.CreatedAt, p.ApprovedByEmployeeId, p.ApprovedAtUtc,
        p.Status == "Failed" ? "ProviderRefundFailed" : null, null, null, CanApprove(p), false, Convert.ToBase64String(order.Version));
}
