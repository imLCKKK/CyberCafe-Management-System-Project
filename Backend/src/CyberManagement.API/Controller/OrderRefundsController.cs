using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Security.Claims;
using CyberManagement.Application.DTOs.Orders;
using CyberManagement.Application.Interfaces.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CyberManagement.API.Controller;

[ApiController]
[Route("api/admin/orders/{orderId:int}/refunds")]
[Authorize(Policy = "permission:order.view")]
[Authorize(Policy = "permission:payment.refund")]
public sealed class OrderRefundsController(IOrderRefundService refunds) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(int orderId, CancellationToken ct, int page = 1, int pageSize = 20) =>
        Ok(await refunds.ListAsync(Staff(), orderId, page, pageSize, ct));

    [HttpGet("{refundId:int}")]
    public async Task<IActionResult> Get(int orderId, int refundId, CancellationToken ct) =>
        Ok(await refunds.GetAsync(Staff(), orderId, refundId, ct));

    [HttpPost("{refundId:int}/approve")]
    public async Task<IActionResult> Approve(int orderId, int refundId, OrderVersionRequest request, CancellationToken ct)
    {
        var keys = Request.Headers["Idempotency-Key"];
        if (keys.Count != 1) throw new ValidationException("Cần một Idempotency-Key.");
        var result = await refunds.ApproveAsync(Staff(), orderId, refundId, request.ExpectedVersion, keys[0]!, ct);
        if (result.Replayed) Response.Headers["Idempotency-Replayed"] = "true";
        return Ok(result.Refund);
    }

    private OrderActor Staff()
    {
        if (User.FindFirstValue("account_type") is not null || User.FindFirstValue("role") is null or "Customer"
            || !int.TryParse(User.FindFirstValue("sub"), NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id <= 0)
            throw new UnauthorizedAccessException("Danh tính nhân viên không hợp lệ.");
        return new("Staff", id);
    }
}
