using System.Collections.Concurrent;
using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text;
using System.Security.Cryptography;
using CyberManagement.API;
using CyberManagement.API.Controller;
using CyberManagement.Application;
using CyberManagement.Application.DTOs.Identity;
using CyberManagement.Application.DTOs.Orders;
using CyberManagement.Application.DTOs.Invoices;
using CyberManagement.Application.DTOs.Payments;
using CyberManagement.Application.DTOs.Realtime;
using CyberManagement.Application.Interfaces.Repositories;
using CyberManagement.Application.Interfaces.Services;
using CyberManagement.Application.Security;
using CyberManagement.Application.Services;
using CyberManagement.Application.Wallets;
using CyberManagement.Domain.Entities;
using CyberManagement.Infrastructure;
using CyberManagement.Infrastructure.Payments;
using CyberManagement.Infrastructure.Persistance;
using CyberManagement.Infrastructure.Repositories;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

internal static class OrderZaloPayChecks
{
    public static async Task<int> RunAsync(string? connection)
    {
        if (string.IsNullOrWhiteSpace(connection)) throw new ArgumentException("--order-zalopay-only requires AUTH_CHECKS_SQL_CONNECTION.");
        var fixture = new AuthCheckDatabase(connection);
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions {
            EnvironmentName = "Development", ApplicationName = typeof(CyberManagement.API.Program).Assembly.FullName });
        builder.WebHost.UseTestServer(); builder.Logging.ClearProviders();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> {
            ["Authentication:Jwt:SigningKey"] = "order-zalopay-check-signing-key-at-least-32-bytes",
            ["ConnectionStrings:DefaultConnection"] = connection });
        builder.Services.AddInfrastructureServices(builder.Configuration);
        var failure = new SettlementFailure();
        var dispatchPause = new RefundDispatchPause();
        builder.Services.AddDbContext<ApplicationDbContext>(options =>
        {
            fixture.Configure(options);
            options.AddInterceptors(failure, dispatchPause);
        });
        builder.Services.AddApplicationServices(); builder.Services.AddApiServices(builder.Configuration);
        var clock = new CheckoutClock(); builder.Services.AddSingleton<TimeProvider>(clock);
        var events = new CheckoutEvents(); builder.Services.AddSingleton<IRealtimePublisher>(events);
        builder.Services.AddSingleton<GatewayChecksGateway>();
        builder.Services.AddSingleton<IZaloPayGateway>(p => p.GetRequiredService<GatewayChecksGateway>());
        builder.Services.AddScoped<IZaloPayIntentRepository, ZaloPayIntentRepository>();
        builder.Services.AddZaloPaySettlements();
        builder.Services.AddScoped<IZaloPayPaymentService, ZaloPayPaymentService>();
        var refundGateway = new RefundFixtureGateway();
        builder.Services.AddSingleton<IZaloPayRefundGateway>(refundGateway);
        builder.Services.AddScoped<ZaloPayRefundProcessor>();
        builder.Services.AddControllers().AddApplicationPart(typeof(AuthController).Assembly);
        await using var app = builder.Build();
        var checks = 0; int owner = 0, product = 0, adminId = 0;
        const string password = "Order-ZaloPay-fixture-2026!";
        try
        {
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var db = Db(scope); await fixture.InitializeAsync(db);
                await scope.ServiceProvider.GetRequiredService<IIdentitySeeder>().SeedAsync(new IdentitySeedOptions(true,
                    RolePermissionCatalog.Roles.ToDictionary(x => x.Name, _ => (string?)password)), default);
                var customer = new Customer { FullName = "Checkout customer", Phone = "0900028001", WalletBalance = 90000 };
                var food = new Product { ProductName = "Reserved food", Price = 10000, Stock = 100,
                    Category = new Category { CategoryName = "Checkout category" } };
                db.AddRange(customer, food);
                db.Promotions.AddRange(new Promotion { Code = "HOLDONE", PromoName = "One held use", DiscountType = "Fixed",
                    DiscountValue = 1000, TotalUsageLimit = 1, StartDate = DateTimeOffset.UtcNow.AddDays(-1), EndDate = DateTimeOffset.UtcNow.AddDays(1) },
                    new Promotion { Code = "FREEZALO", PromoName = "Free", DiscountType = "Percent", DiscountValue = 100,
                    StartDate = DateTimeOffset.UtcNow.AddDays(-1), EndDate = DateTimeOffset.UtcNow.AddDays(1) });
                await db.SaveChangesAsync(); owner = customer.CustomerId; product = food.ProductId;
                adminId = await db.Employees.Where(x => x.Username == "admin").Select(x => x.EmployeeId).SingleAsync();
                Check("Model matches additive migration", !db.Database.HasPendingModelChanges());
            }
            app.UseExceptionHandler(); app.UseAuthentication(); app.UseAuthorization(); app.MapControllers(); await app.StartAsync();
            using var client = app.GetTestClient();
            using var login = await client.PostAsJsonAsync("/api/auth/login", new { username = "admin", password });
            var token = (await login.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString();
            var gateway = app.Services.GetRequiredService<GatewayChecksGateway>();
            var actor = new OrderActor("Staff", adminId);
            var body = new StaffCreateOrderRequest(owner, null, [new(product, 1)], "ZaloPay", "HOLDONE");
            using var create = await Send(body, "zalo-original");
            Check("HTTP creates ZaloPay reservation", create.StatusCode == HttpStatusCode.Created);
            var order = (await create.Content.ReadFromJsonAsync<OrderDto>())!;
            Check("Pending bill, URL and durable 15 minute deadline", order.Status == "AwaitingPayment"
                && order.Payment.PaymentStatus == "Pending" && order.Payment.PaymentUrl is not null
                && order.Payment.ExpiresAtUtc == new DateTimeOffset(order.CreatedAtUtc).AddMinutes(15));
            Check("Waiting order cannot be received", await CannotConfirm(order));
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var db = Db(scope); var payment = await db.Payments.SingleAsync(x => x.OrderId == order.Id);
                var intent = await db.Set<ZaloPayIntent>().SingleAsync(x => x.OrderId == order.Id);
                Check("One bill uses committed merchant, amount and deadline", payment.MerchantTransactionId == intent.MerchantTransactionId
                    && payment.Amount == 9000 && intent.ExpectedAmountVnd == 9000 && intent.ExpiresAtUtc == order.Payment.ExpiresAtUtc
                    && (await db.Products.FindAsync(product))!.Stock == 99 && await db.PromotionUsages.CountAsync() == 1
                    && await db.WalletTransactions.CountAsync() == 0);
            }
            using (var replay = await Send(body, "zalo-original"))
                Check("Replay reuses bill and deadline", replay.StatusCode == HttpStatusCode.OK
                    && (await replay.Content.ReadFromJsonAsync<OrderDto>())!.Payment.ExpiresAtUtc == order.Payment.ExpiresAtUtc && gateway.CreateCount == 1);
            using (var limit = await Send(body, "zalo-voucher-limit")) Check("Held voucher blocks last-use competitor", limit.StatusCode == HttpStatusCode.Conflict);
            using (var spoof = await Send(new { customerId = owner, items = new[] { new { productId = product, quantity = 1 } }, paymentMethod = "ZaloPay", totalAmount = 1 }, "zalo-spoof"))
                Check("Browser cannot choose gateway amount", spoof.StatusCode == HttpStatusCode.BadRequest);

            await Succeed(order.Id, "261120000000001");
            var paid = await Read(order.Id);
            Check("Verified Query changes order to paid Pending", paid.Status == "Pending" && paid.Payment.PaymentStatus == "Paid");
            var snapshot = await Snapshot(order.Id);
            clock.Now = clock.Now.AddMinutes(16);
            await Apply(order.Id); await Apply(order.Id);
            Check("Success replay after TTL cannot expire or refund", snapshot == await Snapshot(order.Id));
            clock.Reset();

            var expiring = await New("zalo-expiring");
            clock.Now = expiring.Payment.ExpiresAtUtc!.Value; // Exact deadline is already expired.
            await Task.WhenAll(Apply(expiring.Id), Apply(expiring.Id));
            var expired = await Read(expiring.Id);
            Check("Two workers release once at exact deadline", expired.Status == "Expired" && expired.Items.All(x => x.Status == "Cancelled")
                && expired.Payment.PaymentStatus == "Expired" && expired.Payment.PaymentUrl is null);
            var expirySnapshot = await Snapshot(expiring.Id); await Apply(expiring.Id);
            Check("Restart-style expiry replay is idempotent", expirySnapshot == await Snapshot(expiring.Id));
            await Succeed(expiring.Id, "261120000000002");
            var late = await Read(expiring.Id);
            Check("Late money does not resurrect order", late.Status == "Expired" && late.Payment.PaymentStatus == "RefundPending"
                && late.Payment.CollectedAmount == 10000 && late.Payment.RefundPendingAmount == 10000);
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var db = Db(scope); var refund = await db.Payments.SingleAsync(x => x.OrderId == late.Id && x.Type == "Refund");
                Check("Late obligation is unapproved and stock returned only once", refund.ApprovedByEmployeeId is null && refund.ApprovedAtUtc is null
                    && await db.InventoryTransactions.CountAsync(x => x.OrderId == late.Id && x.Type == "Return") == 1
                    && await db.WalletTransactions.CountAsync() == 0);
            }
            snapshot = await Snapshot(late.Id); await Task.WhenAll(Apply(late.Id), Apply(late.Id));
            Check("Late settlement replay does not duplicate refund/audit", snapshot == await Snapshot(late.Id));
            int refundId;
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var service = scope.ServiceProvider.GetRequiredService<OrderRefundManagement>();
                var page = await service.ListAsync(actor, late.Id, 1, 20, default);
                refundId = page.Items.Single().Id;
                Check("Unapproved late refund is discoverable", page.Items.Single().CanApprove);
            }
            await ProcessRefund(refundId);
            Check("Unapproved refund never calls gateway", refundGateway.Submissions == 0);
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var service = scope.ServiceProvider.GetRequiredService<OrderRefundManagement>();
                var pendingRefund = await service.GetAsync(actor, late.Id, refundId, default);
                var approval = await service.ApproveAsync(actor, late.Id, refundId, new OrderVersionRequest(pendingRefund.OrderVersion), "late-refund-approve", default);
                Check("Approval does not claim financial success", approval.Status == "Pending"
                    && approval.ApprovedByEmployeeId == adminId && approval.OrderVersion != pendingRefund.OrderVersion);
            }
            await Task.WhenAll(ProcessRefund(refundId), ProcessRefund(refundId));
            Check("Concurrent submission uses one durable attempt and retains Pending on timeout",
                refundGateway.Submissions == 1 && (await Read(late.Id)).Payment.RefundPendingAmount == 10000);
            clock.Now = clock.Now.AddSeconds(31);
            await ProcessRefund(refundId);
            Check("NotFound remains unresolved; no second Refund call", refundGateway.Submissions == 1
                && (await Read(late.Id)).Payment.RefundPendingAmount == 10000);
            var originalAppId = refundGateway.AppId;
            var originalAttempt = await ReadAttempt(refundId);
            clock.Now = clock.Now.AddSeconds(31);
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var db = Db(scope);
                Check("Legacy Sandbox evidence binds to the merchant saved in SQL",
                    await ZaloPayIntegrationDemo.StoredMerchantMatchesAsync(db, originalAppId)
                    && !await ZaloPayIntegrationDemo.StoredMerchantMatchesAsync(db, originalAppId + 1));
                refundGateway.AppId = originalAppId + 1;
                try
                {
                    var processor = scope.ServiceProvider.GetRequiredService<ZaloPayRefundProcessor>();
                    Check("Another merchant does not claim the old refund attempt",
                        !(await processor.DueAsync(default)).Contains(refundId));
                    await processor.ProcessAsync(refundId, default);
                    var afterSwitch = await ReadAttempt(refundId);
                    Check("Wrong merchant leaves the pending refund and its query state intact",
                        afterSwitch.MerchantRefundId == originalAttempt.MerchantRefundId
                        && afterSwitch.LastQueriedAt == originalAttempt.LastQueriedAt
                        && afterSwitch.Status == "NotFound" && refundGateway.Submissions == 1);
                }
                finally { refundGateway.AppId = originalAppId; }
            }
            refundGateway.QueryResult = new("Succeeded", "261120000000099", 1, 1);
            clock.Now = clock.Now.AddSeconds(31);
            await Task.WhenAll(ProcessRefund(refundId), ProcessRefund(refundId));
            await ProcessRefund(refundId);
            var refunded = await Read(late.Id);
            Check("Verified Query makes refund final once without reopening order", refunded.Status == "Expired"
                && refunded.Payment.PaymentStatus == "Refunded" && refunded.Payment.RefundedAmount == 10000
                && refunded.Payment.RefundPendingAmount == 0 && refundGateway.Submissions == 1
                && refundGateway.LastQueryId == originalAttempt.MerchantRefundId);
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var db = Db(scope);
                Check("Refund retains one provider attempt and no wallet credit", await db.RefundAttempts.CountAsync(a => a.PaymentId == refundId) == 1
                    && await db.RefundAttempts.AnyAsync(a => a.PaymentId == refundId && a.Status == "Succeeded" && a.GatewayRefundId == "261120000000099")
                    && await db.WalletTransactions.CountAsync() == 0);
            }
            clock.Reset();

            // Keep the one-use voucher on an unpaid order, then prove the expiry releases it.
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var db = Db(scope); var promo = await db.Promotions.SingleAsync(x => x.Code == "HOLDONE");
                promo.TotalUsageLimit = 2; await db.SaveChangesAsync();
            }
            var release = await New("zalo-release", "HOLDONE"); clock.Now = release.Payment.ExpiresAtUtc!.Value;
            await Apply(release.Id); clock.Reset();
            using (var reusable = await Send(body, "zalo-reuse-voucher")) Check("Expiry frees voucher use", reusable.StatusCode == HttpStatusCode.Created);

            var crash = await New("zalo-crash"); clock.Now = crash.Payment.ExpiresAtUtc!.Value;
            var eventsBefore = events.Messages.Count;
            failure.Return = true;
            await ExpectFailure(() => Apply(crash.Id));
            Check("Expiry rollback keeps reservation and sends no event", (await Read(crash.Id)).Status == "AwaitingPayment" && events.Messages.Count == eventsBefore);
            await Apply(crash.Id); Check("Expiry recovers after transaction failure", (await Read(crash.Id)).Status == "Expired");
            clock.Reset();

            var lateCrash = await New("zalo-audit-crash"); clock.Now = lateCrash.Payment.ExpiresAtUtc!.Value;
            failure.Audit = true; eventsBefore = events.Messages.Count;
            await ExpectFailure(() => Succeed(lateCrash.Id, "261120000000003"));
            Check("Money settlement/audit rollback emits no event", (await Read(lateCrash.Id)).Status == "AwaitingPayment" && events.Messages.Count == eventsBefore);
            await using (var scope = app.Services.CreateAsyncScope())
                Check("Verified receipt survives separate settlement failure", (await Db(scope).Set<ZaloPayIntent>().SingleAsync(x => x.OrderId == lateCrash.Id)).Status == "Succeeded");
            await Apply(lateCrash.Id);
            Check("Durable receipt settles after restart without another charge", (await Read(lateCrash.Id)).Payment.PaymentStatus == "RefundPending");
            clock.Reset();

            var invalid = await New("zalo-invalid-receipt");
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var intent = await Db(scope).Set<ZaloPayIntent>().SingleAsync(x => x.OrderId == invalid.Id);
                gateway.Set(intent.MerchantTransactionId, new("Succeeded", new GatewayReceipt(intent.ProviderAppId,
                    "261120000000004", intent.ExpectedAmountVnd + 1, clock.Now), null));
                await scope.ServiceProvider.GetRequiredService<IZaloPayPaymentService>().SyncOwnAsync(owner, intent.IntentId, default);
                await scope.ServiceProvider.GetRequiredService<IOrderZaloPaySettlement>().ApplyAsync(invalid.Id, default);
            }
            Check("Wrong verified amount cannot pay or receive food", (await Read(invalid.Id)).Payment.CollectedAmount == 0 && await CannotConfirm(invalid));
            using (var badCallback = await client.PostAsJsonAsync("/api/payments/zalopay/callback", new { data = "{}", mac = "invalid", type = 1 }))
                Check("Invalid callback is not acknowledged as paid", (await badCallback.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("return_code").GetInt32() != 1);

            gateway.RejectNextCreate = 1;
            var rejected = await New("zalo-rejected"); await Apply(rejected.Id);
            Check("Definitive create rejection exposes Failed without receiving food", (await Read(rejected.Id)).Payment.PaymentStatus == "Failed" && await CannotConfirm(rejected));
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var intent = await Db(scope).Set<ZaloPayIntent>().SingleAsync(x => x.OrderId == rejected.Id);
                Check("Failed checkout remains eligible for background reconciliation", (await scope.ServiceProvider.GetRequiredService<IZaloPayIntentRepository>()
                    .GetDueIdsAsync(clock.Now, 5, default)).Contains(intent.IntentId));
            }
            await Succeed(rejected.Id, "261120000000005");
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var db = Db(scope); var paymentId = (await Read(rejected.Id)).Payment.PaymentId;
                Check("Independent verified Query recovers Failed with audit", (await Read(rejected.Id)).Payment.PaymentStatus == "Paid"
                    && await db.AuditLogs.AnyAsync(x => x.EntityType == "Payment" && x.EntityId == paymentId && x.Action.Contains("Failed->Succeeded")));
            }

            var racing = await New("zalo-expiry-query-race"); clock.Now = racing.Payment.ExpiresAtUtc!.Value;
            await Task.WhenAll(Apply(racing.Id), Succeed(racing.Id, "261120000000006"));
            Check("Query racing expiry creates one closed-order obligation", (await Read(racing.Id)).Payment.RefundPendingAmount == 10000);
            clock.Reset();

            gateway.Enabled = false;
            var unavailable = await New("zalo-disabled");
            Check("Disabled gateway preserves 201 order for recovery", unavailable.Payment.PaymentUrl is null && unavailable.Payment.RequiresReconciliation);
            gateway.Enabled = true;
            await using (var scope = app.Services.CreateAsyncScope()) await scope.ServiceProvider.GetRequiredService<OrderService>().StartGatewayAsync(unavailable.Id, default);
            Check("Worker recovers missing intent without a new order", (await Read(unavailable.Id)).Payment.PaymentUrl is not null);
            var boot = await New("zalo-worker-startup"); clock.Now = boot.Payment.ExpiresAtUtc!.Value;
            var bootIntent = await ReadIntent(boot.Id);
            gateway.Set(bootIntent.MerchantTransactionId, new("Unavailable", null, "QueryUnavailable"));
            await Sync(bootIntent);
            Check("Provider outage leaves an unverified Order in reconciliation", (await ReadIntent(boot.Id)).RequiresReconciliation);
            await StartCheckoutWorker(async () => (await Read(boot.Id)).Status == "Expired");
            Check("Hosted worker expires a saved order even during a provider outage", (await Read(boot.Id)).Status == "Expired"
                && (await Read(boot.Id)).Payment.CollectedAmount == 0 && (await ReadIntent(boot.Id)).ProviderTransactionId is null);
            gateway.Set(bootIntent.MerchantTransactionId, new("Expired", null, null));
            await Sync(bootIntent);
            await using (var scope = app.Services.CreateAsyncScope())
            {
                Check("Provider-expired Order backs off instead of consuming the next Query slot",
                    (await ReadIntent(boot.Id)).NextQueryAtUtc == clock.Now.AddHours(1)
                    && !(await scope.ServiceProvider.GetRequiredService<IZaloPayIntentRepository>()
                        .GetDueIdsAsync(clock.Now, 5, default)).Contains(bootIntent.IntentId));
            }
            clock.Reset();

            var quarantined = await New("zalo-quarantined-expiry");
            var heldIntent = await ReadIntent(quarantined.Id);
            gateway.Set(heldIntent.MerchantTransactionId, new("Succeeded", new(gateway.AppId, "261120000000011",
                heldIntent.ExpectedAmountVnd, null), null));
            Check("Callback conflict is recorded before settlement",
                await Callback(quarantined.Id, "261120000000012", setQuery: false) == 2);
            clock.Now = quarantined.Payment.ExpiresAtUtc!.Value;
            await StartCheckoutWorker(async () => (await Read(quarantined.Id)).Status == "Expired");
            Check("Expiry releases a quarantined reservation without consuming the suspect receipt",
                (await Read(quarantined.Id)).Items.All(x => x.Status == "Cancelled")
                && (await Read(quarantined.Id)).Payment.CollectedAmount == 0
                && (await ReadIntent(quarantined.Id)).FailureReason == "CallbackReceiptMismatch");
            clock.Reset();

            var restartLate = await New("zalo-late-after-restart");
            int invoiceId;
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var invoice = await scope.ServiceProvider.GetRequiredService<IInvoiceService>().IssueAsync(
                    new IssueInvoiceRequest { Kind = "Orders", OrderIds = [restartLate.Id] }, actor.Id, "zalo-late-invoice");
                invoiceId = invoice.Id;
            }
            clock.Now = restartLate.Payment.ExpiresAtUtc!.Value;
            await Apply(restartLate.Id);
            var recoveryIntent = await ReadIntent(restartLate.Id);
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var repo = scope.ServiceProvider.GetRequiredService<IZaloPayIntentRepository>();
                var lease = await repo.AcquireQueryAsync(recoveryIntent.IntentId, clock.Now, default);
                var saved = await repo.RecordReceiptAsync(recoveryIntent.IntentId, lease.Token!.Value,
                    new(gateway.AppId, "261120000000013", recoveryIntent.ExpectedAmountVnd, null), clock.Now, default);
                Check("Late receipt commits independently before restart", saved.Intent.Status == "Succeeded"
                    && saved.Intent.RequiresReconciliation && saved.Intent.AppliedAtUtc is null);
            }
            var queriesBeforeRestart = gateway.QueryCountFor(recoveryIntent.MerchantTransactionId);
            await StartCheckoutWorker(async () => (await ReadIntent(restartLate.Id)).AppliedAtUtc is not null);
            var recoveredLate = await Read(restartLate.Id);
            Check("Restart settles a durable late Order receipt without another Query or a wallet credit",
                recoveredLate.Status == "Expired" && recoveredLate.Payment.RefundPendingAmount == 10000
                && gateway.QueryCountFor(recoveryIntent.MerchantTransactionId) == queriesBeforeRestart);
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var db = Db(scope);
                var invoice = await scope.ServiceProvider.GetRequiredService<IInvoiceService>().GetByIdAsync(invoiceId, actor.Id);
                Check("Late receipt, original Payment, pending refund and cancelled invoice reconcile",
                    invoice.Status == "Cancelled" && invoice.CancelledAmount == 10000 && invoice.PaidAmount == 10000
                    && invoice.OverpaidAmount == 10000 && invoice.RefundAmount == 0 && invoice.AmountDue == 0
                    && invoice.Payments.Count(x => x is { Type: "Payment", Status: "Succeeded", Amount: 10000 }) == 1
                    && invoice.Payments.Count(x => x is { Type: "Refund", Status: "Pending", Amount: 10000 }) == 1
                    && !await db.WalletTransactions.AnyAsync()
                    && (await db.Customers.FindAsync(owner))!.WalletBalance == 90000);
            }
            clock.Reset();

            var cancelled = await New("zalo-cancelled-before-receipt");
            // S3-K-1 will own cancellation. Use its expected committed state on the
            // isolated database so this test exercises the gateway handoff after cancel.
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var deps = scope.ServiceProvider;
                var orders = deps.GetRequiredService<IOrderRepository>();
                await orders.ExecuteAsync(async () =>
                {
                    await deps.GetRequiredService<IWalletLedgerWriter>().LockCustomerAsync(owner, default);
                    var source = (await orders.LockAsync(cancelled.Id, default))!;
                    var line = source.Details.Single();
                    line.Status = "Cancelled";
                    source.Status = "Cancelled";
                    await deps.GetRequiredService<IInventoryService>().ApplyReturnAsync(line.OrderDetailId, line.ProductId,
                        line.Quantity, actor.Id, $"OrderReturn:{source.OrderId}:{line.OrderDetailId}", default);
                    await orders.SaveAsync(default);
                    return true;
                }, default);
            }
            var cancelledIntent = await ReadIntent(cancelled.Id);
            const string cancelledProvider = "261120000000014";
            gateway.Set(cancelledIntent.MerchantTransactionId, new("Succeeded",
                new(gateway.AppId, cancelledProvider, cancelledIntent.ExpectedAmountVnd, null), null));
            var queryEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var releaseQuery = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            gateway.OnQuery = async merchant =>
            {
                if (merchant != cancelledIntent.MerchantTransactionId) return;
                queryEntered.TrySetResult();
                await releaseQuery.Task.WaitAsync(TimeSpan.FromSeconds(10));
            };
            var inFlight = Sync(cancelledIntent);
            try
            {
                await queryEntered.Task.WaitAsync(TimeSpan.FromSeconds(10));
                Check("Callback defers while the cancelled Order's Query holds the durable lease",
                    await Callback(cancelled.Id, cancelledProvider, setQuery: false) == 0);
            }
            finally
            {
                releaseQuery.TrySetResult();
                try { await inFlight; } finally { gateway.OnQuery = null; }
            }
            var cancelledSnapshot = await Snapshot(cancelled.Id);
            var cancelledResult = await Read(cancelled.Id);
            Check("Late Callback replay keeps cancelled Order closed with one refund obligation",
                await Callback(cancelled.Id, cancelledProvider, setQuery: false) == 1
                && cancelledSnapshot == await Snapshot(cancelled.Id)
                && cancelledResult.Status == "Cancelled" && cancelledResult.Payment.RefundPendingAmount == 10000);
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var db = Db(scope);
                Check("Cancelled Order reconciliation preserves returned stock and does not credit wallet",
                    await db.InventoryTransactions.CountAsync(x => x.OrderId == cancelled.Id && x.Type == "Return") == 1
                    && await db.Payments.CountAsync(x => x.OrderId == cancelled.Id && x.Type == "Refund") == 1
                    && !await db.WalletTransactions.AnyAsync());
            }

            var creates = gateway.CreateCount;
            var free = await New("zalo-zero", "FREEZALO");
            Check("Zero-value ZaloPay skips provider and deadline", free.Payment.PaymentStatus == "NotRequired" && free.Status == "Pending"
                && free.Payment.ExpiresAtUtc is null && gateway.CreateCount == creates);
            var callbackOrder = await New("zalo-callback");
            var callbackCode = await Callback(callbackOrder.Id, "261120000000007");
            Check("Valid callback ACK follows committed Order payment", callbackCode == 1 && (await Read(callbackOrder.Id)).Payment.PaymentStatus == "Paid");
            snapshot = await Snapshot(callbackOrder.Id);
            Check("Callback replay ACK does not duplicate money or events", await Callback(callbackOrder.Id, "261120000000007") == 1
                && snapshot == await Snapshot(callbackOrder.Id));
            // Regression for dev's real cancellation route (not late settlement or manually edited DB rows).
            clock.Reset();
            var paidCancel = await New("zalo-paid-cancel");
            await Succeed(paidCancel.Id, "261120000000091");
            paidCancel = await Read(paidCancel.Id);
            int cancelInvoiceId;
            await using (var scope = app.Services.CreateAsyncScope())
                cancelInvoiceId = (await scope.ServiceProvider.GetRequiredService<IInvoiceService>().IssueAsync(
                    new IssueInvoiceRequest { Kind = "Orders", OrderIds = [paidCancel.Id] }, actor.Id, "zalo-paid-cancel-invoice")).Id;
            var cancelRequest = new CancelOrderRequest { Reason = "Fixture paid cancellation", ExpectedVersion = paidCancel.Version };
            using (var response = await AdminSend(HttpMethod.Post, $"/api/admin/orders/{paidCancel.Id}/cancellations", cancelRequest, "zalo-paid-cancel-action"))
                Check("Paid ZaloPay cancellation route succeeds", response.StatusCode == HttpStatusCode.OK);
            RefundDto cancelledRefund;
            using (var response = await AdminSend(HttpMethod.Get, $"/api/admin/orders/{paidCancel.Id}/refunds", null, null))
            {
                Check("Dev refund list route is unambiguous", response.StatusCode == HttpStatusCode.OK);
                cancelledRefund = (await response.Content.ReadFromJsonAsync<RefundPageDto>())!.Items.Single();
            }
            Check("Paid cancellation creates full source snapshot and unapproved obligation", cancelledRefund is
                { OrderDetailId: null, Status: "Pending", CanApprove: true, Amount: 10000 }
                && cancelledRefund.SourceItems.Single().OrderDetailId == paidCancel.Items.Single().Id
                && cancelledRefund.SourceItems.Single().Amount == 10000);
            var submitBeforeCancel = refundGateway.Submissions;
            await ProcessRefund(cancelledRefund.Id);
            Check("Paid cancellation refund does not submit before approval", refundGateway.Submissions == submitBeforeCancel);
            using (var response = await AdminSend(HttpMethod.Get, $"/api/admin/orders/{paidCancel.Id}/refunds/{cancelledRefund.Id}", null, null))
                Check("Dev refund detail route is unambiguous", response.StatusCode == HttpStatusCode.OK);
            var approveRequest = new OrderVersionRequest(cancelledRefund.OrderVersion);
            using (var response = await AdminSend(HttpMethod.Post, $"/api/admin/orders/{paidCancel.Id}/refunds/{cancelledRefund.Id}/approve", approveRequest, "zalo-paid-cancel-approve"))
            {
                Check("Dev approval route succeeds", response.StatusCode == HttpStatusCode.OK);
                var approved = (await response.Content.ReadFromJsonAsync<RefundDto>())!;
                Check("Paid cancellation approval is not settlement", approved.Id == cancelledRefund.Id && approved.Status == "Pending" && approved.ApprovedByEmployeeId == adminId);
            }
            await Task.WhenAll(ProcessRefund(cancelledRefund.Id), ProcessRefund(cancelledRefund.Id));
            Check("Approved paid cancellation reaches Refund once", refundGateway.Submissions == submitBeforeCancel + 1
                && refundGateway.LastAmount == 10000 && refundGateway.LastOriginalId == "261120000000091"
                && (await Read(paidCancel.Id)).Payment.RefundPendingAmount == 10000);
            refundGateway.QueryResult = new("Succeeded", "261120000000092", 1, 1);
            clock.Now = clock.Now.AddSeconds(31);
            await Task.WhenAll(ProcessRefund(cancelledRefund.Id), ProcessRefund(cancelledRefund.Id));
            await ProcessRefund(cancelledRefund.Id);
            var cancelledPaid = await Read(paidCancel.Id);
            Check("QueryRefund settles paid cancellation without reopening order", cancelledPaid.Status == "Cancelled"
                && cancelledPaid.Payment.RefundedAmount == 10000 && cancelledPaid.Payment.RefundPendingAmount == 0
                && refundGateway.Submissions == submitBeforeCancel + 1 && refundGateway.LastQueryId == refundGateway.LastRefundId);
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var db = Db(scope);
                var invoice = await scope.ServiceProvider.GetRequiredService<IInvoiceService>().GetByIdAsync(cancelInvoiceId, adminId);
                Check("Paid cancellation refund reconciles Payment, invoice, stock and wallet", invoice.Status == "Cancelled"
                    && invoice.CancelledAmount == 10000 && invoice.PaidAmount == 0 && invoice.RefundAmount == 10000
                    && invoice.OverpaidAmount == 0 && invoice.AmountDue == 0
                    && invoice.Payments.Count(x => x is { Type: "Refund", Status: "Succeeded", Amount: 10000 }) == 1
                    && await db.RefundAttempts.CountAsync(x => x.PaymentId == cancelledRefund.Id && x.Status == "Succeeded") == 1
                    && await db.InventoryTransactions.CountAsync(x => x.OrderId == paidCancel.Id && x.Type == "Return") == 1
                    && !await db.WalletTransactions.AnyAsync() && (await db.Customers.FindAsync(owner))!.WalletBalance == 90000);
            }
            using (var response = await AdminSend(HttpMethod.Post, $"/api/admin/orders/{paidCancel.Id}/refunds/{cancelledRefund.Id}/approve", approveRequest, "zalo-paid-cancel-approve"))
                Check("Paid cancellation approval replay returns same settled refund", response.StatusCode == HttpStatusCode.OK
                    && (await response.Content.ReadFromJsonAsync<RefundDto>()) is { Status: "Succeeded" } replayRefund && replayRefund.Id == cancelledRefund.Id);
            clock.Reset();

            int otherProduct;
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var db = Db(scope);
                var food = new Product { ProductName = "Second refund fixture", Price = 12000, Stock = 10,
                    CategoryId = (await db.Products.FindAsync(product))!.CategoryId };
                db.Products.Add(food); await db.SaveChangesAsync(); otherProduct = food.ProductId;
            }
            using var partialResponse = await Send(body with { VoucherCode = null,
                Items = [new(product, 1), new(otherProduct, 1)] }, "zalo-partial-refunds");
            Check("Two-line ZaloPay order is created", partialResponse.StatusCode == HttpStatusCode.Created);
            var partial = (await partialResponse.Content.ReadFromJsonAsync<OrderDto>())!;
            await Succeed(partial.Id, "261120000000093");
            partial = await Read(partial.Id);
            var firstLine = partial.Items.Single(x => x.ProductId == product);
            var secondLine = partial.Items.Single(x => x.ProductId == otherProduct);
            using (var response = await AdminSend(HttpMethod.Post, $"/api/admin/orders/{partial.Id}/cancellations",
                new CancelOrderRequest { ItemIds = [firstLine.Id], Reason = "First line", ExpectedVersion = partial.Version }, "zalo-partial-cancel-first"))
                Check("First paid partial cancellation succeeds", response.StatusCode == HttpStatusCode.OK);
            var mixed = await Read(partial.Id);
            Check("Partial cancellation keeps other line and exact pending amount", mixed.Status == "Mixed"
                && mixed.Payment.RefundPendingAmount == 10000 && mixed.Items.Single(x => x.Id == secondLine.Id).Status == "Pending");
            clock.Now = clock.Now.AddSeconds(1);
            using (var response = await AdminSend(HttpMethod.Post, $"/api/admin/orders/{partial.Id}/cancellations",
                new CancelOrderRequest { ItemIds = [secondLine.Id], Reason = "Second line", ExpectedVersion = mixed.Version }, "zalo-partial-cancel-second"))
                Check("Second cancellation is not skipped while first refund Pending", response.StatusCode == HttpStatusCode.OK);
            RefundPageDto partialRefunds;
            using (var response = await AdminSend(HttpMethod.Get, $"/api/admin/orders/{partial.Id}/refunds", null, null))
            {
                Check("Partial refund list succeeds", response.StatusCode == HttpStatusCode.OK);
                partialRefunds = (await response.Content.ReadFromJsonAsync<RefundPageDto>())!;
            }
            var firstRefund = partialRefunds.Items.Single(x => x.SourceItems.Single().OrderDetailId == firstLine.Id);
            var secondRefund = partialRefunds.Items.Single(x => x.SourceItems.Single().OrderDetailId == secondLine.Id);
            Check("Two pending refunds have distinct immutable source and exact net amounts", partialRefunds.TotalCount == 2
                && firstRefund.Amount == 10000 && secondRefund.Amount == 12000 && firstRefund.Id != secondRefund.Id
                && (await Read(partial.Id)).Payment.RefundPendingAmount == 22000);
            var firstApproval = new OrderVersionRequest(firstRefund.OrderVersion);
            using (var response = await AdminSend(HttpMethod.Post, $"/api/admin/orders/{partial.Id}/refunds/{firstRefund.Id}/approve", firstApproval, "zalo-partial-approve-first"))
                Check("First partial refund approval succeeds", response.StatusCode == HttpStatusCode.OK);
            using (var response = await AdminSend(HttpMethod.Post, $"/api/admin/orders/{partial.Id}/refunds/{firstRefund.Id}/approve", firstApproval, "zalo-partial-approve-first"))
                Check("Approval replay selects correct older refund", response.StatusCode == HttpStatusCode.OK
                    && (await response.Content.ReadFromJsonAsync<RefundDto>())!.Id == firstRefund.Id);
            var partialSubmissions = refundGateway.Submissions;
            await ProcessRefund(firstRefund.Id);
            Check("Partial refund submits exactly its own amount", refundGateway.Submissions == partialSubmissions + 1 && refundGateway.LastAmount == 10000);
            refundGateway.QueryResult = new("Succeeded", "261120000000094", 1, 1);
            clock.Now = clock.Now.AddSeconds(31); await ProcessRefund(firstRefund.Id);
            Check("First partial refund leaves second amount Pending", (await Read(partial.Id)).Payment is
                { RefundedAmount: 10000, RefundPendingAmount: 12000 });
            var secondApproval = new OrderVersionRequest((await Read(partial.Id)).Version);
            using (var response = await AdminSend(HttpMethod.Post, $"/api/admin/orders/{partial.Id}/refunds/{secondRefund.Id}/approve", secondApproval, "zalo-partial-approve-second"))
                Check("Second partial refund approval succeeds", response.StatusCode == HttpStatusCode.OK);
            await ProcessRefund(secondRefund.Id);
            Check("Second partial refund submits distinct amount", refundGateway.Submissions == partialSubmissions + 2 && refundGateway.LastAmount == 12000);
            refundGateway.QueryResult = new("Succeeded", "261120000000095", 1, 1);
            clock.Now = clock.Now.AddSeconds(31); await ProcessRefund(secondRefund.Id); await ProcessRefund(secondRefund.Id);
            Check("Both partial refunds reconcile exactly once", (await Read(partial.Id)).Payment is
                { RefundedAmount: 22000, RefundPendingAmount: 0 } && refundGateway.Submissions == partialSubmissions + 2);
            clock.Reset();

            var legacy = await New("zalo-legacy-full-refund");
            await Succeed(legacy.Id, "261120000000096");
            using (var response = await AdminSend(HttpMethod.Post, $"/api/admin/orders/{legacy.Id}/cancellations",
                new CancelOrderRequest { Reason = "Legacy full cancellation", ExpectedVersion = (await Read(legacy.Id)).Version },
                "zalo-legacy-full-cancel"))
                Check("Legacy full refund fixture uses the paid cancellation route", response.StatusCode == HttpStatusCode.OK);
            int legacyRefundId;
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var db = Db(scope);
                var refund = await db.Payments.SingleAsync(x => x.OrderId == legacy.Id && x.Type == "Refund");
                Check("Full cancellation keeps the dev aggregate key",
                    refund.OperationKey == $"OrderRefund:{legacy.Id}:All" && refund.OrderDetailId is null);
                // Reproduce the row written by dev before the additive snapshot migration.
                refund.RefundSourceSnapshot = null;
                await db.SaveChangesAsync();
                legacyRefundId = refund.PaymentId;
            }
            var legacyApproval = new OrderVersionRequest((await Read(legacy.Id)).Version);
            using (var response = await AdminSend(HttpMethod.Post, $"/api/admin/orders/{legacy.Id}/refunds/{legacyRefundId}/approve",
                legacyApproval, "zalo-legacy-full-approve"))
                Check("Legacy full refund without snapshot can be approved from the cancelled source", response.StatusCode == HttpStatusCode.OK);
            var legacySubmissions = refundGateway.Submissions;
            await ProcessRefund(legacyRefundId);
            Check("Original dev aggregate refund reaches Refund exactly once", refundGateway.Submissions == legacySubmissions + 1
                && refundGateway.LastAmount == 10000 && refundGateway.LastOriginalId == "261120000000096");
            refundGateway.QueryResult = new("Succeeded", "261120000000097", 1, 1);
            clock.Now = clock.Now.AddSeconds(31);
            await ProcessRefund(legacyRefundId);
            await ProcessRefund(legacyRefundId);
            Check("QueryRefund settles the original dev aggregate once", (await Read(legacy.Id)).Payment is
                { RefundedAmount: 10000, RefundPendingAmount: 0 } && refundGateway.Submissions == legacySubmissions + 1);
            clock.Reset();

            var (preparedOrder, preparedRefund) = await CancelAndApprove("prepared-crash", "261120000000100");
            var beforeCrash = refundGateway.Submissions;
            failure.RefundDispatch = true;
            await ExpectFailure(() => ProcessRefund(preparedRefund));
            var preparedAttempt = await ReadAttempt(preparedRefund);
            Check("Crash after saving the prepared attempt leaves exactly one unsent ID",
                preparedAttempt.Status == "Created" && preparedAttempt.LastApi is null && refundGateway.Submissions == beforeCrash);
            await Task.WhenAll(ProcessRefund(preparedRefund), ProcessRefund(preparedRefund));
            var claimedAttempt = await ReadAttempt(preparedRefund);
            Check("Restart claims the prepared refund once and keeps its saved ID",
                claimedAttempt.Status == "Submitted" && claimedAttempt.RefundAttemptId == preparedAttempt.RefundAttemptId
                && refundGateway.LastRefundId == preparedAttempt.MerchantRefundId && refundGateway.Submissions == beforeCrash + 1);
            refundGateway.QueryResult = new("Succeeded", "261120000000101", 1, 1);
            clock.Now = clock.Now.AddSeconds(31);
            await ProcessRefund(preparedRefund);
            Check("Recovered dispatch settles once from QueryRefund", (await Read(preparedOrder)).Payment.RefundedAmount == 10000);
            clock.Reset();

            var (uncertainOrder, uncertainRefund) = await CancelAndApprove("claimed-crash", "261120000000102");
            beforeCrash = refundGateway.Submissions;
            refundGateway.BeforeSubmission = () => throw new InvalidOperationException("Injected checkout failure");
            try { await ExpectFailure(() => ProcessRefund(uncertainRefund)); }
            finally { refundGateway.BeforeSubmission = null; }
            var uncertainAttempt = await ReadAttempt(uncertainRefund);
            Check("Crash after dispatch claim but before HTTP leaves an uncertain submission",
                uncertainAttempt.Status == "Submitted" && refundGateway.Submissions == beforeCrash);
            refundGateway.QueryResult = new("NotFound", null, 2, -101);
            for (var poll = 0; poll < 2; poll++)
            {
                clock.Now = clock.Now.AddSeconds(31);
                await ProcessRefund(uncertainRefund);
            }
            var uncertainPath = $"/api/admin/orders/{uncertainOrder}/refunds/{uncertainRefund}";
            var uncertainVersion = (await Read(uncertainOrder)).Version;
            var replaceRequest = new RefundReplacementRequest { ExpectedVersion = uncertainVersion, Reason = "Recovery fixture" };
            using (var response = await AdminSend(HttpMethod.Post, uncertainPath + "/replacements", replaceRequest, "uncertain-replace-too-early"))
                Check("Repeated NotFound retains the reservation and blocks replacement",
                    response.StatusCode == HttpStatusCode.Conflict && refundGateway.Submissions == beforeCrash
                    && (await Read(uncertainOrder)).Payment.RefundPendingAmount == 10000
                    && refundGateway.LastQueryId == uncertainAttempt.MerchantRefundId);
            using (var response = await AdminSend(HttpMethod.Get, uncertainPath, null, null))
            {
                var detail = (await response.Content.ReadFromJsonAsync<RefundDto>())!;
                Check("Staff refund detail exposes the saved ID for provider reconciliation", detail.Reconciliation is { CanCloseAsNotExecuted: true }
                    && detail.Reconciliation.MerchantRefundId == uncertainAttempt.MerchantRefundId);
            }
            var resolution = new CloseUnexecutedRefundRequest(uncertainVersion, uncertainAttempt.RefundAttemptId,
                "SANDBOX-FIXTURE-102", false);
            var resolvePath = uncertainPath + "/reconciliation/not-executed";
            using (var response = await AdminSend(HttpMethod.Post, resolvePath, resolution, "uncertain-close-no-proof"))
                Check("Reconciliation requires an explicit provider closure confirmation", response.StatusCode == HttpStatusCode.BadRequest);
            resolution = resolution with { ProviderConfirmedNotExecuted = true };
            var queryStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var continueQuery = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            refundGateway.BeforeQuery = async () =>
            {
                queryStarted.SetResult();
                await continueQuery.Task.WaitAsync(TimeSpan.FromSeconds(10));
            };
            clock.Now = clock.Now.AddSeconds(31);
            var pendingQuery = ProcessRefund(uncertainRefund);
            try
            {
                await queryStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
                using var response = await AdminSend(HttpMethod.Post, resolvePath, resolution, "uncertain-close-during-query");
                Check("Manual closure cannot race an in-flight QueryRefund", response.StatusCode == HttpStatusCode.Conflict);
            }
            finally
            {
                continueQuery.SetResult();
                try { await pendingQuery; } finally { refundGateway.BeforeQuery = null; }
            }
            for (var replay = 0; replay < 2; replay++)
            {
                using var response = await AdminSend(HttpMethod.Post, resolvePath, resolution, "uncertain-close-confirmed");
                Check("Provider closure records an idempotent failed attempt", response.StatusCode == HttpStatusCode.OK
                    && (await response.Content.ReadFromJsonAsync<RefundDto>()) is { Status: "Failed", CanReplace: true });
            }
            await ProcessRefund(uncertainRefund);
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var db = Db(scope);
                Check("Closure records one audit reference and no refund money",
                    await db.AuditLogs.CountAsync(x => x.EntityId == uncertainRefund
                        && x.Action == "RefundReconciliation:ProviderConfirmedNotExecuted"
                        && x.ResponseJson!.Contains("SANDBOX-FIXTURE-102")) == 1
                    && (await ReadAttempt(uncertainRefund)).Status == "Failed"
                    && (await Read(uncertainOrder)).Payment is { RefundedAmount: 0, RefundPendingAmount: 0 }
                    && refundGateway.Submissions == beforeCrash);
            }
            using (var response = await AdminSend(HttpMethod.Post, uncertainPath + "/replacements",
                replaceRequest with { ExpectedVersion = (await Read(uncertainOrder)).Version }, "uncertain-replace-after-closure"))
                Check("Existing replacement flow opens one unapproved obligation after verified closure",
                    response.StatusCode == HttpStatusCode.OK
                    && (await response.Content.ReadFromJsonAsync<RefundDto>()) is { Status: "Pending", CanApprove: true }
                    && refundGateway.Submissions == beforeCrash);
            clock.Reset();

            var (staleOrder, staleRefund) = await CancelAndApprove("stale-dispatch", "261120000000103");
            var priorSubmissions = refundGateway.Submissions;
            dispatchPause.PaymentId = staleRefund;
            var staleDispatch = ProcessRefund(staleRefund);
            try
            {
                await dispatchPause.ClaimCommitted.Task.WaitAsync(TimeSpan.FromSeconds(10));
                var staleAttempt = await ReadAttempt(staleRefund);
                clock.Now = clock.Now.AddSeconds(31);
                await ProcessRefund(staleRefund);
                var stalePath = $"/api/admin/orders/{staleOrder}/refunds/{staleRefund}";
                using (var response = await AdminSend(HttpMethod.Post, stalePath + "/reconciliation/not-executed",
                    new CloseUnexecutedRefundRequest((await Read(staleOrder)).Version, staleAttempt.RefundAttemptId,
                        "SANDBOX-FIXTURE-103", true), "stale-close"))
                    Check("A claimed refund paused before dispatch can be closed with provider evidence", response.StatusCode == HttpStatusCode.OK);
                using var replacementResponse = await AdminSend(HttpMethod.Post, stalePath + "/replacements",
                    new RefundReplacementRequest { ExpectedVersion = (await Read(staleOrder)).Version, Reason = "Stale worker fixture" }, "stale-replace");
                replacementResponse.EnsureSuccessStatusCode();
                var replacement = (await replacementResponse.Content.ReadFromJsonAsync<RefundDto>())!;
                using var approveReplacement = await AdminSend(HttpMethod.Post,
                    $"/api/admin/orders/{staleOrder}/refunds/{replacement.Id}/approve",
                    new OrderVersionRequest(replacement.OrderVersion), "stale-approve-replacement");
                approveReplacement.EnsureSuccessStatusCode();
                await ProcessRefund(replacement.Id);
            }
            finally
            {
                dispatchPause.Resume.TrySetResult();
                await staleDispatch;
            }
            Check("Stale worker skips Refund after closure and only the replacement is sent",
                refundGateway.Submissions == priorSubmissions + 1
                && (await ReadAttempt(staleRefund)).Status == "Failed"
                && refundGateway.LastRefundId != (await ReadAttempt(staleRefund)).MerchantRefundId);
            clock.Reset();

            var (sendingOrder, sendingRefund) = await CancelAndApprove("locked-dispatch", "261120000000105");
            var sendEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var continueSend = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            refundGateway.BeforeSubmission = async () =>
            {
                sendEntered.TrySetResult();
                await continueSend.Task.WaitAsync(TimeSpan.FromSeconds(10));
            };
            var activeSend = ProcessRefund(sendingRefund);
            try
            {
                await sendEntered.Task.WaitAsync(TimeSpan.FromSeconds(10));
                clock.Now = clock.Now.AddSeconds(31);
                await ProcessRefund(sendingRefund);
                var sendingAttempt = await ReadAttempt(sendingRefund);
                using var response = await AdminSend(HttpMethod.Post,
                    $"/api/admin/orders/{sendingOrder}/refunds/{sendingRefund}/reconciliation/not-executed",
                    new CloseUnexecutedRefundRequest((await Read(sendingOrder)).Version, sendingAttempt.RefundAttemptId,
                        "SANDBOX-FIXTURE-105", true), "sending-close");
                Check("A concurrent NotFound cannot close a refund while another worker owns the dispatch lock",
                    sendingAttempt.Status == "NotFound" && response.StatusCode == HttpStatusCode.Conflict
                    && (await Read(sendingOrder)).Payment.RefundPendingAmount == 10000);
            }
            finally
            {
                continueSend.TrySetResult();
                try { await activeSend; } finally { refundGateway.BeforeSubmission = null; }
            }
            clock.Reset();

            using var unsupportedResponse = await Send(body with { VoucherCode = null,
                Items = [new(product, 1), new(otherProduct, 1)] }, "zalo-unsupported-partial");
            unsupportedResponse.EnsureSuccessStatusCode();
            var unsupported = (await unsupportedResponse.Content.ReadFromJsonAsync<OrderDto>())!;
            await Succeed(unsupported.Id, "261120000000104");
            using (var response = await AdminSend(HttpMethod.Post, $"/api/admin/orders/{unsupported.Id}/cancellations",
                new CancelOrderRequest { ItemIds = [unsupported.Items.Single(x => x.ProductId == product).Id],
                    Reason = "Provider partial refund limitation", ExpectedVersion = (await Read(unsupported.Id)).Version }, "unsupported-cancel"))
                response.EnsureSuccessStatusCode();
            var unsupportedPath = $"/api/admin/orders/{unsupported.Id}/refunds";
            using var unsupportedList = await AdminSend(HttpMethod.Get, unsupportedPath, null, null);
            var unsupportedRefund = (await unsupportedList.Content.ReadFromJsonAsync<RefundPageDto>())!.Items.Single();
            using (var response = await AdminSend(HttpMethod.Post, $"{unsupportedPath}/{unsupportedRefund.Id}/approve",
                new OrderVersionRequest(unsupportedRefund.OrderVersion), "unsupported-approve"))
                response.EnsureSuccessStatusCode();
            await ProcessRefund(unsupportedRefund.Id);
            refundGateway.QueryResult = new("Failed", null, 2, -32);
            clock.Now = clock.Now.AddSeconds(31);
            await ProcessRefund(unsupportedRefund.Id);
            using (var response = await AdminSend(HttpMethod.Post, $"{unsupportedPath}/{unsupportedRefund.Id}/replacements",
                new RefundReplacementRequest { ExpectedVersion = (await Read(unsupported.Id)).Version, Reason = "Unsupported partial replacement" }, "unsupported-replace"))
                Check("Provider -32 blocks a partial replacement with the contract 409",
                    response.StatusCode == HttpStatusCode.Conflict
                    && (await response.Content.ReadAsStringAsync()).Contains("RefundReplacementNotAllowed", StringComparison.Ordinal)
                    && (await ReadAttempt(unsupportedRefund.Id)).Status == "Failed");
            using (var response = await AdminSend(HttpMethod.Get, unsupportedPath, null, null))
                Check("Rejected partial replacement leaves only the original failed refund",
                    (await response.Content.ReadFromJsonAsync<RefundPageDto>())!.Items.Single() is { Status: "Failed", CanReplace: false });
            using (var response = await AdminSend(HttpMethod.Get, $"{unsupportedPath}/{unsupportedRefund.Id}", null, null))
                Check("Detail API does not offer replacement when ZaloPay disallows partial refund",
                    (await response.Content.ReadFromJsonAsync<RefundDto>()) is { Status: "Failed", CanReplace: false });
            using (var response = await AdminSend(HttpMethod.Post, $"/api/admin/orders/{unsupported.Id}/cancellations",
                new CancelOrderRequest { ItemIds = [unsupported.Items.Single(x => x.ProductId == otherProduct).Id],
                    Reason = "Second cancelled item", ExpectedVersion = (await Read(unsupported.Id)).Version }, "unsupported-cancel-sibling"))
                response.EnsureSuccessStatusCode();
            using var siblingList = await AdminSend(HttpMethod.Get, unsupportedPath, null, null);
            var pendingSibling = (await siblingList.Content.ReadFromJsonAsync<RefundPageDto>())!.Items.Single(x => x.Status == "Pending");
            using (var response = await AdminSend(HttpMethod.Post, $"{unsupportedPath}/{pendingSibling.Id}/approve",
                new OrderVersionRequest(pendingSibling.OrderVersion), "unsupported-approve-sibling"))
                response.EnsureSuccessStatusCode();
            var previousSubmissions = refundGateway.Submissions;
            await ProcessRefund(pendingSibling.Id);
            using (var response = await AdminSend(HttpMethod.Get, $"{unsupportedPath}/{pendingSibling.Id}", null, null))
                Check("A second partial refund of the same charge stays unresolved without another provider call",
                    (await response.Content.ReadFromJsonAsync<RefundDto>()) is { Status: "Failed", CanReplace: false }
                    && refundGateway.Submissions == previousSubmissions && (await Read(unsupported.Id)).Payment is
                        { RefundPendingAmount: 0, RefundUnresolvedAmount: 22000, RequiresReconciliation: true });
            clock.Reset();

            await using (var scope = app.Services.CreateAsyncScope())
            { var db = Db(scope); (await db.Products.FindAsync(product))!.Stock = 1; await db.SaveChangesAsync(); }
            var stockRace = await Task.WhenAll(Send(body with { VoucherCode = null }, "zalo-last-stock-a"), Send(body with { VoucherCode = null }, "zalo-last-stock-b"));
            try { Check("Concurrent ZaloPay checkouts reserve last stock once", stockRace.Count(x => x.StatusCode == HttpStatusCode.Created) == 1
                && stockRace.Count(x => x.StatusCode == HttpStatusCode.Conflict) == 1); }
            finally { foreach (var response in stockRace) response.Dispose(); }
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var waiter = await Db(scope).Employees.Where(x => x.Username == "waiter01").Select(x => x.EmployeeId).SingleAsync();
                try { await scope.ServiceProvider.GetRequiredService<OrderService>().CreateAsync(new("Staff", waiter), body, "waiter-zalo-denied"); throw new Exception("Waiter spent gateway"); }
                catch (UnauthorizedAccessException) { Check("Waiter cannot create ZaloPay bill", true); }
            }
            return checks;

            async Task<HttpResponseMessage> AdminSend(HttpMethod method, string url, object? data, string? key)
            {
                using var request = new HttpRequestMessage(method, url);
                if (data is not null) request.Content = JsonContent.Create(data);
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                if (key is not null) request.Headers.Add("Idempotency-Key", key);
                return await client.SendAsync(request);
            }
            async Task<HttpResponseMessage> Send<T>(T data, string key)
            {
                var request = new HttpRequestMessage(HttpMethod.Post, "/api/admin/orders") { Content = JsonContent.Create(data) };
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                request.Headers.Add("Idempotency-Key", key); return await client.SendAsync(request);
            }
            async Task<OrderDto> New(string key, string? voucher = null)
            {
                using var response = await Send(body with { VoucherCode = voucher }, key);
                if (response.StatusCode != HttpStatusCode.Created) throw new Exception(await response.Content.ReadAsStringAsync());
                return (await response.Content.ReadFromJsonAsync<OrderDto>())!;
            }
            async Task<OrderDto> Read(int id)
            { await using var scope = app.Services.CreateAsyncScope(); return await scope.ServiceProvider.GetRequiredService<OrderService>().GetAsync(actor, id); }
            async Task ProcessRefund(int id)
            { await using var scope = app.Services.CreateAsyncScope(); await scope.ServiceProvider.GetRequiredService<ZaloPayRefundProcessor>().ProcessAsync(id, default); }
            async Task Apply(int id)
            { await using var scope = app.Services.CreateAsyncScope(); await scope.ServiceProvider.GetRequiredService<IOrderZaloPaySettlement>().ApplyAsync(id, default); }
            async Task Succeed(int id, string providerId)
            {
                await using var scope = app.Services.CreateAsyncScope(); var db = Db(scope);
                var intent = await db.Set<ZaloPayIntent>().AsNoTracking().SingleAsync(x => x.OrderId == id);
                gateway.Set(intent.MerchantTransactionId, new("Succeeded", new GatewayReceipt(intent.ProviderAppId, providerId, intent.ExpectedAmountVnd, clock.Now), null));
                await scope.ServiceProvider.GetRequiredService<IZaloPayPaymentService>().SyncOwnAsync(owner, intent.IntentId, default);
            }
            async Task<int> Callback(int id, string providerId, bool setQuery = true)
            {
                var intent = await ReadIntent(id);
                if (setQuery)
                    gateway.Set(intent.MerchantTransactionId, new("Succeeded", new GatewayReceipt(intent.ProviderAppId, providerId, intent.ExpectedAmountVnd, clock.Now), null));
                var data = JsonSerializer.Serialize(new { app_id = intent.ProviderAppId, app_trans_id = intent.MerchantTransactionId,
                    app_user = "customer:" + owner, app_time = intent.CreatedAtUtc.ToUnixTimeMilliseconds(), amount = (long)intent.ExpectedAmountVnd,
                    zp_trans_id = long.Parse(providerId, System.Globalization.CultureInfo.InvariantCulture), server_time = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() });
                var mac = Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(GatewayChecksGateway.CallbackKey), Encoding.UTF8.GetBytes(data)));
                using var response = await client.PostAsJsonAsync("/api/payments/zalopay/callback", new { data, mac, type = 1 });
                return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("return_code").GetInt32();
            }
            async Task<ZaloPayIntent> ReadIntent(int orderId)
            {
                await using var scope = app.Services.CreateAsyncScope();
                return await Db(scope).Set<ZaloPayIntent>().AsNoTracking().SingleAsync(x => x.OrderId == orderId);
            }
            async Task<RefundAttempt> ReadAttempt(int refundId)
            {
                await using var scope = app.Services.CreateAsyncScope();
                return await Db(scope).RefundAttempts.AsNoTracking().SingleAsync(x => x.PaymentId == refundId);
            }
            async Task<(int OrderId, int RefundId)> CancelAndApprove(string key, string providerId)
            {
                var order = await New($"zalo-{key}");
                await Succeed(order.Id, providerId);
                using (var response = await AdminSend(HttpMethod.Post, $"/api/admin/orders/{order.Id}/cancellations",
                    new CancelOrderRequest { Reason = "Restart recovery fixture", ExpectedVersion = (await Read(order.Id)).Version }, $"cancel-{key}"))
                    response.EnsureSuccessStatusCode();
                var path = $"/api/admin/orders/{order.Id}/refunds";
                using var list = await AdminSend(HttpMethod.Get, path, null, null);
                var refund = (await list.Content.ReadFromJsonAsync<RefundPageDto>())!.Items.Single();
                using var approve = await AdminSend(HttpMethod.Post, $"{path}/{refund.Id}/approve",
                    new OrderVersionRequest(refund.OrderVersion), $"approve-{key}");
                approve.EnsureSuccessStatusCode();
                return (order.Id, refund.Id);
            }
            async Task Sync(ZaloPayIntent intent)
            {
                await using var scope = app.Services.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<IZaloPayPaymentService>().SyncOwnAsync(owner, intent.IntentId, default);
            }
            async Task StartCheckoutWorker(Func<Task<bool>> finished)
            {
                using var worker = new CyberManagement.API.Services.OrderCheckoutWorker(app.Services.GetRequiredService<IServiceScopeFactory>(),
                    Microsoft.Extensions.Logging.Abstractions.NullLogger<CyberManagement.API.Services.OrderCheckoutWorker>.Instance);
                await worker.StartAsync(default);
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                while (!await finished()) await Task.Delay(25, deadline.Token);
                await worker.StopAsync(deadline.Token);
            }
            async Task<bool> CannotConfirm(OrderDto item)
            {
                await using var scope = app.Services.CreateAsyncScope();
                var fresh = await Read(item.Id);
                try { await scope.ServiceProvider.GetRequiredService<OrderService>().ConfirmAsync(actor, item.Id, item.Items[0].Id, new(fresh.Version), "zalo-unpaid-confirm"); return false; }
                catch (CyberManagement.Application.Exceptions.OrderRuleException e) { return e.Code == "PaymentRequired"; }
            }
            async Task<string> Snapshot(int id)
            {
                await using var scope = app.Services.CreateAsyncScope(); var db = Db(scope);
                return JsonSerializer.Serialize(new { order = await Read(id), payments = await db.Payments.Where(x => x.OrderId == id).CountAsync(),
                    movements = await db.InventoryTransactions.Where(x => x.OrderId == id).CountAsync(), stock = (await db.Products.FindAsync(product))!.Stock,
                    audits = await db.AuditLogs.CountAsync(), history = await db.OrderStatusHistories.CountAsync() });
            }
        }
        finally { await app.StopAsync(); await fixture.CleanupAsync(); }
        void Check(string name, bool value) { if (!value) throw new Exception("FAIL: " + name); checks++; Console.WriteLine("PASS: " + name); }
    }
    private static ApplicationDbContext Db(AsyncServiceScope scope) => scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    private static async Task ExpectFailure(Func<Task> action)
    { try { await action(); } catch (InvalidOperationException e) when (e.Message == "Injected checkout failure") { return; } throw new Exception("Expected injected failure"); }
    private sealed class RefundFixtureGateway : IZaloPayRefundGateway
    {
        private int submissions;
        public int Submissions => Volatile.Read(ref submissions);
        public decimal LastAmount { get; private set; }
        public string? LastOriginalId { get; private set; }
        public string? LastRefundId { get; private set; }
        public string? LastQueryId { get; private set; }
        public Func<Task>? BeforeSubmission { get; set; }
        public Func<Task>? BeforeQuery { get; set; }
        public bool Enabled => true;
        public int AppId { get; set; } = 2553;
        public GatewayRefundResult QueryResult { get; set; } = new("NotFound", null, 2, -101);
        public async Task<GatewayRefundResult> RefundAsync(int appId, string merchantRefundId, string originalTransactionId, decimal amount, CancellationToken ct)
        {
            if (BeforeSubmission is { } before) await before();
            LastAmount = amount; LastOriginalId = originalTransactionId; LastRefundId = merchantRefundId;
            Interlocked.Increment(ref submissions);
            return new GatewayRefundResult("Unavailable");
        }
        public async Task<GatewayRefundResult> QueryRefundAsync(int appId, string merchantRefundId, CancellationToken ct)
        {
            LastQueryId = merchantRefundId;
            if (BeforeQuery is { } before) await before();
            return QueryResult;
        }
    }
    private sealed class CheckoutClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => Now;
        public void Reset() => Now = DateTimeOffset.UtcNow;
    }
    private sealed class RefundDispatchPause : DbTransactionInterceptor
    {
        public int PaymentId;
        public TaskCompletionSource ClaimCommitted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Resume { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override async Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData,
            CancellationToken cancellationToken = default)
        {
            if (PaymentId != 0 && eventData.Context!.ChangeTracker.Entries<RefundAttempt>()
                .Any(entry => entry.Entity.PaymentId == PaymentId && entry.Entity.Status == "Submitted")
                && ClaimCommitted.TrySetResult())
                await Resume.Task.WaitAsync(TimeSpan.FromSeconds(15), cancellationToken);
        }
    }
    private sealed class SettlementFailure : SaveChangesInterceptor
    {
        public bool Return, Audit, RefundDispatch;
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData data, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            var db = data.Context!;
            if (RefundDispatch && db.ChangeTracker.Entries<RefundAttempt>()
                .Any(x => x.State == EntityState.Modified && x.Entity.Status == "Submitted"))
            {
                RefundDispatch = false;
                throw new InvalidOperationException("Injected checkout failure");
            }
            if (Return && db.ChangeTracker.Entries<InventoryTransaction>().Any(x => x.State == EntityState.Added && x.Entity.Type == "Return")
                || Audit && db.ChangeTracker.Entries<AuditLog>().Any(x => x.State == EntityState.Added))
            { Return = false; Audit = false; throw new InvalidOperationException("Injected checkout failure"); }
            return ValueTask.FromResult(result);
        }
    }
    private sealed class CheckoutEvents : IRealtimePublisher
    {
        public ConcurrentQueue<RealtimeEvent> Messages { get; } = new();
        public Task PublishToPermissionAsync(string p, RealtimeEvent e, CancellationToken ct) { Messages.Enqueue(e); return Task.CompletedTask; }
        public Task PublishToAccountAsync(RealtimeAccountType t, int id, RealtimeEvent e, CancellationToken ct) { Messages.Enqueue(e); return Task.CompletedTask; }
        public Task PublishTournamentChangedAsync(RealtimeEvent e, CancellationToken ct) => Task.CompletedTask;
        public Task PublishInventoryChangedAsync(int productId, CancellationToken ct) => Task.CompletedTask;
        public Task PublishMenuChangedAsync(CancellationToken ct) => Task.CompletedTask;
    }
}
