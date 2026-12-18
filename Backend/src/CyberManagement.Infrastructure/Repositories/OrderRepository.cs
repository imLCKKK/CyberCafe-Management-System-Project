using CyberManagement.Application.DTOs.Orders;
using CyberManagement.Application.Exceptions;
using CyberManagement.Application.Interfaces.Repositories;
using CyberManagement.Domain.Entities;
using CyberManagement.Infrastructure.Persistance;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace CyberManagement.Infrastructure.Repositories;

public sealed class OrderRepository(ApplicationDbContext db, TimeProvider clock) : IOrderRepository
{
    public async Task<T> ExecuteAsync<T>(Func<Task<T>> action, CancellationToken ct)
    {
        if (!db.Database.IsSqlServer() || db.Database.CurrentTransaction is not null)
            throw new InvalidOperationException("Order use cases own one SQL Server transaction.");
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        try
        {
            var result = await action();
            await transaction.CommitAsync(ct);
            return result;
        }
        catch (Exception error)
        {
            await transaction.RollbackAsync(CancellationToken.None);
            db.ChangeTracker.Clear();
            if (error is DbUpdateConcurrencyException || error is SqlException { Number: 1205 or 1222 }
                || error is DbUpdateException { InnerException: SqlException { Number: 2601 or 2627 or 1205 } })
                throw new BusinessRuleException("ConcurrencyConflict: dữ liệu đã thay đổi, đọc lại đơn và retry cùng khóa.");
            throw;
        }    }

    public async Task AuthorizeAsync(OrderActor actor, string? permission, CancellationToken ct)
    {
        if (actor.Id <= 0) throw new UnauthorizedAccessException();
        if (actor.Type == "Customer" && permission is null)
        {
            if (!await db.Customers.AnyAsync(x => x.CustomerId == actor.Id, ct))
                throw new UnauthorizedAccessException("Tài khoản khách không tồn tại.");
            return; // Locked customers may still read/replay their committed orders.
        }
        if (actor.Type != "Staff" || permission is null
            || !await db.Employees.AnyAsync(x => x.EmployeeId == actor.Id && x.IsActive
                && x.Role.RolePermissions.Any(p => p.Permission.PermissionName == permission), ct))
            throw new UnauthorizedAccessException("Nhân viên không còn quyền thực hiện thao tác này.");
    }

    public async Task<int> FindCustomerIdAsync(int orderId, int? ownerId, CancellationToken ct) =>
        await db.Orders.Where(x => x.OrderId == orderId && (ownerId == null || x.CustomerId == ownerId))
            .Select(x => (int?)x.CustomerId).SingleOrDefaultAsync(ct)
        ?? throw new EntityNotFoundException("Không tìm thấy đơn hàng.");

    public async Task ValidateSessionAsync(int customerId, int? sessionId, CancellationToken ct)
    {
        if (sessionId is null) return;
        var candidate = await db.GamingSessions.AsNoTracking().SingleOrDefaultAsync(x => x.GamingSessionId == sessionId, ct);
        if (candidate is null || candidate.CustomerId != customerId)
            throw new BusinessRuleException("SessionNotActive: phiên không thuộc khách hàng.");
        await db.Computers.FromSqlInterpolated(
            $"SELECT * FROM [Computers] WITH (UPDLOCK, HOLDLOCK) WHERE [ComputerId] = {candidate.ComputerId}")
            .AsNoTracking().SingleAsync(ct);
        var session = await db.GamingSessions.FromSqlInterpolated(
            $"SELECT * FROM [GamingSessions] WITH (UPDLOCK, HOLDLOCK) WHERE [GamingSessionId] = {sessionId}")
            .AsNoTracking().SingleAsync(ct);
        if (session.CustomerId != customerId || session.ComputerId != candidate.ComputerId
            || session.Status != "Active" || session.EndTime is not null)
            throw new BusinessRuleException("SessionNotActive: phiên đã kết thúc hoặc không hoạt động.");
    }

    public async Task<bool> CategoryActiveAsync(int categoryId, CancellationToken ct) =>
        (await db.Categories.FromSqlInterpolated(
            $"SELECT * FROM [Categories] WITH (HOLDLOCK) WHERE [CategoryId] = {categoryId}")
            .AsNoTracking().SingleAsync(ct)).IsActive;

