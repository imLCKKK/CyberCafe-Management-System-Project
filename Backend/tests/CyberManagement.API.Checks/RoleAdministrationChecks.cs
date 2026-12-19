using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using CyberManagement.Application.DTOs.Identity;
using CyberManagement.Application.Interfaces.Services;
using CyberManagement.Application.Security;
using CyberManagement.Infrastructure.Persistance;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

internal static class RoleAdministrationChecks
{
    public static async Task<int> RunAsync(IServiceProvider services, HttpClient client,
        string admin, string waiter, string customer)
    {
        var checks = 0;
        using (var response = await Send(HttpMethod.Get, "/api/admin/roles/permissions", admin))
        {
            Check("Admin sees available permissions", response.StatusCode == HttpStatusCode.OK);
            var permissions = await response.Content.ReadFromJsonAsync<PermissionSummaryDto[]>() ?? [];
            Check("Role management cannot be delegated", !permissions.Any(item => item.Name == "role.manage"));
        }
        foreach (var token in new[] { waiter, customer })
        {
            using var response = await Send(HttpMethod.Post, "/api/admin/roles", token,
                new { roleName = "Forbidden", permissions = Array.Empty<string>() });
            Check("Non-admin cannot create roles", response.StatusCode == HttpStatusCode.Forbidden);
        }
        using (var response = await Send(HttpMethod.Post, "/api/admin/roles", admin,
            new { roleName = "Customer", permissions = Array.Empty<string>() }))
            Check("Customer role name is reserved", response.StatusCode == HttpStatusCode.BadRequest);
        using (var response = await Send(HttpMethod.Post, "/api/admin/roles", admin,
            new { roleName = "Forbidden permission", permissions = new[] { "role.manage" } }))
            Check("Cannot delegate role management", response.StatusCode == HttpStatusCode.BadRequest);
        using (var response = await Send(HttpMethod.Post, "/api/admin/roles", admin,
            new { roleName = "Unknown permission", permissions = new[] { "unknown.permission" } }))
            Check("Unknown permissions are rejected", response.StatusCode == HttpStatusCode.BadRequest);

        RoleSummaryDto role;
        using (var response = await Send(HttpMethod.Post, "/api/admin/roles", admin,
            new { roleName = "Role check staff", description = "Fixture", permissions = new[] { "product.view", "employee.view", "employee.manage", "report.view" } }))
        {
            Check("Admin creates a custom role", response.StatusCode == HttpStatusCode.Created && response.Headers.Location is not null);
            role = await response.Content.ReadFromJsonAsync<RoleSummaryDto>() ?? throw new InvalidOperationException("Missing role.");
            Check("Role contains requested permissions", role.Permissions.Order().SequenceEqual(new[] { "employee.manage", "employee.view", "product.view", "report.view" }));
        }
        using (var response = await Send(HttpMethod.Post, "/api/admin/roles", admin,
            new { roleName = "role check staff", permissions = Array.Empty<string>() }))
            Check("Duplicate role names are rejected case-insensitively", response.StatusCode == HttpStatusCode.Conflict);

        int adminRoleId, waiterId, customerRoleId;
        await using (var scope = services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            adminRoleId = await db.Roles.Where(row => row.RoleName == "Admin").Select(row => row.RoleId).SingleAsync();
            waiterId = await db.Employees.Where(row => row.Role.RoleName == "Waiter").Select(row => row.EmployeeId).FirstAsync();
            var legacyCustomerRole = new CyberManagement.Domain.Entities.Role { RoleName = "Customer" };
            db.Roles.Add(legacyCustomerRole);
            await db.SaveChangesAsync();
            customerRoleId = legacyCustomerRole.RoleId;
        }
        using (var response = await Send(HttpMethod.Put, $"/api/admin/roles/{adminRoleId}", admin,
            new { permissions = Array.Empty<string>(), description = "", expectedVersion = "x" }))
            Check("System roles cannot be changed", response.StatusCode == HttpStatusCode.Forbidden);
        using (var response = await Send(HttpMethod.Post, "/api/employees", admin,
            new { username = "forbidden-customer-role", fullName = "Forbidden", password = "Role-check-password-2026!", roleId = customerRoleId }, true))
            Check("A pre-existing Customer role cannot be assigned to employees", response.StatusCode == HttpStatusCode.BadRequest);
        using (var response = await Send(HttpMethod.Post, "/api/employees", admin,
            new { username = "role-check-user", fullName = "Role check", password = "Role-check-password-2026!", roleId = role.RoleId }, true))
            Check("Admin assigns custom role to employee", response.StatusCode == HttpStatusCode.Created);

        var oldToken = await Login();
        using (var response = await Send(HttpMethod.Get, "/api/auth/me", oldToken))
            Check("Custom role can verify its session", response.StatusCode == HttpStatusCode.OK);
        using (var response = await Send(HttpMethod.Get, "/api/admin/categories", oldToken))
            Check("Custom role can use a granted catalog permission", response.StatusCode == HttpStatusCode.OK);
        using (var response = await Send(HttpMethod.Get, "/api/admin/roles/options", oldToken))
            Check("Custom employee manager can load role options", response.StatusCode == HttpStatusCode.OK);
        using (var response = await Send(HttpMethod.Post, "/api/employees", oldToken,
            new { username = "forbidden-admin-role", fullName = "Forbidden", password = "Role-check-password-2026!", roleId = adminRoleId }, true))
            Check("Custom employee manager cannot create an Admin", response.StatusCode == HttpStatusCode.Forbidden);
        JsonElement peer;
        using (var response = await Send(HttpMethod.Post, "/api/employees", oldToken,
            new { username = "role-check-peer", fullName = "Peer", password = "Role-check-password-2026!", roleId = role.RoleId }, true))
        {
            Check("Custom employee manager can create an employee in the same role", response.StatusCode == HttpStatusCode.Created);
            peer = await response.Content.ReadFromJsonAsync<JsonElement>();
        }
        using (var response = await Send(HttpMethod.Put, $"/api/employees/{peer.GetProperty("employeeId").GetInt32()}", oldToken,
            new { roleId = adminRoleId, expectedVersion = peer.GetProperty("version").GetString() }, true))
            Check("Custom employee manager cannot promote a peer to Admin", response.StatusCode == HttpStatusCode.Forbidden);
        using (var response = await Send(HttpMethod.Post, $"/api/employees/{waiterId}/lock", oldToken, null, true))
            Check("Custom employee manager cannot lock another role", response.StatusCode == HttpStatusCode.Forbidden);
        using (var response = await Send(HttpMethod.Post, "/hubs/realtime/negotiate?negotiateVersion=1", oldToken))
            Check("Custom role can negotiate realtime", response.StatusCode == HttpStatusCode.OK);

        var update = new { description = "Updated", permissions = new[] { "computer.view", "employee.view", "employee.manage" }, expectedVersion = role.Version };
        RoleSummaryDto updated;
        using (var response = await Send(HttpMethod.Put, $"/api/admin/roles/{role.RoleId}", admin, update))
        {
            Check("Admin updates a custom role", response.StatusCode == HttpStatusCode.OK);
            updated = await response.Content.ReadFromJsonAsync<RoleSummaryDto>() ?? throw new InvalidOperationException("Missing updated role.");
        }
        using (var response = await Send(HttpMethod.Put, $"/api/admin/roles/{role.RoleId}", admin, update))
            Check("Stale role update is rejected", response.StatusCode == HttpStatusCode.Conflict);
        using (var response = await Send(HttpMethod.Get, "/api/admin/categories", oldToken))
            Check("JWT-based authorization keeps old permissions for the session", response.StatusCode == HttpStatusCode.OK);
        using (var response = await Send(HttpMethod.Get, "/api/admin/reports", oldToken))
            Check("Report access checks the current database permission", response.StatusCode == HttpStatusCode.Forbidden);
        var newToken = await Login();
        using (var response = await Send(HttpMethod.Get, "/api/admin/categories", newToken))
            Check("Revoked JWT permission is absent after login", response.StatusCode == HttpStatusCode.Forbidden);
        using (var response = await Send(HttpMethod.Get, "/api/auth/me", newToken))
        {
            var current = await response.Content.ReadFromJsonAsync<JsonElement>();
            var names = current.GetProperty("permissions").EnumerateArray().Select(item => item.GetString()).ToArray();
            Check("New login receives newly granted permissions", names.Contains("computer.view") && !names.Contains("product.view"));
        }
        using (var response = await Send(HttpMethod.Post, "/api/auth/logout", newToken))
            Check("Custom role can log out", response.StatusCode == HttpStatusCode.NoContent);

        int formerAdminId;
        using (var response = await Send(HttpMethod.Post, "/api/employees", admin,
            new { username = "role-check-former-admin", fullName = "Former Admin", password = "Role-check-password-2026!", roleId = adminRoleId }, true))
        {
            Check("Fixture Admin is created", response.StatusCode == HttpStatusCode.Created);
            var created = await response.Content.ReadFromJsonAsync<JsonElement>();
            formerAdminId = created.GetProperty("employeeId").GetInt32();
        }
        string formerAdminToken;
        using (var response = await client.PostAsJsonAsync("/api/auth/login",
            new { username = "role-check-former-admin", password = "Role-check-password-2026!" }))
        {
            Check("Fixture Admin can log in", response.StatusCode == HttpStatusCode.OK);
            var login = await response.Content.ReadFromJsonAsync<JsonElement>();
            formerAdminToken = login.GetProperty("accessToken").GetString()!;
        }
        await using (var scope = services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var employee = await db.Employees.SingleAsync(item => item.EmployeeId == formerAdminId);
            employee.RoleId = role.RoleId;
            await db.SaveChangesAsync();
        }
        using (var response = await Send(HttpMethod.Get, "/api/admin/roles", formerAdminToken))
            Check("Demoted Admin's unexpired token cannot manage roles", response.StatusCode == HttpStatusCode.Forbidden);

        var sqlServer = false;
        await using (var scope = services.CreateAsyncScope())
            sqlServer = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.IsSqlServer();
        if (sqlServer)
        {
            var concurrent = await Task.WhenAll(
                Send(HttpMethod.Put, $"/api/admin/roles/{role.RoleId}", admin,
                    new { description = "Concurrent A", permissions = updated.Permissions, expectedVersion = updated.Version }),
                Send(HttpMethod.Put, $"/api/admin/roles/{role.RoleId}", admin,
                    new { description = "Concurrent B", permissions = updated.Permissions, expectedVersion = updated.Version }));
            try
            {
                Check("Concurrent role edits produce exactly one success and one conflict",
                    concurrent.Count(response => response.StatusCode == HttpStatusCode.OK) == 1
                    && concurrent.Count(response => response.StatusCode == HttpStatusCode.Conflict) == 1);
            }
            finally
            {
                foreach (var response in concurrent) response.Dispose();
            }
        }

        await using (var scope = services.CreateAsyncScope())
        {
            var seeder = scope.ServiceProvider.GetRequiredService<IIdentitySeeder>();
            var noPasswords = RolePermissionCatalog.Roles.ToDictionary(item => item.Name, _ => (string?)null);
            await seeder.SeedAsync(new IdentitySeedOptions(true, noPasswords), CancellationToken.None);
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var savedNames = await db.RolePermissions.Where(item => item.RoleId == role.RoleId)
                .Select(item => item.Permission.PermissionName).ToListAsync();
            Check("Repeated seed preserves custom permissions", savedNames.Order().SequenceEqual(updated.Permissions.Order()));
            Check("Role mutations are audited", await db.AuditLogs.CountAsync(row => row.EntityType == "Role" && row.EntityId == role.RoleId) == (sqlServer ? 3 : 2));
        }
        return checks;

        async Task<string> Login()
        {
            using var response = await client.PostAsJsonAsync("/api/auth/login",
                new { username = "role-check-user", password = "Role-check-password-2026!" });
            Check("Custom employee login succeeds", response.StatusCode == HttpStatusCode.OK);
            var result = await response.Content.ReadFromJsonAsync<JsonElement>();
            return result.GetProperty("accessToken").GetString() ?? throw new InvalidOperationException("Missing access token.");
        }
        async Task<HttpResponseMessage> Send(HttpMethod method, string path, string token, object? body = null, bool idempotent = false)
        {
            using var request = new HttpRequestMessage(method, path);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (body is not null) request.Content = JsonContent.Create(body);
            if (idempotent) request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
            return await client.SendAsync(request);
        }
        void Check(string name, bool condition)
        {
            if (!condition) throw new InvalidOperationException($"Role check failed: {name}");
            checks++;
        }
    }
}
