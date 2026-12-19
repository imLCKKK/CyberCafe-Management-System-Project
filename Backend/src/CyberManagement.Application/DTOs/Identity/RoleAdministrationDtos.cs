namespace CyberManagement.Application.DTOs.Identity;

/// <summary>Thông tin dùng để tạo nhóm quyền nhân viên.</summary>
public sealed record CreateRoleRequest(string RoleName, string? Description, IReadOnlyList<string> Permissions);

/// <summary>Quyền và phiên bản hiện tại khi cập nhật một nhóm quyền.</summary>
public sealed record UpdateRoleRequest(string? Description, IReadOnlyList<string> Permissions, string ExpectedVersion);

/// <summary>Một chức năng có thể cấp cho nhóm quyền.</summary>
public sealed record PermissionSummaryDto(string Name, string Description);
