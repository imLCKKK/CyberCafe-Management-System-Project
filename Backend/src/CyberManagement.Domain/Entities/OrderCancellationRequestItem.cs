namespace CyberManagement.Domain.Entities;

// Dòng đơn gắn với yêu cầu hủy. Tập chốt tại thời điểm gửi yêu cầu.
public sealed class OrderCancellationRequestItem
{
    public int CancellationRequestItemId { get; set; }
    public int CancellationRequestId { get; set; }
    public int OrderDetailId { get; set; }

    public OrderCancellationRequest CancellationRequest { get; set; } = null!;
    public OrderDetail OrderDetail { get; set; } = null!;
}
