using System.Text.Json;
using CyberManagement.Application.DTOs.Tournaments;
using CyberManagement.Application.Exceptions;
using CyberManagement.Application.Services;
using CyberManagement.Domain.Entities;
using CyberManagement.Infrastructure.TeamBalancing;
using Microsoft.EntityFrameworkCore;

namespace CyberManagement.Infrastructure.Repositories;

public sealed partial class TournamentRepository
{
    private static readonly JsonSerializerOptions PlanJson = new(JsonSerializerDefaults.Web);

    public async Task<SavedTeamPlan?> ReadConfirmedTeamsAsync(int tournamentId, CancellationToken token)
    {
        var state = await database.Tournaments.AsNoTracking().Where(t => t.TournamentId == tournamentId)
            .Select(t => new { t.PlanSnapshot, t.Version, HasTeams = t.Teams.Any() }).SingleOrDefaultAsync(token)
            ?? throw new TeamBalanceException("TournamentNotFound", "Không tìm thấy giải đấu.");
        if (!state.HasTeams) return null;
        var version = Convert.ToBase64String(state.Version);
        if (state.PlanSnapshot is { } json)
        {
            var snapshot = JsonSerializer.Deserialize<TeamPlanSnapshot>(json, PlanJson)!;
            return new(version, snapshot.Teams.Select(t => t with { Version = version }).ToArray(), snapshot.SourceProposal.Proposal);
        }
        var legacy = await database.Teams.AsNoTracking().Where(t => t.TournamentId == tournamentId).OrderBy(t => t.TeamId)
            .Select(t => new SavedTeam(t.TeamId, tournamentId, t.TeamName, t.AvgSkillScore,
                t.Members.OrderBy(m => m.RegistrationId).Select(m => new SavedMember(m.RegistrationId, m.Registration.CustomerId,
                    m.Registration.Customer.FullName, null, null, m.AssignedRole)).ToArray(),
                null, null, null, version)).ToArrayAsync(token);
        return new(version, legacy, null);
    }

