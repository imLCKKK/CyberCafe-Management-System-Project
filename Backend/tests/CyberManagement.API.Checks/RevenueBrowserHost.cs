using CyberManagement.API;
using CyberManagement.API.Controller;
using CyberManagement.API.Realtime;
using CyberManagement.Application;
using CyberManagement.Application.DTOs.Computers;
using CyberManagement.Application.DTOs.Customers;
using CyberManagement.Application.DTOs.Identity;
using CyberManagement.Application.DTOs.Invoices;
using CyberManagement.Application.DTOs.Orders;
using CyberManagement.Application.Interfaces.Repositories;
using CyberManagement.Application.Interfaces.Services;
using CyberManagement.Application.Security;
using CyberManagement.Application.Services;
using CyberManagement.Domain.Entities;
using CyberManagement.Infrastructure;
using CyberManagement.Infrastructure.Persistance;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

// Host Kestrel tạm trên DB SQL Server cô lập để chạy kiểm thử hồi quy UI–API–SQL báo cáo doanh thu.
internal static class RevenueBrowserHost
{
    public const string Password = "Revenue-check-only-2026!";

    public static async Task RunAsync(string? connection)
    {
        if (string.IsNullOrWhiteSpace(connection))
            throw new ArgumentException("AUTH_CHECKS_SQL_CONNECTION is required for revenue browser host.");

        var fixture = new AuthCheckDatabase(connection);
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = "Development",
            ApplicationName = typeof(CyberManagement.API.Program).Assembly.FullName
        });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Authentication:Jwt:SigningKey"] = "revenue-browser-host-signing-key-at-least-32-bytes",
            ["ConnectionStrings:DefaultConnection"] = connection
        });
        builder.Services.AddInfrastructureServices(builder.Configuration);
        builder.Services.AddDbContext<ApplicationDbContext>(options => fixture.Configure(options));
        builder.Services.AddApplicationServices();
        builder.Services.AddApiServices(builder.Configuration);
        builder.Services.AddControllers().AddApplicationPart(typeof(AuthController).Assembly);

        await using var app = builder.Build();
        try
        {
            int adminId, customerId, productAId, productBId, productCId, computerId, historicalPaymentId;
            DateTimeOffset historicalOriginalPaymentTime;
            decimal sessionCost;

            await using (var scope = app.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                await fixture.InitializeAsync(db);
                await scope.ServiceProvider.GetRequiredService<IIdentitySeeder>().SeedAsync(
                    new IdentitySeedOptions(true, RolePermissionCatalog.Roles.ToDictionary(x => x.Name, _ => (string?)Password)),
                    default);

                adminId = await db.Employees.Where(x => x.Username == "admin").Select(x => x.EmployeeId).SingleAsync();
                var customer = new Customer { FullName = "Khách Báo Cáo Live", Phone = "0900044999", WalletBalance = 0, Status = "Active" };
                customer.PasswordHash = scope.ServiceProvider.GetRequiredService<ICustomerPasswordHasher>().HashPassword(customer, Password);
                var category = new Category { CategoryName = "Menu Live Report", IsActive = true };
                var productA = new Product { ProductName = "Mì trứng Live", Price = 60000, Stock = 20, IsActive = true, Category = category };
                var productB = new Product { ProductName = "Trà đào Live", Price = 40000, Stock = 20, IsActive = true, Category = category };
                var productC = new Product { ProductName = "Nước lọc Live", Price = 15000, Stock = 20, IsActive = true, Category = category };
                var room = new ComputerRoom { RoomName = "Phòng VIP Live", Floor = 1 };
                var computerType = new ComputerType { TypeName = "VIP Live", PricePerHour = 36000 };
                var pc1 = new Computer { ComputerName = "LIVE-PC-01", Status = "Available", Room = room, ComputerType = computerType };
                var pc2 = new Computer { ComputerName = "LIVE-PC-02", Status = "Available", Room = room, ComputerType = computerType };
                var now = DateTimeOffset.UtcNow;
                var voucherFixed = new Promotion
                {
                    Code = "LIVE10K", PromoName = "Giảm 10k Live", DiscountType = "Fixed", DiscountValue = 10000,
                    MinOrderAmount = 50000, StartDate = now.AddDays(-1), EndDate = now.AddDays(5), IsActive = true
                };
                var voucherPercent = new Promotion
                {
                    Code = "LIVEP10", PromoName = "Giảm 10% Live", DiscountType = "Percent", DiscountValue = 10,
                    MinOrderAmount = 10000, StartDate = now.AddDays(-1), EndDate = now.AddDays(5), IsActive = true
                };
                db.AddRange(customer, category, productA, productB, productC, room, computerType, pc1, pc2,
                    voucherFixed, voucherPercent);
                await db.SaveChangesAsync();
                customerId = customer.CustomerId;
                productAId = productA.ProductId;
                productBId = productB.ProductId;
                productCId = productC.ProductId;
                computerId = pc1.ComputerId;

                // Dữ liệu lịch sử ngày 2026-11-16: hoàn tiền ZaloPay 50.000đ (Basis=Confirmation) cho đơn đã thu ngày 2026-11-15 -> doanh thu âm -50.000đ.
                var refundDay = new DateTimeOffset(2026, 11, 16, 10, 0, 0, TimeSpan.FromHours(7));
                var originalDay = refundDay.AddDays(-1);
                var histOrder = new Order
                {
                    CustomerId = customerId, EmployeeId = adminId, OrderTime = originalDay.UtcDateTime,
                    PaymentMethod = "ZaloPay", Status = "Cancelled", TotalAmount = 50000,
                    Details = [new OrderDetail { ProductId = productAId, Quantity = 1, UnitPrice = 50000, ProductNameSnapshot = "Mì lịch sử", Status = "Cancelled" }]
                };
                db.Orders.Add(histOrder);
                await db.SaveChangesAsync();
                var histDetailId = histOrder.Details.Single().OrderDetailId;
                var histPay = new Payment
                {
                    OrderId = histOrder.OrderId, Type = "Payment", Method = "ZaloPay", Status = "Succeeded",
                    Amount = 50000, OperationKey = "LiveHist:Pay", MerchantTransactionId = "live-hist-zp-1",
                    GatewayTransactionId = "live-hist-gw-1", CreatedAt = originalDay,
                    PaymentTime = originalDay, ConfirmedAt = originalDay, ProviderOccurredAt = originalDay, PaymentTimeBasis = "Source"
                };
                db.Payments.Add(histPay);
                await db.SaveChangesAsync();
                historicalPaymentId = histPay.PaymentId;
                historicalOriginalPaymentTime = originalDay;
                db.Payments.Add(new Payment
                {
                    OrderId = histOrder.OrderId, OrderDetailId = histDetailId, RefundOfPaymentId = histPay.PaymentId,
                    Type = "Refund", Method = "ZaloPay", Status = "Succeeded", Amount = 50000,
                    OperationKey = "LiveHist:Refund", Reason = "Hoàn ZaloPay lịch sử",
                    CreatedAt = refundDay, PaymentTime = refundDay, ConfirmedAt = refundDay, PaymentTimeBasis = "Confirmation"
                });
                db.InventoryTransactions.AddRange(
                    new InventoryTransaction { ProductId = productAId, OrderId = histOrder.OrderId, OrderDetailId = histDetailId, Type = "Sale", Quantity = -1, ReferenceType = "Order", OperationKey = "LiveHist:Sale", Reason = "Xuất lịch sử", Before = 20, After = 19, CreatedAt = originalDay },
                    new InventoryTransaction { ProductId = productAId, OrderId = histOrder.OrderId, OrderDetailId = histDetailId, Type = "Return", Quantity = 1, ReferenceType = "Order", OperationKey = "LiveHist:Return", Reason = "Hoàn lịch sử", Before = 19, After = 20, CreatedAt = refundDay });
                await db.SaveChangesAsync();
            }

            var staff = new OrderActor("Staff", adminId);

            // 1. Nạp ví tại quầy thật: 100.000đ tiền mặt + 15.000đ tặng = 115.000đ ví.
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var topUps = scope.ServiceProvider.GetRequiredService<ICounterTopUpRepository>();
                var req = await topUps.CreateAsync(customerId, Guid.NewGuid(), new CounterTopUpOptionDto(100000, 15000, 115000), default);
                await topUps.ApproveAsync(req.Request.RequestId, adminId, 100000, default);
            }

            // 2. Đơn Cash thật có voucher (60k + 40k - 10k = 90k) -> thu tiền mặt qua OrderService.CollectCashAsync.
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var orders = scope.ServiceProvider.GetRequiredService<OrderService>();
                var created = await orders.CreateAsync(staff, new StaffCreateOrderRequest(customerId, null,
                    [new CreateOrderItem(productAId, 1), new CreateOrderItem(productBId, 1)], "Cash", "LIVE10K"), "live-rep-cash-1");
                await orders.CollectCashAsync(staff, created.Order.Id, new CashCollectionRequest(created.Order.Version, true), "live-rep-cash-pay-1");
            }

            // 3. Đơn Cash chờ thu (15k): chưa thu nên không vào doanh thu mà nằm ở PendingCashAmount.
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var orders = scope.ServiceProvider.GetRequiredService<OrderService>();
                await orders.CreateAsync(staff, new StaffCreateOrderRequest(customerId, null,
                    [new CreateOrderItem(productCId, 1)], "Cash", null), "live-rep-cash-pending-1");
            }

            // 4. Đơn Wallet thật có voucher (40k + 15k - 10% = 49.5k) -> xuất hóa đơn -> hủy 1 phần dòng C (hoàn 13.5k).
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var orders = scope.ServiceProvider.GetRequiredService<OrderService>();
                var created = await orders.CreateAsync(staff, new StaffCreateOrderRequest(customerId, null,
                    [new CreateOrderItem(productBId, 1), new CreateOrderItem(productCId, 1)], "Wallet", "LIVEP10"), "live-rep-wallet-1");
                var detailCId = created.Order.Items.Single(x => x.ProductId == productCId).Id;
                await scope.ServiceProvider.GetRequiredService<IInvoiceService>().IssueAsync(
                    new IssueInvoiceRequest { Kind = "Orders", OrderIds = [created.Order.Id] }, adminId, "LiveRep:WalletInvoice");
                await scope.ServiceProvider.GetRequiredService<OrderCancellations>().CancelAsync(staff, created.Order.Id,
                    new CancelOrderRequest { ItemIds = [detailCId], Reason = "Khách đổi ý 1 món", ExpectedVersion = created.Order.Version },
                    "live-rep-cancel-1");
            }

            // 5. Phiên máy thật mở -> chạy >= 1 giây -> đóng phiên qua SessionRepository thật.
            int sessionId;
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var sessions = scope.ServiceProvider.GetRequiredService<ISessionRepository>();
                sessionId = (await sessions.OpenAsync(new OpenSessionCommand { ComputerId = computerId, CustomerId = customerId },
                    adminId, "LiveRepSessionOpen", default)).GamingSessionId;
            }
            await Task.Delay(1150);
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var sessions = scope.ServiceProvider.GetRequiredService<ISessionRepository>();
                sessionCost = (await sessions.CloseAsync(sessionId, adminId, "LiveRepSessionClose", default)).TotalCost;
            }

            app.UseExceptionHandler();
            app.UseAuthentication();
            app.UseAuthorization();
            app.MapControllers();
            app.MapHub<RealtimeHub>(RealtimeHub.Endpoint);

            app.MapGet("/__checks/reports/meta", () => new
            {
                sessionCost,
                expectedFoodNet = 126000m,
                expectedTotalNet = 126000m + sessionCost,
                expectedDiscount = 14000m,
                expectedRefund = 13500m,
                expectedTopUp = 100000m,
                expectedBonus = 15000m,
                expectedPendingCash = 15000m,
                historicalRefundDay = "2026-11-16",
            }).RequireAuthorization("permission:report.view");

            app.MapPost("/__checks/reports/corrupt-payment", async () =>
            {
                await using var scope = app.Services.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var payment = await db.Payments.SingleAsync(x => x.PaymentId == historicalPaymentId);
                payment.ProviderOccurredAt = null;
                await db.SaveChangesAsync();
                return new { corrupted = true };
            }).RequireAuthorization("permission:report.view");

            app.MapPost("/__checks/reports/restore-payment", async () =>
            {
                await using var scope = app.Services.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var payment = await db.Payments.SingleAsync(x => x.PaymentId == historicalPaymentId);
                payment.ProviderOccurredAt = historicalOriginalPaymentTime;
                await db.SaveChangesAsync();
                return new { restored = true };
            }).RequireAuthorization("permission:report.view");

            await app.StartAsync();
            Console.WriteLine("REVENUE_HOST_READY " + app.Urls.Single());
            _ = Task.Run(async () =>
            {
                while (await Console.In.ReadLineAsync() is { } line)
                    if (line.Trim() == "stop") break;
                app.Lifetime.StopApplication();
            });
            await app.WaitForShutdownAsync();
        }
        finally
        {
            await fixture.CleanupAsync();
        }
    }
}