    public async Task LockWalletSourcesAsync(int customerId, CancellationToken ct)
    {
        // Acquire the session lock group before Order/Product/Promotion, even when the
        // amount is only known after applying a voucher. Zero-value orders do not settle.
        var sessions = await db.GamingSessions.AsNoTracking().Where(x => x.CustomerId == customerId
            && (x.Status == "Active" || x.EndTime == null)).OrderBy(x => x.ComputerId).ToListAsync(ct);
        if (sessions.Count > 1) throw new BusinessRuleException("Khách có nhiều phiên chưa đóng; cần đối soát.");
        foreach (var session in sessions)
        {
            await db.Computers.FromSqlInterpolated(
                $"SELECT * FROM [Computers] WITH (UPDLOCK, HOLDLOCK) WHERE [ComputerId] = {session.ComputerId}")
                .AsNoTracking().SingleAsync(ct);
            await db.GamingSessions.FromSqlInterpolated(
                $"SELECT * FROM [GamingSessions] WITH (UPDLOCK, HOLDLOCK) WHERE [GamingSessionId] = {session.GamingSessionId}")
                .AsNoTracking().SingleAsync(ct);
            await db.SessionCharges.FromSqlInterpolated(
                $"SELECT * FROM [SessionCharges] WITH (UPDLOCK, HOLDLOCK) WHERE [GamingSessionId] = {session.GamingSessionId}")
                .AsNoTracking().ToListAsync(ct);
        }
    }

    public async Task LockRelatedSessionAsync(int orderId, CancellationToken ct)
    {
        var sessionId = await db.Orders.Where(x => x.OrderId == orderId).Select(x => x.GamingSessionId).SingleAsync(ct);
        if (sessionId is null) return;
        var computerId = await db.GamingSessions.Where(x => x.GamingSessionId == sessionId).Select(x => x.ComputerId).SingleAsync(ct);
        await db.Computers.FromSqlInterpolated(
            $"SELECT * FROM [Computers] WITH (UPDLOCK, HOLDLOCK) WHERE [ComputerId] = {computerId}")
            .AsNoTracking().SingleAsync(ct);
        await db.GamingSessions.FromSqlInterpolated(
            $"SELECT * FROM [GamingSessions] WITH (UPDLOCK, HOLDLOCK) WHERE [GamingSessionId] = {sessionId}")
            .AsNoTracking().SingleAsync(ct);
        await db.SessionCharges.FromSqlInterpolated(
            $"SELECT * FROM [SessionCharges] WITH (UPDLOCK, HOLDLOCK) WHERE [GamingSessionId] = {sessionId}")
            .AsNoTracking().ToListAsync(ct);
    }

    public async Task<Order?> LockAsync(int orderId, CancellationToken ct)
    {
        var snapshot = await db.Orders.FromSqlInterpolated(
            $"SELECT * FROM [Orders] WITH (UPDLOCK, HOLDLOCK) WHERE [OrderId] = {orderId}")
            .AsNoTracking().SingleOrDefaultAsync(ct);
        if (snapshot is null) return null;
        var order = db.Orders.Local.SingleOrDefault(x => x.OrderId == orderId);
        if (order is null) { order = snapshot; db.Attach(order); }
        else
        {
            db.Entry(order).CurrentValues.SetValues(snapshot);
            db.Entry(order).OriginalValues.SetValues(snapshot);
        }
        await db.Entry(order).Collection(x => x.Details).LoadAsync(ct);
        return order;
    }

    // Đọc dòng món dưới khoá mà không gắn entity vào change tracker để ghi.
    // Thao tác chỉ ghi thêm bản ghi khác (ví dụ yêu cầu hủy) không được UPDATE đơn.
    public async Task<OrderLineSnapshot?> LockLinesAsync(int orderId, CancellationToken ct)
    {
        var snapshot = await db.Orders.FromSqlInterpolated(
            $"SELECT * FROM [Orders] WITH (UPDLOCK, HOLDLOCK) WHERE [OrderId] = {orderId}")
            .AsNoTracking().SingleOrDefaultAsync(ct);
        if (snapshot is null) return null;
        var details = await db.OrderDetails.FromSqlInterpolated(
            $"SELECT * FROM [OrderDetails] WITH (UPDLOCK, HOLDLOCK) WHERE [OrderId] = {orderId}")
            .AsNoTracking().ToListAsync(ct);
        return new OrderLineSnapshot(snapshot.OrderId, snapshot.CustomerId, snapshot.Status, snapshot.Version,
            details.Select(row => new OrderLineSnapshotItem(row.OrderDetailId, row.ProductId, row.Quantity,
                row.UnitPrice, row.DiscountAmount, row.Status)).ToArray());
    }

