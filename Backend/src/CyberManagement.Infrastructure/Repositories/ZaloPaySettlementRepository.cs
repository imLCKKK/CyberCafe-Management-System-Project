using System.Globalization;
using CyberManagement.Application.DTOs.Payments;
using CyberManagement.Application.Exceptions;
using CyberManagement.Application.Interfaces.Repositories;
using CyberManagement.Application.Wallets;
using CyberManagement.Domain.Entities;
using CyberManagement.Infrastructure.Persistance;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace CyberManagement.Infrastructure.Repositories;

// S2-M-3 consumer of a verified gateway receipt. TopUp credits the wallet ledger in one
// SQL Server transaction; Order is settled by IOrderZaloPaySettlement (S2-K-2) because the
// checkout source owns its own transaction, stock, voucher and invoice rules.
public sealed class ZaloPaySettlementRepository(ApplicationDbContext database, IWalletLedgerWriter wallet)
    : IZaloPaySettlementRepository
{
    public async Task<ZaloPaySettlementResult> ApplyAsync(int intentId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (intentId <= 0) throw new System.ComponentModel.DataAnnotations.ValidationException("Mã giao dịch không hợp lệ.");
        RequireCleanUnitOfWork();
        try
        {
            await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
            var (customer, intent) = await ZaloPaySettlementLocks.LoadTopUpAsync(database, wallet, intentId, cancellationToken);
            ZaloPaySettlementResult result;
            if (intent.AppliedAtUtc is not null) result = new(intent, false);
            else if (!ZaloPaySettlementLocks.VerifiedReceipt(intent)) result = new(intent, false);
            else if (now < intent.VerifiedAtUtc) result = ZaloPaySettlementLocks.Review(intent, "InvalidConfirmationTime");
            else if (intent.RequiresReconciliation)
            {
                intent.SettlementFailureReason ??= intent.FailureReason ?? "ManualReconciliationRequired";
                result = new(intent, false);
            }
            else if (intent.Purpose != "TopUp" || intent.OrderId is not null)
            {
                // Order receipts are settled by IOrderZaloPaySettlement, which owns the checkout
                // transaction. This TopUp consumer never flags an Order receipt for review.
                result = new(intent, false);
            }
            else result = await ApplyTopUpAsync(customer, intent, now, cancellationToken);
            if (database.ChangeTracker.HasChanges()) await database.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return result;
        }
        catch (DbUpdateException error) when (error.InnerException is SqlException { Number: 2601 or 2627 })
        {
            // The failed unit of work has rolled back completely. Re-read before flagging review.
            database.ChangeTracker.Clear();
            await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
            var (_, intent) = await ZaloPaySettlementLocks.LoadTopUpAsync(database, wallet, intentId, cancellationToken);
            var result = intent.AppliedAtUtc is null
                ? ZaloPaySettlementLocks.Review(intent, "SettlementConflict") : new ZaloPaySettlementResult(intent, false);
            if (database.ChangeTracker.HasChanges()) await database.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return result;
        }
    }

    private async Task<ZaloPaySettlementResult> ApplyTopUpAsync(Customer customer, ZaloPayIntent intent,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (customer.Status != "Active") return ZaloPaySettlementLocks.Review(intent, "CustomerLocked");
        // Recovery may run after the QR expires; the durable provider confirmation determines lateness.
        if (intent.VerifiedAtUtc >= intent.ExpiresAtUtc) return ZaloPaySettlementLocks.Review(intent, "LatePayment");
        if (customer.WalletBalance < 0 || customer.WalletBalance + intent.ExpectedAmountVnd > 999_999_999_999_999_999m)
            return ZaloPaySettlementLocks.Review(intent, "BalanceLimit");
        if (await ZaloPaySettlementLocks.HasGatewayPaymentConflictAsync(database, intent, null, cancellationToken))
            return ZaloPaySettlementLocks.Review(intent, "GatewayTransactionConflict");
        try
        {
            var credited = await wallet.RecordAsync(new WalletMutation(intent.CustomerId, WalletMutationKind.Credit,
                intent.ExpectedAmountVnd, "TopUp", "ZaloPayTopUp", intent.MerchantTransactionId,
                "ZaloPayTopUp:" + intent.MerchantTransactionId, new WalletActor("System"), now,
                Description: "Nạp ZaloPay Sandbox #" + intent.IntentId.ToString(CultureInfo.InvariantCulture)), cancellationToken);
            intent.WalletTransaction = credited.Entry;
            intent.AppliedAtUtc = now;
            intent.SettlementFailureReason = null;
            return new(intent, !credited.Replayed);
        }
        catch (BusinessRuleException)
        {
            return ZaloPaySettlementLocks.Review(intent, "LedgerConflict");
        }
    }

    public async Task<IReadOnlyList<int>> GetDueIdsAsync(DateTimeOffset now, int take, CancellationToken cancellationToken)
    {
        if (take <= 0) return [];
        return await database.Set<ZaloPayIntent>().AsNoTracking()
            .Where(row => row.Purpose == "TopUp" && row.Status == "Succeeded" && row.AppliedAtUtc == null
                && !row.RequiresReconciliation)
            .OrderBy(row => row.VerifiedAtUtc).ThenBy(row => row.IntentId)
            .Take(Math.Min(take, 5)).Select(row => row.IntentId).ToListAsync(cancellationToken);
    }

    private void RequireCleanUnitOfWork()
    {
        if (!database.Database.IsSqlServer() || database.Database.CurrentTransaction is not null)
            throw new InvalidOperationException("Gateway settlement repository owns an independent SQL Server transaction.");
        if (database.ChangeTracker.HasChanges())
            throw new InvalidOperationException("Save or discard caller changes before applying a gateway receipt.");
        database.ChangeTracker.Clear();
    }
}

