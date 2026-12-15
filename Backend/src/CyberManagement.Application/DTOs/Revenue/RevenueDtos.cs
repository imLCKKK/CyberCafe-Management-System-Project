using System;
using System.Collections.Generic;
using System.Text;

namespace CyberManagement.Application.DTOs.Revenue
{
    // Khoảng ngày cần xem báo cáo.
    public sealed record RevenueFilterRequest
    {
        public DateOnly From { get; init; }
        public DateOnly To { get; init; }
    }

    // Thu và hoàn theo nguồn dịch vụ: Food hoặc Gaming.
    public sealed record RevenueSourceDto(
        string Source,
        decimal CollectedAmount,
        decimal RefundedAmount,
        decimal NetRevenue);

    // Thu và hoàn theo phương thức thanh toán: Wallet, Cash hoặc ZaloPay.
    public sealed record RevenuePaymentMethodDto(
        string Method,
        decimal CollectedAmount,
        decimal RefundedAmount,
        decimal NetRevenue);

    // Tách chi tiết tiền nạp ví thực nhận và tiền tặng (không cộng vào doanh thu dịch vụ).
    public sealed record RevenueTopUpBreakdownDto(
        decimal CounterCashCollectedAmount,
        decimal CounterBonusAmount,
        decimal ZaloPayCollectedAmount,
        decimal TotalCollectedAmount);

    // Thống kê sản phẩm bán chạy theo snapshot lúc đặt của các đơn hợp lệ trong kỳ (loại dòng đã hủy).
    public sealed record RevenueTopProductDto(
        int ProductId,
        string ProductName,
        int Quantity,
        decimal GrossAmount,
        decimal DiscountAmount,
        decimal NetAmount);

    // Chỉ số vận hành và dòng tiền đối chiếu đọc trực tiếp từ SQL (không cộng vào doanh thu).
    public sealed record RevenueOperationsSummaryDto(
        int SessionsStartedCount,
        decimal PendingCashAmount,
        decimal StockReceiptTotalAmount,
        int StockReceiveUnits,
        int StockAdjustNetUnits,
        int StockSaleUnits,
        int StockReturnUnits,
        int OccupiedComputersCount,
        int TotalComputersCount);

    // Thu ròng từng ngày, dùng cho bảng và biểu đồ.
    public sealed record RevenueDailyDto(
        DateOnly Date,
        decimal FoodRevenue,
        decimal GamingRevenue,
        decimal NetRevenue)
    {
        public decimal CollectedAmount { get; init; }
        public decimal RefundedAmount { get; init; }
        public decimal DiscountAmount { get; init; }
        public decimal TopUpCollectedAmount { get; init; }
    }

    // Truy vết khoản thu/hoàn và căn cứ thời gian đã lưu.
    // EntityType là Payment hoặc WalletTransaction; thời gian chưa có bằng chứng giữ null.
    public sealed record RevenueTransactionDto(
        string EntityType,
        int EntityId,
        int? OrderId,
        int? OrderDetailId,
        int? SessionChargeId,
        string Method,
        string Type,
        string Status,
        decimal Amount,
        DateTimeOffset? PaymentTime,
        DateTimeOffset? ConfirmedAt,
        DateTimeOffset? ProviderOccurredAt,
        string? PaymentTimeBasis);

    // Toàn bộ kết quả báo cáo doanh thu.
    // TopUpCollectedAmount là tiền nạp thực nhận, không gồm tiền tặng hoặc doanh thu dịch vụ.
    // DiscountAmount là tổng giảm giá voucher trên các dòng còn hiệu lực của đơn đã thanh toán (hoặc 0đ voucher 100%) trong kỳ.
    public sealed record RevenueReportDto(
        DateOnly From,
        DateOnly To,
        decimal CollectedAmount,
        decimal RefundedAmount,
        decimal NetRevenue,
        decimal TopUpCollectedAmount,
        IReadOnlyList<RevenueSourceDto> Sources,
        IReadOnlyList<RevenueDailyDto> Daily)
    {
        public decimal DiscountAmount { get; init; }
        public IReadOnlyList<RevenuePaymentMethodDto> PaymentMethods { get; init; } = [];
        public RevenueTopUpBreakdownDto TopUpBreakdown { get; init; } = new(0, 0, 0, 0);
        public IReadOnlyList<RevenueTopProductDto> TopProducts { get; init; } = [];
        public RevenueOperationsSummaryDto Operations { get; init; } = new(0, 0, 0, 0, 0, 0, 0, 0, 0);
    }
}