    public Task<OrderOperation?> FindOperationAsync(OrderActor actor, string route, string key, CancellationToken ct) =>
        db.Set<OrderOperation>().AsNoTracking().SingleOrDefaultAsync(x => x.ActorType == actor.Type
            && x.ActorId == actor.Id && x.Route == route && x.Key == key, ct);

    // Multi-query DTO reads take the same customer lock as every writer.
    public async Task<OrderDto> ReadAsync(int orderId, int? customerId, CancellationToken ct)
    {
        await using var transaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(ct) : null;
        var owner = await FindCustomerIdAsync(orderId, customerId, ct);
        await LockReadCustomerAsync(owner, ct);
        var result = await ReadSelectedAsync(orderId, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return result;
    }

    public async Task<OrderPageDto> ReadPageAsync(int? customerId, string? status, int page, int pageSize, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var query = db.Orders.AsNoTracking().Where(x => (customerId == null || x.CustomerId == customerId)
            && (status == null || x.Status == status));
        var selected = await query.OrderByDescending(x => x.OrderTime).ThenByDescending(x => x.OrderId)
            .Skip((page - 1) * pageSize).Take(pageSize).Select(x => new { x.OrderId, x.CustomerId }).ToListAsync(ct);
        foreach (var id in selected.Select(x => x.CustomerId).Distinct().Order()) await LockReadCustomerAsync(id, ct);
        var items = new List<OrderDto>();
        foreach (var source in selected) items.Add(await ReadSelectedAsync(source.OrderId, ct));
        var result = new OrderPageDto(items, page, pageSize, await query.CountAsync(ct));
        await transaction.CommitAsync(ct);
        return result;
    }

    private Task<Customer> LockReadCustomerAsync(int id, CancellationToken ct) => db.Customers.FromSqlInterpolated(
        $"SELECT * FROM [Customers] WITH (UPDLOCK, HOLDLOCK) WHERE [CustomerId] = {id}").AsNoTracking().SingleAsync(ct);

    private async Task<OrderDto> ReadSelectedAsync(int orderId, CancellationToken ct)
    {
        var order = await db.Orders.AsNoTracking().Include(x => x.Details).SingleAsync(x => x.OrderId == orderId, ct);
        var payments = await PaymentsAsync(orderId, ct);
        var cancellationRequests = await CancellationRequestsAsync(orderId, ct);
        var subtotal = order.Details.Sum(x => x.UnitPrice * x.Quantity);
        var cancelled = order.Details.Where(x => x.Status == "Cancelled" || order.Status is "Cancelled" or "Expired")
            .Sum(x => x.UnitPrice * x.Quantity - x.DiscountAmount);
        var collected = payments.Where(x => x.Type == "Payment" && x.Status == "Succeeded").Sum(x => x.Amount);
        var refunded = payments.Where(x => x.Type == "Refund" && x.Status == "Succeeded").Sum(x => x.Amount);
        var pending = payments.Where(x => x.Type == "Refund" && x.Status == "Pending").Sum(x => x.Amount);
        var intent = await GatewayIntentAsync(orderId, ct);
        var waitingGateway = order.PaymentMethod == "ZaloPay" && order.TotalAmount > 0 && collected == 0;
        var payable = order.TotalAmount - cancelled;
        var outstanding = Math.Max(0, payable - collected + refunded);
        var unresolved = Math.Max(0, Math.Min(cancelled, collected) - refunded);
        var status = unresolved > 0 ? "RefundPending" : refunded > 0
            ? (refunded == collected ? "Refunded" : "PartiallyRefunded")
            : collected > 0 && outstanding == 0 ? "Paid"
            : waitingGateway ? (payments.Any(x => x.Type == "Payment" && x.Status == "Failed") ? "Failed"
                : order.Status == "Expired" ? "Expired" : "Pending")
            : payable == 0 && collected == 0 ? "NotRequired"
            : order.PaymentMethod == "Cash" ? "PendingCollection" : "Pending";
        VoucherSnapshotDto? voucher = null;
        if (order.VoucherCodeSnapshot is not null)
        {
            var promotionId = await db.PromotionUsages.Where(x => x.OrderId == orderId).Select(x => x.PromotionId).SingleAsync(ct);
            voucher = new(promotionId, order.VoucherCodeSnapshot, order.VoucherDiscountTypeSnapshot!,
                order.VoucherDiscountValueSnapshot!.Value, order.DiscountAmount);
        }
        var result = new OrderDto(orderId, order.CustomerId, order.GamingSessionId, order.EmployeeId,
            DateTime.SpecifyKind(order.OrderTime, DateTimeKind.Utc), order.Status, Convert.ToBase64String(order.Version),
            subtotal, order.DiscountAmount, order.TotalAmount, cancelled, payable, voucher,
            order.Details.OrderBy(x => x.LineNumber).ThenBy(x => x.OrderDetailId).Select(x => new OrderItemDto(
                x.OrderDetailId, x.ProductId, x.ProductNameSnapshot, x.Quantity, x.UnitPrice, x.DiscountAmount,
                x.UnitPrice * x.Quantity - x.DiscountAmount, x.Status, x.CancelReason)).ToArray(),
            new(order.PaymentMethod, status, collected, refunded, pending, unresolved, outstanding,
                payments.SingleOrDefault(x => x.Type == "Payment")?.PaymentId,
                order.Status == "AwaitingPayment" && order.ReservedUntilUtc > clock.GetUtcNow()
                    && intent?.Status == "Pending" ? intent.PaymentUrl : null,
                order.ReservedUntilUtc,
                intent?.RequiresReconciliation == true || waitingGateway && (intent is null || intent.PaymentUrl is null
                    || order.ReservedUntilUtc <= clock.GetUtcNow())
                    || unresolved > 0))
        {
            CancellationRequests = cancellationRequests.Select(request => new OrderCancellationDto(
                request.CancellationRequestId, request.OrderId,
                request.Items.Select(item => item.OrderDetailId).Order().ToArray(),
                request.Status, request.Reason, request.ResolutionReason,
                request.RequestedAtUtc, request.ResolvedAtUtc)).ToArray(),
        };
        return result;
    }

    public Task<Payment> LockZaloPayPaymentAsync(int orderId, CancellationToken ct) => db.Payments.FromSqlInterpolated(
        $"SELECT * FROM [Payments] WITH (UPDLOCK, HOLDLOCK) WHERE [OrderId] = {orderId} AND [Type] = 'Payment' AND [Method] = 'ZaloPay'")
        .SingleAsync(ct);

    // A gateway receipt must not confirm an order that another method already paid.
    public async Task<bool> HasOtherSucceededPaymentAsync(int orderId, int paymentId, CancellationToken ct) =>
        await db.Payments.FromSqlInterpolated(
                $"SELECT * FROM [Payments] WITH (UPDLOCK, HOLDLOCK) WHERE [OrderId] = {orderId} AND [Type] = 'Payment' AND [Status] = N'Succeeded' AND [PaymentId] <> {paymentId}")
            .AsNoTracking().AnyAsync(ct);

    public Task<ZaloPayIntent?> GatewayIntentAsync(int orderId, CancellationToken ct) => db.Set<ZaloPayIntent>()
        .AsNoTracking().SingleOrDefaultAsync(x => x.OrderId == orderId, ct);

    // The gateway receipt is stamped inside the checkout transaction so the intent, the
    // canonical Payment and the applied marker commit together or not at all.
    public async Task<ZaloPayIntent?> LockGatewayIntentAsync(int orderId, CancellationToken ct)
    {
        var snapshot = await db.Set<ZaloPayIntent>().FromSqlInterpolated(
            $"SELECT * FROM [ZaloPayIntents] WITH (UPDLOCK, HOLDLOCK) WHERE [OrderId] = {orderId}")
            .AsNoTracking().SingleOrDefaultAsync(ct);
        if (snapshot is null) return null;
        var intent = db.Set<ZaloPayIntent>().Local.SingleOrDefault(x => x.IntentId == snapshot.IntentId);
        if (intent is null) { intent = snapshot; db.Attach(intent); }
        else
        {
            db.Entry(intent).CurrentValues.SetValues(snapshot);
            db.Entry(intent).OriginalValues.SetValues(snapshot);
        }
        return intent;
    }

    public async Task<IReadOnlyList<int>> CheckoutWorkAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        return await db.Orders.AsNoTracking().Where(order => order.PaymentMethod == "ZaloPay"
                && order.TotalAmount > 0 && order.ReservedUntilUtc != null
                && db.Payments.Any(payment => payment.OrderId == order.OrderId
                    && payment.Type == "Payment" && payment.Status != "Succeeded")
                && ((order.Status == "AwaitingPayment" && order.ReservedUntilUtc <= now)
                    || db.Set<ZaloPayIntent>().Any(intent => intent.OrderId == order.OrderId
                        && (intent.Status == "Failed" && order.Status == "AwaitingPayment"
                            && db.Payments.Any(payment => payment.OrderId == order.OrderId
                                && payment.Type == "Payment" && payment.Status == "Pending")
                            || intent.Status == "Succeeded" && intent.AppliedAtUtc == null
                                && intent.FailureReason != "CallbackReceiptMismatch"
                                && intent.SettlementFailureReason == null))))
            .OrderBy(order => order.OrderId).Select(order => order.OrderId).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<int>> GatewayCreateWorkAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        // Existing intents are recovered by the intent worker using their saved query schedule.
        return await db.Orders.AsNoTracking().Where(order => order.PaymentMethod == "ZaloPay"
                && order.Status == "AwaitingPayment" && order.TotalAmount > 0 && order.ReservedUntilUtc > now
                && !db.Set<ZaloPayIntent>().Any(intent => intent.OrderId == order.OrderId))
            .OrderBy(order => order.OrderId).Select(order => order.OrderId).ToListAsync(ct);
    }

