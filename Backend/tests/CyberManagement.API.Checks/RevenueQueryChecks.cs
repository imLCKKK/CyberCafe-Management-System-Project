using System.Reflection;
using CyberManagement.Application.DTOs.Realtime;
using CyberManagement.Application.Interfaces.Repositories;
using CyberManagement.Application.Interfaces.Services;
using CyberManagement.Domain.Entities;
using CyberManagement.Infrastructure.Persistance;
using CyberManagement.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using CyberManagement.Infrastructure;


internal static class RevenueQueryChecks
{
    // Kiểm tra phần đọc dữ liệu và DI; không thay kiểm thử khóa/transaction SQL.
    public static async Task<int> RunAsync()
    {
        var from = new DateTimeOffset(2026, 11, 16, 0, 0, 0, TimeSpan.FromHours(7));
        var to = from.AddDays(1);
        var failures = new List<string>();
        await Check("Historical composite refund remains available for invoice reconciliation", async db =>
        {
            AddOrder(db);
            AddInvoice(db);
            AddDebit(db, "Order", "11");
            AddRefund(db, "11:111", from.AddDays(-1));
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            var data = await Read(db);
            Require(data.WalletTransactions.Any(x => x.TransactionId == 102), "Missing historical OrderRefund with SourceId 11:111");
            Require(data.WalletTransactions.Any(x => x.TransactionId == 101), "Missing original debit");
            Require(data.Orders.Single().OrderId == 11, "Missing invoice order");
        });
        await Check("Composite refund finds source when original debit has legacy metadata", async db =>
        {
            AddOrder(db);
            AddDebit(db, null, null);
            AddRefund(db, "11:111", from.AddHours(1));
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            var data = await Read(db);
            Require(data.Orders.Any(x => x.OrderId == 11), "Composite refund did not resolve source order");
            Require(data.WalletTransactions.Count == 2, "Refund and original debit must remain available");
        });
        await Check("Mismatched composite source does not attach another order", async db =>
        {
            AddOrder(db);
            db.Orders.Add(new Order { OrderId=12, CustomerId=1, OrderTime=from.AddDays(-3).UtcDateTime });
            AddDebit(db, null, null);
            AddRefund(db, "12:111", from.AddHours(1));
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            var data = await Read(db);
            Require(data.Orders.Count == 0, "Mismatched order/detail pair must not resolve a source");
            Require(data.WalletTransactions.Count == 2, "Keep unresolved money for the service to flag");
        });
        await Check("Payment wallet link and refund original payment survive date filtering", async db =>
        {
            AddOrder(db); AddInvoice(db); AddDebit(db, null, null);
            db.Payments.AddRange(
                new Payment { PaymentId=201, OrderId=11, Method="Wallet", Type="Payment", Status="Succeeded", Amount=100, OperationKey="original", WalletTransactionId=101, CreatedAt=from.AddDays(-2), PaymentTime=from.AddDays(-2) },
                new Payment { PaymentId=202, OrderId=11, Method="Wallet", Type="Refund", Status="Pending", Amount=20, OperationKey="refund", RefundOfPaymentId=201, CreatedAt=from.AddHours(1) });
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            var data = await Read(db);
            Require(data.Payments.Select(x => x.PaymentId).SequenceEqual(new[] {201,202}), "Keep original payment outside period");
            Require(data.WalletTransactions.Single().TransactionId == 101, "Keep ledger through Payment.WalletTransactionId");
        });
        await Check("OriginalDebitId keeps refunds with unresolved legacy source", async db =>
        {
            AddOrder(db); AddInvoice(db); AddDebit(db, "Order", "11");
            AddRefund(db, "legacy-line", from.AddDays(-1));
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            var data = await Read(db);
            Require(data.WalletTransactions.Any(x => x.TransactionId == 102), "Keep refund through its original debit even when source text is invalid");
        });
        await Check("Promotion usage includes promotion code for voucher snapshot reconciliation", async db =>
        {
            AddOrder(db); AddInvoice(db);
            db.Promotions.Add(new Promotion { PromotionId=5, Code="SAVE10", PromoName="Save 10", DiscountType="Fixed", DiscountValue=10, StartDate=from.AddDays(-5), EndDate=from.AddDays(5) });
            db.PromotionUsages.Add(new PromotionUsage { PromotionUsageId=301, PromotionId=5, OrderId=11, CustomerId=1, UsedAt=from.AddDays(-3) });
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            var data = await Read(db);
            Require(data.PromotionUsages.Single().Promotion?.Code == "SAVE10", "Load Promotion navigation on PromotionUsage");
        });
        await Check("Single-id OrderDetail refund from OrderCancellations is loaded for order period", async db =>
        {
            AddOrder(db); AddInvoice(db);
            db.WalletTransactions.Add(new WalletTransaction
            {
                TransactionId=105, CustomerId=1, Type="OrderRefund", Kind="Refund", SourceType="OrderDetail",
                SourceId="111", Amount=20, CreatedAt=from.AddDays(-1).UtcDateTime
            });
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            var data = await Read(db);
            Require(data.WalletTransactions.Any(x => x.TransactionId == 105), "Load single-id OrderDetail wallet refund");
        });
        await Check("Operational read set counts sessions, pending cash, stock movements and computers", async db =>
        {
            var room = new ComputerRoom { RoomId=1, RoomName="R1", Floor=1 };
            var type = new ComputerType { ComputerTypeId=1, TypeName="VIP", PricePerHour=20000 };
            var pc1 = new Computer { ComputerId=1, ComputerName="PC1", RoomId=1, ComputerTypeId=1, Status="Occupied", Room=room, ComputerType=type };
            var pc2 = new Computer { ComputerId=2, ComputerName="PC2", RoomId=1, ComputerTypeId=1, Status="Available", Room=room, ComputerType=type };
            db.AddRange(room, type, pc1, pc2);
            db.GamingSessions.Add(new GamingSession { GamingSessionId=1, CustomerId=1, ComputerId=1, StartTime=from.AddHours(2).UtcDateTime, Status="Active" });
            db.Orders.Add(new Order
            {
                OrderId=20, CustomerId=1, PaymentMethod="Cash", Status="Pending", OrderTime=from.AddHours(1).UtcDateTime, TotalAmount=45000,
                Details=[
                    new OrderDetail { OrderDetailId=201, OrderId=20, ProductId=1, Quantity=1, UnitPrice=50000, DiscountAmount=5000, ProductNameSnapshot="Combo", Status="Pending" },
                    new OrderDetail { OrderDetailId=202, OrderId=20, ProductId=2, Quantity=1, UnitPrice=10000, DiscountAmount=0, ProductNameSnapshot="Hủy", Status="Cancelled" }
                ]
            });
            db.StockReceipts.Add(new StockReceipt { ReceiptId=1, SupplierId=1, EmployeeId=1, ReceiptDate=from.AddHours(3).UtcDateTime, TotalAmount=120000 });
            db.InventoryTransactions.AddRange(
                new InventoryTransaction { InvTransId=1, ProductId=1, Type="Receive", Quantity=10, ReferenceType="Manual", Reason="Nhập", Before=0, After=10, CreatedAt=from.AddHours(1) },
                new InventoryTransaction { InvTransId=2, ProductId=1, Type="Adjust", Quantity=-2, ReferenceType="Manual", Reason="Hao hụt", Before=10, After=8, CreatedAt=from.AddHours(2) },
                new InventoryTransaction { InvTransId=3, ProductId=1, OrderId=20, OrderDetailId=201, Type="Sale", Quantity=-3, ReferenceType="Order", Reason="Bán", Before=8, After=5, CreatedAt=from.AddHours(3) },
                new InventoryTransaction { InvTransId=4, ProductId=1, OrderId=20, OrderDetailId=202, Type="Return", Quantity=1, ReferenceType="Order", Reason="Hoàn", Before=5, After=6, CreatedAt=from.AddHours(4) });
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            var data = await Read(db);
            var op = data.Operational ?? throw new InvalidOperationException("Operational summary must be populated");
            Require(op.SessionsStartedCount == 1 && op.PendingCashAmount == 45000 && op.StockReceiptTotalAmount == 120000
                && op.StockReceiveUnits == 10 && op.StockAdjustNetUnits == -2 && op.StockSaleUnits == 3 && op.StockReturnUnits == 1
                && op.OccupiedComputersCount == 1 && op.TotalComputersCount == 2,
                "Operational counts must match SQL rows");
        });
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IRealtimePublisher, NoOpRealtimePublisher>();
        services.AddInfrastructureServices(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>
        {
            ["ConnectionStrings:DefaultConnection"] = "Server=localhost;Database=RevenueDiOnly;Integrated Security=True;TrustServerCertificate=True"
        }).Build());
        using (var provider = services.BuildServiceProvider())
        using (var first = provider.CreateScope())
        using (var second = provider.CreateScope())
        {
            var firstQuery = first.ServiceProvider.GetService<IRevenueQueries>();
            var sameQuery = first.ServiceProvider.GetService<IRevenueQueries>();
            var otherQuery = second.ServiceProvider.GetService<IRevenueQueries>();
            if (firstQuery is not RevenueQueries || !ReferenceEquals(firstQuery,sameQuery) || ReferenceEquals(firstQuery,otherQuery))
            {
                failures.Add("Scoped DI registration"); Console.WriteLine("FAIL Scoped DI registration for IRevenueQueries");
            }
            else Console.WriteLine("PASS Scoped DI registration for IRevenueQueries");
        }
        Console.WriteLine($"{9-failures.Count}/9 InMemory read-data checks passed; SQL locks/transactions not exercised.");
        if (failures.Count > 0) throw new InvalidOperationException(string.Join("; ", failures));
        return 9;

