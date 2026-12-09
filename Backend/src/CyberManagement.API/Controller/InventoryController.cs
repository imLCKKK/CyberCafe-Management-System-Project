using CyberManagement.Application.DTOs.Inventory;
using CyberManagement.Application.Interfaces.Repositories;
using CyberManagement.Application.Interfaces.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using CyberManagement.API.Security;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Security.Claims;

namespace CyberManagement.API.Controller;

[ApiController]
[Route("api/admin/inventory")]
[Authorize(Policy = ApiPolicies.ActiveAccount)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType(StatusCodes.Status403Forbidden)]
public sealed class InventoryController : ControllerBase
{
    private readonly IInventoryQueries _queries;
    private readonly IInventoryRepository _inventoryRepository;
    private readonly IInventoryService _inventoryService;
    private readonly IAuthorizationService _authorizationService;
    private readonly IRealtimePublisher _realtime;

    public InventoryController(
        IInventoryQueries queries,
        IInventoryRepository inventoryRepository,
        IInventoryService inventoryService,
        IAuthorizationService authorizationService,
        IRealtimePublisher realtime)
    {
        _queries = queries;
        _inventoryRepository = inventoryRepository;
        _inventoryService = inventoryService;
        _authorizationService = authorizationService;
        _realtime = realtime;
    }

    // Xem danh sách tồn kho.
    [HttpGet]
    [Authorize(Policy = "permission:stockreceipt.view")]
    [ProducesResponseType<IReadOnlyList<InventoryItemDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<InventoryItemDto>>> GetInventory(CancellationToken cancellationToken)
    {
        _ = await AuthorizeEmployeeAsync("stockreceipt.view", cancellationToken);
        var result = await _queries.GetInventoryAsync(cancellationToken);

        return Ok(result);
    }

    // Xem tối đa 500 biến động mới nhất (có thể lọc theo sản phẩm, loại, đơn, ngày +07:00 hoặc từ khóa).
    [HttpGet("movements")]
    [Authorize(Policy = "permission:stockreceipt.view")]
    [ProducesResponseType<IReadOnlyList<InventoryMovementDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<InventoryMovementDto>>> GetMovements(
        CancellationToken cancellationToken,
        [FromQuery] int? productId = null,
        [FromQuery] string? type = null,
        [FromQuery] int? orderId = null,
        [FromQuery] int? orderItemId = null,
        [FromQuery] string? from = null,
        [FromQuery] string? to = null,
        [FromQuery] string? query = null)
    {
        _ = await AuthorizeEmployeeAsync("stockreceipt.view", cancellationToken);

        var filter = new InventoryMovementFilter
        {
            ProductId = productId,
            Type = type,
            OrderId = orderId,
            OrderItemId = orderItemId,
            From = ParseDate("from", from),
            To = ParseDate("to", to),
            Query = query
        };

        var result = await _inventoryService.GetMovementsAsync(filter, cancellationToken);

        return Ok(result);
    }

    // Nhập hoặc điều chỉnh tồn thủ công.
    [HttpPost("movements")]
    [ProducesResponseType<InventoryMovementDto>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<InventoryMovementDto>> CreateMovement(
        [FromBody] CreateInventoryMovementRequest request,
        [FromHeader(Name = "Idempotency-Key"), Required] string idempotencyKey,
        CancellationToken cancellationToken)
    {
        // Chọn quyền theo đúng loại thao tác.
        var (policy, permission) = request.Type switch
        {
            "Receive" => ("permission:stockreceipt.create", "stockreceipt.create"),
            "Adjust" => ("permission:inventory.adjust", "inventory.adjust"),
            _ => throw new ValidationException(
                "Thao tác thủ công chỉ hỗ trợ Receive hoặc Adjust.")
        };

        var authorization = await _authorizationService.AuthorizeAsync(User, null, policy);

        if (!authorization.Succeeded)
        {
            return Forbid();
        }

        // Lấy nhân viên từ JWT và đối chiếu lại trạng thái/quyền hiện tại trong SQL.
        var employeeId = await AuthorizeEmployeeAsync(permission, cancellationToken);

        var rawKey = Request.Headers["Idempotency-Key"];
        if (rawKey.Count != 1 || !Guid.TryParseExact(idempotencyKey, "D", out var key)
            || key == Guid.Empty)
        {
            throw new ValidationException("Idempotency-Key phải là một UUID dạng chuẩn, khác rỗng.");
        }

        var result = await _inventoryService.CreateMovementAsync(
            request, employeeId, key, cancellationToken);

        await _realtime.PublishInventoryChangedAsync(result.ProductId, CancellationToken.None);
        return Created("/api/admin/inventory/movements", result);
    }

    // Bật hoặc tắt trạng thái bán của sản phẩm.
    [HttpPut("/api/admin/products/{id:int}/status")]
    [Authorize(Policy = "permission:product.manage")]
    [ProducesResponseType<InventoryItemDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<InventoryItemDto>> UpdateProductStatus(int id, [FromBody] UpdateProductStatusRequest request, CancellationToken cancellationToken)
    {
        _ = await AuthorizeEmployeeAsync("product.manage", cancellationToken);
        var result = await _inventoryService.UpdateProductStatusAsync(id, request, cancellationToken);

        await _realtime.PublishInventoryChangedAsync(id, CancellationToken.None);
        return Ok(result);
    }

    private async Task<int> AuthorizeEmployeeAsync(string permission, CancellationToken cancellationToken)
    {
        if (User.IsInRole("Customer") || User.FindFirstValue("account_type") == "Customer"
            || !int.TryParse(User.FindFirstValue("sub"), NumberStyles.None, CultureInfo.InvariantCulture, out var employeeId)
            || employeeId <= 0
            || !await _inventoryRepository.EmployeeHasPermissionAsync(employeeId, permission, cancellationToken))
        {
            throw new UnauthorizedAccessException("Nhân viên hiện không có quyền thao tác kho.");
        }

        return employeeId;
    }

    private DateOnly? ParseDate(string name, string? value)
    {
        if (!Request.Query.TryGetValue(name, out var values)) return null;
        if (values.Count != 1 || string.IsNullOrWhiteSpace(value))
            throw new ValidationException($"{name} phải có đúng một ngày dạng YYYY-MM-DD.");
        if (!DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            throw new ValidationException($"{name} phải có đúng một ngày dạng YYYY-MM-DD.");
        return date;
    }
}
