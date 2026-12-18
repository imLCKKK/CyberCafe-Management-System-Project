using System.Text.Json;
using CyberManagement.API;
using CyberManagement.API.Controller;
using CyberManagement.Application;
using CyberManagement.Application.DTOs.Identity;
using CyberManagement.Application.Interfaces.Repositories;
using CyberManagement.Application.Interfaces.Services;
using CyberManagement.Application.Security;
using CyberManagement.Application.Wallets;
using CyberManagement.Domain.Entities;
using CyberManagement.Infrastructure.Persistance;
using CyberManagement.Infrastructure.Repositories;
using CyberManagement.Infrastructure.Security;
using CyberManagement.Infrastructure.TeamBalancing;
using CyberManagement.Infrastructure.Wallets;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

// Test assembly only: real HTTP, authentication, order use cases and a disposable SQL database.
// The browser check drives the real client and admin UI against this host and then reads SQL directly.
internal static class OrdersBrowserHost
{
    public const string CustomerPhone = "0900015001";
    public const string CustomerPassword = "Customer-check-password-2026!";
    public const string VoucherCode = "E2E10";

    public static async Task RunAsync()
    {
        var connection = Environment.GetEnvironmentVariable("AUTH_CHECKS_SQL_CONNECTION");
        if (string.IsNullOrWhiteSpace(connection))
            throw new InvalidOperationException("AUTH_CHECKS_SQL_CONNECTION is required; no InMemory fallback.");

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
            ["Authentication:Jwt:SigningKey"] = "checks-only-signing-key-that-is-at-least-32-bytes"
        });
        builder.Services.AddDbContext<ApplicationDbContext>((provider, options) =>
        {
            fixture.Configure(options);
            options.AddInterceptors(provider.GetRequiredService<SessionCommitEvents>());
        });
        builder.Services.AddApplicationServices();
        builder.Services.AddApiServices(builder.Configuration);
        builder.Services.AddScoped<IIdentityRepository, IdentityRepository>();
        builder.Services.AddScoped<ICustomerIdentityRepository, CustomerIdentityRepository>();
        builder.Services.AddScoped<ICustomerRepository, CustomerRepository>();
        builder.Services.AddScoped<ICounterTopUpRepository, CounterTopUpRepository>();
        builder.Services.AddScoped<IWalletLedgerWriter, WalletLedgerWriter>();
        builder.Services.AddScoped<SessionCommitEvents>();
        builder.Services.AddScoped<ISessionRepository, SessionRepository>();
        builder.Services.AddScoped<ISessionSettlement, SessionSettlement>();
        builder.Services.AddScoped<ICatalogRepository, CatalogRepository>();
        builder.Services.AddScoped<IRevenueQueries, RevenueQueries>();
        builder.Services.AddScoped<IInventoryQueries, InventoryQueries>();
        builder.Services.AddScoped<ITournamentRepository, TournamentRepository>();
        builder.Services.AddScoped<IVoucherRepository, VoucherRepository>();
        builder.Services.AddScoped<IPromotionUsageRepository, PromotionUsageRepository>();
        builder.Services.AddScoped<IVoucherUnitOfWork, VoucherUnitOfWork>();
        builder.Services.AddScoped<IInvoiceRepository, InvoiceRepository>();
        builder.Services.AddScoped<IOrderRepository, OrderRepository>();
        builder.Services.AddScoped<IInvoiceUnitOfWork, InvoiceUnitOfWork>();
        builder.Services.AddScoped<IInventoryRepository, InventoryRepository>();
        builder.Services.AddScoped<IInventoryMovementRepository, InventoryMovementRepository>();
        builder.Services.AddScoped<IInventoryUnitOfWork, InventoryUnitOfWork>();
        builder.Services.AddScoped<IComputerRepository, ComputerRepository>();
        builder.Services.AddScoped<ITeamPreviewRosterReader, TeamPreviewRosterReader>();
        builder.Services.AddScoped<IEmployeePasswordHasher, EmployeePasswordHasher>();
        builder.Services.AddScoped<ICustomerPasswordHasher, CustomerPasswordHasher>();
        builder.Services.AddControllers().AddApplicationPart(typeof(AuthController).Assembly);
        await using var app = builder.Build();

        try
        {
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                await fixture.InitializeAsync(database);
                var passwords = RolePermissionCatalog.Roles.ToDictionary(role => role.Name,
                    role => (string?)$"{role.Name}-check-password-2026!");
                await scope.ServiceProvider.GetRequiredService<IIdentitySeeder>()
                    .SeedAsync(new IdentitySeedOptions(true, passwords), CancellationToken.None);

                var category = new Category { CategoryName = "TEST_Orders", IsActive = true };
                // Two dishes keep the wheel weighted and give the 0/1 dish cases a reference.
                database.Products.AddRange(
                    new Product { ProductName = "TEST_Order_Dish_A", Category = category, Price = 28000, Stock = 12 },
                    new Product { ProductName = "TEST_Order_Dish_B", Category = category, Price = 32000, Stock = 3 });
                database.Promotions.Add(new Promotion
                {
                    Code = VoucherCode, PromoName = "E2E voucher", DiscountType = "Percent", DiscountValue = 10,
                    TotalUsageLimit = 20, PerCustomerUsageLimit = 5,
                    StartDate = DateTimeOffset.UtcNow.AddDays(-1), EndDate = DateTimeOffset.UtcNow.AddDays(30)
                });

                var hasher = scope.ServiceProvider.GetRequiredService<ICustomerPasswordHasher>();
                var customer = new Customer
                {
                    FullName = "TEST Order Customer", Phone = CustomerPhone, Status = "Active", WalletBalance = 500000
                };
                customer.PasswordHash = hasher.HashPassword(customer, CustomerPassword);
                database.Customers.Add(customer);
                var computer = new Computer
                {
                    ComputerName = "TEST Order PC", Status = "Occupied",
                    Room = new ComputerRoom { RoomName = "TEST Order room" },
                    ComputerType = new ComputerType { TypeName = "TEST Order type", PricePerHour = 20000 }
                };
                database.Computers.Add(computer);
                await database.SaveChangesAsync();
                database.GamingSessions.Add(new GamingSession
                {
                    Customer = customer, Computer = computer, StartTime = DateTime.UtcNow.AddMinutes(-5),
                    PricePerHourSnapshot = 20000, HourlyRateSnapshot = 20000, Status = "Active"
                });
                await database.SaveChangesAsync();
            }

            app.UseExceptionHandler();
            app.UseAuthentication();
            app.UseAuthorization();
            app.MapGet("/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous();
            app.MapControllers();

            // Independent SQL reads bypass the order use cases. These endpoints never exist in production.
            app.MapPost("/api/admin/__checks/orders-sql", async (ApplicationDbContext database, HttpContext context) =>
            {
                var request = await context.Request.ReadFromJsonAsync<SqlRequest>();
                if (request?.Query == "snapshot")
                {
                    var customer = await database.Customers.AsNoTracking().OrderBy(row => row.CustomerId).FirstAsync();
                    return Results.Ok(new
                    {
                        orders = await database.Orders.CountAsync(),
                        // Session fees and order money are counted apart: a wallet order writes
                        // one session-fee entry and one order entry, a cash order writes neither.
                        sessionLedger = await database.WalletTransactions.CountAsync(row => row.SourceType == "SessionCharge"),
                        orderLedger = await database.WalletTransactions.CountAsync(row => row.SourceType == "Order"),
                        sessionPayments = await database.Payments.CountAsync(row => row.SessionChargeId != null),
                        orderPayments = await database.Payments.CountAsync(row => row.OrderId != null),
                        movements = await database.InventoryTransactions.CountAsync(row => row.OrderId != null),
                        voucherUsages = await database.PromotionUsages.CountAsync(),
                        stock = await database.Products.AsNoTracking().OrderBy(row => row.ProductId)
                            .Select(row => new { row.ProductId, row.Stock, row.ProductName }).ToListAsync(),
                        walletBalance = customer.WalletBalance,
                        discountAmount = await database.Orders.SumAsync(row => row.DiscountAmount),
                        sessionFee = await database.SessionCharges.SumAsync(row => row.Amount),
                        orderRows = await database.Orders.AsNoTracking().OrderBy(row => row.OrderId).Select(row => new
                        {
                            row.OrderId, row.CustomerId, row.Status, row.PaymentMethod, row.TotalAmount,
                            row.DiscountAmount, row.VoucherCodeSnapshot
                        }).ToListAsync()
                    });
                }
                return Results.BadRequest(new { detail = "Unsupported SQL check query." });
            }).RequireAuthorization(policy => policy.RequireRole("Admin"));

            await app.StartAsync();
            Console.WriteLine(JsonSerializer.Serialize(new { type = "ready", url = app.Urls.Single() }));
            await Console.In.ReadLineAsync();
        }
        finally
        {
            try { await app.StopAsync(); }
            finally { await fixture.CleanupAsync(); }
        }
    }

    private sealed record SqlRequest(string? Query);
}
