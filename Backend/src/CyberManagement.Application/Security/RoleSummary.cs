using System.Security.Cryptography;
using System.Text.Json;
using CyberManagement.Application.DTOs.Identity;
using CyberManagement.Domain.Entities;

namespace CyberManagement.Application.Security;

public static class RoleSummary
{
    public static bool IsSystem(string roleName) =>
        string.Equals(roleName, "Customer", StringComparison.OrdinalIgnoreCase)
        || RolePermissionCatalog.Roles.Any(role => string.Equals(role.Name, roleName, StringComparison.OrdinalIgnoreCase));

    public static RoleSummaryDto FromRole(Role role)
    {
        var permissions = role.RolePermissions.Select(item => item.Permission.PermissionName)
            .Order(StringComparer.Ordinal).ToArray();
        var version = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
            new { role.RoleId, role.RoleName, role.Description, Permissions = permissions })));
        return new(role.RoleId, role.RoleName, role.Description, permissions, IsSystem(role.RoleName), version);
    }
}
