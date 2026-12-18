using System.Text.Json.Serialization;

namespace CyberManagement.Application.DTOs.Orders;

// Khách gửi yêu cầu hủy. itemIds null nghĩa là hủy toàn đơn.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CancellationRequest
{
    public List<int>? ItemIds { get; init; }
    public required string Reason { get; init; }
}

// Nhân viên hủy trực tiếp. cancellationRequestId trỏ về yêu cầu cần duyệt.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CancelOrderRequest
{
    public List<int>? ItemIds { get; init; }
    public required string Reason { get; init; }
    public required string ExpectedVersion { get; init; }
    public int? CancellationRequestId { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RejectCancellationRequest
{
    public required string ExpectedVersion { get; init; }
    public required string Reason { get; init; }
}

// Nguồn hủy đã được xác minh, dùng để tính và đối soát khoản hoàn.
public sealed record RefundSourceItemDto(int OrderDetailId, decimal Amount);

public sealed record RefundDto(int Id, int OrderId, int RefundOfPaymentId, int? OrderDetailId,
    IReadOnlyList<RefundSourceItemDto> SourceItems, decimal Amount, string Method, string Status,
    string Reason, DateTimeOffset CreatedAtUtc, int? ApprovedByEmployeeId, DateTimeOffset? ApprovedAtUtc,
    string? FailureReason, int? ReplacementOfRefundId, int? ReplacedByRefundId,
    bool CanApprove, bool CanReplace, string OrderVersion)
{
    // Tương thích với tên thời gian theo contract hóa đơn.
    public DateTimeOffset CreatedAt => CreatedAtUtc;
    public RefundReconciliationDto? Reconciliation { get; init; }
}

public sealed record RefundReconciliationDto(int AttemptId, int ProviderAppId, string MerchantRefundId,
    DateTimeOffset? LastQueriedAtUtc, bool CanCloseAsNotExecuted);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CloseUnexecutedRefundRequest(string ExpectedVersion, int AttemptId,
    string ProviderCaseReference, bool ProviderConfirmedNotExecuted);

public sealed record RefundPageDto(IReadOnlyList<RefundDto> Items, int Page, int PageSize, int TotalCount);

// Phương án hoàn thay thế cho khoản hoàn ZaloPay Failed. Không nhận tiền/nguồn từ browser.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RefundReplacementRequest
{
    public required string ExpectedVersion { get; init; }
    public required string Reason { get; init; }
}
