using CyberManagement.Application.DTOs.Computers;
using CyberManagement.Application.DTOs.Customers;
using CyberManagement.Application.DTOs.Invoices;
using CyberManagement.Application.DTOs.Orders;
using CyberManagement.Application.DTOs.Revenue;
using CyberManagement.Application.Interfaces.Repositories;
using CyberManagement.Application.Interfaces.Services;
using CyberManagement.Application.Services;
using CyberManagement.Domain.Entities;
using CyberManagement.Infrastructure.Persistance;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

// Kiểm thử tích hợp đầu-cuối trên SQL Server giữa báo cáo doanh thu và các service thật
// từ SCRUM-21/24/27/30/31/32/41/43 (CounterTopUp, OrderService, OrderCancellations, Voucher, Inventory, Invoice, Session).
internal static class RevenueOrderIntegrationChecks
{
    public static async Task<int> RunAsync(IServiceProvider services, RevenueSqlChecks.SeedData seed)
    {
        var checks = 0;
        var adminId = seed.Employees["Admin"];
        var staffActor = new OrderActor("Staff", adminId);
        var today = DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(7)).DateTime);
        int customerId, productAId, productBId, productCId, computerId;
        int baseSaleUnits, baseReturnUnits;

        await using (var scope = services.CreateAsyncScope())
        {
            var (baseline, _) = await ReadAsync(scope.ServiceProvider, today, adminId);
            baseSaleUnits = baseline.Operations.StockSaleUnits;
            baseReturnUnits = baseline.Operations.StockReturnUnits;
        }

        await using (var scope = services.CreateAsyncScope())
        {
            var db = Db(scope);
            var customer = new Customer { FullName = "Revenue E2E Customer", Phone = "0900044001", WalletBalance = 0, Status = "Active" };
            var category = new Category { CategoryName = "Revenue E2E", IsActive = true };
            var productA = new Product { ProductName = "Mì trứng E2E", Price = 60000, Stock = 10, IsActive = true, Category = category };
            var productB = new Product { ProductName = "Trà đào E2E", Price = 40000, Stock = 10, IsActive = true, Category = category };
            var productC = new Product { ProductName = "Nước lọc E2E", Price = 15000, Stock = 10, IsActive = true, Category = category };
            var room = new ComputerRoom { RoomName = "Revenue E2E Room", Floor = 2 };
            var computerType = new ComputerType { TypeName = "Revenue E2E VIP", PricePerHour = 36000 };
            var computer = new Computer { ComputerName = "REV-E2E-01", Status = "Available", Room = room, ComputerType = computerType };
            var now = DateTimeOffset.UtcNow;
            var voucherFixed = new Promotion
            {
                Code = "REV10K", PromoName = "Giảm 10k E2E", DiscountType = "Fixed", DiscountValue = 10000,
                MinOrderAmount = 50000, StartDate = now.AddDays(-1), EndDate = now.AddDays(5), IsActive = true
            };
            var voucherPercent = new Promotion
            {
                Code = "REVP10", PromoName = "Giảm 10% E2E", DiscountType = "Percent", DiscountValue = 10,
                MinOrderAmount = 10000, StartDate = now.AddDays(-1), EndDate = now.AddDays(5), IsActive = true
            };
            var voucherFree = new Promotion
            {
                Code = "REVFREE", PromoName = "Miễn phí 100% E2E", DiscountType = "Percent", DiscountValue = 100,
                MinOrderAmount = 0, StartDate = now.AddDays(-1), EndDate = now.AddDays(5), IsActive = true
            };
            db.AddRange(customer, category, productA, productB, productC, room, computerType, computer,
                voucherFixed, voucherPercent, voucherFree);
            await db.SaveChangesAsync();
            customerId = customer.CustomerId;
            productAId = productA.ProductId;
            productBId = productB.ProductId;
            productCId = productC.ProductId;
            computerId = computer.ComputerId;
        }

        // 1. Nạp ví tại quầy thật (50k + 5k bonus = 55k ví): tách khỏi doanh thu dịch vụ và không cộng bonus vào tiền thực nhận.
        await using (var scope = services.CreateAsyncScope())
        {
            var topUps = scope.ServiceProvider.GetRequiredService<ICounterTopUpRepository>();
            var created = await topUps.CreateAsync(customerId, Guid.NewGuid(), new CounterTopUpOptionDto(50000, 5000, 55000), default);
            await topUps.ApproveAsync(created.Request.RequestId, adminId, 50000, default);
            var (report, recon) = await ReadAsync(scope.ServiceProvider, today, adminId);
            Check(report.TopUpCollectedAmount == 50000
                && report.TopUpBreakdown.CounterCashCollectedAmount == 50000
                && report.TopUpBreakdown.CounterBonusAmount == 5000
                && report.NetRevenue == 0 && recon.IsBalanced,
                "Real CounterTopUp separates cash/bonus and excludes top-up from service revenue");
        }

        // 2. Đặt đơn Cash thật có voucher (60k + 40k - 10k = 90k): trước thu -> PendingCash, sau CollectCashAsync (Basis=Confirmation) -> 200 OK và cân bằng.
        int cashOrderId;
        string cashOrderVersion;
        await using (var scope = services.CreateAsyncScope())
        {
            var orders = scope.ServiceProvider.GetRequiredService<OrderService>();
            var created = await orders.CreateAsync(staffActor, new StaffCreateOrderRequest(customerId, null,
                [new CreateOrderItem(productAId, 1), new CreateOrderItem(productBId, 1)], "Cash", "REV10K"), "rev-e2e-cash-1");
            cashOrderId = created.Order.Id;
            cashOrderVersion = created.Order.Version;
            var (beforeCollect, reconBefore) = await ReadAsync(scope.ServiceProvider, today, adminId);
            Check(beforeCollect.NetRevenue == 0 && beforeCollect.DiscountAmount == 0
                && beforeCollect.TopProducts.Count == 0
                && beforeCollect.Operations.PendingCashAmount == 90000
                && beforeCollect.Operations.StockSaleUnits == baseSaleUnits + 2
                && reconBefore.IsBalanced,
                "Real unpaid Cash order stays out of revenue/discount and shows in PendingCashAmount");
        }
        await using (var scope = services.CreateAsyncScope())
        {
            var orders = scope.ServiceProvider.GetRequiredService<OrderService>();
            await orders.CollectCashAsync(staffActor, cashOrderId, new CashCollectionRequest(cashOrderVersion, true), "rev-e2e-cash-collect-1");
            var (afterCollect, reconAfter) = await ReadAsync(scope.ServiceProvider, today, adminId);
            Check(afterCollect.CollectedAmount == 90000 && afterCollect.NetRevenue == 90000
                && afterCollect.DiscountAmount == 10000
                && afterCollect.PaymentMethods.Single(x => x.Method == "Cash").NetRevenue == 90000
                && afterCollect.Operations.PendingCashAmount == 0
                && afterCollect.TopProducts.Count == 2
                && afterCollect.TopProducts.Sum(x => x.DiscountAmount) == 10000
                && reconAfter.IsBalanced && reconAfter.ConfirmationSummary.TransactionCount == 0,
                "Real OrderService.CollectCashAsync (Confirmation basis) reconciles and reports Cash/Discount/TopProducts");
        }

        // 3. Đặt đơn Wallet thật có voucher (2 món: 20k? Dùng B=40k? Tổng 55k ví -> dùng 2xC=30k? Ta dùng 1xB(40k) + 1xC(15k) = 55k, giảm 10% = 5.5k -> 49.5k <= 55k!).
        // Chú ý: 10% của 40k=4k, 15k=1.5k -> tổng giảm 5.5k, phải trả 49.5k (nguyên đồng).
        int walletOrderId, detailBId, detailCId;
        string walletOrderVersion;
        await using (var scope = services.CreateAsyncScope())
        {
            var orders = scope.ServiceProvider.GetRequiredService<OrderService>();
            var created = await orders.CreateAsync(staffActor, new StaffCreateOrderRequest(customerId, null,
                [new CreateOrderItem(productBId, 1), new CreateOrderItem(productCId, 1)], "Wallet", "REVP10"), "rev-e2e-wallet-1");
            walletOrderId = created.Order.Id;
            walletOrderVersion = created.Order.Version;
            detailBId = created.Order.Items.Single(x => x.ProductId == productBId).Id;
            detailCId = created.Order.Items.Single(x => x.ProductId == productCId).Id;
            // Phát hành hóa đơn thật cho đơn ví trước khi hủy từng phần.
            await scope.ServiceProvider.GetRequiredService<IInvoiceService>().IssueAsync(
                new IssueInvoiceRequest { Kind = "Orders", OrderIds = [walletOrderId] }, adminId, "RevE2E:WalletInvoice");
            var (report, recon) = await ReadAsync(scope.ServiceProvider, today, adminId);
            Check(report.CollectedAmount == 90000 + 49500 && report.NetRevenue == 90000 + 49500
                && report.DiscountAmount == 10000 + 5500
                && report.PaymentMethods.Single(x => x.Method == "Wallet").NetRevenue == 49500
                && recon.IsBalanced,
                "Real Wallet order with voucher and issued invoice reconciles cleanly");
        }

        // 4. Hủy một phần dòng C bằng OrderCancellations thật (SCRUM-41): hoàn ví 13.5k, trả tồn 1, giữ lượt voucher, cập nhật hóa đơn.
        await using (var scope = services.CreateAsyncScope())
        {
            var cancellations = scope.ServiceProvider.GetRequiredService<OrderCancellations>();
            var cancelled = await cancellations.CancelAsync(staffActor, walletOrderId, new CancelOrderRequest
            {
                ItemIds = [detailCId], Reason = "Khách đổi ý 1 món", ExpectedVersion = walletOrderVersion
            }, "rev-e2e-cancel-part");
            walletOrderVersion = cancelled.Order.Version;
            var (report, recon) = await ReadAsync(scope.ServiceProvider, today, adminId);
            Check(report.CollectedAmount == 90000 + 49500
                && report.RefundedAmount == 13500
                && report.NetRevenue == 90000 + 36000
                && report.DiscountAmount == 10000 + 4000
                && report.TopProducts.Sum(x => x.DiscountAmount) == report.DiscountAmount
                && report.Operations.StockReturnUnits == baseReturnUnits + 1
                && recon.IsBalanced,
                "Real SCRUM-41 partial cancellation reconciles wallet refund, stock return, voucher retention and invoice snapshot");
        }

        // 5. Hủy phần còn lại (dòng B) bằng OrderCancellations thật: hủy toàn đơn, hoàn ví 36k, giải phóng lượt voucher.
        await using (var scope = services.CreateAsyncScope())
        {
            var cancellations = scope.ServiceProvider.GetRequiredService<OrderCancellations>();
            await cancellations.CancelAsync(staffActor, walletOrderId, new CancelOrderRequest
            {
                ItemIds = [detailBId], Reason = "Hủy nốt món còn lại", ExpectedVersion = walletOrderVersion
            }, "rev-e2e-cancel-rest");
            var (report, recon) = await ReadAsync(scope.ServiceProvider, today, adminId);
            Check(report.CollectedAmount == 90000 + 49500
                && report.RefundedAmount == 49500
                && report.NetRevenue == 90000
                && report.DiscountAmount == 10000
                && report.Operations.StockReturnUnits == baseReturnUnits + 2
                && recon.IsBalanced,
                "Real SCRUM-41 full cancellation reconciles full refund, stock return and voucher release");
        }

        // 6. Đơn 0 đồng (voucher 100%): không tạo Payment, vẫn ghi nhận DiscountAmount & TopProducts, cân bằng đối soát.
        await using (var scope = services.CreateAsyncScope())
        {
            var orders = scope.ServiceProvider.GetRequiredService<OrderService>();
            await orders.CreateAsync(staffActor, new StaffCreateOrderRequest(customerId, null,
                [new CreateOrderItem(productCId, 1)], "Cash", "REVFREE"), "rev-e2e-free-1");
            var (report, recon) = await ReadAsync(scope.ServiceProvider, today, adminId);
            Check(report.NetRevenue == 90000
                && report.DiscountAmount == 10000 + 15000
                && report.TopProducts.Any(x => x.ProductId == productCId && x.GrossAmount == 15000 && x.DiscountAmount == 15000 && x.NetAmount == 0)
                && recon.IsBalanced,
                "Real 100%-voucher 0-VND order counts in DiscountAmount/TopProducts without fake payment");
        }

        // 7. Phiên máy thật mở -> chạy >= 1 giây -> đóng phiên qua SessionRepository thật: GamingCharge + Payment + Invoice tự động cân bằng.
        int sessionId;
        await using (var scope = services.CreateAsyncScope())
        {
            var sessions = scope.ServiceProvider.GetRequiredService<ISessionRepository>();
            var opened = await sessions.OpenAsync(new OpenSessionCommand { ComputerId = computerId, CustomerId = customerId },
                adminId, "RevE2ESessionOpen", default);
            sessionId = opened.GamingSessionId;
        }
        await Task.Delay(1150);
        decimal sessionCost;
        await using (var scope = services.CreateAsyncScope())
        {
            var sessions = scope.ServiceProvider.GetRequiredService<ISessionRepository>();
            var closed = await sessions.CloseAsync(sessionId, adminId, "RevE2ESessionClose", default);
            sessionCost = closed.TotalCost;
            var (report, recon) = await ReadAsync(scope.ServiceProvider, today, adminId);
            var gaming = report.Sources.Single(x => x.Source == "Gaming");
            var food = report.Sources.Single(x => x.Source == "Food");
            Check(sessionCost > 0
                && gaming.NetRevenue == sessionCost
                && food.NetRevenue == 90000
                && report.NetRevenue == 90000 + sessionCost
                && report.Daily.Sum(x => x.NetRevenue) == report.NetRevenue
                && report.PaymentMethods.Sum(x => x.NetRevenue) == report.NetRevenue
                && report.Operations.SessionsStartedCount >= 1
                && recon.IsBalanced,
                "Real SessionRepository open/close reconciles Gaming revenue once alongside Food/TopUp/Operations");
        }

        return checks;

        async Task<(RevenueReportDto Report, ReconciliationReportDto Reconciliation)> ReadAsync(IServiceProvider sp, DateOnly date, int employeeId)
        {
            var revenue = sp.GetRequiredService<IRevenueService>();
            var filter = new RevenueFilterRequest { From = date, To = date };
            return (await revenue.GetRevenueAsync(filter, employeeId), await revenue.GetReconciliationAsync(filter, employeeId));
        }

        void Check(bool result, string name)
        {
            if (!result) throw new InvalidOperationException(name);
            checks++;
            Console.WriteLine("PASS " + name);
        }
    }

    private static ApplicationDbContext Db(AsyncServiceScope scope) =>
        scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
}
