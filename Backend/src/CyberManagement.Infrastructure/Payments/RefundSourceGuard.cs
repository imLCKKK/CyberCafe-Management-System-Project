using CyberManagement.Application.Services;
using CyberManagement.Domain.Entities;
using CyberManagement.Infrastructure.Persistance;
using Microsoft.EntityFrameworkCore;

namespace CyberManagement.Infrastructure.Payments;

internal static class RefundSourceGuard
{
    public static async Task<bool> IsValidAsync(ApplicationDbContext db, Order order, Payment original, Payment refund, CancellationToken ct)
    {
        var active = await db.Payments.AsNoTracking().Where(p => p.RefundOfPaymentId == original.PaymentId
            && (p.Status == "Pending" || p.Status == "Succeeded")).ToListAsync(ct);
        var covered = new HashSet<int>();
        foreach (var claim in active)
        {
            if (claim.OrderId != order.OrderId || claim.Type != "Refund" || claim.Method != "ZaloPay") return false;
            var sources = RefundSources.ForValidation(order, original, claim);
            if (!RefundSources.MatchCancelled(order, claim, sources)) return false;
            foreach (var source in sources)
                if (!covered.Add(source.OrderDetailId)) return false;
        }
        if (!active.Any(p => p.PaymentId == refund.PaymentId)) return false;
        if (refund.ReplacementOfRefundId is int predecessorId)
        {
            var predecessor = await db.Payments.AsNoTracking().SingleOrDefaultAsync(p => p.PaymentId == predecessorId, ct);
            if (predecessor is null || predecessor.OrderId != order.OrderId || predecessor.Type != "Refund"
                || predecessor.Method != "ZaloPay" || predecessor.Status != "Failed"
                || predecessor.RefundOfPaymentId != original.PaymentId || predecessor.Amount != refund.Amount
                || predecessor.RefundSourceSnapshot != refund.RefundSourceSnapshot
                || predecessor.OrderDetailId != refund.OrderDetailId
                || refund.OperationKey != $"OrderRefundReplacement:{predecessorId}"
                || await db.RefundAttempts.AnyAsync(a => a.PaymentId == predecessorId && a.Status != "Failed", ct)) return false;
        }
        return true;
    }
}
