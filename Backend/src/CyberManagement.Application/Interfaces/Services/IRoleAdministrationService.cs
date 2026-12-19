using CyberManagement.Application.DTOs.Identity;

namespace CyberManagement.Application.Interfaces.Services;

public interface IRoleAdministrationService
{
    Task<RoleSummaryDto?> GetAsync(int roleId, CancellationToken cancellationToken);
    Task<RoleSummaryDto> CreateAsync(CreateRoleRequest request, int actorId, CancellationToken cancellationToken);
    Task<RoleSummaryDto> UpdateAsync(int roleId, UpdateRoleRequest request, int actorId, CancellationToken cancellationToken);
}
