using System.Text.Json;
using CyberManagement.API;
using CyberManagement.API.Controller;
using CyberManagement.Application;
using CyberManagement.Application.DTOs.Identity;
using CyberManagement.Application.Interfaces.Repositories;
using CyberManagement.Application.Interfaces.Services;
using CyberManagement.Application.Security;
using CyberManagement.Domain.Entities;
using CyberManagement.Infrastructure.Persistance;
using CyberManagement.Infrastructure.Repositories;
using CyberManagement.Application.Wallets;
using CyberManagement.Infrastructure.Wallets;
using CyberManagement.Infrastructure.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

// Test assembly only. Real HTTP/JWT/repositories/SQL, with a disposable database.
internal static class ComputerBrowserHost
{
    public static async Task RunAsync(bool catalog = false)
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
        builder.Logging.AddConsole().SetMinimumLevel(LogLevel.Warning);
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Authentication:Jwt:SigningKey"] = "checks-only-signing-key-that-is-at-least-32-bytes"
        });
        builder.Services.AddDbContext<ApplicationDbContext>(fixture.Configure);
        builder.Services.AddApplicationServices();
        builder.Services.AddApiServices(builder.Configuration);
        builder.Services.AddScoped<IIdentityRepository, IdentityRepository>();
        builder.Services.AddScoped<ICustomerIdentityRepository, CustomerIdentityRepository>();
        builder.Services.AddScoped<ICustomerRepository, CustomerRepository>();
        builder.Services.AddScoped<ITournamentRepository, TournamentRepository>();
        builder.Services.AddScoped<ICounterTopUpRepository, CounterTopUpRepository>();
        builder.Services.AddScoped<IWalletLedgerWriter, WalletLedgerWriter>();
        builder.Services.AddScoped<ISessionSettlement, SessionSettlement>();
        builder.Services.AddScoped<IComputerRepository, ComputerRepository>();
        builder.Services.AddScoped<SessionCommitEvents>();
        builder.Services.AddScoped<ISessionRepository, SessionRepository>();
        builder.Services.AddScoped<ICatalogRepository, CatalogRepository>();
        builder.Services.AddScoped<IRevenueQueries, RevenueQueries>();
        builder.Services.AddScoped<ITournamentRepository, TournamentRepository>();
        builder.Services.AddScoped<IInventoryQueries, InventoryQueries>();
        builder.Services.AddScoped<IVoucherRepository, VoucherRepository>();
        builder.Services.AddScoped<IPromotionUsageRepository, PromotionUsageRepository>();
        builder.Services.AddScoped<IVoucherUnitOfWork, VoucherUnitOfWork>();
        builder.Services.AddScoped<IInvoiceRepository, InvoiceRepository>();
        builder.Services.AddScoped<IOrderRepository, OrderRepository>();
        builder.Services.AddScoped<IInvoiceUnitOfWork, InvoiceUnitOfWork>();
        builder.Services.AddScoped<IInventoryRepository, InventoryRepository>();
        builder.Services.AddScoped<IInventoryMovementRepository, InventoryMovementRepository>();
        builder.Services.AddScoped<IInventoryUnitOfWork, InventoryUnitOfWork>();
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
                database.Computers.Add(new Computer
                {
                    ComputerName = "SQL-PC-01", Status = "Available",
                    Room = new ComputerRoom { RoomName = "SQL room", Floor = 1 },
                    ComputerType = new ComputerType { TypeName = "SQL type", PricePerHour = 12345 }
                });
                await database.SaveChangesAsync();
                if (catalog)
                {
                    var category = new Category { CategoryName = "TEST_Catalog", IsActive = true };
                    database.Products.AddRange(
                        new Product { ProductName = "TEST_Menu_Stocked", Category = category, Price = 30000, Stock = 7, ImageUrl = "/food/com-ga-xoi-mo-v1.640.jpg" },
                        new Product { ProductName = "TEST_Menu_Empty", Category = category, Price = 10000, Stock = 0 },
                        new Product { ProductName = "TEST_Menu_Inactive", Category = category, Price = 20000, Stock = 9, IsActive = false },
                        new Product { ProductName = "TEST_Category_Inactive", Category = new Category { CategoryName = "TEST_Hidden", IsActive = false }, Price = 20000, Stock = 9 });
                    var customer = new Customer { FullName = "Catalog Customer", Phone = "0900000010", Status = "Active" };
                    customer.PasswordHash = scope.ServiceProvider.GetRequiredService<ICustomerPasswordHasher>()
                        .HashPassword(customer, "Catalog-check-password-2026!");
                    database.Customers.Add(customer);
                    await database.SaveChangesAsync();
                }
            }
            app.UseExceptionHandler();
            app.UseAuthentication();
            app.UseAuthorization();
            app.MapControllers();
            // Independent SQL read in a fresh request scope, bypassing the computer service.
            // This endpoint is never mapped by the production API.
            app.MapGet("/api/admin/__checks/computers-sql", async (ApplicationDbContext database) =>
                Results.Ok(await database.Computers.FromSqlRaw("SELECT * FROM Computers")
                    .AsNoTracking().OrderBy(row => row.ComputerId)
                    .Select(row => new { row.ComputerId, row.ComputerName, row.Status, row.RoomId, row.ComputerTypeId })
                    .ToListAsync()))
                .RequireAuthorization(policy => policy.RequireRole("Admin"));
            app.MapGet("/api/admin/__checks/employees-sql", async (ApplicationDbContext database) =>
                Results.Ok(new
                {
                    employees = await database.Employees.AsNoTracking().OrderBy(row => row.EmployeeId)
                        .Select(row => new
                        {
                            row.EmployeeId, row.Username, row.FullName, row.Phone, row.RoleId,
                            row.Role.RoleName, row.IsActive, row.Version
                        }).ToListAsync(),
                    audits = await database.AuditLogs.AsNoTracking().Where(row => row.EntityType == "Employee")
                        .OrderBy(row => row.LogId)
                        .Select(row => new { row.EmployeeId, row.EntityId, row.Action, row.CreatedAt }).ToListAsync()
                }))
                .RequireAuthorization(policy => policy.RequireRole("Admin"));
            await app.StartAsync();
            Console.WriteLine(JsonSerializer.Serialize(new { type = "ready", url = app.Urls.Single() }));
            // Parent closes stdin on success or failure; cleanup owns only the generated DB.
            await Console.In.ReadLineAsync();
        }
        finally
        {
            try { await app.StopAsync(); }
            finally { await fixture.CleanupAsync(); }
        }
    }
}
