using System.Globalization;
using System.Security.Claims;
using System.Text.RegularExpressions;
using CyberManagement.API.Security;
using CyberManagement.Application.DTOs.Realtime;
using CyberManagement.Application.Interfaces.Repositories;
using CyberManagement.Application.DTOs.Tournaments;
using CyberManagement.Application.Interfaces.Services;
using CyberManagement.Application.Exceptions;
using CyberManagement.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CyberManagement.API.Controller;

[ApiController]
[Route("api")]
public sealed class TournamentsController(ITournamentService tournaments) : ControllerBase
{
    [HttpGet("client/games")]
    [Authorize(Roles = "Customer")]
    public async Task<IActionResult> GetClientGames(CancellationToken cancellationToken) =>
        Ok(await tournaments.GetGamesAsync(false, cancellationToken));

    [HttpGet("client/games/{gameId:int}/ranks")]
    [Authorize(Roles = "Customer")]
    public async Task<IActionResult> GetClientRanks(int gameId, CancellationToken cancellationToken) =>
        Ok(await tournaments.GetRanksAsync(gameId, cancellationToken));

    [HttpGet("client/tournaments")]
    [Authorize(Roles = "Customer")]
    public async Task<IActionResult> GetClientTournaments(CancellationToken cancellationToken) =>
        Ok(await tournaments.GetTournamentsAsync(false, cancellationToken));

    [HttpGet("client/tournaments/{tournamentId:int}")]
    [Authorize(Roles = "Customer")]
    public async Task<IActionResult> GetClientTournament(int tournamentId, CancellationToken cancellationToken) =>
        Ok(await tournaments.GetTournamentAsync(tournamentId, false, cancellationToken));

    [HttpGet("client/tournaments/{tournamentId:int}/registrations")]
    [Authorize(Roles = "Customer")]
    public async Task<IActionResult> GetClientRegistrations(int tournamentId, CancellationToken cancellationToken) =>
        Ok(await tournaments.GetClientRegistrationsAsync(tournamentId, GetOwnCustomerId(), cancellationToken));

    [HttpPost("client/tournaments/{tournamentId:int}/registrations")]
    [Authorize(Roles = "Customer")]
    public async Task<IActionResult> Register(
        int tournamentId, [FromBody] TournamentRegistrationRequest request, CancellationToken cancellationToken)
    {
        var registration = await tournaments.RegisterAsync(
            tournamentId, GetOwnCustomerId(), request, cancellationToken);
        return CreatedAtAction(nameof(GetClientRegistrations), new { tournamentId }, registration);
    }

