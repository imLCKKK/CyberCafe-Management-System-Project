using CyberManagement.Application.DTOs.Orders;
using CyberManagement.Domain.Entities;

namespace CyberManagement.Application.Interfaces.Repositories;

public interface IOrderRepository
{
    Task<T> ExecuteAsync<T>(Func<Task<T>> action, CancellationToken ct);
    Task AuthorizeAsync(OrderActor actor, string? permission, CancellationToken ct);
    Task<int> FindCustomerIdAsync(int orderId, int? ownerId, CancellationToken ct);
    Task ValidateSessionAsync(int customerId, int? sessionId, CancellationToken ct);
    Task LockWalletSourcesAsync(int customerId, CancellationToken ct);
    Task LockRelatedSessionAsync(int orderId, CancellationToken ct);
    Task<bool> CategoryActiveAsync(int categoryId, CancellationToken ct);
    Task<Order?> LockAsync(int orderId, CancellationToken ct);
    // Đọc dòng món dưới khoá mà không gắn entity để ghi, dùng cho thao tác chỉ ghi thêm bản ghi khác.
    Task<OrderLineSnapshot?> LockLinesAsync(int orderId, CancellationToken ct);
    Task<OrderOperation?> FindOperationAsync(OrderActor actor, string route, string key, CancellationToken ct);
    Task<OrderDto> ReadAsync(int orderId, int? customerId, CancellationToken ct);
    Task<OrderPageDto> ReadPageAsync(int? customerId, string? status, int page, int pageSize, CancellationToken ct);
    Task<IReadOnlyList<Payment>> PaymentsAsync(int orderId, CancellationToken ct);
    Task<Payment> LockZaloPayPaymentAsync(int orderId, CancellationToken ct);
    Task<bool> HasOtherSucceededPaymentAsync(int orderId, int paymentId, CancellationToken ct);
    Task<ZaloPayIntent?> GatewayIntentAsync(int orderId, CancellationToken ct);
    Task<ZaloPayIntent?> LockGatewayIntentAsync(int orderId, CancellationToken ct);
    Task<IReadOnlyList<int>> CheckoutWorkAsync(CancellationToken ct);
    Task<IReadOnlyList<int>> GatewayCreateWorkAsync(CancellationToken ct);
    void AddAudit(AuditLog audit);
    Task<IReadOnlyList<WalletTransaction>> LedgersAsync(int orderId, CancellationToken ct);
    void Add(Order order);
    void AddPayment(Payment payment);
    void AddOperation(OrderOperation operation);
    // Ghi lịch sử trạng thái mà không gắn entity đơn để ghi, giữ rowversion của đơn nguyên vẹn.
    void AddStatusHistory(OrderStatusHistory history);
    Task SaveAsync(CancellationToken ct);

    // Yêu cầu hủy của khách và duyệt/hủy của nhân viên.
    Task<IReadOnlyList<OrderCancellationRequest>> CancellationRequestsAsync(int orderId, CancellationToken ct);
    Task<OrderCancellationRequest?> LockCancellationRequestAsync(int orderId, int requestId, CancellationToken ct);
    Task<IReadOnlyList<OrderCancellationRequest>> PendingCancellationRequestsAsync(int orderId, CancellationToken ct);
    void AddCancellationRequest(OrderCancellationRequest request);

    // Khoản hoàn: đọc, duyệt và tạo yêu cầu thay thế.
    Task<IReadOnlyList<Payment>> RefundsAsync(int orderId, CancellationToken ct);
    Task<IReadOnlySet<int>> PartialRefundBlockedIdsAsync(int orderId, CancellationToken ct);
    Task<Payment?> LockRefundAsync(int orderId, int refundId, CancellationToken ct);
    Task<IReadOnlyList<RefundAttempt>> RefundAttemptsAsync(int paymentId, CancellationToken ct);
    Task<RefundAttempt?> LockRefundAttemptAsync(int paymentId, int attemptId, CancellationToken ct);
    Task<IAsyncDisposable?> TryAcquireRefundDispatchAsync(int paymentId, CancellationToken ct);
    Task<IReadOnlyList<int>> ApprovedRefundWorkAsync(CancellationToken ct);
}