internal static class ZaloPaySettlementLocks
{
    internal static void RequireTransaction(ApplicationDbContext database)
    {
        if (!database.Database.IsSqlServer() || database.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Gateway settlement requires a caller-owned SQL Server transaction.");
    }

    internal static async Task<(Customer Customer, ZaloPayIntent Intent)> LoadTopUpAsync(
        ApplicationDbContext database, IWalletLedgerWriter wallet, int intentId, CancellationToken cancellationToken)
    {
        RequireTransaction(database);
        var source = await database.Set<ZaloPayIntent>().AsNoTracking().Where(row => row.IntentId == intentId)
            .Select(row => new { row.CustomerId }).SingleOrDefaultAsync(cancellationToken)
            ?? throw new EntityNotFoundException("Không tìm thấy ý định thanh toán.");
        var customer = await wallet.LockCustomerAsync(source.CustomerId, cancellationToken);
        var intentSnapshot = await database.Set<ZaloPayIntent>().FromSqlInterpolated(
                $"SELECT * FROM [ZaloPayIntents] WITH (UPDLOCK, HOLDLOCK) WHERE [IntentId] = {intentId}")
            .AsNoTracking().SingleAsync(cancellationToken);
        var intent = TrackFresh(database, intentSnapshot, row => row.IntentId == intentId);
        return (customer, intent);
    }

    private static T TrackFresh<T>(ApplicationDbContext database, T snapshot, Func<T, bool> matches) where T : class
    {
        var tracked = database.Set<T>().Local.SingleOrDefault(matches);
        if (tracked is null) { database.Attach(snapshot); return snapshot; }
        var values = database.Entry(snapshot).CurrentValues;
        foreach (var property in database.Entry(tracked).Properties)
        {
            if (property.IsModified) continue; // Keep changes made by the owner of this transaction.
            property.CurrentValue = values[property.Metadata.Name];
            property.OriginalValue = values[property.Metadata.Name];
        }
        return tracked;
    }

    internal static bool VerifiedReceipt(ZaloPayIntent intent) => intent.Status == "Succeeded"
        && intent.VerifiedAtUtc is not null && intent.ProviderAmountVnd == intent.ExpectedAmountVnd
        && intent.ExpectedAmountVnd is > 0 and <= 999_999_999
        && !string.IsNullOrEmpty(intent.ProviderTransactionId);

    internal static ZaloPaySettlementResult Review(ZaloPayIntent intent, string reason)
    {
        intent.RequiresReconciliation = true;
        intent.SettlementFailureReason = reason;
        return new(intent, false);
    }

    internal static async Task<bool> HasGatewayPaymentConflictAsync(ApplicationDbContext database, ZaloPayIntent intent,
        Payment? allowed, CancellationToken cancellationToken)
    {
        // The held SQL key ranges also protect a TopUp (which intentionally has no Payment row)
        // against a concurrent legacy writer using the same merchant/provider reference.
        var stored = await database.Payments.FromSqlInterpolated(
            $"SELECT * FROM [Payments] WITH (UPDLOCK, HOLDLOCK) WHERE [Method] = N'ZaloPay' AND [Type] = N'Payment' AND ([MerchantTransactionId] = {intent.MerchantTransactionId} OR ([GatewayTransactionId] = {intent.ProviderTransactionId} AND [GatewayTransactionId] IS NOT NULL))")
            .AsNoTracking().ToListAsync(cancellationToken);
        var rows = stored.Concat(database.Payments.Local.Where(row => database.Entry(row).State == EntityState.Added
            && row.Method == "ZaloPay" && row.Type == "Payment" && (row.MerchantTransactionId == intent.MerchantTransactionId
                || (intent.ProviderTransactionId is not null && row.GatewayTransactionId == intent.ProviderTransactionId))));
        return rows.Any(row => !ReferenceEquals(row, allowed) && !(allowed?.PaymentId > 0 && row.PaymentId == allowed.PaymentId));
    }
}
