namespace CyberManagement.Application.DTOs.Inventory;

// Bộ lọc lịch sử biến động kho phía server (ngày tính theo UTC+07:00).
public sealed record InventoryMovementFilter
{
    public int? ProductId { get; init; }
    public string? Type { get; init; }
    public int? OrderId { get; init; }
    public int? OrderItemId { get; init; }
    public DateOnly? From { get; init; }
    public DateOnly? To { get; init; }
    public string? Query { get; init; }
}
