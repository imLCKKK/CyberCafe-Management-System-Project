using System.Globalization;
using System.Security.Claims;
using CyberManagement.Application.DTOs.Vouchers;
using CyberManagement.Application.DTOs.Realtime;
using CyberManagement.Application.Interfaces.Repositories;
using CyberManagement.Application.Interfaces.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CyberManagement.API.Controller;

[ApiController]
[Route("api/admin/vouchers")]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType(StatusCodes.Status400BadRequest)]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType(StatusCodes.Status403Forbidden)]
[ProducesResponseType(StatusCodes.Status404NotFound)]
[ProducesResponseType(StatusCodes.Status409Conflict)]
public sealed class VouchersController(
    IVoucherService vouchers,
    IVoucherRepository voucherRepository,
    IRealtimePublisher publisher) : ControllerBase
{
    // Quyền đọc và quyền quản lý được kiểm tra riêng, kèm đối chiếu trạng thái nhân viên hiện tại trong SQL.
    [HttpGet]
    [Authorize(Policy = "permission:promotion.view")]
    [ProducesResponseType<IReadOnlyList<VoucherDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<VoucherDto>>> GetAll(CancellationToken cancellationToken)
    {
        await AuthorizeEmployeeAsync("promotion.view", cancellationToken);
        return Ok(await vouchers.GetAllAsync(cancellationToken));
    }

    [HttpGet("{id:int}")]
    [Authorize(Policy = "permission:promotion.view")]
    [ProducesResponseType<VoucherDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<VoucherDto>> GetById(int id, CancellationToken cancellationToken)
    {
        await AuthorizeEmployeeAsync("promotion.view", cancellationToken);
        return Ok(await vouchers.GetByIdAsync(id, cancellationToken));
    }

    [HttpPost]
    [Authorize(Policy = "permission:promotion.manage")]
    [ProducesResponseType<VoucherDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<VoucherDto>> Create([FromBody] SaveVoucherRequest request,
        CancellationToken cancellationToken)
    {
        await AuthorizeEmployeeAsync("promotion.manage", cancellationToken);
        var result = await vouchers.CreateAsync(request, cancellationToken);
        await PublishChangedAsync(result.Id);
        return CreatedAtAction(nameof(GetById), new { id = result.Id }, result);
    }

    [HttpPut("{id:int}")]
    [Authorize(Policy = "permission:promotion.manage")]
    [ProducesResponseType<VoucherDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<VoucherDto>> Update(int id, [FromBody] SaveVoucherRequest request,
        CancellationToken cancellationToken)
    {
        await AuthorizeEmployeeAsync("promotion.manage", cancellationToken);
        var result = await vouchers.UpdateAsync(id, request, cancellationToken);
        await PublishChangedAsync(result.Id);
        return Ok(result);
    }

    // Tắt voucher thay cho xóa lịch sử.
    [HttpPut("{id:int}/status")]
    [Authorize(Policy = "permission:promotion.manage")]
    [ProducesResponseType<VoucherDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<VoucherDto>> UpdateStatus(int id, [FromBody] UpdateVoucherStatusRequest request,
        CancellationToken cancellationToken)
    {
        await AuthorizeEmployeeAsync("promotion.manage", cancellationToken);
        var result = await vouchers.UpdateStatusAsync(id, request, cancellationToken);
        await PublishChangedAsync(result.Id);
        return Ok(result);
    }

    private async Task AuthorizeEmployeeAsync(string permission, CancellationToken cancellationToken)
    {
        if (User.IsInRole("Customer") || User.FindFirstValue("account_type") == "Customer"
            || !int.TryParse(User.FindFirstValue("sub"), NumberStyles.None, CultureInfo.InvariantCulture, out var employeeId)
            || employeeId <= 0
            || !await voucherRepository.EmployeeHasPermissionAsync(employeeId, permission, cancellationToken))
        {
            throw new UnauthorizedAccessException("Nhân viên hiện không có quyền thao tác voucher.");
        }
    }

    // Management services return after commit; cancellation must not suppress a committed change.
    private Task PublishChangedAsync(int id) =>
        publisher.PublishToPermissionAsync("promotion.view",
            new RealtimeEvent(Guid.NewGuid(), RealtimeEvent.PromotionChanged, id, DateTimeOffset.UtcNow),
            CancellationToken.None);
}
