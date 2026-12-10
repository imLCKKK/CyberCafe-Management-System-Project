using CyberManagement.Domain.Entities;
using CyberManagement.Infrastructure.Persistance;
using Microsoft.EntityFrameworkCore;

namespace CyberManagement.Infrastructure.Payments;

// This checkout has no immutable multi-line RefundSourceItems table. Only accept a
// single cancelled detail or a full late-payment obligation, not an arbitrary partial total.
internal static class RefundSourceGuard
{
    public static async Task<bool> IsValidAsync(ApplicationDbContext db, Order order, Payment original, Payment refund, CancellationToken ct)
    {
        var other = db.Payments.Where(p => p.RefundOfPaymentId == original.PaymentId && p.PaymentId != refund.PaymentId
            && (p.Status == "Pending" || p.Status == "Succeeded"));
        if (refund.OrderDetailId is int detailId)
        {
            if (!order.Details.Any(d => d.OrderDetailId == detailId && d.Status == "Cancelled"
                && refund.Amount == d.UnitPrice * d.Quantity - d.DiscountAmount)) return false;
            return !await other.AnyAsync(p => p.OrderDetailId == null || p.OrderDetailId == detailId, ct);
        }
        return order.Status is "Expired" or "Cancelled" && order.Details.Count > 0
            && order.Details.All(d => d.Status == "Cancelled") && refund.Amount == original.Amount
            && refund.OperationKey == $"OrderLateRefund:{order.OrderId}:{original.PaymentId}"
            && !await other.AnyAsync(ct);
    }
}
