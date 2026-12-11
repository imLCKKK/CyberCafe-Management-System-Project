using CyberManagement.Application.DTOs.Realtime;
using CyberManagement.Application.Interfaces.Repositories;
using CyberManagement.Application.Interfaces.Services;
using CyberManagement.Application.Wallets;
using CyberManagement.Domain.Entities;
using CyberManagement.Infrastructure.Persistance;
using Microsoft.EntityFrameworkCore;

namespace CyberManagement.Infrastructure.Payments;

// One durable submission per approved Payment. Unknown results are queried, never blindly resent.
public sealed class ZaloPayRefundProcessor(ApplicationDbContext db, IOrderRepository orders,
    IWalletLedgerWriter wallet, IInvoiceService invoices, IZaloPayRefundGateway gateway,
    IRealtimePublisher realtime, TimeProvider clock)
{
    private sealed record Work(int PaymentId, int OrderId, int CustomerId, int AttemptId,
        int AppId, string MerchantId, string OriginalId, decimal Amount, bool Submit, DateTimeOffset? QueryClaim);

    public async Task<int[]> DueAsync(CancellationToken ct)
    {
        if (!gateway.Enabled) return [];
        var cutoff = clock.GetUtcNow().AddSeconds(-30);
        var appId = gateway.AppId;
        return await db.Payments.AsNoTracking().Where(p => p.Type == "Refund" && p.Method == "ZaloPay"
            && p.Status == "Pending" && p.OrderId != null && p.ApprovedAtUtc != null && p.ApprovedByEmployeeId != null
            && (!db.RefundAttempts.Any(a => a.PaymentId == p.PaymentId)
                || db.RefundAttempts.Any(a => a.PaymentId == p.PaymentId && a.ProviderAppId == appId
                    && a.Status != "Succeeded" && a.Status != "Failed" && a.CreatedAt <= cutoff
                    && (a.LastQueriedAt == null || a.LastQueriedAt <= cutoff))))
            .OrderBy(p => p.PaymentId).Select(p => p.PaymentId).ToArrayAsync(ct);
    }

    public async Task ProcessAsync(int paymentId, CancellationToken ct)
    {
        if (!gateway.Enabled) return;
        var orderId = await db.Payments.AsNoTracking().Where(p => p.PaymentId == paymentId).Select(p => p.OrderId).SingleOrDefaultAsync(ct);
        if (orderId is not int oid) return;
        var customerId = await orders.FindCustomerIdAsync(oid, null, ct);
        var work = await orders.ExecuteAsync<Work?>(async () =>
        {
            var order = await LockAsync(oid, customerId, ct);
            if (order is null) return null;
            var refund = await db.Payments.SingleAsync(p => p.PaymentId == paymentId, ct);
            if (refund.Status != "Pending" || refund.Type != "Refund" || refund.Method != "ZaloPay"
                || refund.OrderId != oid || refund.ApprovedAtUtc is null || refund.ApprovedByEmployeeId is null) return null;
            var original = await orders.LockZaloPayPaymentAsync(oid, ct);
            var intent = await orders.GatewayIntentAsync(oid, ct);
            if (refund.RefundOfPaymentId != original.PaymentId || original.Status != "Succeeded"
                || intent is not { Status: "Succeeded", Purpose: "Order", VerifiedAtUtc: not null }
                || intent.ProviderAppId != gateway.AppId || intent.CustomerId != customerId || intent.OrderId != oid
                || intent.AppliedAtUtc is null || intent.PaymentId != original.PaymentId
                || intent.FailureReason == "CallbackReceiptMismatch"
                || intent.ProviderTransactionId != original.GatewayTransactionId || string.IsNullOrEmpty(original.GatewayTransactionId)
                || intent.ProviderAmountVnd != original.Amount || intent.ExpectedAmountVnd != original.Amount
                || intent.MerchantTransactionId != original.MerchantTransactionId) return null;
            var attempts = await db.RefundAttempts.Where(a => a.PaymentId == paymentId).ToListAsync(ct);
            // Existing ambiguous/multiple legacy attempts require manual reconciliation, not another submission.
            if (attempts.Count > 1) return null;
            var attempt = attempts.SingleOrDefault();
            var now = clock.GetUtcNow();
            var submit = attempt is null;
            if (submit)
            {
                var reserved = await db.Payments.Where(p => p.RefundOfPaymentId == original.PaymentId
                    && (p.Status == "Pending" || p.Status == "Succeeded")).SumAsync(p => p.Amount, ct);
                var cancelled = order.Details.Where(d => d.Status == "Cancelled" || order.Status == "Cancelled" || order.Status == "Expired")
                    .Sum(d => d.UnitPrice * d.Quantity - d.DiscountAmount);
                if (refund.Amount is < 1 or > 999_999_999 || refund.Amount != decimal.Truncate(refund.Amount)
                    || reserved > original.Amount || reserved > cancelled) return null;
                if (!await RefundSourceGuard.IsValidAsync(db, order, original, refund, ct)) return null;
                // Claim and commit BEFORE HTTP. If the process dies between commit and send, query only.
                attempt = new RefundAttempt { PaymentId = paymentId, ProviderAppId = gateway.AppId,
                    MerchantRefundId = FormattableString.Invariant($"{now.ToOffset(TimeSpan.FromHours(7)):yyMMdd}_{gateway.AppId}_{Guid.NewGuid().ToString("N")[..26]}"),
                    CreatedAt = now, Status = "Submitted", LastApi = "Refund" };
                // 6 + 2 separators + up to 10 app digits + 26 hex digits <= 44.
                db.RefundAttempts.Add(attempt);
            }
            else
            {
                if (attempt!.ProviderAppId != gateway.AppId || attempt.Status is "Succeeded" or "Failed"
                    || attempt.CreatedAt > now.AddSeconds(-30) || attempt.LastQueriedAt > now.AddSeconds(-30)) return null;
                attempt.LastQueriedAt = now;
            }
            await db.SaveChangesAsync(ct);
            return new Work(paymentId, oid, customerId, attempt!.RefundAttemptId, attempt.ProviderAppId,
                attempt.MerchantRefundId, original.GatewayTransactionId!, refund.Amount, submit, attempt.LastQueriedAt);
        }, ct);
        if (work is null) return;
        db.ChangeTracker.Clear();
        var result = work.Submit
            ? await gateway.RefundAsync(work.AppId, work.MerchantId, work.OriginalId, work.Amount, ct)
            : await gateway.QueryRefundAsync(work.AppId, work.MerchantId, ct);
        var changed = await orders.ExecuteAsync(async () =>
        {
            var order = await LockAsync(work.OrderId, work.CustomerId, ct);
            if (order is null) return false;
            var refund = await db.Payments.SingleAsync(p => p.PaymentId == work.PaymentId, ct);
            var attempt = await db.RefundAttempts.SingleAsync(a => a.RefundAttemptId == work.AttemptId, ct);
            if (refund.Status != "Pending" || attempt.Status is "Succeeded" or "Failed"
                || attempt.LastQueriedAt != work.QueryClaim || attempt.MerchantRefundId != work.MerchantId
                || attempt.ProviderAppId != work.AppId || refund.Amount != work.Amount) return false;
            attempt.LastApi = work.Submit ? "Refund" : "QueryRefund";
            attempt.LastReturnCode = result.ReturnCode;
            attempt.LastSubReturnCode = result.SubReturnCode;
            if (result.GatewayRefundId is not null && attempt.GatewayRefundId is not null
                && result.GatewayRefundId != attempt.GatewayRefundId)
            {
                db.AuditLogs.Add(new AuditLog { EntityType = "Payment", EntityId = refund.PaymentId,
                    Action = "RefundGatewayIdMismatch", CreatedAt = clock.GetUtcNow().UtcDateTime });
                await db.SaveChangesAsync(ct);
                return false;
            }
            attempt.GatewayRefundId ??= result.GatewayRefundId;
            if (result.State is "Processing" or "NotFound") attempt.Status = result.State;
            // Only a final query may change the financial record. Timeout/NotFound never release reserved funds.
            if (work.Submit || result.State is not ("Succeeded" or "Failed"))
            {
                await db.SaveChangesAsync(ct);
                return false;
            }
            var now = clock.GetUtcNow();
            attempt.Status = result.State;
            refund.Status = result.State;
            if (result.State == "Succeeded")
            {
                refund.GatewayTransactionId = attempt.GatewayRefundId;
                refund.PaymentTime = now;
                refund.ConfirmedAt = now;
                refund.PaymentTimeBasis = "Confirmation";
            }
            order.LastChangedAtUtc = now.UtcDateTime;
            db.Entry(order).Property(o => o.LastChangedAtUtc).IsModified = true;
            db.AuditLogs.Add(new AuditLog { EntityType = "Payment", EntityId = refund.PaymentId,
                Action = "RefundQuery:" + result.State, CreatedAt = now.UtcDateTime });
            await db.SaveChangesAsync(ct);
            await invoices.ApplyFinancialChangeAsync(work.OrderId, null, ct);
            return true;
        }, ct);
        if (changed)
        {
            var message = new RealtimeEvent(Guid.NewGuid(), "OrderChanged", work.OrderId, clock.GetUtcNow());
            await realtime.PublishToPermissionAsync("order.view", message, CancellationToken.None);
            await realtime.PublishToAccountAsync(RealtimeAccountType.Customer, work.CustomerId, message, CancellationToken.None);
        }
    }

    private async Task<Order?> LockAsync(int orderId, int customerId, CancellationToken ct)
    {
        await wallet.LockCustomerAsync(customerId, ct);
        await orders.LockRelatedSessionAsync(orderId, ct);
        return await orders.LockAsync(orderId, ct);
    }
}
