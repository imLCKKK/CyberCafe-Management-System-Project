using CyberManagement.Application.DTOs.Realtime;
using CyberManagement.Application.Interfaces.Repositories;
using CyberManagement.Application.Interfaces.Services;
using CyberManagement.Application.Wallets;
using CyberManagement.Domain.Entities;
using CyberManagement.Infrastructure.Persistance;
using Microsoft.EntityFrameworkCore;

namespace CyberManagement.Infrastructure.Payments;

// A reserved ID is safe to claim after restart. A claimed submission is always queried.
public sealed class ZaloPayRefundProcessor(ApplicationDbContext db, IOrderRepository orders,
    IWalletLedgerWriter wallet, IInvoiceService invoices, IZaloPayRefundGateway gateway,
    IRealtimePublisher realtime, TimeProvider clock)
{
    private enum Step { Prepare, Submit, Query }
    private sealed record Work(int PaymentId, int OrderId, int CustomerId, int AttemptId,
        int AppId, string MerchantId, string OriginalId, decimal Amount, Step Step, DateTimeOffset? QueryClaim);

    public async Task<int[]> DueAsync(CancellationToken ct)
    {
        if (!gateway.Enabled) return [];
        var cutoff = clock.GetUtcNow().AddSeconds(-30);
        var appId = gateway.AppId;
        return await db.Payments.AsNoTracking().Where(p => p.Type == "Refund" && p.Method == "ZaloPay"
            && p.Status == "Pending" && p.OrderId != null && p.ApprovedAtUtc != null && p.ApprovedByEmployeeId != null
            && (!db.RefundAttempts.Any(a => a.PaymentId == p.PaymentId)
                || db.RefundAttempts.Any(a => a.PaymentId == p.PaymentId && a.ProviderAppId == appId
                    && (a.Status == "Created" || (a.Status != "Succeeded" && a.Status != "Failed"
                        && a.CreatedAt <= cutoff && (a.LastQueriedAt == null || a.LastQueriedAt <= cutoff))))))
            .OrderBy(p => p.PaymentId).Select(p => p.PaymentId).ToArrayAsync(ct);
    }

    public async Task ProcessAsync(int paymentId, CancellationToken ct)
    {
        if (!gateway.Enabled) return;
        var orderId = await db.Payments.AsNoTracking().Where(p => p.PaymentId == paymentId).Select(p => p.OrderId).SingleOrDefaultAsync(ct);
        if (orderId is not int oid) return;
        var customerId = await orders.FindCustomerIdAsync(oid, null, ct);
        var blockedPartialRefund = false;
        var work = await ClaimAsync();
        if (work?.Step == Step.Prepare) work = await ClaimAsync();
        if (blockedPartialRefund) await PublishOrderChangedAsync(oid, customerId);
        if (work is null || work.Step == Step.Prepare) return;
        db.ChangeTracker.Clear();
        var submit = work.Step == Step.Submit;
        await using var dispatch = submit ? await orders.TryAcquireRefundDispatchAsync(work.PaymentId, ct) : null;
        if (submit && (dispatch is null || !await CanDispatchAsync(work, ct))) return;
        var result = submit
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
            attempt.LastApi = submit ? "Refund" : "QueryRefund";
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
            if (result.State == "Processing" || (result.State == "NotFound" && attempt.Status != "Processing"))
                attempt.Status = result.State;
            // Only a final query may change the financial record. Timeout/NotFound never release reserved funds.
            if (submit || result.State is not ("Succeeded" or "Failed"))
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
        if (changed) await PublishOrderChangedAsync(work.OrderId, work.CustomerId);

        Task<Work?> ClaimAsync() => orders.ExecuteAsync<Work?>(async () =>
        {
            db.ChangeTracker.Clear();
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
            if (attempt is not null && attempt.ProviderAppId != gateway.AppId) return null;
            Step step;
            if (attempt is null || attempt.Status == "Created")
            {
                if (attempt is not null && (attempt.GatewayRefundId is not null || attempt.LastApi is not null
                    || attempt.LastQueriedAt is not null)) return null;
                if ((await orders.PartialRefundBlockedIdsAsync(oid, ct)).Contains(paymentId))
                {
                    // An unclaimed ID has never reached HTTP. Keep the order's unresolved
                    // obligation but release this impossible partial attempt.
                    if (attempt is not null) attempt.Status = "Failed";
                    refund.Status = "Failed";
                    order.LastChangedAtUtc = now.UtcDateTime > order.LastChangedAtUtc
                        ? now.UtcDateTime : order.LastChangedAtUtc.AddTicks(1);
                    db.AuditLogs.Add(new AuditLog { EntityType = "Payment", EntityId = paymentId,
                        Action = "RefundPartialUnsupported", CreatedAt = now.UtcDateTime });
                    await db.SaveChangesAsync(ct);
                    blockedPartialRefund = true;
                    return null;
                }
                var reserved = await db.Payments.Where(p => p.RefundOfPaymentId == original.PaymentId
                    && (p.Status == "Pending" || p.Status == "Succeeded")).SumAsync(p => p.Amount, ct);
                var cancelled = order.Details.Where(d => d.Status == "Cancelled" || order.Status == "Cancelled" || order.Status == "Expired")
                    .Sum(d => d.UnitPrice * d.Quantity - d.DiscountAmount);
                if (refund.Amount is < 1 or > 999_999_999 || refund.Amount != decimal.Truncate(refund.Amount)
                    || reserved > original.Amount || reserved > cancelled) return null;
                if (!await RefundSourceGuard.IsValidAsync(db, order, original, refund, ct)) return null;
                if (attempt is null)
                {
                    attempt = new RefundAttempt { PaymentId = paymentId, ProviderAppId = gateway.AppId,
                        MerchantRefundId = NewMerchantId(now, gateway.AppId), CreatedAt = now };
                    db.RefundAttempts.Add(attempt);
                    step = Step.Prepare;
                }
                else
                {
                    if (!attempt.MerchantRefundId.StartsWith(VietnamDate(now) + "_", StringComparison.Ordinal))
                        attempt.MerchantRefundId = NewMerchantId(now, gateway.AppId);
                    // Start the query cooldown when the dispatch is claimed, including after downtime.
                    attempt.CreatedAt = now;
                    attempt.Status = "Submitted";
                    attempt.LastApi = "Refund";
                    step = Step.Submit;
                }
            }
            else
            {
                if (attempt.Status is "Succeeded" or "Failed" || attempt.CreatedAt > now.AddSeconds(-30)
                    || attempt.LastQueriedAt > now.AddSeconds(-30)) return null;
                attempt.LastQueriedAt = now;
                // A reconciliation decision cannot race a Query still awaiting a response.
                attempt.LastApi = null;
                step = Step.Query;
            }
            await db.SaveChangesAsync(ct);
            return new Work(paymentId, oid, customerId, attempt.RefundAttemptId, attempt.ProviderAppId,
                attempt.MerchantRefundId, original.GatewayTransactionId!, refund.Amount, step, attempt.LastQueriedAt);
        }, ct);
    }

    private static string VietnamDate(DateTimeOffset now) =>
        now.ToOffset(TimeSpan.FromHours(7)).ToString("yyMMdd", System.Globalization.CultureInfo.InvariantCulture);

    // 6 + 2 separators + up to 10 app digits + 26 hex digits <= 44.
    private static string NewMerchantId(DateTimeOffset now, int appId) =>
        FormattableString.Invariant($"{VietnamDate(now)}_{appId}_{Guid.NewGuid().ToString("N")[..26]}");

    private Task<bool> CanDispatchAsync(Work work, CancellationToken ct) =>
        db.RefundAttempts.AsNoTracking().AnyAsync(attempt => attempt.RefundAttemptId == work.AttemptId
            && attempt.PaymentId == work.PaymentId && attempt.MerchantRefundId == work.MerchantId
            && attempt.ProviderAppId == work.AppId && attempt.Status == "Submitted"
            && attempt.LastApi == "Refund" && attempt.LastQueriedAt == null
            && attempt.Payment.Status == "Pending" && attempt.Payment.Amount == work.Amount, ct);

    private async Task PublishOrderChangedAsync(int orderId, int customerId)
    {
        var message = new RealtimeEvent(Guid.NewGuid(), "OrderChanged", orderId, clock.GetUtcNow());
        await realtime.PublishToPermissionAsync("order.view", message, CancellationToken.None);
        await realtime.PublishToAccountAsync(RealtimeAccountType.Customer, customerId, message, CancellationToken.None);
    }

    private async Task<Order?> LockAsync(int orderId, int customerId, CancellationToken ct)
    {
        await wallet.LockCustomerAsync(customerId, ct);
        await orders.LockRelatedSessionAsync(orderId, ct);
        return await orders.LockAsync(orderId, ct);
    }
}
