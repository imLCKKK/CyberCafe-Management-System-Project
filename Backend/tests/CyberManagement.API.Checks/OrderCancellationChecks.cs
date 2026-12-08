using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using CyberManagement.API;
using CyberManagement.API.Controller;
using CyberManagement.Application;
using CyberManagement.Application.DTOs.Orders;
using CyberManagement.Application.DTOs.Identity;
using CyberManagement.Application.DTOs.Payments;
using CyberManagement.Application.DTOs.Realtime;
using CyberManagement.Application.Interfaces.Repositories;
using CyberManagement.Application.Interfaces.Services;
using CyberManagement.Application.Security;
using CyberManagement.Application.Services;
using CyberManagement.Domain.Entities;
using CyberManagement.Infrastructure;
using CyberManagement.Infrastructure.Payments;
using CyberManagement.Infrastructure.Persistance;
using CyberManagement.Infrastructure.Repositories;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

// Kiểm tra luồng hủy/hoàn của S3-K-1: khách yêu cầu hủy, nhân viên duyệt/từ chối,
// hủy trực tiếp, khoá hủy khi đã thu tiền mặt, hoàn ví, nghĩa vụ hoàn ZaloPay và khoản hoàn thay thế.
internal static class OrderCancellationChecks
{
    public static async Task<int> RunAsync(string? connection)
    {
        if (string.IsNullOrWhiteSpace(connection)) throw new ArgumentException("--order-cancellations-only requires AUTH_CHECKS_SQL_CONNECTION.");
        var fixture = new AuthCheckDatabase(connection);
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions {
            EnvironmentName = "Development", ApplicationName = typeof(CyberManagement.API.Program).Assembly.FullName });
        builder.WebHost.UseTestServer(); builder.Logging.ClearProviders();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> {
            ["Authentication:Jwt:SigningKey"] = "cancel-check-only-signing-key-at-least-32-bytes",
            ["ConnectionStrings:DefaultConnection"] = connection });
        builder.Services.AddInfrastructureServices(builder.Configuration);
        builder.Services.AddDbContext<ApplicationDbContext>(options => fixture.Configure(options));
        builder.Services.AddApplicationServices(); builder.Services.AddApiServices(builder.Configuration);
        var events = new CancellationEvents(); builder.Services.AddSingleton<IRealtimePublisher>(events);
        // Gateway fixture: không gọi provider thật, chỉ mô phỏng hợp đồng ZaloPay cho luồng hoàn.
        builder.Services.AddSingleton<GatewayChecksGateway>();
        builder.Services.AddSingleton<IZaloPayGateway>(provider => provider.GetRequiredService<GatewayChecksGateway>());
        builder.Services.AddScoped<IZaloPayIntentRepository, ZaloPayIntentRepository>();
        builder.Services.AddZaloPaySettlements();
        builder.Services.AddScoped<IZaloPayPaymentService, ZaloPayPaymentService>();
        builder.Services.AddControllers().AddApplicationPart(typeof(AuthController).Assembly);
        await using var app = builder.Build();
        const string password = "Cancel-check-only-2026!";
        var checks = 0;
        int customerA = 0, customerB = 0, productId = 0, secondId = 0, sessionId = 0, cashierId = 0;
        try
        {
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var db = Db(scope); await fixture.InitializeAsync(db);
                await scope.ServiceProvider.GetRequiredService<IIdentitySeeder>().SeedAsync(new IdentitySeedOptions(true,
                    RolePermissionCatalog.Roles.ToDictionary(x => x.Name, _ => (string?)password)), default);
                var customers = new[] {
                    new Customer { FullName = "Cancel A", Phone = "0900071001", WalletBalance = 1000000 },
                    new Customer { FullName = "Cancel B", Phone = "0900071002", WalletBalance = 1000000 } };
                foreach (var account in customers) account.PasswordHash = scope.ServiceProvider.GetRequiredService<ICustomerPasswordHasher>().HashPassword(account, password);
                var category = new Category { CategoryName = "Cancel checks" };
                var food = new Product { ProductName = "Cancel food", Category = category, Price = 10000, Stock = 100 };
                var second = new Product { ProductName = "Cancel second", Category = category, Price = 5000, Stock = 100 };
                var session = new GamingSession { Customer = customers[0], StartTime = DateTime.UtcNow.AddSeconds(-60),
                    PricePerHourSnapshot = 10000, HourlyRateSnapshot = 10000,
                    Computer = new Computer { ComputerName = "Cancel PC", Status = "Occupied",
                        Room = new ComputerRoom { RoomName = "Cancel room" },
                        ComputerType = new ComputerType { TypeName = "Cancel type", PricePerHour = 10000 } } };
                db.AddRange(customers); db.AddRange(food, second, session);
                db.Promotions.Add(Promo("CANCEL25", "Percent", 25));
                await db.SaveChangesAsync();
                customerA = customers[0].CustomerId; customerB = customers[1].CustomerId;
                productId = food.ProductId; secondId = second.ProductId; sessionId = session.GamingSessionId;
                cashierId = await db.Employees.Where(row => row.Username == "cashier01").Select(row => row.EmployeeId).SingleAsync();
                Check("Model and migrations synchronized", !db.Database.HasPendingModelChanges());
            }
            app.UseExceptionHandler(); app.UseAuthentication(); app.UseAuthorization(); app.MapControllers(); await app.StartAsync();
            using var client = app.GetTestClient();
            var admin = await Login("admin"); var waiter = await Login("waiter01"); var cashier = await Login("cashier01");
            var customer = await Login("0900071001", customer: true); var other = await Login("0900071002", customer: true);

            await CheckClientRequestAndApprove(customer, admin, other, productId, secondId, sessionId);
            await CheckClientRequestRejected(customer, admin, productId, secondId, sessionId);
            await CheckStaffDirectCancel(customer, admin, productId, secondId, sessionId);
            await CheckCashCancellationLocked(customer, cashier, admin, productId, secondId, sessionId, cashierId);
            await CheckZaloPayRefundObligation(customer, admin, productId, secondId, sessionId);
            await CheckRefundReplacement(customer, admin, productId, secondId, sessionId);
            await CheckWalletRefundAndVoucherRelease(customer, admin, productId, secondId, sessionId);
            return checks;

            async Task CheckClientRequestAndApprove(string customerToken, string adminToken, string otherToken,
                int foodId, int otherFoodId, int sourceSessionId)
            {
                var order = await CreateClient(customerToken, foodId, otherFoodId, sourceSessionId, "cancel-client-approve");
                Check("Client order starts with no cancellation request", order.CancellationRequests.Count == 0);

                await Expect("Customer cannot cancel another customer order", HttpStatusCode.NotFound, HttpMethod.Post,
                    $"/api/client/orders/{order.Id}/cancellation-requests", otherToken,
                    new { reason = "Không phải đơn của tôi" }, "cancel-wrong-owner");
                await Expect("Cancellation without idempotency key is rejected", HttpStatusCode.BadRequest, HttpMethod.Post,
                    $"/api/client/orders/{order.Id}/cancellation-requests", customerToken,
                    new { reason = "Không có key" });
                await Expect("Cancellation without reason is rejected", HttpStatusCode.BadRequest, HttpMethod.Post,
                    $"/api/client/orders/{order.Id}/cancellation-requests", customerToken,
                    new { reason = "   " }, "cancel-no-reason");
                await Expect("Staff cannot use the client cancellation route", HttpStatusCode.Forbidden, HttpMethod.Post,
                    $"/api/client/orders/{order.Id}/cancellation-requests", adminToken,
                    new { reason = "Staff gọi nhầm" }, "cancel-staff-principal");

                var before = await Snapshot();
                using var request = await Send(HttpMethod.Post, $"/api/client/orders/{order.Id}/cancellation-requests",
                    customerToken, new { reason = "Khách đổi ý" }, "cancel-client-approve-request");
                await Status("Customer creates a pending cancellation request", HttpStatusCode.Created, request);
                var cancellation = (await request.Content.ReadFromJsonAsync<OrderCancellationDto>())!;
                Check("Request is Pending and carries the requested lines", cancellation.Status == "Pending"
                    && cancellation.OrderId == order.Id && cancellation.ItemIds.Count == order.Items.Count);

                await using (var scope = app.Services.CreateAsyncScope())
                {
                    var db = Db(scope);
                    Check("Request creates no side effect on the order yet",
                        (await db.OrderDetails.Where(row => row.OrderId == order.Id).Select(row => row.Status).ToListAsync())
                            .All(status => status == "Pending")
                        && await db.Payments.CountAsync(row => row.OrderId == order.Id && row.Type == "Refund") == 0
                        && await db.InventoryTransactions.CountAsync(row => row.OrderId == order.Id) == 2);
                }
                Check("Request leaves money, stock and voucher untouched", before == await Snapshot());
                await using (var scope = app.Services.CreateAsyncScope())
                {
                    var db = Db(scope);
                    Check("Request writes exactly one request row, its items and one operation key",
                        await db.Set<OrderCancellationRequest>().CountAsync() == 1
                        && await db.Set<OrderCancellationRequestItem>().CountAsync() == order.Items.Count
                        && await db.Set<OrderOperation>().CountAsync() == 2);
                }

                using (var replay = await Send(HttpMethod.Post, $"/api/client/orders/{order.Id}/cancellation-requests",
                    customerToken, new { reason = "Khách đổi ý" }, "cancel-client-approve-request"))
                {
                    await Status("Replay returns the same cancellation request", HttpStatusCode.Created, replay);
                    Check("Replay keeps one request and one operation",
                        (await replay.Content.ReadFromJsonAsync<OrderCancellationDto>())!.Id == cancellation.Id);
                }
                await Expect("Same key with another payload is rejected", HttpStatusCode.Conflict, HttpMethod.Post,
                    $"/api/client/orders/{order.Id}/cancellation-requests", customerToken,
                    new { reason = "Lý do khác" }, "cancel-client-approve-request");

                using var read = await Send(HttpMethod.Get, $"/api/client/orders/{order.Id}", customerToken);
                await Status("Order exposes the pending request", HttpStatusCode.OK, read);
                Check("Order snapshot lists the pending request",
                    (await read.Content.ReadFromJsonAsync<OrderDto>())!.CancellationRequests.Count == 1);

                await Expect("Waiter cannot approve a cancellation", HttpStatusCode.Forbidden, HttpMethod.Post,
                    $"/api/admin/orders/{order.Id}/cancellations", waiter,
                    new { reason = "Hủy", expectedVersion = order.Version }, "cancel-waiter-approve");
                await Expect("Cancellation with a stale version is rejected", HttpStatusCode.Conflict, HttpMethod.Post,
                    $"/api/admin/orders/{order.Id}/cancellations", adminToken,
                    new { reason = "Hủy", expectedVersion = "AAAAAAAAAAE=" }, "cancel-stale-version");

                using var approved = await Send(HttpMethod.Post, $"/api/admin/orders/{order.Id}/cancellations", adminToken,
                    new { reason = "Nhân viên duyệt hủy", expectedVersion = order.Version, cancellationRequestId = cancellation.Id },
                    "cancel-approve-request");
                await Status("Admin approves the customer request", HttpStatusCode.OK, approved);
                var cancelled = (await approved.Content.ReadFromJsonAsync<OrderDto>())!;
                Check("Approved order is fully cancelled with the request marked Approved",
                    cancelled.Status == "Cancelled"
                    && cancelled.Items.All(item => item.Status == "Cancelled")
                    && cancelled.CancellationRequests.Single().Status == "Approved");
                await using (var scope = app.Services.CreateAsyncScope())
                {
                    var db = Db(scope);
                    var refunds = await db.Payments.Where(row => row.OrderId == order.Id && row.Type == "Refund").ToListAsync();
                    Check("Wallet cancellation records one refund per cancelled line",
                        refunds.Count == order.Items.Count
                        && refunds.All(row => row.Method == "Wallet" && row.Status == "Succeeded" && row.OrderDetailId is not null)
                        && refunds.Select(row => row.OrderDetailId).Distinct().Count() == order.Items.Count);
                    Check("Cancelled lines keep the cancel reason",
                        (await db.OrderDetails.Where(row => row.OrderId == order.Id).Select(row => row.CancelReason).ToListAsync())
                            .All(reason => reason == "Nhân viên duyệt hủy"));
                }
            }

            async Task CheckClientRequestRejected(string customerToken, string adminToken, int foodId, int otherFoodId, int sourceSessionId)
            {
                var order = await CreateClient(customerToken, foodId, otherFoodId, sourceSessionId, "cancel-client-reject");
                using var request = await Send(HttpMethod.Post, $"/api/client/orders/{order.Id}/cancellation-requests",
                    customerToken, new { reason = "Gọi nhầm món" }, "cancel-client-reject-request");
                await Status("Customer creates a request to reject", HttpStatusCode.Created, request);
                var cancellation = (await request.Content.ReadFromJsonAsync<OrderCancellationDto>())!;

                var before = await Snapshot();
                using var rejected = await Send(HttpMethod.Post,
                    $"/api/admin/orders/{order.Id}/cancellation-requests/{cancellation.Id}/reject", adminToken,
                    new { reason = "Khách vẫn cần món", expectedVersion = order.Version }, "cancel-reject-request");
                await Status("Admin rejects the customer request", HttpStatusCode.OK, rejected);
                var after = (await rejected.Content.ReadFromJsonAsync<OrderDto>())!;
                Check("Rejected request keeps every line Pending",
                    after.Status == "Pending" && after.Items.All(item => item.Status == "Pending")
                    && after.CancellationRequests.Single().Status == "Rejected");
                Check("Rejection changes no money, stock or voucher", before == await Snapshot());

                await Expect("Rejected request cannot be rejected twice", HttpStatusCode.Conflict, HttpMethod.Post,
                    $"/api/admin/orders/{order.Id}/cancellation-requests/{cancellation.Id}/reject", adminToken,
                    new { reason = "Từ chối lần hai", expectedVersion = after.Version }, "cancel-reject-again");
                await Expect("Rejecting an unknown request returns not found", HttpStatusCode.NotFound, HttpMethod.Post,
                    $"/api/admin/orders/{order.Id}/cancellation-requests/999999/reject", adminToken,
                    new { reason = "Không có", expectedVersion = after.Version }, "cancel-reject-missing");
            }

            async Task CheckStaffDirectCancel(string customerToken, string adminToken, int foodId, int otherFoodId, int sourceSessionId)
            {
                var order = await CreateClient(customerToken, foodId, otherFoodId, sourceSessionId, "cancel-staff-direct");
                var line = order.Items[0];
                using var response = await Send(HttpMethod.Post, $"/api/admin/orders/{order.Id}/cancellations", adminToken,
                    new { reason = "Khách đổi món tại quầy", expectedVersion = order.Version, itemIds = new[] { line.Id } },
                    "cancel-staff-direct-line");
                await Status("Admin cancels one line directly", HttpStatusCode.OK, response);
                var partial = (await response.Content.ReadFromJsonAsync<OrderDto>())!;
                Check("Partial cancellation keeps the order Mixed and the other line alive",
                    partial.Status == "Mixed"
                    && partial.Items.Single(item => item.Id == line.Id).Status == "Cancelled"
                    && partial.Items.Single(item => item.Id != line.Id).Status == "Pending");
                await using (var scope = app.Services.CreateAsyncScope())
                {
                    var db = Db(scope);
                    var cancelledLine = order.Items.Single(item => item.Id == line.Id);
                    // Đơn đặt 2 phần; hủy 1 dòng (2 phần) chỉ trả lại đúng số phần của dòng đó.
                    Check("Partial cancellation returns stock only for the cancelled line",
                        (await db.Products.FindAsync(foodId))!.Stock == 100 - cancelledLine.Quantity
                        && await db.InventoryTransactions.CountAsync(row => row.OrderId == order.Id && row.Type == "Return") == 1);
                    Check("Partial cancellation refunds only the cancelled line net of voucher",
                        await db.Payments.CountAsync(row => row.OrderId == order.Id && row.Type == "Refund") == 1
                        && (await db.Payments.SingleAsync(row => row.OrderId == order.Id && row.Type == "Refund")).Amount
                            == line.UnitPrice * line.Quantity - line.DiscountAmount);
                }
                await Expect("Cancelling an already cancelled line is rejected", HttpStatusCode.Conflict, HttpMethod.Post,
                    $"/api/admin/orders/{order.Id}/cancellations", adminToken,
                    new { reason = "Hủy lại", expectedVersion = partial.Version, itemIds = new[] { line.Id } },
                    "cancel-staff-direct-repeat");
                await Expect("Cancelling a line of another order is rejected", HttpStatusCode.NotFound, HttpMethod.Post,
                    $"/api/admin/orders/{order.Id}/cancellations", adminToken,
                    new { reason = "Sai dòng", expectedVersion = partial.Version, itemIds = new[] { 999999 } },
                    "cancel-staff-direct-missing-line");
            }

            async Task CheckCashCancellationLocked(string customerToken, string cashierToken, string adminToken,
                int foodId, int otherFoodId, int sourceSessionId, int cashierEmployeeId)
            {
                using var created = await Send(HttpMethod.Post, "/api/admin/orders", adminToken,
                    new StaffCreateOrderRequest(customerA, null, [new(foodId, 1)], "Cash", null), "cancel-cash-create");
                await Status("Cash order is created unpaid", HttpStatusCode.Created, created);
                var cash = (await created.Content.ReadFromJsonAsync<OrderDto>())!;
                Check("Cash order waits for collection", cash.Payment.PaymentStatus == "PendingCollection");

                using var collected = await Send(HttpMethod.Post, $"/api/admin/orders/{cash.Id}/cash-collections",
                    cashierToken, new CashCollectionRequest(cash.Version, true), "cancel-cash-collect");
                await Status("Cashier collects the cash order", HttpStatusCode.OK, collected);
                var paid = (await collected.Content.ReadFromJsonAsync<OrderDto>())!;
                Check("Collected cash order reports Paid", paid.Payment.PaymentStatus == "Paid");

                await using (var scope = app.Services.CreateAsyncScope())
                {
                    var db = Db(scope);
                    Check("Collected cash order keeps a Succeeded cash payment",
                        await db.Payments.AnyAsync(row => row.OrderId == cash.Id && row.Type == "Payment"
                            && row.Method == "Cash" && row.Status == "Succeeded"));
                }
                await Expect("Collected cash order cannot be cancelled", HttpStatusCode.Conflict, HttpMethod.Post,
                    $"/api/admin/orders/{cash.Id}/cancellations", adminToken,
                    new { reason = "Hủy sau khi thu", expectedVersion = paid.Version }, "cancel-cash-locked");
                await Expect("Collected cash order cannot request cancellation", HttpStatusCode.Conflict, HttpMethod.Post,
                    $"/api/client/orders/{cash.Id}/cancellation-requests", customerToken,
                    new { reason = "Hủy sau khi thu" }, "cancel-cash-locked-request");
                await using (var scope = app.Services.CreateAsyncScope())
                {
                    var db = Db(scope);
                    Check("Locked cash cancellation writes no refund, return or history",
                        await db.Payments.CountAsync(row => row.OrderId == cash.Id && row.Type == "Refund") == 0
                        && await db.InventoryTransactions.CountAsync(row => row.OrderId == cash.Id && row.Type == "Return") == 0
                        && (await db.Orders.FindAsync(cash.Id))!.Status == "Pending");
                }
                await using (var scope = app.Services.CreateAsyncScope())
                {
                    var db = Db(scope);
                    var history = await db.OrderStatusHistories.Where(row => row.OrderId == cash.Id).ToListAsync();
                    Check("Locked cash cancellation leaves no cancellation history",
                        !history.Any(row => row.Reason == "OrderCancelled"));
                }
                _ = cashierEmployeeId;
            }

            async Task CheckZaloPayRefundObligation(string customerToken, string adminToken, int foodId, int otherFoodId, int sourceSessionId)
            {
                // Tạo đơn ZaloPay qua API thật, xác nhận thanh toán bằng gateway fixture rồi kiểm tra nghĩa vụ hoàn.
                var gateway = app.Services.GetRequiredService<GatewayChecksGateway>();
                using var created = await Send(HttpMethod.Post, "/api/admin/orders", adminToken,
                    new StaffCreateOrderRequest(customerA, null, [new(foodId, 1)], "ZaloPay", null), "cancel-zalopay-create");
                await Status("ZaloPay order is created awaiting payment", HttpStatusCode.Created, created);
                var reserved = (await created.Content.ReadFromJsonAsync<OrderDto>())!;
                Check("ZaloPay order waits for the gateway", reserved.Status == "AwaitingPayment"
                    && reserved.Payment.PaymentStatus == "Pending" && reserved.Payment.PaymentUrl is not null);

                int intentId;
                await using (var scope = app.Services.CreateAsyncScope())
                {
                    var db = Db(scope);
                    var intent = await db.Set<ZaloPayIntent>().AsNoTracking().SingleAsync(x => x.OrderId == reserved.Id);
                    intentId = intent.IntentId;
                    gateway.Set(intent.MerchantTransactionId, new("Succeeded",
                        new GatewayReceipt(intent.ProviderAppId, "261120000000901", intent.ExpectedAmountVnd, DateTimeOffset.UtcNow), null));
                    await scope.ServiceProvider.GetRequiredService<IZaloPayPaymentService>()
                        .SyncOwnAsync(customerA, intent.IntentId, default);
                    await scope.ServiceProvider.GetRequiredService<IOrderZaloPaySettlement>().ApplyAsync(reserved.Id, default);
                }
                using var read = await Send(HttpMethod.Get, $"/api/admin/orders/{reserved.Id}", adminToken);
                await Status("ZaloPay order is readable", HttpStatusCode.OK, read);
                var snapshot = (await read.Content.ReadFromJsonAsync<OrderDto>())!;
                Check("Verified ZaloPay receipt settles the order as paid", snapshot.Payment.PaymentStatus == "Paid"
                    && snapshot.Status == "Pending");

                using var cancelled = await Send(HttpMethod.Post, $"/api/admin/orders/{reserved.Id}/cancellations", adminToken,
                    new { reason = "Khách hủy món ZaloPay", expectedVersion = snapshot.Version }, "cancel-zalopay");
                await Status("Admin cancels a paid ZaloPay order", HttpStatusCode.OK, cancelled);
                await using (var scope = app.Services.CreateAsyncScope())
                {
                    var db = Db(scope);
                    var refund = await db.Payments.SingleAsync(row => row.OrderId == reserved.Id && row.Type == "Refund");
                    Check("ZaloPay cancellation records a pending refund obligation, not a completed refund",
                        refund.Method == "ZaloPay" && refund.Status == "Pending" && refund.ApprovedByEmployeeId is null
                        && refund.OrderDetailId is null);
                    // Khoản hoàn ZaloPay không ghi ledger ví: chỉ ghi nghĩa vụ Payment.
                    var zaloDetailIds = await db.OrderDetails.Where(row => row.OrderId == reserved.Id)
                        .Select(row => row.OrderDetailId).ToListAsync();
                    var refundLedgers = await db.WalletTransactions.Where(row => row.Kind == "Refund" && row.CustomerId == customerA)
                        .Select(row => row.SourceId).ToListAsync();
                    Check("ZaloPay refund obligation does not credit the wallet",
                        refundLedgers.All(source => !zaloDetailIds.Contains(
                            int.Parse(source, System.Globalization.CultureInfo.InvariantCulture))));
                }
                using var refunds = await Send(HttpMethod.Get, $"/api/admin/orders/{reserved.Id}/refunds", adminToken);
                await Status("Admin lists the refunds of the order", HttpStatusCode.OK, refunds);
                var page = (await refunds.Content.ReadFromJsonAsync<RefundPageDto>())!;
                var pending = page.Items.Single(item => item.Status == "Pending");
                Check("Refund list marks the ZaloPay refund as approvable", pending.CanApprove && !pending.CanReplace
                    && pending.Method == "ZaloPay");

                await Expect("Approving a refund with a stale version is rejected", HttpStatusCode.Conflict, HttpMethod.Post,
                    $"/api/admin/orders/{reserved.Id}/refunds/{pending.Id}/approve", adminToken,
                    new { expectedVersion = "AAAAAAAAAAE=" }, "cancel-zalopay-approve-stale");
                using var approved = await Send(HttpMethod.Post, $"/api/admin/orders/{reserved.Id}/refunds/{pending.Id}/approve",
                    adminToken, new { expectedVersion = page.Items[0].OrderVersion }, "cancel-zalopay-approve");
                await Status("Admin approves the ZaloPay refund", HttpStatusCode.OK, approved);
                var approvedRefund = (await approved.Content.ReadFromJsonAsync<RefundDto>())!;
                Check("Approved refund records the approver and time",
                    approvedRefund.ApprovedByEmployeeId is int approver && approver > 0
                    && approvedRefund.ApprovedAtUtc is not null && !approvedRefund.CanApprove);
                await using (var scope = app.Services.CreateAsyncScope())
                {
                    var db = Db(scope);
                    var refund = await db.Payments.SingleAsync(row => row.OrderId == reserved.Id && row.Type == "Refund");
                    Check("Approval only records the decision, it does not settle the refund",
                        refund.ApprovedByEmployeeId is not null && refund.Status == "Pending");
                }
            }

            async Task CheckRefundReplacement(string customerToken, string adminToken, int foodId, int otherFoodId, int sourceSessionId)
            {
                // Tạo đơn ZaloPay đã trả, hủy để có nghĩa vụ hoàn Pending, rồi đánh dấu khoản hoàn thất bại.
                var gateway = app.Services.GetRequiredService<GatewayChecksGateway>();
                using var created = await Send(HttpMethod.Post, "/api/admin/orders", adminToken,
                    new StaffCreateOrderRequest(customerA, null, [new(foodId, 1)], "ZaloPay", null), "cancel-zalopay-replace-create");
                await Status("ZaloPay order for replacement is created", HttpStatusCode.Created, created);
                var reserved = (await created.Content.ReadFromJsonAsync<OrderDto>())!;
                await using (var scope = app.Services.CreateAsyncScope())
                {
                    var db = Db(scope);
                    var intent = await db.Set<ZaloPayIntent>().AsNoTracking().SingleAsync(x => x.OrderId == reserved.Id);
                    gateway.Set(intent.MerchantTransactionId, new("Succeeded",
                        new GatewayReceipt(intent.ProviderAppId, "261120000000902", intent.ExpectedAmountVnd, DateTimeOffset.UtcNow), null));
                    await scope.ServiceProvider.GetRequiredService<IZaloPayPaymentService>()
                        .SyncOwnAsync(customerA, intent.IntentId, default);
                    await scope.ServiceProvider.GetRequiredService<IOrderZaloPaySettlement>().ApplyAsync(reserved.Id, default);
                }
                using var read = await Send(HttpMethod.Get, $"/api/admin/orders/{reserved.Id}", adminToken);
                var snapshot = (await read.Content.ReadFromJsonAsync<OrderDto>())!;
                using var cancelled = await Send(HttpMethod.Post, $"/api/admin/orders/{reserved.Id}/cancellations", adminToken,
                    new { reason = "Khách hủy món ZaloPay", expectedVersion = snapshot.Version }, "cancel-zalopay-replace-cancel");
                await Status("Admin cancels the ZaloPay order to create a refund obligation", HttpStatusCode.OK, cancelled);

                // Gateway báo hoàn thất bại: nghĩa vụ hoàn chuyển Failed để tạo phương án thay thế.
                await using (var scope = app.Services.CreateAsyncScope())
                {
                    var db = Db(scope);
                    var refund = await db.Payments.SingleAsync(row => row.OrderId == reserved.Id && row.Type == "Refund");
                    refund.Status = "Failed";
                    refund.Reason = "Hoàn thất bại";
                    await db.SaveChangesAsync();
                }
                using var refunds = await Send(HttpMethod.Get, $"/api/admin/orders/{reserved.Id}/refunds", adminToken);
                var page = (await refunds.Content.ReadFromJsonAsync<RefundPageDto>())!;
                var failed = page.Items.Single(item => item.Status == "Failed");
                Check("Failed ZaloPay refund is replaceable", failed.CanReplace && !failed.CanApprove);

                // Lần hủy đã đổi rowversion của đơn: đọc lại trước khi tạo phương án thay thế.
                using var current = await Send(HttpMethod.Get, $"/api/admin/orders/{reserved.Id}", adminToken);
                var currentVersion = (await current.Content.ReadFromJsonAsync<OrderDto>())!.Version;

                using var replacement = await Send(HttpMethod.Post,
                    $"/api/admin/orders/{reserved.Id}/refunds/{failed.Id}/replacements", adminToken,
                    new { reason = "Gửi lại yêu cầu hoàn", expectedVersion = currentVersion }, "cancel-zalopay-replace");
                await Status("Admin creates a replacement refund", HttpStatusCode.OK, replacement);
                var createdRefund = (await replacement.Content.ReadFromJsonAsync<RefundDto>())!;
                Check("Replacement links to the failed refund and waits for approval",
                    createdRefund.ReplacementOfRefundId == failed.Id && createdRefund.Status == "Pending" && createdRefund.CanApprove);
                await using (var scope = app.Services.CreateAsyncScope())
                {
                    var db = Db(scope);
                    Check("Replacement writes one new pending refund and keeps the failed one",
                        await db.Payments.CountAsync(row => row.OrderId == reserved.Id && row.Type == "Refund") == 2
                        && await db.Payments.CountAsync(row => row.OrderId == reserved.Id && row.Type == "Refund" && row.Status == "Pending") == 1
                        && await db.Payments.CountAsync(row => row.OrderId == reserved.Id && row.Type == "Refund" && row.Status == "Failed") == 1);
                }
                using var after = await Send(HttpMethod.Get, $"/api/admin/orders/{reserved.Id}/refunds", adminToken);
                var updated = (await after.Content.ReadFromJsonAsync<RefundPageDto>())!;
                Check("Failed refund now points to its replacement",
                    updated.Items.Single(item => item.Id == failed.Id).ReplacedByRefundId == createdRefund.Id
                    && !updated.Items.Single(item => item.Id == failed.Id).CanReplace);
                await Expect("A failed refund cannot get a second replacement", HttpStatusCode.Conflict, HttpMethod.Post,
                    $"/api/admin/orders/{reserved.Id}/refunds/{failed.Id}/replacements", adminToken,
                    new { reason = "Thay thế lần hai", expectedVersion = currentVersion }, "cancel-zalopay-replace-twice");
                // Lần tạo phương án thay thế đã đổi rowversion: đọc lại trước khi kiểm tra khoản hoàn không tồn tại.
                using var latest = await Send(HttpMethod.Get, $"/api/admin/orders/{reserved.Id}", adminToken);
                var latestVersion = (await latest.Content.ReadFromJsonAsync<OrderDto>())!.Version;
                await Expect("Replacing a refund of another order returns not found", HttpStatusCode.NotFound, HttpMethod.Post,
                    $"/api/admin/orders/{reserved.Id}/refunds/999999/replacements", adminToken,
                    new { reason = "Không có", expectedVersion = latestVersion }, "cancel-zalopay-replace-missing");
            }

            async Task CheckWalletRefundAndVoucherRelease(string customerToken, string adminToken, int foodId, int otherFoodId, int sourceSessionId)
            {
                var order = await CreateClient(customerToken, foodId, otherFoodId, sourceSessionId, "cancel-voucher-release", "CANCEL25");
                var balanceBefore = await Balance(customerA);
                // Hoàn tính trên từng dòng: tổng net của đơn sau voucher, không phải riêng dòng đầu.
                events.Messages.Clear();
                var expectedRefund = order.Items.Sum(item => item.UnitPrice * item.Quantity - item.DiscountAmount);
                using var response = await Send(HttpMethod.Post, $"/api/admin/orders/{order.Id}/cancellations", adminToken,
                    new { reason = "Hủy nốt để giải phóng voucher", expectedVersion = order.Version }, "cancel-voucher-release-full");
                await Status("Admin cancels the whole voucher order", HttpStatusCode.OK, response);
                var cancelled = (await response.Content.ReadFromJsonAsync<OrderDto>())!;
                Check("Whole order cancellation ends in Cancelled", cancelled.Status == "Cancelled"
                    && cancelled.CancelledAmount == cancelled.OriginalPayable);
                Check("Wallet is credited back the net of the voucher", await Balance(customerA) == balanceBefore + expectedRefund);
                var walletEvents = events.Messages.Where(row => row.Message.Type == "WalletChanged").ToArray();
                Check("A multi-line refund notifies the wallet owner and wallet staff once each",
                    walletEvents.Length == 2 && walletEvents.All(row => row.Message.EntityId == customerA)
                    && walletEvents.Any(row => row.Target == $"Customer:{customerA}")
                    && walletEvents.Any(row => row.Target == "wallet.view"));
                await using (var scope = app.Services.CreateAsyncScope())
                {
                    var db = Db(scope);
                    Check("Every cancelled line has exactly one refund",
                        await db.Payments.CountAsync(row => row.OrderId == order.Id && row.Type == "Refund") == order.Items.Count
                        && await db.Payments.Where(row => row.OrderId == order.Id && row.Type == "Refund")
                            .SumAsync(row => row.Amount) == expectedRefund);
                    Check("Voucher usage is released when the whole order is cancelled",
                        await db.PromotionUsages.CountAsync(row => row.OrderId == order.Id && row.ReleasedAt != null) == 1);
                    Check("Cancelled lines keep the cancel reason",
                        (await db.OrderDetails.Where(row => row.OrderId == order.Id).Select(row => row.CancelReason).ToListAsync())
                            .All(reason => reason == "Hủy nốt để giải phóng voucher"));
                }
                events.Messages.Clear();
                using (var replay = await Send(HttpMethod.Post, $"/api/admin/orders/{order.Id}/cancellations", adminToken,
                    new { reason = "Hủy nốt để giải phóng voucher", expectedVersion = order.Version }, "cancel-voucher-release-full"))
                {
                    await Status("Replay of a committed cancellation succeeds", HttpStatusCode.OK, replay);
                    Check("Replay does not credit the wallet twice", await Balance(customerA) == balanceBefore + expectedRefund);
                    Check("Replay does not notify the wallet again", !events.Messages.Any(row => row.Message.Type == "WalletChanged"));
                }
            }

            async Task<OrderDto> CreateClient(string customerToken, int foodId, int otherFoodId, int sourceSessionId,
                string key, string? voucher = null)
            {
                using var response = await Send(HttpMethod.Post, "/api/client/orders", customerToken,
                    new CreateOrderRequest(sourceSessionId, [new(foodId, 2), new(otherFoodId, 1)], "Wallet", voucher), key);
                await Status("Create order " + key, HttpStatusCode.Created, response);
                return (await response.Content.ReadFromJsonAsync<OrderDto>())!;
            }
            async Task<decimal> Balance(int ownerId)
            {
                await using var scope = app.Services.CreateAsyncScope();
                return await Db(scope).Customers.Where(row => row.CustomerId == ownerId).Select(row => row.WalletBalance).SingleAsync();
            }
            async Task<string> Login(string username, bool customer = false)
            {
                using var response = await client.PostAsJsonAsync(customer ? "/api/auth/customer/login" : "/api/auth/login",
                    customer ? (object)new { phone = username, password } : new { username, password });
                await Status("Login " + username, HttpStatusCode.OK, response);
                using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                return json.RootElement.GetProperty("accessToken").GetString()!;
            }
            async Task<HttpResponseMessage> Send(HttpMethod method, string path, string? token, object? request = null, string? key = null)
            {
                using var message = new HttpRequestMessage(method, path);
                if (token is not null) message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                if (key is not null) message.Headers.Add("Idempotency-Key", key);
                if (request is not null) message.Content = JsonContent.Create(request);
                return await client.SendAsync(message);
            }
            async Task Expect(string name, HttpStatusCode expected, HttpMethod method, string path, string? token, object? request = null, string? key = null)
            { using var response = await Send(method, path, token, request, key); await Status(name, expected, response); }
            async Task Status(string name, HttpStatusCode expected, HttpResponseMessage response)
            {
                if (response.StatusCode != expected) throw new Exception($"{name}: expected {expected}, got {response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
                Check(name, true);
            }
        }
        finally { await app.StopAsync(); await fixture.CleanupAsync(); }

        void Check(string name, bool condition)
        { if (!condition) throw new Exception("FAIL: " + name); checks++; Console.WriteLine("PASS: " + name); }

        async Task<string> Snapshot()
        {
            await using var scope = app.Services.CreateAsyncScope(); var db = Db(scope);
            // Không đếm bản ghi yêu cầu hủy/khoá HTTP: hai bảng này tăng theo nghiệp vụ, không phải tiền hay tồn.
            return JsonSerializer.Serialize(new { orders = await db.Orders.CountAsync(), details = await db.OrderDetails.CountAsync(),
                payments = await db.Payments.CountAsync(), usages = await db.PromotionUsages.CountAsync(),
                ledger = await db.WalletTransactions.CountAsync(), movements = await db.InventoryTransactions.CountAsync(),
                stocks = await db.Products.OrderBy(x => x.ProductId).Select(x => x.Stock).ToListAsync(),
                balances = await db.Customers.OrderBy(x => x.CustomerId).Select(x => x.WalletBalance).ToListAsync() });
        }
    }

    private static ApplicationDbContext Db(AsyncServiceScope scope) => scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

    private static Promotion Promo(string code, string type, decimal value, int? limit = null, bool expired = false) => new()
    {
        Code = code, PromoName = code, DiscountType = type, DiscountValue = value, TotalUsageLimit = limit,
        StartDate = DateTimeOffset.UtcNow.AddDays(-2), EndDate = DateTimeOffset.UtcNow.AddDays(expired ? -1 : 2), IsActive = true
    };

    private sealed class CancellationEvents : IRealtimePublisher
    {
        public ConcurrentQueue<(string Target, RealtimeEvent Message)> Messages { get; } = new();
        public Task PublishToPermissionAsync(string permission, RealtimeEvent message, CancellationToken ct) { Messages.Enqueue((permission, message)); return Task.CompletedTask; }
        public Task PublishToAccountAsync(RealtimeAccountType type, int id, RealtimeEvent message, CancellationToken ct) { Messages.Enqueue(($"{type}:{id}", message)); return Task.CompletedTask; }
        public Task PublishTournamentChangedAsync(RealtimeEvent message, CancellationToken ct) => Task.CompletedTask;
        public Task PublishInventoryChangedAsync(int productId, CancellationToken ct) => Task.CompletedTask;
        public Task PublishMenuChangedAsync(CancellationToken ct) => Task.CompletedTask;
    }
}