        async Task Check(string name, Func<ApplicationDbContext,Task> test)
        {
            await using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
            db.Customers.Add(new Customer { CustomerId=1, FullName="Test", Phone="0900000000" });
            try { await test(db); Console.WriteLine("PASS " + name); }
            catch(Exception ex) { failures.Add(name); Console.WriteLine("FAIL " + name + ": " + ex.Message); }
        }
        void AddOrder(ApplicationDbContext db)
        {
            db.Orders.Add(new Order { OrderId=11, CustomerId=1, OrderTime=from.AddDays(-3).UtcDateTime });
            db.OrderDetails.Add(new OrderDetail { OrderDetailId=111, OrderId=11, ProductId=1, Quantity=1, UnitPrice=100, ProductNameSnapshot="Test" });
        }
        void AddInvoice(ApplicationDbContext db)
        {
            db.Invoices.Add(new Invoice { InvoiceId=1, CustomerId=1, InvoiceDate=from.AddHours(2).UtcDateTime });
            db.InvoiceOrders.Add(new InvoiceOrder { InvoiceId=1, OrderId=11 });
        }
        void AddDebit(ApplicationDbContext db, string? sourceType, string? sourceId) => db.WalletTransactions.Add(new WalletTransaction
        {
            TransactionId=101, CustomerId=1, Type="OrderPayment", Kind=sourceType is null ? null : "Debit",
            SourceType=sourceType, SourceId=sourceId, Amount=-100, CreatedAt=from.AddDays(-3).UtcDateTime
        });
        void AddRefund(ApplicationDbContext db, string sourceId, DateTimeOffset time) => db.WalletTransactions.Add(new WalletTransaction
        {
            TransactionId=102, CustomerId=1, Type="OrderRefund", Kind="Refund", SourceType="OrderDetail", SourceId=sourceId,
            Amount=20, OriginalDebitId=101, CreatedAt=time.UtcDateTime
        });
        async Task<RevenueReadSet> Read(ApplicationDbContext db)
        {
            var method=typeof(RevenueQueries).GetMethod("ReadDataAsync", BindingFlags.NonPublic | BindingFlags.Instance)!;
            return await (Task<RevenueReadSet>)method.Invoke(new RevenueQueries(db), new object[] { new[]{1}, from, to, CancellationToken.None })!;
        }
        static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }

    private sealed class NoOpRealtimePublisher : IRealtimePublisher
    {
        public Task PublishToPermissionAsync(string permission, RealtimeEvent message, CancellationToken ct) => Task.CompletedTask;
        public Task PublishToAccountAsync(RealtimeAccountType type, int id, RealtimeEvent message, CancellationToken ct) => Task.CompletedTask;
        public Task PublishTournamentChangedAsync(RealtimeEvent message, CancellationToken ct) => Task.CompletedTask;
        public Task PublishInventoryChangedAsync(int productId, CancellationToken ct) => Task.CompletedTask;
        public Task PublishMenuChangedAsync(CancellationToken ct) => Task.CompletedTask;
    }
}
