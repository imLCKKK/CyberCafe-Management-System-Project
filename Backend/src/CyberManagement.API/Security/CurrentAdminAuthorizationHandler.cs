using System.IdentityModel.Tokens.Jwt;
using CyberManagement.Application.Interfaces.Repositories;
using Microsoft.AspNetCore.Authorization;

namespace CyberManagement.API.Security;

public sealed record CurrentAdminRequirement : IAuthorizationRequirement;

public sealed class CurrentAdminAuthorizationHandler(IIdentityRepository repository)
    : AuthorizationHandler<CurrentAdminRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, CurrentAdminRequirement requirement)
    {
        if (!context.User.IsInRole("Admin")
            || context.User.HasClaim(claim => claim.Type == "account_type")
            || !int.TryParse(context.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out var employeeId))
            return;

        var employee = await repository.GetEmployeeByIdAsync(employeeId, CancellationToken.None);
        if (employee is { IsActive: true } && employee.Role.RoleName == "Admin")
            context.Succeed(requirement);
    }
}
