using System.ComponentModel.DataAnnotations;
using System.Data;
using CyberManagement.Application.DTOs.Identity;
using CyberManagement.Application.Exceptions;
using CyberManagement.Application.Interfaces.Services;
using CyberManagement.Application.Security;
using CyberManagement.Domain.Entities;
using CyberManagement.Infrastructure.Persistance;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace CyberManagement.Infrastructure.Repositories;

public sealed class RoleAdministrationService(ApplicationDbContext database) : IRoleAdministrationService
{
    public async Task<RoleSummaryDto?> GetAsync(int roleId, CancellationToken cancellationToken)
    {
        var role = await Roles().AsNoTracking().SingleOrDefaultAsync(row => row.RoleId == roleId, cancellationToken);
        return role is null ? null : RoleSummary.FromRole(role);
    }

    public async Task<RoleSummaryDto> CreateAsync(
        CreateRoleRequest request, int actorId, CancellationToken cancellationToken)
    {
        var name = request.RoleName?.Trim();
        if (string.IsNullOrWhiteSpace(name) || name.Length > 100)
            throw new ValidationException("Tên nhóm quyền phải có từ 1 đến 100 ký tự.");
        if (RoleSummary.IsSystem(name))
            throw new ValidationException("Tên nhóm quyền được dành riêng cho hệ thống.");
        var description = NormalizeDescription(request.Description);
        var names = ValidatePermissions(request.Permissions);

        await using var transaction = await BeginMutationAsync(cancellationToken);
        await EnsureAdminAsync(actorId, cancellationToken);
        if (await database.Roles.AnyAsync(role => role.RoleName.ToUpper() == name.ToUpper(), cancellationToken))
            throw new ConflictException("Tên nhóm quyền đã tồn tại.");
        var permissions = await ResolvePermissionsAsync(names, cancellationToken);
        var role = new Role { RoleName = name, Description = description };
        foreach (var permission in permissions)
            role.RolePermissions.Add(new RolePermission { Role = role, Permission = permission });
        database.Roles.Add(role);
        try
        {
            await database.SaveChangesAsync(cancellationToken);
            database.AuditLogs.Add(new AuditLog { EmployeeId = actorId, EntityType = "Role", EntityId = role.RoleId, Action = "Created" });
            await database.SaveChangesAsync(cancellationToken);
            if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException error) when (error.InnerException is SqlException { Number: 2601 or 2627 })
        {
            throw new ConflictException("Tên nhóm quyền đã tồn tại.");
        }
        return RoleSummary.FromRole(role);
    }

    public async Task<RoleSummaryDto> UpdateAsync(
        int roleId, UpdateRoleRequest request, int actorId, CancellationToken cancellationToken)
    {
        var description = NormalizeDescription(request.Description);
        var names = ValidatePermissions(request.Permissions);
        if (string.IsNullOrWhiteSpace(request.ExpectedVersion))
            throw new ValidationException("Thiếu phiên bản nhóm quyền. Vui lòng tải lại.");

        await using var transaction = await BeginMutationAsync(cancellationToken);
        await EnsureAdminAsync(actorId, cancellationToken);
        var role = await Roles().SingleOrDefaultAsync(row => row.RoleId == roleId, cancellationToken)
            ?? throw new EntityNotFoundException("Không tìm thấy nhóm quyền.");
        if (RoleSummary.IsSystem(role.RoleName))
            throw new UnauthorizedAccessException("Không thể sửa nhóm quyền mặc định.");
        if (!string.Equals(RoleSummary.FromRole(role).Version, request.ExpectedVersion, StringComparison.Ordinal))
            throw new ConflictException("Nhóm quyền đã thay đổi. Vui lòng tải lại.");

        var permissions = await ResolvePermissionsAsync(names, cancellationToken);
        foreach (var assignment in role.RolePermissions.Where(item => !names.Contains(item.Permission.PermissionName)).ToArray())
        {
            database.RolePermissions.Remove(assignment);
            role.RolePermissions.Remove(assignment);
        }
        role.Description = description;
        var existingIds = role.RolePermissions.Select(item => item.PermissionId).ToHashSet();
        foreach (var permission in permissions.Where(item => !existingIds.Contains(item.PermissionId)))
            role.RolePermissions.Add(new RolePermission { Role = role, Permission = permission });
        database.AuditLogs.Add(new AuditLog { EmployeeId = actorId, EntityType = "Role", EntityId = roleId, Action = "Updated" });
        await database.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return RoleSummary.FromRole(role);
    }

    private IQueryable<Role> Roles() => database.Roles
        .Include(role => role.RolePermissions).ThenInclude(item => item.Permission);

    private async Task<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction?> BeginMutationAsync(CancellationToken ct)
    {
        if (!database.Database.IsRelational()) return null;
        var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (database.Database.IsSqlServer())
        {
            const string resource = "RoleAdministration";
            await database.Database.ExecuteSqlInterpolatedAsync(
                $"DECLARE @result int; EXEC @result = sys.sp_getapplock @Resource = {resource}, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 10000; IF @result < 0 THROW 51003, 'Could not acquire role administration lock.', 1;", ct);
        }
        return transaction;
    }

    private async Task EnsureAdminAsync(int actorId, CancellationToken ct)
    {
        if (!await database.Employees.AnyAsync(row => row.EmployeeId == actorId && row.IsActive && row.Role.RoleName == "Admin", ct))
            throw new UnauthorizedAccessException("Chỉ Admin đang hoạt động được quản lý nhóm quyền.");
    }

    private static string? NormalizeDescription(string? description)
    {
        description = description?.Trim();
        if (description?.Length > 255) throw new ValidationException("Mô tả tối đa 255 ký tự.");
        return string.IsNullOrEmpty(description) ? null : description;
    }

    private static string[] ValidatePermissions(IReadOnlyList<string>? permissions)
    {
        if (permissions is null || permissions.Any(name => name is null || name == "role.manage"
                || !RolePermissionCatalog.PermissionDescriptions.ContainsKey(name))
            || permissions.Distinct(StringComparer.Ordinal).Count() != permissions.Count)
            throw new ValidationException("Danh sách chức năng không hợp lệ hoặc có quyền chỉ dành cho Admin.");
        return permissions.Order(StringComparer.Ordinal).ToArray();
    }

    private async Task<List<Permission>> ResolvePermissionsAsync(string[] names, CancellationToken ct)
    {
        var permissions = await database.Permissions.Where(item => names.Contains(item.PermissionName)).ToListAsync(ct);
        if (permissions.Count != names.Length)
            throw new ValidationException("Danh mục chức năng chưa được khởi tạo đầy đủ.");
        return permissions;
    }
}
