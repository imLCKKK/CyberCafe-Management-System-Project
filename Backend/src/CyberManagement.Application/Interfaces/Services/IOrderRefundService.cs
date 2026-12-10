using CyberManagement.Application.DTOs.Orders;

namespace CyberManagement.Application.Interfaces.Services;

public sealed record RefundSourceItemDto(int OrderDetailId, decimal Amount);
public sealed record RefundDto(int Id, int OrderId, int RefundOfPaymentId, int? OrderDetailId,
    IReadOnlyList<RefundSourceItemDto> SourceItems, decimal Amount, string Method, string Status, string? Reason,
    DateTimeOffset CreatedAtUtc, int? ApprovedByEmployeeId, DateTimeOffset? ApprovedAtUtc, string? FailureReason,
    int? ReplacementOfRefundId, int? ReplacedByRefundId, bool CanApprove, bool CanReplace, string OrderVersion);
public sealed record RefundPageDto(IReadOnlyList<RefundDto> Items, int Page, int PageSize, int TotalCount);
public interface IOrderRefundService
{
    Task<RefundPageDto> ListAsync(OrderActor actor, int orderId, int page, int pageSize, CancellationToken ct);
    Task<RefundDto> GetAsync(OrderActor actor, int orderId, int refundId, CancellationToken ct);
    Task<(RefundDto Refund, bool Replayed)> ApproveAsync(OrderActor actor, int orderId, int refundId,
        string expectedVersion, string key, CancellationToken ct);
}
