using CyberManagement.Application.DTOs.Revenue;
using CyberManagement.Application.Exceptions;
using CyberManagement.Application.Interfaces.Repositories;
using CyberManagement.Application.Interfaces.Services;
using CyberManagement.Application.Interfaces.Validation;

namespace CyberManagement.Application.Services;

public sealed class RevenueService(IRevenueQueries queries,
    IRequestValidator<RevenueFilterRequest> validator) : IRevenueService
{
    private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);

    // Chỉ cộng nguồn tiền đã xác định, không dùng tổng hóa đơn để thay khoản thực thu.
    public async Task<RevenueReportDto> GetRevenueAsync(RevenueFilterRequest request, int employeeId,
        CancellationToken cancellationToken = default)
    {
        var (data, from, to) = await ReadAsync(request, employeeId, cancellationToken);
        var money = RevenueAccounting.Analyze(data, from, to);
        if (money.Issues.Count != 0)
            throw new BusinessRuleException("Chưa đủ căn cứ tính doanh thu. Hãy xem đối soát: "
                + string.Join(", ", money.Issues.Select(x => x.Code).Distinct()));
        var entries = money.Entries.Where(x => InPeriod(x.Transaction.PaymentTime, from, to)).ToArray();
        var sources = new[] { "Food", "Gaming" }.Select(source =>
        {
            var rows = entries.Where(x => x.Source == source).Select(x => x.Transaction).ToArray();
            var collected = rows.Where(x => x.Type == "Payment").Sum(x => x.Amount);
            var refunded = rows.Where(x => x.Type == "Refund").Sum(x => x.Amount);
            return new RevenueSourceDto(source, collected, refunded, collected - refunded);
        }).ToArray();
        var paymentMethods = new[] { "Wallet", "Cash", "ZaloPay" }.Select(method =>
        {
            var rows = entries.Where(x => x.Transaction.Method == method).Select(x => x.Transaction).ToArray();
            var collected = rows.Where(x => x.Type == "Payment").Sum(x => x.Amount);
            var refunded = rows.Where(x => x.Type == "Refund").Sum(x => x.Amount);
            return new RevenuePaymentMethodDto(method, collected, refunded, collected - refunded);
        }).ToArray();

        // Xác định các đơn món hợp lệ được ghi nhận trong kỳ để tổng hợp giảm giá voucher và món bán chạy theo snapshot.
        var firstPaymentByOrder = money.Entries
            .Where(x => x.Source == "Food" && x.Transaction.Type == "Payment" && x.Transaction.OrderId != null && x.Transaction.PaymentTime != null)
            .GroupBy(x => x.Transaction.OrderId!.Value)
            .ToDictionary(g => g.Key, g => g.Min(x => x.Transaction.PaymentTime!.Value));
        var recognizedOrders = new List<(DateOnly Date, CyberManagement.Domain.Entities.Order Order)>();
        foreach (var order in data.Orders)
        {
            if (order.Status is "Cancelled" or "Expired") continue;
            DateTimeOffset? recognizedAt = null;
            if (firstPaymentByOrder.TryGetValue(order.OrderId, out var paidAt))
                recognizedAt = paidAt;
            else if (order.TotalAmount == 0 && order.Details.Count > 0)
                recognizedAt = RevenueAccounting.Utc(order.OrderTime);
            if (recognizedAt is not null && InPeriod(recognizedAt, from, to))
                recognizedOrders.Add((VietnamDate(recognizedAt.Value), order));
        }

        var discountByDay = recognizedOrders
            .GroupBy(x => x.Date)
            .ToDictionary(
                g => g.Key,
                g => g.Sum(x => x.Order.Details.Where(d => d.Status != "Cancelled").Sum(d => d.DiscountAmount)));
        var totalDiscount = discountByDay.Values.Sum();

        var topProducts = recognizedOrders
            .SelectMany(x => x.Order.Details
                .Where(d => d.Status != "Cancelled")
                .Select(d => new { x.Order.OrderTime, x.Order.OrderId, Detail = d }))
            .GroupBy(x => x.Detail.ProductId)
            .Select(g =>
            {
                var latest = g.OrderByDescending(x => x.OrderTime).ThenByDescending(x => x.OrderId)
                    .ThenByDescending(x => x.Detail.OrderDetailId).First();
                var quantity = g.Sum(x => x.Detail.Quantity);
                var gross = g.Sum(x => x.Detail.UnitPrice * x.Detail.Quantity);
                var discount = g.Sum(x => x.Detail.DiscountAmount);
                return new RevenueTopProductDto(g.Key, latest.Detail.ProductNameSnapshot, quantity, gross, discount, gross - discount);
            })
            .Where(x => x.Quantity > 0)
            .OrderByDescending(x => x.Quantity)
            .ThenByDescending(x => x.NetAmount)
            .ThenBy(x => x.ProductId)
            .ToArray();

        var counterCashTopUp = money.TopUps.Where(x => x.Channel == "Counter").Sum(x => x.CollectedAmount);
        var counterBonusTopUp = money.TopUps.Where(x => x.Channel == "Counter").Sum(x => x.BonusAmount);
        var zaloPayTopUp = money.TopUps.Where(x => x.Channel == "ZaloPay").Sum(x => x.CollectedAmount);
        var topUpBreakdown = new RevenueTopUpBreakdownDto(counterCashTopUp, counterBonusTopUp, zaloPayTopUp, counterCashTopUp + zaloPayTopUp);

        var daily = Enumerable.Range(0, request.To.DayNumber - request.From.DayNumber + 1).Select(offset =>
        {
            var date = request.From.AddDays(offset);
            var dayEntries = entries.Where(x => VietnamDate(x.Transaction.PaymentTime!.Value) == date).ToArray();
            decimal Net(string source) => dayEntries.Where(x => x.Source == source)
                .Sum(x => x.Transaction.Type == "Payment" ? x.Transaction.Amount : -x.Transaction.Amount);
            var food = Net("Food"); var gaming = Net("Gaming");
            var dayCollected = dayEntries.Where(x => x.Transaction.Type == "Payment").Sum(x => x.Transaction.Amount);
            var dayRefunded = dayEntries.Where(x => x.Transaction.Type == "Refund").Sum(x => x.Transaction.Amount);
            var dayDiscount = discountByDay.TryGetValue(date, out var value) ? value : 0m;
            var dayTopUp = money.TopUps.Where(x => VietnamDate(x.OccurredAt) == date).Sum(x => x.CollectedAmount);
            return new RevenueDailyDto(date, food, gaming, food + gaming)
            {
                CollectedAmount = dayCollected,
                RefundedAmount = dayRefunded,
                DiscountAmount = dayDiscount,
                TopUpCollectedAmount = dayTopUp
            };
        }).ToArray();

        var totalCollected = sources.Sum(x => x.CollectedAmount);
        var totalRefunded = sources.Sum(x => x.RefundedAmount);
        var op = data.Operational;
        var operations = op is null
            ? new RevenueOperationsSummaryDto(0, 0, 0, 0, 0, 0, 0, 0, 0)
            : new RevenueOperationsSummaryDto(op.SessionsStartedCount, op.PendingCashAmount,
                op.StockReceiptTotalAmount, op.StockReceiveUnits, op.StockAdjustNetUnits,
                op.StockSaleUnits, op.StockReturnUnits, op.OccupiedComputersCount, op.TotalComputersCount);

        return new RevenueReportDto(request.From, request.To, totalCollected, totalRefunded, totalCollected - totalRefunded,
            money.TopUpCollectedAmount, sources, daily)
        {
            DiscountAmount = totalDiscount,
            PaymentMethods = paymentMethods,
            TopUpBreakdown = topUpBreakdown,
            TopProducts = topProducts,
            Operations = operations
        };
    }

    // Trả sai lệch và giao dịch liên quan; không tự sửa tiền, tồn hoặc chứng từ.
    public async Task<ReconciliationReportDto> GetReconciliationAsync(RevenueFilterRequest request, int employeeId,
        CancellationToken cancellationToken = default)
    {
        var (data, from, to) = await ReadAsync(request, employeeId, cancellationToken);
        var money = RevenueAccounting.Analyze(data, from, to);
        var confirmation = money.Entries.Select(x => x.Transaction).Where(x =>
            x.Method == "ZaloPay" && x.PaymentTimeBasis == "Confirmation" && InPeriod(x.PaymentTime, from, to)).ToArray();
        return new(request.From, request.To, data.Orders.Count, data.SessionCharges.Count, data.Invoices.Count,
            RevenueReconciliation.Check(data, money), money.Transactions,
            new(confirmation.Length, confirmation.Where(x => x.Type == "Payment").Sum(x => x.Amount),
                confirmation.Where(x => x.Type == "Refund").Sum(x => x.Amount)));
    }

    private static DateOnly VietnamDate(DateTimeOffset utcTime) =>
        DateOnly.FromDateTime(utcTime.ToOffset(VietnamOffset).DateTime);

    private async Task<(RevenueReadSet Data, DateTimeOffset From, DateTimeOffset To)> ReadAsync(
        RevenueFilterRequest request, int employeeId, CancellationToken ct)
    {
        var employee = employeeId > 0 ? await queries.GetEmployeeAsync(employeeId, ct) : null;
        if (employee is null || !employee.IsActive || employee.EmployeeId != employeeId
            || employee.Role is null || !employee.Role.RolePermissions.Any(x => x.Permission?.PermissionName == "report.view"))
            throw new UnauthorizedAccessException("Bạn không có quyền xem báo cáo.");
        validator.Validate(request);
        var from = new DateTimeOffset(request.From.ToDateTime(TimeOnly.MinValue), VietnamOffset).ToUniversalTime();
        var to = new DateTimeOffset(request.To.AddDays(1).ToDateTime(TimeOnly.MinValue), VietnamOffset).ToUniversalTime();
        return (await queries.ReadAsync(from, to, ct), from, to);
    }

    internal static bool InPeriod(DateTimeOffset? time, DateTimeOffset from, DateTimeOffset to) => time >= from && time < to;
}
