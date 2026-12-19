using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using System.Threading.Channels;
using CyberManagement.API;
using CyberManagement.API.Controller;
using CyberManagement.API.Realtime;
using CyberManagement.Application;
using CyberManagement.Application.DTOs.Identity;
using CyberManagement.Application.DTOs.Realtime;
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
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

// Test assembly only: real Kestrel/SQL/Hub, isolated database, no production test endpoints.
internal static class RealtimeIntegrationHost
{
    public static async Task RunAsync(bool teamDemo = false, bool mlDemo = false)
    {
        var serverConnection = Environment.GetEnvironmentVariable("AUTH_CHECKS_SQL_CONNECTION");
        if (string.IsNullOrWhiteSpace(serverConnection))
            throw new InvalidOperationException("AUTH_CHECKS_SQL_CONNECTION is required for the isolated realtime SQL host.");
        var fixture = new AuthCheckDatabase(serverConnection);
        var commands = Channel.CreateUnbounded<string>();
        var listenUrl = Environment.GetEnvironmentVariable("REALTIME_CHECKS_URL")
            ?? (mlDemo ? "http://127.0.0.1:5098" : "http://127.0.0.1:0");
        if (mlDemo && (!Uri.TryCreate(listenUrl, UriKind.Absolute, out var address)
            || address.Scheme != Uri.UriSchemeHttp || !IPAddress.TryParse(address.Host, out var ip)
            || !IPAddress.IsLoopback(ip)))
            throw new InvalidOperationException("The fixture ML demo only accepts a loopback HTTP address.");
        WebApplication? app = null;
        var firstStart = true;
        ConsoleCancelEventHandler cancel = (_, args) => { args.Cancel = true; commands.Writer.TryWrite("stop"); };
        Console.CancelKeyPress += cancel;
        _ = Task.Run(async () =>
        {
            while (await Console.In.ReadLineAsync() is { } command)
                commands.Writer.TryWrite(command.Trim());
            if (!mlDemo) commands.Writer.TryWrite("stop");
        });
        try
        {
            while (true)
            {
                var builder = WebApplication.CreateBuilder(new WebApplicationOptions
                {
                    EnvironmentName = "Development",
                    ApplicationName = typeof(CyberManagement.API.Program).Assembly.FullName
                });
                builder.WebHost.UseUrls(listenUrl);
                builder.Logging.ClearProviders();
                builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Authentication:Jwt:SigningKey"] = "checks-only-signing-key-that-is-at-least-32-bytes"
                });
                builder.Services.Configure<HostOptions>(options => options.ShutdownTimeout = TimeSpan.FromSeconds(2));
                builder.Services.AddDbContext<ApplicationDbContext>((provider, options) =>
                {
                    fixture.Configure(options);
                    options.AddInterceptors(provider.GetRequiredService<SessionCommitEvents>());
                });
                builder.Services.AddApplicationServices();
                builder.Services.AddApiServices(builder.Configuration);
                if (mlDemo) builder.Services.AddSingleton<ITeamBalanceScorer, PreviewFixtureScorer>();
                var hubConnections = new HubConnections();
                builder.Services.AddSignalR(options => options.AddFilter(hubConnections));
                builder.Services.AddScoped<IIdentityRepository, IdentityRepository>();
                builder.Services.AddScoped<ICustomerIdentityRepository, CustomerIdentityRepository>();
                builder.Services.AddScoped<ICustomerRepository, CustomerRepository>();
                builder.Services.AddScoped<ITournamentRepository, TournamentRepository>();
                builder.Services.AddScoped<ITeamPreviewRosterReader, CyberManagement.Infrastructure.TeamBalancing.TeamPreviewRosterReader>();
                builder.Services.AddScoped<ICounterTopUpRepository, CounterTopUpRepository>();
                builder.Services.AddScoped<IWalletLedgerWriter, WalletLedgerWriter>();
                builder.Services.AddScoped<ISessionSettlement, SessionSettlement>();
                builder.Services.AddScoped<IComputerRepository, ComputerRepository>();
                builder.Services.AddScoped<SessionCommitEvents>();
                builder.Services.AddScoped<ISessionRepository, SessionRepository>();
                builder.Services.AddScoped<ICatalogRepository, CatalogRepository>();
                builder.Services.AddScoped<IRevenueQueries, RevenueQueries>();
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
                app = builder.Build();
                if (firstStart)
                {
                    await using var scope = app.Services.CreateAsyncScope();
                    var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                    await fixture.InitializeAsync(database);
                    var passwords = RolePermissionCatalog.Roles.ToDictionary(role => role.Name,
                        role => (string?)$"{role.Name}-check-password-2026!");
                    await scope.ServiceProvider.GetRequiredService<IIdentitySeeder>()
                        .SeedAsync(new IdentitySeedOptions(true, passwords), CancellationToken.None);
                    if (mlDemo)
                    {
                        var (tournament, _) = await TeamPreviewChecks.SeedAsync(database);
                        tournament.TournamentName = "DEMO ML - SYNTHETIC DATA ONLY";
                        await database.SaveChangesAsync();
                    }
                    else if (teamDemo) await TeamPreviewChecks.SeedAsync(database);
                    else
                    {
                        GameRank? rank = null;
                        for (var round = 1; round <= 10; round++)
                        {
                            var (_, registrations) = await TeamPreviewChecks.SeedAsync(database, round, rank);
                            rank ??= registrations[0].Rank;
                        }
                    }
                    var customer = new Customer { FullName = "Realtime check customer", Phone = "0900000010", Status = "Active" };
                    var observer = new Customer { FullName = "Realtime check observer", Phone = "0900000011", Status = "Active" };
                    var hasher = scope.ServiceProvider.GetRequiredService<ICustomerPasswordHasher>();
                    foreach (var account in new[] { customer, observer })
                        account.PasswordHash = hasher.HashPassword(account, "Customer-check-password-2026!");
                    var room = new ComputerRoom { RoomName = "Realtime check room", Floor = 1 };
                    var type = new ComputerType { TypeName = "Realtime check type", PricePerHour = 10000 };
                    var category = new Category { CategoryName = "LAN check menu" };
                    database.AddRange(customer, observer, room, type,
                        new Product { ProductName = "LAN check food", Category = category, Price = 10000 },
                        new Game { GameName = "LAN check game", TeamSize = 5 }, new Computer
                    {
                        ComputerName = "LAN-PC-01", Room = room, ComputerType = type, Status = "Available"
                    });
                    await database.SaveChangesAsync();
                }

                var instanceId = Guid.NewGuid();
                app.UseExceptionHandler();
                app.UseAuthentication();
                app.UseAuthorization();
                app.MapGet("/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous();
                app.MapControllers();
                app.MapHub<RealtimeHub>(RealtimeHub.Endpoint, options => options.CloseOnAuthenticationExpiration = true);
                app.MapGet("/api/admin/__checks/instance", () => Results.Ok(new { instanceId }))
                    .RequireAuthorization(policy => policy.RequireRole("Admin"));
                app.MapGet("/api/admin/__checks/connections/{employeeId:int}", (int employeeId) => Results.Ok(
                    hubConnections.ForEmployee(employeeId))).RequireAuthorization(policy => policy.RequireRole("Admin"));
                foreach (var command in new[] { "restart", "stop" })
                {
                    var requestedCommand = command;
                    app.MapPost($"/api/admin/__checks/{command}", (HttpContext context) =>
                    {
                        context.Response.OnCompleted(() =>
                        {
                            commands.Writer.TryWrite(requestedCommand);
                            return Task.CompletedTask;
                        });
                        return Results.Accepted();
                    }).RequireAuthorization(policy => policy.RequireRole("Admin"));
                }
                app.MapPost("/api/admin/__checks/customer-barrier", async (IRealtimePublisher publisher,
                    ApplicationDbContext database) =>
                {
                    var message = new RealtimeEvent(Guid.NewGuid(), "CheckBarrier", 0, DateTimeOffset.UtcNow);
                    var observers = await database.Customers.AsNoTracking().Where(account => account.Phone == "0900000010"
                        || account.Phone == "0900000011").Select(account => account.CustomerId).ToArrayAsync();
                    foreach (var id in observers)
                        await publisher.PublishToAccountAsync(RealtimeAccountType.Customer, id, message, CancellationToken.None);
                    await publisher.PublishToPermissionAsync("computer.view", message, CancellationToken.None);
                    return Results.Ok(new { message.EventId });
                }).RequireAuthorization(policy => policy.RequireRole("Admin"));

                await app.StartAsync();
                listenUrl = app.Urls.Single();
                Console.WriteLine(JsonSerializer.Serialize(new { type = firstStart ? "ready" : "restarted", url = listenUrl, instanceId }));
                firstStart = false;
                string instruction;
                do { instruction = await commands.Reader.ReadAsync(); }
                while (instruction is not ("restart" or "stop"));
                await StopAsync(app);
                app = null;
                if (instruction == "stop") break;
            }
        }
        finally
        {
            Console.CancelKeyPress -= cancel;
            if (app is not null) await StopAsync(app);
            await fixture.CleanupAsync();
        }
    }

    private sealed class HubConnections : IHubFilter
    {
        private readonly ConcurrentDictionary<string, string> accountsByConnection = new();

        public string[] ForEmployee(int employeeId)
        {
            var account = RealtimeGroups.ForAccount(RealtimeAccountType.Staff, employeeId);
            return accountsByConnection.Where(entry => entry.Value == account).Select(entry => entry.Key).ToArray();
        }

        public async Task OnConnectedAsync(HubLifetimeContext context, Func<HubLifetimeContext, Task> next)
        {
            await next(context);
            if (RealtimeGroups.FromPrincipal(context.Context.User) is { } account)
                accountsByConnection.TryAdd(context.Context.ConnectionId, account);
        }

        public async Task OnDisconnectedAsync(HubLifetimeContext context, Exception? exception,
            Func<HubLifetimeContext, Exception?, Task> next)
        {
            await next(context, exception);
            accountsByConnection.TryRemove(context.Context.ConnectionId, out _);
        }
    }

    private static async Task StopAsync(WebApplication app)
    {
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            await app.StopAsync(timeout.Token);
        }
        catch (OperationCanceledException) { }
        finally { await app.DisposeAsync(); }
    }
}
