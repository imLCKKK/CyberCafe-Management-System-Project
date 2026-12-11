using CyberManagement.Application.DTOs.Tournaments;

namespace CyberManagement.Application.Interfaces.Repositories;

public interface ITournamentRepository
{
    Task<SavedTeamPlan?> ReadConfirmedTeamsAsync(int tournamentId, CancellationToken token);
    Task<ConfirmTeamsResult> ConfirmTeamsAsync(int tournamentId, int employeeId, string requestKey, ConfirmTeamsRequest request,
        TeamPlanBinding? binding, CancellationToken token);
    Task<string> GetStatsRiotIdAsync(int tournamentId, int registrationId, int? ownerId, CancellationToken token);
    Task<(OpggSnapshot Snapshot, bool Changed)> SaveStatsAsync(int tournamentId, int registrationId, int? ownerId,
        string riotId, string canonical, CancellationToken token);
    Task RequireActiveEmployeeAsync(int employeeId, CancellationToken cancellationToken);
    Task<IReadOnlyList<GameDto>> GetGamesAsync(bool includeInactive, CancellationToken cancellationToken);
    Task<IReadOnlyList<GameRankDto>> GetRanksAsync(int gameId, CancellationToken cancellationToken);
    Task<IReadOnlyList<TournamentDto>> GetTournamentsAsync(bool includeDrafts, CancellationToken cancellationToken);
    Task<TournamentDto> GetTournamentAsync(int tournamentId, bool includeDraft, CancellationToken cancellationToken);
    Task<IReadOnlyList<TournamentRegistrationDto>> GetAdminRegistrationsAsync(int tournamentId, CancellationToken cancellationToken);
    Task<IReadOnlyList<ClientTournamentRegistrationDto>> GetClientRegistrationsAsync(
        int tournamentId, int customerId, CancellationToken cancellationToken);
    Task<CreateTournamentResult> CreateAsync(int employeeId, string key, CreateTournamentRequest request, CancellationToken cancellationToken);
    Task<TournamentDto> UpdateAsync(int employeeId, int tournamentId, UpdateTournamentRequest request, CancellationToken cancellationToken);
    Task<TransitionTournamentResult> TransitionAsync(int employeeId, int tournamentId, string key, TransitionTournamentRequest request, CancellationToken cancellationToken);
    Task<TournamentRegistrationDto> RegisterAsync(
        int tournamentId, int customerId, TournamentRegistrationRequest request, CancellationToken cancellationToken);
    Task<CancelTournamentRegistrationResult> CancelRegistrationAsync(
        int registrationId, int customerId, string key, CancelTournamentRegistrationRequest request, CancellationToken cancellationToken);
}