    [HttpPost("client/registrations/{registrationId:int}/cancel")]
    [Authorize(Roles = "Customer")]
    public async Task<IActionResult> CancelRegistration(int registrationId,
        [FromBody] CancelTournamentRegistrationRequest request,
        [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken cancellationToken)
    {
        var result = await tournaments.CancelRegistrationAsync(registrationId, GetOwnCustomerId(), key, request, cancellationToken);
        if (result.Replayed) Response.Headers["Idempotency-Replayed"] = "true";
        return Ok(result.Registration);
    }
    [HttpGet("admin/games")]
    [Authorize(Policy = ApiPolicies.ActiveAccount)]
    [Authorize(Policy = ApiPolicies.TournamentView)]
    public async Task<IActionResult> GetAdminGames(CancellationToken cancellationToken)
    {
        await tournaments.RequireActiveEmployeeAsync(GetEmployeeId(), cancellationToken);
        return Ok(await tournaments.GetGamesAsync(true, cancellationToken));
    }

    [HttpGet("admin/games/{gameId:int}/ranks")]
    [Authorize(Policy = ApiPolicies.ActiveAccount)]
    [Authorize(Policy = ApiPolicies.TournamentView)]
    public async Task<IActionResult> GetAdminRanks(int gameId, CancellationToken cancellationToken)
    {
        await tournaments.RequireActiveEmployeeAsync(GetEmployeeId(), cancellationToken);
        return Ok(await tournaments.GetRanksAsync(gameId, cancellationToken));
    }

    [HttpGet("admin/tournaments")]
    [Authorize(Policy = ApiPolicies.ActiveAccount)]
    [Authorize(Policy = ApiPolicies.TournamentView)]
    public async Task<IActionResult> GetAdminTournaments(CancellationToken cancellationToken)
    {
        await tournaments.RequireActiveEmployeeAsync(GetEmployeeId(), cancellationToken);
        return Ok(await tournaments.GetTournamentsAsync(true, cancellationToken));
    }

    [HttpGet("admin/tournaments/{tournamentId:int}")]
    [Authorize(Policy = ApiPolicies.ActiveAccount)]
    [Authorize(Policy = ApiPolicies.TournamentView)]
    public async Task<IActionResult> GetAdminTournament(int tournamentId, CancellationToken cancellationToken)
    {
        await tournaments.RequireActiveEmployeeAsync(GetEmployeeId(), cancellationToken);
        return Ok(await tournaments.GetTournamentAsync(tournamentId, true, cancellationToken));
    }

    [HttpPost("admin/tournaments")]
    [Authorize(Policy = ApiPolicies.ActiveAccount)]
    [Authorize(Policy = ApiPolicies.TournamentManage)]
    public async Task<IActionResult> Create(
        [FromBody] CreateTournamentRequest request, [FromHeader(Name = "Idempotency-Key")] string key,
        CancellationToken cancellationToken)
    {
        var result = await tournaments.CreateAsync(GetEmployeeId(), key, request, cancellationToken);
        if (result.Replayed)
        {
            Response.Headers["Idempotency-Replayed"] = "true";
            return Ok(result.Tournament);
        }
        return CreatedAtAction(nameof(GetAdminTournament), new { tournamentId = result.Tournament.Id }, result.Tournament);
    }

    [HttpPut("admin/tournaments/{tournamentId:int}")]
    [Authorize(Policy = ApiPolicies.ActiveAccount)]
    [Authorize(Policy = ApiPolicies.TournamentManage)]
    public async Task<IActionResult> Update(
        int tournamentId, [FromBody] UpdateTournamentRequest request, CancellationToken cancellationToken) =>
        Ok(await tournaments.UpdateAsync(GetEmployeeId(), tournamentId, request, cancellationToken));

    [HttpPost("admin/tournaments/{tournamentId:int}/transitions")]
    [Authorize(Policy = ApiPolicies.ActiveAccount)]
    [Authorize(Policy = ApiPolicies.TournamentManage)]
    public async Task<IActionResult> Transition(
        int tournamentId, [FromBody] TransitionTournamentRequest request,
        [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken cancellationToken)
    {
        var result = await tournaments.TransitionAsync(GetEmployeeId(), tournamentId, key, request, cancellationToken);
        if (result.Replayed) Response.Headers["Idempotency-Replayed"] = "true";
        return Ok(result.Tournament);
    }

    [HttpGet("admin/tournaments/{tournamentId:int}/registrations")]
    [Authorize(Policy = ApiPolicies.ActiveAccount)]
    [Authorize(Policy = ApiPolicies.TournamentView)]
    public async Task<IActionResult> GetAdminRegistrations(int tournamentId, CancellationToken cancellationToken)
    {
        await tournaments.RequireActiveEmployeeAsync(GetEmployeeId(), cancellationToken);
        return Ok(await tournaments.GetAdminRegistrationsAsync(tournamentId, cancellationToken));
    }

    [HttpPost("client/tournaments/{tournamentId:int}/registrations/{registrationId:int}/opgg/refresh")]
    [Authorize(Roles = "Customer")]
    public async Task<IActionResult> RefreshOwnStats(int tournamentId, int registrationId,
        [FromBody] RefreshOpggRequest request, CancellationToken token) =>
        Ok(await tournaments.RefreshStatsAsync(tournamentId, registrationId, GetOwnCustomerId(), token));

    [HttpPost("admin/tournaments/{tournamentId:int}/registrations/{registrationId:int}/opgg/refresh")]
    [Authorize(Policy = ApiPolicies.TournamentManage)]
    public async Task<IActionResult> RefreshRegistrationStats(int tournamentId, int registrationId,
        [FromBody] RefreshOpggRequest request, CancellationToken token)
    {
        await tournaments.RequireActiveEmployeeAsync(GetEmployeeId(), token);
        return Ok(await tournaments.RefreshStatsAsync(tournamentId, registrationId, null, token));
    }

    [HttpPost("admin/tournaments/{tournamentId:int}/teams/preview")]
    [Authorize(Policy = ApiPolicies.TeamAssign)]
    public async Task<ActionResult<TeamPlanDto>> PreviewTeams(int tournamentId, [FromBody] TeamPreviewRequest request,
        [FromServices] ITeamPreviewRosterReader reader, [FromServices] ITeamBalancingService balancing,
        [FromServices] TeamPreviewPlans plans, [FromServices] ITournamentRepository repository, CancellationToken token)
    {
        var employee = GetEmployeeId();
        await tournaments.RequireActiveEmployeeAsync(employee, token);
        var versionBytes = new byte[8];
        if (tournamentId <= 0 || request.ExpectedVersion is null || request.ExpectedVersion.Length != 12
            || !Convert.TryFromBase64String(request.ExpectedVersion, versionBytes, out var written) || written != 8
            || Convert.ToBase64String(versionBytes) != request.ExpectedVersion)
            throw new TeamBalanceException("ValidationError", "ID hoặc expectedVersion không hợp lệ.");
        var strategy = request.Strategy switch
        {
            "ML" => "ml", "Balanced" => TeamBalanceVersions.Baseline,
            _ => throw new TeamBalanceException("ValidationError", "Strategy phải là ML hoặc Balanced.")
        };
        var saved = await repository.ReadConfirmedTeamsAsync(tournamentId, token);
        if (saved != null)
        {
            var source = saved.Proposal;
            var savedTeams = saved.Teams.Select(t => new TeamPreviewTeam(t.Name, (double?)t.AvgSkillScore,
                t.Members.Select(m => new TeamPreviewMember(m.RegistrationId, m.DisplayName, m.SkillScore, m.RankName, m.AssignedRole)).ToArray())).ToArray();
            return Ok(new TeamPlanDto(saved.Version, source?.RosterVersion, source?.ProposalId, null, null,
                saved.Teams.FirstOrDefault()?.ModelSource, source?.ModelVersion, source?.BaselineVersion, savedTeams, [],
                source?.Quality.RankMeanGap, source?.Quality, source?.Warnings ?? ["LEGACY_PLAN_METADATA_UNAVAILABLE"]));
        }
        var roster = await reader.ReadAsync(tournamentId, strategy, request.ExpectedVersion, token);
        var proposal = balancing.Propose(roster.Input);
        var current = await reader.ReadAsync(tournamentId, strategy, request.ExpectedVersion, token);
        if (current.Input.RosterVersion != proposal.RosterVersion)
            throw new TeamBalanceException("TeamPlanInvalid", "Danh sách hoặc snapshot đã đổi trong lúc chia đội.");
        var stats = TeamBalanceValidation.Roster(current.Input);
        var ids = proposal.Teams.SelectMany(t => t.Members).Select(m => m.RegistrationId).ToArray();
        if (proposal.Teams.Count != current.Input.TeamCount || proposal.Teams.Any(t => t.Members.Count != current.Input.TeamSize)
            || ids.Length != stats.Count || !stats.Keys.ToHashSet().SetEquals(ids))
            throw new TeamBalanceException("TeamPlanInvalid", "Đề xuất không khớp toàn bộ danh sách đăng ký.");
        var participants = current.Input.Participants.ToDictionary(p => p.RegistrationId);
        var teams = proposal.Teams.Select(t =>
        {
            var members = t.Members.Select(m => new TeamPreviewMember(m.RegistrationId, current.CustomerNames[m.RegistrationId],
                stats[m.RegistrationId].RankTier, participants[m.RegistrationId].Snapshot.Stats.GetProperty("rank").GetProperty("label").GetString()!,
                m.AssignedRole)).ToArray();
            return new TeamPreviewTeam($"Đội {t.TeamKey}", members.Average(m => m.SkillScore), members);
        }).ToArray();
        var expiry = DateTimeOffset.UtcNow.AddMinutes(10);
        var planToken = plans.Issue(new(employee, roster.Input, proposal, expiry));
        return Ok(new TeamPlanDto(request.ExpectedVersion, proposal.RosterVersion, proposal.ProposalId, planToken, expiry,
            request.Strategy, proposal.ModelVersion, proposal.BaselineVersion, teams, [], proposal.Quality.RankMeanGap,
            proposal.Quality, proposal.Warnings));
    }

    [HttpPost("admin/tournaments/{tournamentId:int}/teams")]
    [Authorize(Policy = ApiPolicies.TeamAssign)]
    public async Task<ActionResult<TeamPageDto>> ConfirmTeams(int tournamentId, [FromBody] ConfirmTeamsRequest request,
        [FromHeader(Name = "Idempotency-Key")] string key, [FromServices] ITournamentRepository repository,
        [FromServices] TeamPreviewPlans plans, [FromServices] IRealtimePublisher events, CancellationToken token)
    {
        var version = new byte[8];
        if (tournamentId <= 0 || request.PlanToken == Guid.Empty || key == null || !Regex.IsMatch(key, @"\A[A-Za-z0-9._:-]{8,100}\z")
            || request.ExpectedVersion is not { Length: 12 } ||
            !Convert.TryFromBase64String(request.ExpectedVersion, version, out var length) || length != 8 ||
            Convert.ToBase64String(version) != request.ExpectedVersion || request.Teams is not { Length: > 0 }
            || request.Teams.Any(t => t is null || string.IsNullOrWhiteSpace(t.TeamName) || t.TeamName.Trim().Length > 100
                || t.Members is not { Length: > 0 } || t.Members.Any(m => m is null || m.RegistrationId <= 0)))
            throw new TeamBalanceException("ValidationError", "Thiếu token, phiên bản, khóa gửi lại hoặc thông tin đội hợp lệ.");
        if (request.Teams.SelectMany(t => t.Members).Any(m => m.AssignedRole is { } role && !TeamBalanceValidation.Roles.Contains(role)))
            throw new TeamBalanceException("ValidationError", "Vai trò được gửi không thuộc danh sách vai trò hỗ trợ.");
        var employee = GetEmployeeId();
        var result = await repository.ConfirmTeamsAsync(tournamentId, employee, key, request,
            plans.Find(request.PlanToken, employee, tournamentId), token);
        if (result.Replayed)
        {
            Response.Headers["Idempotency-Replayed"] = "true";
            return Ok(result.Page);
        }
        plans.Consume(request.PlanToken);
        await events.PublishTournamentChangedAsync(new(Guid.NewGuid(), RealtimeEvent.TournamentChanged, tournamentId, DateTimeOffset.UtcNow), CancellationToken.None);
        return CreatedAtAction(nameof(GetTeams), new { tournamentId }, result.Page);
    }

    [HttpGet("admin/tournaments/{tournamentId:int}/teams")]
    [Authorize(Policy = ApiPolicies.TournamentView)]
    public async Task<ActionResult<TeamPageDto>> GetTeams(int tournamentId, [FromServices] ITournamentRepository repository,
        CancellationToken token, [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
    {
        await tournaments.RequireActiveEmployeeAsync(GetEmployeeId(), token);
        if (page < 1 || pageSize is < 1 or > 100)
            throw new TeamBalanceException("ValidationError", "Trang hoặc số đội mỗi trang không hợp lệ.");
        var saved = await repository.ReadConfirmedTeamsAsync(tournamentId, token);
        var teams = saved?.Teams ?? [];
        var start = (int)Math.Min((long)(page - 1) * pageSize, teams.Length);
        return Ok(new TeamPageDto(teams.Skip(start).Take(pageSize).ToArray(), page, pageSize, teams.Length));
    }

    private int GetOwnCustomerId()
    {
        var claim = User.FindFirstValue("customer_id");
        if (User.FindFirstValue("account_type") != "Customer"
            || !int.TryParse(claim, NumberStyles.None, CultureInfo.InvariantCulture, out var customerId)
            || customerId <= 0 || User.FindFirstValue("sub") != claim)
            throw new UnauthorizedAccessException("Danh tính khách hàng không hợp lệ.");
        return customerId;
    }

    private int GetEmployeeId()
    {
        var claim = User.FindFirstValue("sub");
        if (User.FindFirstValue("account_type") is not null
            || !int.TryParse(claim, NumberStyles.None, CultureInfo.InvariantCulture, out var employeeId)
            || employeeId <= 0)
            throw new UnauthorizedAccessException("Danh tính nhân viên không hợp lệ.");
        return employeeId;
    }
}