    public void AddAudit(AuditLog audit) => db.AuditLogs.Add(audit);

    public async Task<IReadOnlyList<OrderCancellationRequest>> CancellationRequestsAsync(int orderId, CancellationToken ct) =>
        await db.Set<OrderCancellationRequest>().AsNoTracking().Include(x => x.Items)
            .Where(x => x.OrderId == orderId)
            .OrderByDescending(x => x.RequestedAtUtc).ThenByDescending(x => x.CancellationRequestId)
            .ToListAsync(ct);

    public async Task<OrderCancellationRequest?> LockCancellationRequestAsync(int orderId, int requestId, CancellationToken ct)
    {
        var snapshot = await db.Set<OrderCancellationRequest>().FromSqlInterpolated(
                $"SELECT * FROM [OrderCancellationRequests] WITH (UPDLOCK, HOLDLOCK) WHERE [CancellationRequestId] = {requestId}")
            .AsNoTracking().SingleOrDefaultAsync(ct);
        if (snapshot is null || snapshot.OrderId != orderId) return null;
        var request = db.Set<OrderCancellationRequest>().Local.SingleOrDefault(x => x.CancellationRequestId == requestId);
        if (request is null) { request = snapshot; db.Attach(request); }
        else
        {
            db.Entry(request).CurrentValues.SetValues(snapshot);
            db.Entry(request).OriginalValues.SetValues(snapshot);
        }
        await db.Entry(request).Collection(x => x.Items).LoadAsync(ct);
        return request;
    }

