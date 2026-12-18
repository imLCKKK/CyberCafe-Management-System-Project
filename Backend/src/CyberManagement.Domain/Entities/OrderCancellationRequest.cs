namespace CyberManagement.Domain.Entities;

// Yêu cầu hủy của khách. Chỉ tạo yêu cầu; nhân viên có order.cancel mới hủy thật.
// Tập dòng chốt tại thời điểm gửi để không suy lại từ trạng thái đơn về sau.
public sealed class OrderCancellationRequest
{
    public int CancellationRequestId { get; set; }
    public int OrderId { get; set; }
    public string ActorType { get; set; } = "Customer";
    public int ActorId { get; set; }
    public string Status { get; set; } = "Pending";
    public string Reason { get; set; } = null!;
    public string? ResolutionReason { get; set; }
    public DateTimeOffset RequestedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ResolvedAtUtc { get; set; }
    public int? ResolvedByEmployeeId { get; set; }

    public Order Order { get; set; } = null!;
    public Employee? ResolvedByEmployee { get; set; } = null!;

    // Dòng đơn mà yêu cầu áp dụng. Rỗng nghĩa là hủy toàn đơn.
    public ICollection<OrderCancellationRequestItem> Items { get; set; } = new List<OrderCancellationRequestItem>();
}
