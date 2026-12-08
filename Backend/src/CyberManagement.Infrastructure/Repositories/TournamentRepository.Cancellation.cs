using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CyberManagement.Application.DTOs.Tournaments;
using CyberManagement.Application.Exceptions;
using CyberManagement.Application.Wallets;
using CyberManagement.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CyberManagement.Infrastructure.Repositories;

public sealed partial class TournamentRepository
{
    public async Task<CancelTournamentRegistrationResult> CancelRegistrationAsync(
        int registrationId, int customerId, string key, CancelTournamentRegistrationRequest request, CancellationToken token)
    {
        var tournamentId = await database.TournamentRegistrations.AsNoTracking()
            .Where(row => row.RegistrationId == registrationId && row.CustomerId == customerId)
            .Select(row => (int?)row.TournamentId).SingleOrDefaultAsync(token)
            ?? throw new EntityNotFoundException("Không tìm thấy đăng ký.");
        await using var transaction = await BeginTransactionAsync(token);
        if (database.Database.IsSqlServer()) await wallet.LockCustomerAsync(customerId, token);
        else if (!await database.Customers.AnyAsync(row => row.CustomerId == customerId, token))
            throw new EntityNotFoundException("Không tìm thấy khách hàng.");

        var receiptKey = "TournamentCancel:" + Convert.ToHexString(SHA256.HashData(
            Encoding.UTF8.GetBytes($"{customerId.ToString(CultureInfo.InvariantCulture)}:{key}")));
        var fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
            new { registrationId, request.ExpectedVersion, request.Reason })));
        var prior = await database.AuditLogs.AsNoTracking().SingleOrDefaultAsync(
            row => row.EmployeeId == null && row.RequestKey == receiptKey, token);
        if (prior is not null)
        {
            if (prior.Action != "CancelTournamentRegistration" || prior.EntityId != registrationId
                || prior.RequestFingerprint != fingerprint)
                throw new BusinessRuleException("IdempotencyConflict: khóa đã được dùng cho yêu cầu khác.");
            var replay = JsonSerializer.Deserialize<CancelTournamentRegistrationDto>(prior.ResponseJson!)
                ?? throw new InvalidOperationException("Biên nhận hủy đăng ký không hợp lệ.");
            if (transaction is not null) await transaction.CommitAsync(token);
            return new(replay, true);
        }

        var tournament = await FindTournamentForUpdateAsync(tournamentId, token);
        var registration = await database.TournamentRegistrations.SingleAsync(
            row => row.RegistrationId == registrationId && row.CustomerId == customerId, token);
        if (!registration.Version.SequenceEqual(Convert.FromBase64String(request.ExpectedVersion)))
            throw new BusinessRuleException("VersionConflict: đăng ký đã thay đổi. Vui lòng tải lại.");
        if (registration.Status != "Registered" || tournament.Status != "RegistrationOpen"
            || await database.Teams.AnyAsync(team => team.TournamentId == tournamentId, token))
            throw new BusinessRuleException("Không thể hủy đăng ký ở trạng thái hiện tại.");

        var source = registrationId.ToString(CultureInfo.InvariantCulture);
        if (registration.FeeCharged is null || registration.FeeCharged < 0
            || decimal.Truncate(registration.FeeCharged.Value) != registration.FeeCharged)
            throw new BusinessRuleException("Phí đăng ký lịch sử không hợp lệ; cần đối soát.");
        if (registration.FeeCharged == 0 && registration.ChargeTransactionId != null)
            throw new BusinessRuleException("Khoản thu đăng ký không khớp phí; cần đối soát.");
        if (registration.FeeCharged > 0)
        {
            var debit = await database.WalletTransactions.AsNoTracking().SingleOrDefaultAsync(
                row => row.TransactionId == registration.ChargeTransactionId, token);
            if (debit is null || debit.CustomerId != customerId || debit.Kind != "Debit"
                || debit.Type != "TournamentFee" || debit.SourceType != "TournamentRegistration"
                || debit.SourceId != source || debit.Amount != -registration.FeeCharged
                || await database.WalletTransactions.AnyAsync(row => row.OriginalDebitId == debit.TransactionId, token))
                throw new BusinessRuleException("Khoản thu đăng ký không hợp lệ hoặc đã được hoàn; cần đối soát.");
        }

        var now = DateTime.UtcNow;
        var refund = now < tournament.FullRefundBeforeUtc ? registration.FeeCharged.Value : 0m;
        if (refund > 0)
        {
            if (!database.Database.IsSqlServer())
                throw new InvalidOperationException("Tournament refunds require a SQL Server transaction.");
            await wallet.RecordAsync(new WalletMutation(customerId, WalletMutationKind.Refund, refund,
                "TournamentRefund", "TournamentRegistration", source, $"TournamentRefund:{source}",
                new WalletActor("System"), now, registration.ChargeTransactionId,
                $"Hoàn phí đăng ký giải đấu #{tournamentId}"), token);
        }
        registration.Status = "Cancelled";
        registration.CancelledAtUtc = now;
        registration.CancelReason = request.Reason;
        registration.FeeRefunded = refund;
        database.Entry(tournament).Property(row => row.Status).IsModified = true;
        await database.SaveChangesAsync(token);
        var result = new CancelTournamentRegistrationDto(registrationId, tournamentId, registration.Status,
            AsUtc(now), refund, Convert.ToBase64String(registration.Version));
        database.AuditLogs.Add(new AuditLog
        {
            EntityType = "TournamentRegistration", EntityId = registrationId,
            Action = "CancelTournamentRegistration", RequestKey = receiptKey,
            RequestFingerprint = fingerprint, ResponseJson = JsonSerializer.Serialize(result)
        });
        await database.SaveChangesAsync(token);
        if (transaction is not null) await transaction.CommitAsync(token);
        return new(result, false);
    }
}