    public async Task<IReadOnlyList<OrderCancellationRequest>> PendingCancellationRequestsAsync(int orderId, CancellationToken ct) =>
        await db.Set<OrderCancellationRequest>().AsNoTracking().Include(x => x.Items)
            .Where(x => x.OrderId == orderId && x.Status == "Pending")
            .OrderBy(x => x.CancellationRequestId).ToListAsync(ct);

    public void AddCancellationRequest(OrderCancellationRequest request) => db.Set<OrderCancellationRequest>().Add(request);

    public async Task<IReadOnlyList<Payment>> RefundsAsync(int orderId, CancellationToken ct) =>
        await db.Payments.AsNoTracking().Where(x => x.OrderId == orderId && x.Type == "Refund")
            .OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.PaymentId).ToListAsync(ct);

    public async Task<IReadOnlySet<int>> PartialRefundBlockedIdsAsync(int orderId, CancellationToken ct)
    {
        // The provider restriction belongs to the original charge, including other
        // cancelled lines that use the same charge.
        var blockedCharges = db.RefundAttempts.Where(attempt => attempt.Status == "Failed"
            && attempt.LastApi == "QueryRefund" && attempt.LastReturnCode == 2 && attempt.LastSubReturnCode == -32
            && attempt.Payment.OrderId == orderId && attempt.Payment.Type == "Refund" && attempt.Payment.Method == "ZaloPay")
            .Select(attempt => attempt.Payment.RefundOfPaymentId);
        var ids = await db.Payments.Where(refund => refund.OrderId == orderId && refund.Type == "Refund"
                && refund.Method == "ZaloPay" && blockedCharges.Contains(refund.RefundOfPaymentId)
                && db.Payments.Any(original => original.PaymentId == refund.RefundOfPaymentId
                    && original.OrderId == orderId && original.Type == "Payment" && original.Method == "ZaloPay"
                    && original.Amount > refund.Amount))
            .Select(refund => refund.PaymentId).ToListAsync(ct);
        return ids.ToHashSet();
    }

    public async Task<Payment?> LockRefundAsync(int orderId, int refundId, CancellationToken ct)
    {
        var snapshot = await db.Payments.FromSqlInterpolated(
                $"SELECT * FROM [Payments] WITH (UPDLOCK, HOLDLOCK) WHERE [PaymentId] = {refundId}")
            .AsNoTracking().SingleOrDefaultAsync(ct);
        if (snapshot is null || snapshot.OrderId != orderId || snapshot.Type != "Refund") return null;
        var refund = db.Payments.Local.SingleOrDefault(x => x.PaymentId == refundId);
        if (refund is null) { refund = snapshot; db.Attach(refund); }
        else
        {
            db.Entry(refund).CurrentValues.SetValues(snapshot);
            db.Entry(refund).OriginalValues.SetValues(snapshot);
        }
        return refund;
    }

    public async Task<IReadOnlyList<RefundAttempt>> RefundAttemptsAsync(int paymentId, CancellationToken ct) =>
        await db.Set<RefundAttempt>().AsNoTracking().Where(x => x.PaymentId == paymentId)
            .OrderBy(x => x.RefundAttemptId).ToListAsync(ct);

    public Task<RefundAttempt?> LockRefundAttemptAsync(int paymentId, int attemptId, CancellationToken ct) =>
        db.Set<RefundAttempt>().FromSqlInterpolated(
            $"SELECT * FROM [RefundAttempts] WITH (UPDLOCK, HOLDLOCK) WHERE [PaymentId] = {paymentId} AND [RefundAttemptId] = {attemptId}")
            .SingleOrDefaultAsync(ct);

    public async Task<IAsyncDisposable?> TryAcquireRefundDispatchAsync(int paymentId, CancellationToken ct)
    {
        // Closing this dedicated session releases the app lock. No SQL transaction spans HTTP.
        var settings = new SqlConnectionStringBuilder(db.Database.GetConnectionString()) { Pooling = false };
        var connection = new SqlConnection(settings.ConnectionString);
        try
        {
            await connection.OpenAsync(ct);
            await using var command = connection.CreateCommand();
            command.CommandText = """
                DECLARE @result int;
                EXEC @result = sys.sp_getapplock @Resource = @key, @LockMode = 'Exclusive',
                    @LockOwner = 'Session', @LockTimeout = 0;
                SELECT @result;
                """;
            command.Parameters.Add("@key", System.Data.SqlDbType.NVarChar, 255).Value =
                FormattableString.Invariant($"ZaloPayRefundDispatch:{paymentId}");
            if ((int)(await command.ExecuteScalarAsync(ct))! >= 0) return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
        await connection.DisposeAsync();
        return null;
    }

    // Khoản hoàn đã duyệt mà worker chưa gửi; chỉ claim khi không còn attempt đang chạy.
    public async Task<IReadOnlyList<int>> ApprovedRefundWorkAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        return await db.Payments.AsNoTracking().Where(refund => refund.Type == "Refund"
                && refund.Method == "ZaloPay" && refund.Status == "Pending"
                && refund.ApprovedByEmployeeId != null && refund.ApprovedAtUtc != null
                && !db.Set<RefundAttempt>().Any(attempt => attempt.PaymentId == refund.PaymentId
                    && (attempt.Status == "Submitted" || attempt.Status == "Processing")))
            .OrderBy(refund => refund.PaymentId).Select(refund => refund.PaymentId).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<Payment>> PaymentsAsync(int orderId, CancellationToken ct) =>
        await db.Payments.AsNoTracking().Where(x => x.OrderId == orderId).ToListAsync(ct);
    public async Task<IReadOnlyList<WalletTransaction>> LedgersAsync(int orderId, CancellationToken ct)
    {
        var source = orderId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var linked = db.Payments.Where(x => x.OrderId == orderId && x.WalletTransactionId != null)
            .Select(x => x.WalletTransactionId!.Value);
        return await db.WalletTransactions.AsNoTracking().Where(x => linked.Contains(x.TransactionId)
            || (x.SourceType == "Order" && x.SourceId == source)).ToListAsync(ct);
    }
    public void Add(Order order) => db.Orders.Add(order);
    public void AddPayment(Payment payment) => db.Payments.Add(payment);
    public void AddOperation(OrderOperation operation) => db.Set<OrderOperation>().Add(operation);
    public void AddStatusHistory(OrderStatusHistory history) => db.OrderStatusHistories.Add(history);
    public async Task SaveAsync(CancellationToken ct) => await db.SaveChangesAsync(ct);
}
