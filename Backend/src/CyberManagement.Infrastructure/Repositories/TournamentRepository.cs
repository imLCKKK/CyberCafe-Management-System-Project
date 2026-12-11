using System.Data;
using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text.Json;
using CyberManagement.Application.DTOs.Tournaments;
using CyberManagement.Application.Exceptions;
using CyberManagement.Application.Interfaces.Repositories;
using CyberManagement.Application.Interfaces.Services;
using CyberManagement.Application.Wallets;
using CyberManagement.Domain.Entities;
using CyberManagement.Infrastructure.Persistance;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace CyberManagement.Infrastructure.Repositories;

public sealed partial class TournamentRepository(
    ApplicationDbContext database, IWalletLedgerWriter wallet, ISessionSettlement settlement, ITeamBalancingService balancing) : ITournamentRepository
{
    public async Task<IReadOnlyList<GameDto>> GetGamesAsync(bool includeInactive, CancellationToken cancellationToken) =>
        await database.Games.AsNoTracking()
            .Where(game => includeInactive || game.IsActive)
            .OrderBy(game => game.GameName).ThenBy(game => game.GameId)
            .Select(game => new GameDto(game.GameId, game.GameName, game.TeamSize, game.IsActive))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<GameRankDto>> GetRanksAsync(int gameId, CancellationToken cancellationToken)
    {
        if (!await database.Games.AnyAsync(game => game.GameId == gameId, cancellationToken))
            throw new EntityNotFoundException("Không tìm thấy trò chơi.");
        return await database.GameRanks.AsNoTracking()
            .Where(rank => rank.GameId == gameId)
            .OrderBy(rank => rank.RankOrder).ThenBy(rank => rank.RankId)
            .Select(rank => new GameRankDto(rank.RankId, rank.GameId, rank.RankName, rank.RankOrder))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<TournamentDto>> GetTournamentsAsync(
        bool includeDrafts, CancellationToken cancellationToken) =>
        await TournamentQuery(includeDrafts).ToListAsync(cancellationToken);

    public async Task<TournamentDto> GetTournamentAsync(
        int tournamentId, bool includeDraft, CancellationToken cancellationToken) =>
        await ProjectTournaments(TournamentEntities(includeDraft)
            .Where(tournament => tournament.TournamentId == tournamentId))
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new EntityNotFoundException("Không tìm thấy giải đấu.");

    public async Task<IReadOnlyList<TournamentRegistrationDto>> GetAdminRegistrationsAsync(
        int tournamentId, CancellationToken cancellationToken) =>
        await database.TournamentRegistrations.AsNoTracking()
            .Where(registration => registration.TournamentId == tournamentId && registration.Status != "Cancelled")
            .OrderBy(registration => registration.RegisteredAt).ThenBy(registration => registration.RegistrationId)
            .Select(registration => new TournamentRegistrationDto(
                registration.RegistrationId, registration.TournamentId, registration.CustomerId,
                registration.Customer.FullName, registration.RiotId, registration.RankId,
                registration.Rank.RankName, registration.PreferredRole, registration.WinRate,
                registration.HoursPlayed, registration.SkillScore, registration.Status,
                AsUtc(registration.RegisteredAt), Convert.ToBase64String(registration.Version), registration.FeeCharged,
                OpggSnapshot.ForRegistration(registration.StatsSnapshots.Where(s => s.RiotId == registration.RiotId).OrderByDescending(s => s.FetchedAt)
                    .Select(s => s.CanonicalJson).FirstOrDefault(), registration.RiotId)))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ClientTournamentRegistrationDto>> GetClientRegistrationsAsync(
        int tournamentId, int customerId, CancellationToken cancellationToken) =>
        await database.TournamentRegistrations.AsNoTracking()
            .Where(registration => registration.TournamentId == tournamentId
                && (registration.Status != "Cancelled" || registration.CustomerId == customerId))
            .OrderBy(registration => registration.RegisteredAt).ThenBy(registration => registration.RegistrationId)
            .Select(registration => new ClientTournamentRegistrationDto(
                registration.RegistrationId, registration.Customer.FullName, registration.RiotId,
                registration.Rank.RankName, registration.PreferredRole, registration.WinRate,
                registration.HoursPlayed, registration.Status, AsUtc(registration.RegisteredAt),
                Convert.ToBase64String(registration.Version), registration.CustomerId == customerId,
                OpggSnapshot.ForRegistration(registration.StatsSnapshots.Where(s => s.RiotId == registration.RiotId).OrderByDescending(s => s.FetchedAt)
                    .Select(s => s.CanonicalJson).FirstOrDefault(), registration.RiotId)))
            .ToListAsync(cancellationToken);

    public async Task<string> GetStatsRiotIdAsync(int tournamentId, int registrationId, int? ownerId, CancellationToken token)
    {
        if (ownerId is int customerId && !await database.Customers.AnyAsync(c => c.CustomerId == customerId && c.Status == "Active", token))
            throw new UnauthorizedAccessException("Tài khoản khách hàng hiện không hoạt động.");
        return await ReadStatsRiotIdAsync(tournamentId, registrationId, ownerId, token);
    }

    private async Task<string> ReadStatsRiotIdAsync(int tournamentId, int registrationId, int? ownerId, CancellationToken token)
    {
        var row = await database.TournamentRegistrations.AsNoTracking()
            .Where(r => r.RegistrationId == registrationId && r.TournamentId == tournamentId
                && (ownerId == null || r.CustomerId == ownerId))
            .Select(r => new { r.RiotId, r.Status, Game = r.Tournament.Game.GameName, TournamentStatus = r.Tournament.Status })
            .SingleOrDefaultAsync(token) ?? throw new EntityNotFoundException("Không tìm thấy đăng ký.");
        if (row.Status != "Registered" || row.TournamentStatus is not ("RegistrationOpen" or "RegistrationClosed"))
            throw new BusinessRuleException("Giải hoặc đăng ký đã khóa đồng bộ OP.GG.");
        if (!string.Equals(row.Game.Trim(), "Valorant", StringComparison.OrdinalIgnoreCase))
            throw new BusinessRuleException("OP.GG chỉ hỗ trợ VALORANT PC Competitive cho giải này.");
        if (string.IsNullOrWhiteSpace(row.RiotId))
            throw new ValidationException("Đăng ký chưa có Riot ID.");
        return row.RiotId;
    }

    public async Task<(OpggSnapshot Snapshot, bool Changed)> SaveStatsAsync(int tournamentId, int registrationId,
        int? ownerId, string riotId, string canonical, CancellationToken token)
    {
        var incoming = OpggSnapshot.FromCanonical(canonical)!;
        var fetched = incoming.Stats.GetProperty("fetchedAt").GetDateTimeOffset();
        await using var transaction = await BeginTransactionAsync(token);
        if (ownerId is int customerId)
        {
            var customer = database.Database.IsSqlServer() ? await wallet.LockCustomerAsync(customerId, token)
                : await database.Customers.SingleAsync(c => c.CustomerId == customerId, token);
            if (customer.Status != "Active") throw new UnauthorizedAccessException("Tài khoản khách hàng hiện không hoạt động.");
        }
        var tournament = await FindTournamentForUpdateAsync(tournamentId, token);
        var currentId = await ReadStatsRiotIdAsync(tournamentId, registrationId, ownerId, token);
        if (!string.Equals(currentId, riotId, StringComparison.Ordinal)
            || !string.Equals(riotId, incoming.Stats.GetProperty("riotId").GetString(), StringComparison.OrdinalIgnoreCase))
            throw new BusinessRuleException("Riot ID đã thay đổi. Hãy tải lại đăng ký.");
        var current = await database.Set<RegistrationStatsSnapshot>().AsNoTracking()
            .Where(s => s.RegistrationId == registrationId && s.RiotId == riotId).OrderByDescending(s => s.FetchedAt).FirstOrDefaultAsync(token);
        if (current != null && current.FetchedAt >= fetched && OpggSnapshot.ForRegistration(current.CanonicalJson, riotId) is { } saved)
            return (saved, false);

        database.Add(new RegistrationStatsSnapshot {
            SnapshotId = Guid.Parse(incoming.Provenance.SnapshotId), RegistrationId = registrationId,
            RiotId = riotId, FetchedAt = fetched, CanonicalJson = canonical
        });
        // Every new snapshot invalidates team previews bound to this tournament rowversion.
        database.Entry(tournament).Property(t => t.Status).IsModified = true;
        await database.SaveChangesAsync(token);
        if (transaction != null) await transaction.CommitAsync(token);
        return (incoming, true);
    }

    public async Task<CreateTournamentResult> CreateAsync(
        int employeeId, string key, CreateTournamentRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginTransactionAsync(cancellationToken);
        await RequireActiveEmployeeAsync(employeeId, cancellationToken);
        var fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            request.GameId, Name = request.Name.Trim(),
            RegistrationStart = AsUtc(request.RegistrationStartUtc),
            RegistrationEnd = AsUtc(request.RegistrationEndUtc),
            FullRefundBeforeUtc = AsUtc(request.RegistrationEndUtc),
            StartTime = AsUtc(request.StartTimeUtc), EntryFee = decimal.ToInt64(request.EntryFee)
        })));
        var priorQuery = database.Database.IsSqlServer()
            ? database.Tournaments.FromSqlInterpolated(
                $"SELECT * FROM [Tournaments] WITH (UPDLOCK, HOLDLOCK) WHERE [CreatedBy] = {employeeId} AND [CreateRequestKey] = {key}")
            : database.Tournaments.Where(row => row.CreatedBy == employeeId && row.CreateRequestKey == key);
        var prior = await priorQuery.Include(row => row.Game).SingleOrDefaultAsync(cancellationToken);
        if (prior is not null)
        {
            if (prior.CreateRequestFingerprint != fingerprint)
                throw new BusinessRuleException("IdempotencyConflict: khóa đã được dùng với nội dung khác.");
            var count = await database.TournamentRegistrations.CountAsync(
                row => row.TournamentId == prior.TournamentId && row.Status != "Cancelled", cancellationToken);
            if (transaction is not null) await transaction.CommitAsync(cancellationToken);
            return new CreateTournamentResult(ToDto(prior, prior.Game, count), true);
        }
        if (request.StartTimeUtc <= DateTime.UtcNow)
            throw new ValidationException("Thời gian thi đấu phải ở tương lai.");
        var game = await database.Games.SingleOrDefaultAsync(
            item => item.GameId == request.GameId && item.IsActive, cancellationToken)
            ?? throw new BusinessRuleException("Chỉ có thể tạo giải cho trò chơi đang hoạt động.");
        var tournament = new Tournament
        {
            GameId = game.GameId,
            CreatedBy = employeeId,
            TournamentName = request.Name.Trim(),
            RegistrationStart = AsUtc(request.RegistrationStartUtc),
            RegistrationEnd = AsUtc(request.RegistrationEndUtc),
            FullRefundBeforeUtc = AsUtc(request.RegistrationEndUtc),
            StartTime = AsUtc(request.StartTimeUtc),
            EntryFee = request.EntryFee,
            Status = "Draft",
            CreateRequestKey = key,
            CreateRequestFingerprint = fingerprint
        };
        database.Tournaments.Add(tournament);
        await database.SaveChangesAsync(cancellationToken);
        var result = ToDto(tournament, game, 0);
        if (transaction is not null)
            await transaction.CommitAsync(cancellationToken);
        return new CreateTournamentResult(result, false);
    }

    public async Task<TournamentDto> UpdateAsync(
        int employeeId, int tournamentId, UpdateTournamentRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginTransactionAsync(cancellationToken);
        await RequireActiveEmployeeAsync(employeeId, cancellationToken);
        var tournament = await FindTournamentForUpdateAsync(tournamentId, cancellationToken);
        if (!tournament.Version.SequenceEqual(Convert.FromBase64String(request.ExpectedVersion)))
            throw new BusinessRuleException("VersionConflict: giải đấu đã thay đổi. Vui lòng tải lại.");
        if (request.StartTimeUtc <= DateTime.UtcNow)
            throw new ValidationException("Thời gian thi đấu phải ở tương lai.");
        if (tournament.Status is not ("Draft" or "RegistrationOpen" or "RegistrationClosed"))
            throw new BusinessRuleException("Giải đấu không còn cho phép chỉnh sửa.");
        var hasRegistrations = await database.TournamentRegistrations
            .AnyAsync(row => row.TournamentId == tournamentId, cancellationToken);
        if (hasRegistrations && (tournament.GameId != request.GameId || tournament.EntryFee != request.EntryFee))
            throw new BusinessRuleException("Không thể đổi trò chơi hoặc lệ phí sau khi đã có đăng ký.");
        var game = await database.Games.SingleOrDefaultAsync(
            item => item.GameId == request.GameId && item.IsActive, cancellationToken)
            ?? throw new BusinessRuleException("Chỉ có thể chọn trò chơi đang hoạt động.");

        tournament.GameId = game.GameId;
        tournament.TournamentName = request.Name.Trim();
        tournament.RegistrationStart = AsUtc(request.RegistrationStartUtc);
        tournament.RegistrationEnd = AsUtc(request.RegistrationEndUtc);
        if (!hasRegistrations) tournament.FullRefundBeforeUtc = AsUtc(request.RegistrationEndUtc);
        tournament.StartTime = AsUtc(request.StartTimeUtc);
        tournament.EntryFee = request.EntryFee;
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new BusinessRuleException("VersionConflict: giải đấu đã thay đổi. Vui lòng tải lại.");
        }
        var registrationCount = await database.TournamentRegistrations
            .CountAsync(row => row.TournamentId == tournamentId && row.Status != "Cancelled", cancellationToken);
        var result = ToDto(tournament, game, registrationCount);
        if (transaction is not null)
            await transaction.CommitAsync(cancellationToken);
        return result;
    }

    public async Task<TransitionTournamentResult> TransitionAsync(
        int employeeId, int tournamentId, string key, TransitionTournamentRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginTransactionAsync(cancellationToken);
        await RequireActiveEmployeeAsync(employeeId, cancellationToken);
        var tournament = await FindTournamentForUpdateAsync(tournamentId, cancellationToken);
        var expectedVersion = Convert.FromBase64String(request.ExpectedVersion);
        var canonicalVersion = Convert.ToBase64String(expectedVersion);
        var prior = await database.TournamentTransitions.SingleOrDefaultAsync(
            row => row.TournamentId == tournamentId && row.EmployeeId == employeeId && row.RequestKey == key,
            cancellationToken);
        if (prior is not null)
        {
            if (prior.ToStatus != request.ToStatus || prior.ExpectedVersion != canonicalVersion)
                throw new BusinessRuleException("IdempotencyConflict: khóa đã được dùng với nội dung khác.");
            var replay = JsonSerializer.Deserialize<TournamentDto>(prior.ResponseJson)
                ?? throw new InvalidOperationException("Kết quả chuyển trạng thái đã lưu không hợp lệ.");
            if (transaction is not null) await transaction.CommitAsync(cancellationToken);
            return new TransitionTournamentResult(replay, true);
        }
        if (!tournament.Version.SequenceEqual(expectedVersion))
            throw new BusinessRuleException("VersionConflict: giải đấu đã thay đổi. Vui lòng tải lại.");
        if (request.ToStatus == "RegistrationOpen")
        {
            var canOpen = tournament.RegistrationEnd > DateTime.UtcNow
                && (tournament.Status == "Draft"
                    || tournament.Status == "RegistrationClosed"
                        && !await database.Teams.AnyAsync(team => team.TournamentId == tournamentId, cancellationToken));
            if (!canOpen || !tournament.Game.IsActive)
                throw new BusinessRuleException("Không thể mở đăng ký ở trạng thái hiện tại hoặc trò chơi đã ngừng hoạt động.");
            tournament.Status = "RegistrationOpen";
        }
        else if (request.ToStatus == "RegistrationClosed" && tournament.Status == "RegistrationOpen")
        {
            tournament.Status = "RegistrationClosed";
        }
        else if (request.ToStatus == "InProgress" && tournament.Status == "TeamsAssigned")
        {
            var teams = await database.Teams.Where(team => team.TournamentId == tournamentId)
                .Select(team => new
                {
                    Members = team.Members.Select(member => new
                    {
                        member.RegistrationId,
                        member.Registration.TournamentId,
                        member.Registration.Status
                    }).ToList()
                }).ToListAsync(cancellationToken);
            var registeredIds = await database.TournamentRegistrations
                .Where(row => row.TournamentId == tournamentId && row.Status == "Registered")
                .Select(row => row.RegistrationId).ToListAsync(cancellationToken);
            var members = teams.SelectMany(team => team.Members).ToArray();
            if (tournament.Game.TeamSize <= 0 || teams.Count < 2
                || teams.Any(team => team.Members.Count != tournament.Game.TeamSize)
                || members.Any(member => member.TournamentId != tournamentId || member.Status != "Registered")
                || members.Select(member => member.RegistrationId).Distinct().Count() != members.Length
                || !members.Select(member => member.RegistrationId).ToHashSet().SetEquals(registeredIds))
                throw new BusinessRuleException("Không thể bắt đầu: đội hoặc danh sách đăng ký không hợp lệ.");
            tournament.Status = "InProgress";
        }
        else if (request.ToStatus == "Completed" && tournament.Status == "InProgress")
        {
            tournament.Status = "Completed";
        }
        else
        {
            throw new BusinessRuleException("Trạng thái giải đấu không thể chuyển theo yêu cầu.");
        }

        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new BusinessRuleException("VersionConflict: giải đấu đã thay đổi. Vui lòng tải lại.");
        }
        var result = ToDto(tournament, tournament.Game,
            await database.TournamentRegistrations.CountAsync(
                row => row.TournamentId == tournamentId && row.Status != "Cancelled", cancellationToken));
        database.TournamentTransitions.Add(new TournamentTransition
        {
            TournamentId = tournamentId, EmployeeId = employeeId, RequestKey = key,
            ToStatus = request.ToStatus, ExpectedVersion = canonicalVersion,
            ResponseJson = JsonSerializer.Serialize(result)
        });
        await database.SaveChangesAsync(cancellationToken);
        if (transaction is not null)
            await transaction.CommitAsync(cancellationToken);
        return new TransitionTournamentResult(result, false);
    }

    public async Task<TournamentRegistrationDto> RegisterAsync(
        int tournamentId, int customerId, TournamentRegistrationRequest request, CancellationToken cancellationToken)
    {
        var quotedFee = await database.Tournaments.AsNoTracking().Where(row => row.TournamentId == tournamentId)
            .Select(row => (decimal?)row.EntryFee).SingleOrDefaultAsync(cancellationToken)
            ?? throw new EntityNotFoundException("Không tìm thấy giải đấu.");
        await using var transaction = await BeginTransactionAsync(cancellationToken);
        var customer = database.Database.IsSqlServer()
            ? await wallet.LockCustomerAsync(customerId, cancellationToken)
            : await database.Customers.SingleOrDefaultAsync(item => item.CustomerId == customerId, cancellationToken)
                ?? throw new EntityNotFoundException("Không tìm thấy khách hàng.");
        var now = DateTime.UtcNow;
        if (customer.Status != "Active")
            throw new BusinessRuleException("Tài khoản khách hàng hiện không hoạt động.");
        if (quotedFee > 0)
        {
            if (!database.Database.IsSqlServer())
                throw new InvalidOperationException("Paid tournament registration requires a SQL Server transaction.");
            await settlement.BeforeWalletDebitAsync(customerId, now, cancellationToken);
        }
        var tournament = await FindTournamentForUpdateAsync(tournamentId, cancellationToken);
        if (tournament.EntryFee != quotedFee)
            throw new BusinessRuleException("Lệ phí giải đã thay đổi. Vui lòng tải lại và thử đăng ký.");
        if (tournament.EntryFee > 0 && request.ExpectedVersion is null
            || request.ExpectedVersion is not null
                && !tournament.Version.SequenceEqual(Convert.FromBase64String(request.ExpectedVersion)))
            throw new BusinessRuleException("Thông tin giải đã thay đổi. Vui lòng tải lại trước khi đăng ký.");
        if (tournament.Status != "RegistrationOpen"
            || now < tournament.RegistrationStart || now >= tournament.RegistrationEnd)
            throw new BusinessRuleException("Giải đấu hiện không nhận đăng ký.");
        if (!tournament.Game.IsActive)
            throw new BusinessRuleException("Trò chơi của giải đấu hiện không hoạt động.");
        if (tournament.EntryFee < 0 || tournament.EntryFee > 999999999
            || decimal.Truncate(tournament.EntryFee) != tournament.EntryFee)
            throw new BusinessRuleException("Lệ phí giải không hợp lệ; cần đối soát trước khi đăng ký.");
        if (await database.TournamentRegistrations
            .AnyAsync(row => row.TournamentId == tournamentId && row.CustomerId == customerId, cancellationToken))
            throw new BusinessRuleException("Khách hàng đã đăng ký giải đấu này.");
        if (!await database.GameRanks.AnyAsync(
            rank => rank.RankId == request.RankId && rank.GameId == tournament.GameId, cancellationToken))
            throw new BusinessRuleException("Hạng đã chọn không thuộc trò chơi của giải đấu.");
        var rank = await database.GameRanks.SingleAsync(
            item => item.RankId == request.RankId, cancellationToken);
        var maxRankOrder = await database.GameRanks.Where(item => item.GameId == tournament.GameId)
            .Select(item => (int?)item.RankOrder).MaxAsync(cancellationToken) ?? 0;
        var winRate = request.WinRate ?? 0;
        var hoursPlayed = request.HoursPlayed ?? 0;
        var skillScore = maxRankOrder <= 0 ? 0 : decimal.Round(100m * (
            0.5m * rank.RankOrder / maxRankOrder
            + 0.3m * winRate / 100m
            + 0.2m * Math.Min(hoursPlayed, 2000) / 2000m), 2, MidpointRounding.AwayFromZero);
        var registration = new TournamentRegistration
        {
            TournamentId = tournamentId,
            CustomerId = customerId,
            RankId = rank.RankId,
            RiotId = request.RiotId,
            PreferredRole = request.PreferredRole,
            WinRate = winRate,
            HoursPlayed = hoursPlayed,
            SkillScore = skillScore,
            Status = "Registered",
            RegisteredAt = now,
            FeeCharged = tournament.EntryFee
        };
        database.TournamentRegistrations.Add(registration);
        var result = new TournamentRegistrationDto(
            registration.RegistrationId, tournamentId, customerId, customer.FullName, registration.RiotId,
            rank.RankId, rank.RankName, registration.PreferredRole, registration.WinRate,
            registration.HoursPlayed, registration.SkillScore, registration.Status, AsUtc(registration.RegisteredAt),
            Convert.ToBase64String(registration.Version), registration.FeeCharged);
        try
        {
            await database.SaveChangesAsync(cancellationToken);
            if (tournament.EntryFee > 0)
            {
                var source = registration.RegistrationId.ToString(System.Globalization.CultureInfo.InvariantCulture);
                var debit = await wallet.RecordAsync(new WalletMutation(customerId, WalletMutationKind.Debit,
                    tournament.EntryFee, "TournamentFee", "TournamentRegistration", source,
                    $"TournamentFee:{source}", new WalletActor("System"), now,
                    Description: $"Đăng ký giải đấu #{tournamentId}"), cancellationToken);
                registration.ChargeTransaction = debit.Entry;
                await database.SaveChangesAsync(cancellationToken);
            }
        }
        catch (DbUpdateException exception) when (exception.InnerException is SqlException { Number: 2601 or 2627 } sql
            && sql.Message.Contains("IX_TournamentRegistrations_TournamentId_CustomerId", StringComparison.Ordinal))
        {
            throw new BusinessRuleException("Khách hàng đã đăng ký giải đấu này.");
        }

        if (transaction is not null)
            await transaction.CommitAsync(cancellationToken);
        return result with { Id = registration.RegistrationId, Version = Convert.ToBase64String(registration.Version) };
    }

    private IQueryable<TournamentDto> TournamentQuery(bool includeDrafts) =>
        ProjectTournaments(TournamentEntities(includeDrafts));

    private IQueryable<Tournament> TournamentEntities(bool includeDrafts) =>
        database.Tournaments.AsNoTracking()
            .Where(tournament => includeDrafts || tournament.Status != "Draft")
            .OrderBy(tournament => tournament.StartTime).ThenBy(tournament => tournament.TournamentId);

    private static IQueryable<TournamentDto> ProjectTournaments(IQueryable<Tournament> tournaments) =>
        tournaments
            .Select(tournament => new TournamentDto(
                tournament.TournamentId, tournament.GameId, tournament.Game.GameName, tournament.Game.TeamSize,
                tournament.TournamentName, AsUtc(tournament.RegistrationStart), AsUtc(tournament.RegistrationEnd),
                AsUtc(tournament.FullRefundBeforeUtc), AsUtc(tournament.StartTime), tournament.EntryFee,
                tournament.Registrations.Count(registration => registration.Status != "Cancelled"),
                tournament.Status, tournament.CreatedBy, Convert.ToBase64String(tournament.Version)));

    public async Task RequireActiveEmployeeAsync(int employeeId, CancellationToken cancellationToken)
    {
        if (!await database.Employees.AnyAsync(
            employee => employee.EmployeeId == employeeId && employee.IsActive, cancellationToken))
            throw new UnauthorizedAccessException("Tài khoản nhân viên hiện không hoạt động.");
    }

    private async Task<Tournament> FindTournamentAsync(int tournamentId, CancellationToken cancellationToken) =>
        await database.Tournaments.Include(item => item.Game)
            .SingleOrDefaultAsync(item => item.TournamentId == tournamentId, cancellationToken)
            ?? throw new EntityNotFoundException("Không tìm thấy giải đấu.");

    private async Task<Tournament> FindTournamentForUpdateAsync(int tournamentId, CancellationToken cancellationToken)
    {
        var query = database.Database.IsSqlServer()
            ? database.Tournaments.FromSqlInterpolated(
                $"SELECT * FROM [Tournaments] WITH (UPDLOCK, HOLDLOCK) WHERE [TournamentId] = {tournamentId}")
            : database.Tournaments.Where(item => item.TournamentId == tournamentId);
        return await query.Include(item => item.Game).SingleOrDefaultAsync(cancellationToken)
            ?? throw new EntityNotFoundException("Không tìm thấy giải đấu.");
    }

    private async Task<IDbContextTransaction?> BeginTransactionAsync(CancellationToken cancellationToken) =>
        database.Database.IsRelational()
            ? await database.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken)
            : null;

    private static DateTime AsUtc(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Utc);

    private static TournamentDto ToDto(Tournament tournament, Game game, int registeredCount) =>
        new(tournament.TournamentId, tournament.GameId, game.GameName, game.TeamSize,
            tournament.TournamentName, AsUtc(tournament.RegistrationStart), AsUtc(tournament.RegistrationEnd),
            AsUtc(tournament.FullRefundBeforeUtc), AsUtc(tournament.StartTime), tournament.EntryFee, registeredCount,
            tournament.Status, tournament.CreatedBy, Convert.ToBase64String(tournament.Version));
}
