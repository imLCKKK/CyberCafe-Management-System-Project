using CyberManagement.API.Security;
using CyberManagement.Application.Interfaces.Services;
using CyberManagement.Application.DTOs.Identity;
using CyberManagement.Application.Security;
using System.IdentityModel.Tokens.Jwt;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CyberManagement.API.Controller;

[ApiController]
[Route("api/admin/roles")]
[Authorize(Policy = ApiPolicies.ActiveAccount)]
public sealed class RolesController(IIdentityService identityService) : ControllerBase
{
    [HttpGet]
    [Authorize(Policy = ApiPolicies.CurrentAdmin)]
    public async Task<IActionResult> GetRoles(CancellationToken cancellationToken) =>
        Ok(await identityService.GetRolesAsync(cancellationToken));

    [HttpGet("options")]
    [Authorize(Policy = ApiPolicies.EmployeeAccount)]
    [Authorize(Policy = ApiPolicies.EmployeeManage)]
    public async Task<IActionResult> GetRoleOptions(CancellationToken cancellationToken) =>
        Ok((await identityService.GetRolesAsync(cancellationToken))
            .Where(role => !string.Equals(role.RoleName, "Customer", StringComparison.OrdinalIgnoreCase))
            .Select(role => new { role.RoleId, role.RoleName }));

    [HttpGet("permissions")]
    [Authorize(Policy = ApiPolicies.CurrentAdmin)]
    public IActionResult GetPermissions() => Ok(RolePermissionCatalog.PermissionDescriptions
        .Where(item => item.Key != "role.manage")
        .OrderBy(item => item.Key, StringComparer.Ordinal)
        .Select(item => new PermissionSummaryDto(item.Key, item.Value)));

    [HttpGet("{id:int}")]
    [Authorize(Policy = ApiPolicies.CurrentAdmin)]
    public async Task<IActionResult> GetRole(int id, [FromServices] IRoleAdministrationService roles, CancellationToken cancellationToken)
    {
        var role = await roles.GetAsync(id, cancellationToken);
        return role is null ? NotFound() : Ok(role);
    }

    [HttpPost]
    [Authorize(Policy = ApiPolicies.CurrentAdmin)]
    public async Task<IActionResult> CreateRole(CreateRoleRequest request, [FromServices] IRoleAdministrationService roles, CancellationToken cancellationToken)
    {
        var result = await roles.CreateAsync(request, ActorId(), cancellationToken);
        return CreatedAtAction(nameof(GetRole), new { id = result.RoleId }, result);
    }

    [HttpPut("{id:int}")]
    [Authorize(Policy = ApiPolicies.CurrentAdmin)]
    public async Task<IActionResult> UpdateRole(int id, UpdateRoleRequest request, [FromServices] IRoleAdministrationService roles, CancellationToken cancellationToken) =>
        Ok(await roles.UpdateAsync(id, request, ActorId(), cancellationToken));

    private int ActorId() => int.Parse(User.FindFirst(JwtRegisteredClaimNames.Sub)!.Value);
}