    public async Task<ConfirmTeamsResult> ConfirmTeamsAsync(int tournamentId, int employeeId, string requestKey, ConfirmTeamsRequest request,
        TeamPlanBinding? binding, CancellationToken token)
    {
        await using var transaction = await BeginTransactionAsync(token);
        await RequireActiveEmployeeAsync(employeeId, token);
        var tournament = await FindTournamentForUpdateAsync(tournamentId, token);
        var fingerprint = TeamBalanceJson.Hash(new { tournamentId, request })["sha256:".Length..];
        var auditQuery = database.Database.IsSqlServer()
            ? database.AuditLogs.FromSqlInterpolated($"SELECT * FROM [AuditLogs] WITH (UPDLOCK,HOLDLOCK) WHERE [EmployeeId]={employeeId} AND [RequestKey]={requestKey}")
            : database.AuditLogs.Where(log => log.EmployeeId == employeeId && log.RequestKey == requestKey);
        var receipt = await auditQuery.AsNoTracking().SingleOrDefaultAsync(token);
        if (receipt != null)
        {
            if (receipt.Action != "ConfirmTeams" || receipt.EntityId != tournamentId || receipt.RequestFingerprint != fingerprint)
                throw new TeamBalanceException("IdempotencyConflict", "Khóa gửi lại đã dùng cho yêu cầu khác.");
            return new(JsonSerializer.Deserialize<TeamPageDto>(receipt.ResponseJson!, PlanJson)!, true);
        }
        if (await database.Teams.AnyAsync(t => t.TournamentId == tournamentId, token))
            throw new TeamBalanceException("TeamsAlreadyFormed", "Giải đã có đội xác nhận.");
        if (binding is null || binding.ExpiresAtUtc <= DateTimeOffset.UtcNow || binding.EmployeeId != employeeId || binding.Input.TournamentId != tournamentId)
            throw new TeamBalanceException("InvalidPlanToken", "Đề xuất hết hạn hoặc không thuộc nhân viên và giải hiện tại.");
        if (binding.Input.ExpectedVersion != request.ExpectedVersion)
            throw new TeamBalanceException("VersionConflict", "Phiên bản gửi xác nhận không khớp đề xuất.");
        // Use the same context and serializable transaction as the tournament update lock.
        var roster = await new TeamPreviewRosterReader(database).ReadAsync(tournamentId, binding.Input.Strategy, request.ExpectedVersion, token);
        var proposal = binding.Proposal;
        if (roster.Input.RosterVersion != proposal.RosterVersion || binding.Input.RosterVersion != proposal.RosterVersion)
            throw new TeamBalanceException("TeamPlanInvalid", "Danh sách đăng ký hoặc snapshot đã đổi.");
        var stats = TeamBalanceValidation.Roster(roster.Input);
        balancing.ValidateArtifact(proposal);
        var names = MatchTeams(request.Teams, proposal.Teams);
        var players = roster.Input.Participants.ToDictionary(p => p.RegistrationId);
        var entities = proposal.Teams.Select((team, i) => new Team {
            TournamentId = tournamentId, TeamName = names[i], AvgSkillScore = team.Members.Average(m => (decimal)stats[m.RegistrationId].RankTier),
            Members = team.Members.Select(m => new TeamMember { RegistrationId = m.RegistrationId, AssignedRole = m.AssignedRole }).ToList()
        }).ToArray();
        database.Teams.AddRange(entities);
        tournament.Status = "TeamsAssigned";
        await database.SaveChangesAsync(token);
        var teams = entities.Select(t => new SavedTeam(t.TeamId, tournamentId, t.TeamName, t.AvgSkillScore,
            t.Members.Select(m => new SavedMember(m.RegistrationId, players[m.RegistrationId].CustomerId, roster.CustomerNames[m.RegistrationId],
                stats[m.RegistrationId].RankTier, players[m.RegistrationId].Snapshot.Stats.GetProperty("rank").GetProperty("label").GetString(), m.AssignedRole)).ToArray(),
            proposal.Method == "ml" ? "ML" : "Balanced", proposal.ModelVersion, proposal.BaselineVersion, request.ExpectedVersion)).ToArray();
        tournament.PlanSnapshot = JsonSerializer.Serialize(new TeamPlanSnapshot(binding, teams, "OpggRankTier"), PlanJson);
        await database.SaveChangesAsync(token);
        var page = new TeamPageDto(teams.Select(t => t with { Version = Convert.ToBase64String(tournament.Version) }).ToArray(), 1, teams.Length, teams.Length);
        database.AuditLogs.Add(new AuditLog { EmployeeId = employeeId, EntityType = "Tournament", EntityId = tournamentId,
            Action = "ConfirmTeams", RequestKey = requestKey, RequestFingerprint = fingerprint, ResponseJson = JsonSerializer.Serialize(page, PlanJson) });
        await database.SaveChangesAsync(token);
        if (transaction != null) await transaction.CommitAsync(token);
        return new(page, false);
    }

    private static string[] MatchTeams(ConfirmTeam[] requested, IReadOnlyList<TeamBalanceTeam> proposed)
    {
        var mismatch = new TeamBalanceException("TeamPlanMismatch", "Phân đội hoặc vai trò đã khác với đề xuất.");
        if (requested.Length != proposed.Count) throw mismatch;
        var names = new string[proposed.Count];
        var groups = proposed.Select((team, index) => (team, index)).ToDictionary(x => x.team.Members.Min(m => m.RegistrationId));
        var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var team in requested)
        {
            var name = team.TeamName.Trim();
            if (!usedNames.Add(name)) throw new TeamBalanceException("TeamNameConflict", "Tên đội phải khác nhau.");
            var members = team.Members.OrderBy(m => m.RegistrationId).ToArray();
            if (!groups.Remove(members[0].RegistrationId, out var group) || members.Length != group.team.Members.Count) throw mismatch;
            if (!members.Zip(group.team.Members).All(pair => pair.First.RegistrationId == pair.Second.RegistrationId
                && (pair.First.AssignedRole == null || pair.First.AssignedRole == pair.Second.AssignedRole))) throw mismatch;
            names[group.index] = name;
        }
        return names;
    }
}
