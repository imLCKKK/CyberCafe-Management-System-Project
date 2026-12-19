using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using CyberManagement.API;
using CyberManagement.API.Controller;
using CyberManagement.API.Realtime;
using CyberManagement.Application;
using CyberManagement.Application.DTOs.Identity;
using CyberManagement.Application.Services;
using CyberManagement.Application.Interfaces.Repositories;
using CyberManagement.Application.Interfaces.Services;
using CyberManagement.Application.Security;
using CyberManagement.Domain.Entities;
using CyberManagement.Infrastructure.Repositories;
using CyberManagement.Application.Wallets;
using CyberManagement.Infrastructure.Wallets;
using CyberManagement.Infrastructure.Security;
using CyberManagement.Infrastructure.Persistance;
using CyberManagement.Infrastructure.Payments;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.EntityFrameworkCore;

if (args.Contains("--zalopay-integration-host") || args.Contains("--zalopay-integration-prepare-order"))
{
    await ZaloPayIntegrationDemo.RunAsync(args.Contains("--zalopay-integration-prepare-order"), args.Contains("--new-order-fixture"));
    return;
}

if (args.Contains("--order-zalopay-only"))
{
    Console.WriteLine($"{await OrderZaloPayChecks.RunAsync(Environment.GetEnvironmentVariable("AUTH_CHECKS_SQL_CONNECTION"))} order ZaloPay SQL/API checks passed (fixture gateway; no provider call).");
    return;
}

if (args.Contains("--orders-only"))
{
    Console.WriteLine($"{await OrderChecks.RunAsync(Environment.GetEnvironmentVariable("AUTH_CHECKS_SQL_CONNECTION"))} order SQL/API checks passed.");
    return;
}

if (args.Contains("--order-cancellations-only"))
{
    Console.WriteLine($"{await OrderCancellationChecks.RunAsync(Environment.GetEnvironmentVariable("AUTH_CHECKS_SQL_CONNECTION"))} order cancellation/refund SQL/API checks passed.");
    return;
}

if (args.Contains("--sessions-only"))
{
    Console.WriteLine($"{await SessionBillingChecks.RunAsync(Environment.GetEnvironmentVariable("AUTH_CHECKS_SQL_CONNECTION"))} session SQL/API checks passed.");
    return;
}

if (args.Contains("--session-schema"))
{
    SessionSchemaChecks.RunModel();
    return;
}

if (args.Contains("--menu-seed-only"))
{
    await NexoraMenuSeedChecks.RunAsync();
    return;
}

if (args.Contains("--zalopay-live-checks"))
{
    await ZaloPayLiveChecks.RunAsync();
    return;
}

if (args.Contains("--zalopay-gateway-checks"))
{
    Console.WriteLine($"{ZaloPayContractChecks.Run()} configuration/signature fixtures and {await ZaloPayGatewayChecks.RunAsync()} gateway protocol fixtures passed (no provider call).");
    return;
}

if (args.Contains("--voucher-only"))
{
    Console.WriteLine($"{await VoucherChecks.RunAsync(Environment.GetEnvironmentVariable("AUTH_CHECKS_SQL_CONNECTION"))} voucher SQL/API checks passed.");
    return;
}

if (args.Contains("--invoice-only") || args.Contains("--invoice-browser-host"))
{
    Console.WriteLine($"{await InvoiceChecks.RunAsync(Environment.GetEnvironmentVariable("AUTH_CHECKS_SQL_CONNECTION"), args.Contains("--invoice-browser-host"))} invoice SQL/API checks passed.");
    return;
}

if (args.Contains("--database-handoff-checks"))
{
    await DatabaseHandoffChecks.RunAsync(Environment.GetEnvironmentVariable("AUTH_CHECKS_SQL_CONNECTION"));
    return;
}

if (args.Contains("--revenue-browser-host"))
{
    await RevenueBrowserHost.RunAsync(Environment.GetEnvironmentVariable("AUTH_CHECKS_SQL_CONNECTION"));
    return;
}

if (args.Contains("--revenue-api-checks") || args.Contains("--revenue-api-di-checks"))
{
    await RevenueApiChecks.RunAsync(validateOnly: args.Contains("--revenue-api-di-checks"));
    return;
}

if (args.Contains("--revenue-sql-checks"))
{
    await RevenueSqlChecks.RunAsync();
    return;
}

if (args.Contains("--revenue-service-checks"))
{
    await RevenueServiceChecks.RunAsync();
    return;
}

if (args.Contains("--revenue-query-checks"))
{
    await RevenueQueryChecks.RunAsync();
    return;
}

if (args.Contains("--counter-demo-seed"))
{
    await CounterDemoSeed.RunAsync();
    return;
}

if (args.Contains("--counter-synthetic-ml-host"))
{
    await CounterSyntheticMlHost.RunAsync();
    return;
}

if (args.Contains("--wallet-migration-checks"))
{
    var connection = Environment.GetEnvironmentVariable("AUTH_CHECKS_SQL_CONNECTION");
    if (string.IsNullOrWhiteSpace(connection)) throw new ArgumentException("AUTH_CHECKS_SQL_CONNECTION is required.");
    Console.WriteLine($"{await CounterTopUpMigrationChecks.RunAsync(connection)} counter top-up migration SQL checks passed.");
    return;
}

if (args.Contains("--zalopay-checks"))
{
    Console.WriteLine($"{ZaloPayContractChecks.Run()} ZaloPay configuration and signature fixture checks passed (no provider call).");
    return;
}

if (args.Contains("--zalopay-probe-host"))
{
    await ZaloPayCallbackProbeHost.RunAsync();
    return;
}

if (args.Contains("--realtime-host", StringComparer.Ordinal) || args.Contains("--team-demo-host", StringComparer.Ordinal)
    || args.Contains("--team-demo-ml-host", StringComparer.Ordinal))
{
    await RealtimeIntegrationHost.RunAsync(args.Contains("--team-demo-host", StringComparer.Ordinal),
        args.Contains("--team-demo-ml-host", StringComparer.Ordinal));
    return;
}

if (args.Contains("--computer-browser-host"))
{
    await ComputerBrowserHost.RunAsync();
    return;
}

if (args.Contains("--customer-browser-host"))
{
    await CustomerBrowserHost.RunAsync();
    return;
}

if (args.Contains("--catalog-browser-host"))
{
    await ComputerBrowserHost.RunAsync(catalog: true);
    return;
}

if (args.Contains("--orders-browser-host"))
{
    await OrdersBrowserHost.RunAsync();
    return;
}

var catalogOnly = args.Contains("--catalog-only");
var customerOnly = args.Contains("--customer-only");
var walletOnly = args.Contains("--wallet-only");
var employeesOnly = args.Contains("--employees-only");
var gatewayOnly = args.Contains("--gateway-only");
var settlementOnly = args.Contains("--settlement-only");
var tournamentsOnly = args.Contains("--tournaments-only");
if (new[] { catalogOnly, customerOnly, walletOnly, employeesOnly, gatewayOnly, settlementOnly, tournamentsOnly }.Count(value => value) > 1)
    throw new ArgumentException("Select one focused check mode at a time.");
if ((walletOnly || gatewayOnly || settlementOnly) && string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("AUTH_CHECKS_SQL_CONNECTION")))
    throw new ArgumentException("Wallet/gateway persistence checks require AUTH_CHECKS_SQL_CONNECTION.");

var databaseFixture = new AuthCheckDatabase(Environment.GetEnvironmentVariable("AUTH_CHECKS_SQL_CONNECTION"));
var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    EnvironmentName = "Development",
    ApplicationName = typeof(CyberManagement.API.Program).Assembly.FullName
});
builder.WebHost.UseTestServer();
builder.Logging.ClearProviders();
builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
{
    ["Authentication:Jwt:SigningKey"] = "checks-only-signing-key-that-is-at-least-32-bytes",
    ["SeedAccounts:Admin:Password"] = "Admin-check-password-2026!",
    ["SeedAccounts:Manager:Password"] = "Manager-check-password-2026!",
    ["SeedAccounts:Cashier:Password"] = "Cashier-check-password-2026!",
    ["SeedAccounts:Waiter:Password"] = "Waiter-check-password-2026!",
    ["SeedAccounts:Technician:Password"] = "Technician-check-password-2026!"
});
var opggLive = args.Contains("--opgg-live");
var opggChecks = opggLive || args.Contains("--opgg-checks");
if (opggLive && databaseFixture.Provider != "SQL Server")
    throw new ArgumentException("--opgg-live requires AUTH_CHECKS_SQL_CONNECTION for an isolated SQL database.");
var realtimeSaveFailure = new RealtimeSaveFailure();
var employeeAuditSaveFailure = new EmployeeAuditSaveFailure();
var adminInvariantLockBarrier = new AdminInvariantLockBarrier();
var employeeMutationReadBarrier = new EmployeeMutationReadBarrier();
builder.Services.AddSingleton(adminInvariantLockBarrier);
builder.Services.AddScoped<SessionCommitEvents>();
builder.Services.AddScoped<ISessionRepository, SessionRepository>();
builder.Services.AddDbContext<ApplicationDbContext>((provider, options) =>
{
    databaseFixture.Configure(options);
    options.AddInterceptors(realtimeSaveFailure, employeeAuditSaveFailure, adminInvariantLockBarrier,
        employeeMutationReadBarrier);
    options.AddInterceptors(provider.GetRequiredService<SessionCommitEvents>());
});
builder.Services.AddApplicationServices();
builder.Services.AddApiServices(builder.Configuration);
var opggTransport = new OpggCheckTransport();
if (opggChecks)
    builder.Services.AddHttpClient<IOpggCollector, OpggCollector>().AddHttpMessageHandler(() => opggTransport);
builder.Services.AddScoped<IIdentityRepository, IdentityRepository>();
builder.Services.AddScoped<IRoleAdministrationService, RoleAdministrationService>();
builder.Services.AddScoped<ICustomerIdentityRepository, CustomerIdentityRepository>();
builder.Services.AddScoped<ICustomerRepository, CustomerRepository>();
builder.Services.AddScoped<ITournamentRepository, TournamentRepository>();
builder.Services.AddScoped<ITeamPreviewRosterReader, CyberManagement.Infrastructure.TeamBalancing.TeamPreviewRosterReader>();
if (args.Contains("--team-preview-checks") || args.Contains("--team-preview-ml-checks") || args.Contains("--team-preview-synthetic-checks"))
{
    builder.Services.AddSingleton<PreviewReadInterleaving>();
    builder.Services.AddScoped<CyberManagement.Infrastructure.TeamBalancing.TeamPreviewRosterReader>();
    builder.Services.AddScoped<ITeamPreviewRosterReader, PreviewInterleavedReader>();
}
if (args.Contains("--team-preview-ml-checks"))
    builder.Services.AddSingleton<ITeamBalanceScorer, PreviewFixtureScorer>();
if (args.Contains("--team-preview-synthetic-checks"))
    builder.Services.AddSingleton<ITeamBalancingService, SyntheticTeamBalancingService>();
builder.Services.AddScoped<ICounterTopUpRepository, CounterTopUpRepository>();
builder.Services.AddScoped<IWalletLedgerWriter, WalletLedgerWriter>();
builder.Services.AddScoped<ISessionSettlement, SessionSettlement>();
builder.Services.AddScoped<IComputerRepository, ComputerRepository>();
builder.Services.AddScoped<ICatalogRepository, CatalogRepository>();
builder.Services.AddScoped<IRevenueQueries, RevenueQueries>();
builder.Services.AddScoped<IOrderRepository, OrderRepository>();
builder.Services.AddScoped<IInventoryQueries, InventoryQueries>();
builder.Services.AddScoped<IVoucherRepository, VoucherRepository>();
builder.Services.AddScoped<IPromotionUsageRepository, PromotionUsageRepository>();
builder.Services.AddScoped<IVoucherUnitOfWork, VoucherUnitOfWork>();
builder.Services.AddScoped<IInvoiceRepository, InvoiceRepository>();
builder.Services.AddScoped<IInvoiceUnitOfWork, InvoiceUnitOfWork>();
builder.Services.AddScoped<IInventoryRepository, InventoryRepository>();
builder.Services.AddScoped<IInventoryMovementRepository, InventoryMovementRepository>();
builder.Services.AddScoped<IInventoryUnitOfWork, InventoryUnitOfWork>();
builder.Services.AddScoped<IEmployeePasswordHasher, EmployeePasswordHasher>();
builder.Services.AddScoped<ICustomerPasswordHasher, CustomerPasswordHasher>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<GatewayChecksGateway>();
builder.Services.AddSingleton<IZaloPayGateway>(provider => provider.GetRequiredService<GatewayChecksGateway>());
builder.Services.AddScoped<IZaloPayIntentRepository, ZaloPayIntentRepository>();
builder.Services.AddScoped<IZaloPayPaymentService, ZaloPayPaymentService>();
builder.Services.AddZaloPaySettlements();
builder.Services
    .AddControllers()
    .AddApplicationPart(typeof(AuthController).Assembly);

await using var app = builder.Build();
HttpClient client = null!;
var checks = ZaloPayContractChecks.Run() + await ZaloPayGatewayChecks.RunAsync();
var started = false;
try
{
    await using (var scope = app.Services.CreateAsyncScope())
    {
        await databaseFixture.InitializeAsync(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>());
        var accountPasswords = RolePermissionCatalog.Roles.ToDictionary(
            role => role.Name,
            role => app.Configuration[$"SeedAccounts:{role.Name}:Password"],
            StringComparer.Ordinal);
        await scope.ServiceProvider.GetRequiredService<IIdentitySeeder>().SeedAsync(
            new IdentitySeedOptions(true, accountPasswords),
            CancellationToken.None);
        var passwordHasher = scope.ServiceProvider.GetRequiredService<ICustomerPasswordHasher>();
        var activeCustomer = new Customer
        {
            FullName = "Test Customer",
            Phone = "0900000001",
            Email = "customer@example.test",
            WalletBalance = 100000,
            Status = "Active"
        };
        activeCustomer.PasswordHash = passwordHasher.HashPassword(activeCustomer, "Customer-check-password-2026!");
        var lockedCustomer = new Customer
        {
            FullName = "Locked Customer",
            Phone = "0900000002",
            Status = "Locked"
        };
        lockedCustomer.PasswordHash = passwordHasher.HashPassword(
            lockedCustomer, "Customer-check-password-2026!");
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        database.Customers.AddRange(activeCustomer, lockedCustomer, new Customer
        {
            FullName = "Customer without password",
            Phone = "0900000003",
            Status = "Active"
        });
        await database.SaveChangesAsync();
    }

    await CheckSeedIsolationAsync();

    app.UseExceptionHandler();
    app.UseAuthentication();
    app.UseAuthorization();
    app.MapControllers();
    app.MapHub<RealtimeHub>(RealtimeHub.Endpoint, options => options.CloseOnAuthenticationExpiration = true);
    await app.StartAsync();
    started = true;
    client = app.GetTestClient();

    await CheckStatus("Empty employee username is rejected", HttpStatusCode.BadRequest,
        await client.PostAsJsonAsync("/api/auth/login", new { username = "", password = "password" }));
    await CheckStatus("Employee username over limit is rejected", HttpStatusCode.BadRequest,
        await SendLogin(new string('u', 51), "password"));
    await CheckStatus("Wrong password is rejected", HttpStatusCode.Unauthorized,
        await SendLogin("admin", "incorrect-password"));
    await CheckStatus("Unknown account is rejected", HttpStatusCode.Unauthorized,
        await SendLogin("not-a-user", "incorrect-password"));

    for (var attempt = 1; attempt <= 6; attempt++)
    {
        await CheckStatus($"Failed login attempt {attempt}", HttpStatusCode.Unauthorized,
            await SendLogin("tech01", "incorrect-password"));
    }
    await CheckLogin("Correct password still works after repeated failures",
        "tech01", "Technician-check-password-2026!");

    using var anonymousRequest = new HttpRequestMessage(HttpMethod.Get, "/api/admin/roles");
    await CheckStatus("Anonymous access is rejected", HttpStatusCode.Unauthorized,
        await client.SendAsync(anonymousRequest));

    var admin = await CheckLogin("Admin login succeeds", "admin", "Admin-check-password-2026!");
    await CheckStatus("Admin permission is accepted", HttpStatusCode.OK,
        await SendWithToken(HttpMethod.Get, "/api/admin/roles", admin.AccessToken));
    await CheckStatus("Logout requires authentication", HttpStatusCode.Unauthorized,
        await client.PostAsync("/api/auth/logout", content: null));
    await CheckStatus("Logout succeeds", HttpStatusCode.NoContent,
        await SendWithToken(HttpMethod.Post, "/api/auth/logout", admin.AccessToken));

    var waiter = await CheckLogin("Waiter login succeeds", "waiter01", "Waiter-check-password-2026!");
    await CheckStatus("Waiter cannot manage roles", HttpStatusCode.Forbidden,
        await SendWithToken(HttpMethod.Get, "/api/admin/roles", waiter.AccessToken));
    await CheckStatus("Tampered access token is rejected", HttpStatusCode.Unauthorized,
        await SendWithToken(HttpMethod.Get, "/api/auth/me", admin.AccessToken + "tampered"));

    await CheckStatus("Empty customer phone is rejected", HttpStatusCode.BadRequest,
        await SendCustomerLogin("", "Customer-check-password-2026!"));
    await CheckStatus("Customer phone over limit is rejected", HttpStatusCode.BadRequest,
        await SendCustomerLogin(new string('1', 21), "Customer-check-password-2026!"));
    await CheckStatus("Empty customer password is rejected", HttpStatusCode.BadRequest,
        await SendCustomerLogin("0900000001", ""));
    for (var attempt = 1; attempt <= 6; attempt++)
    {
        await CheckStatus($"Customer wrong password attempt {attempt}", HttpStatusCode.Unauthorized,
            await SendCustomerLogin("0900000001", "incorrect-password"));
    }
    await CheckStatus("Customer without password is rejected", HttpStatusCode.Unauthorized,
        await SendCustomerLogin("0900000003", "Customer-check-password-2026!"));
    await CheckStatus("Locked customer cannot log in", HttpStatusCode.Forbidden,
        await SendCustomerLogin("0900000002", "Customer-check-password-2026!"));
    var customer = await CheckCustomerLogin(
        "Customer login by phone succeeds",
        "0900000001",
        "Customer-check-password-2026!");
    await CheckStatus("Customer can access own profile", HttpStatusCode.OK,
        await SendWithToken(HttpMethod.Get, "/api/auth/customer/me", customer.AccessToken));
    await CheckStatus("Customer cannot access staff profile", HttpStatusCode.Forbidden,
        await SendWithToken(HttpMethod.Get, "/api/auth/me", customer.AccessToken));
    await CheckStatus("Customer cannot manage roles", HttpStatusCode.Forbidden,
        await SendWithToken(HttpMethod.Get, "/api/admin/roles", customer.AccessToken));
    await CheckStatus("Customer logout succeeds", HttpStatusCode.NoContent,
        await SendWithToken(HttpMethod.Post, "/api/auth/customer/logout", customer.AccessToken));

    var staffTokens = new Dictionary<string, string>
    {
        ["Admin"] = admin.AccessToken,
        ["Waiter"] = waiter.AccessToken
    };
    foreach (var account in new[]
    {
        (Username: "manager01", Password: "Manager-check-password-2026!", Role: "Manager"),
        (Username: "cashier01", Password: "Cashier-check-password-2026!", Role: "Cashier"),
        (Username: "tech01", Password: "Technician-check-password-2026!", Role: "Technician")
    })
    {
        var login = await CheckLogin($"{account.Role} login succeeds", account.Username, account.Password);
        if (login.Employee.Role != account.Role)
            throw new InvalidOperationException("Login returned the wrong employee role.");
        staffTokens[account.Role] = login.AccessToken;
        await CheckStatus($"{account.Role} can read own identity", HttpStatusCode.OK,
            await SendWithToken(HttpMethod.Get, "/api/auth/me", login.AccessToken));
        await CheckStatus($"{account.Role} cannot manage roles", HttpStatusCode.Forbidden,
            await SendWithToken(HttpMethod.Get, "/api/admin/roles", login.AccessToken));
    }

    if (args.Contains("--roles-only"))
    {
        checks += await RoleAdministrationChecks.RunAsync(app.Services, client, admin.AccessToken,
            staffTokens["Waiter"], customer.AccessToken);
        Console.WriteLine($"{checks} role administration checks passed ({databaseFixture.Provider}).");
        return;
    }

    if (opggChecks)
    {
        await OpggChecks.RunAsync(app.Services, client, staffTokens, customer.AccessToken, opggTransport, opggLive);
        return;
    }

    if (tournamentsOnly)
    {
        checks += await TournamentChecks.RunAsync(app.Services, client, staffTokens, customer.AccessToken);
        Console.WriteLine($"{checks} tournament checks passed ({databaseFixture.Provider}).");
        return;
    }

    if (args.Contains("--team-preview-checks") || args.Contains("--team-preview-ml-checks") || args.Contains("--team-preview-synthetic-checks"))
    {
        await TeamPreviewChecks.RunAsync(app.Services, client, staffTokens, customer.AccessToken,
            args.Contains("--team-preview-ml-checks") || args.Contains("--team-preview-synthetic-checks"), databaseFixture.Provider,
            args.Contains("--team-preview-synthetic-checks"));
        return;
    }

    if (employeesOnly || (!catalogOnly && !customerOnly && !walletOnly && !gatewayOnly && !settlementOnly))
    {
        checks += await EmployeeAccessChecks.RunAsync(
            app.Services, client, staffTokens, customer.AccessToken, adminInvariantLockBarrier);
        checks += await EmployeeAuditChecks.RunAsync(app.Services, client, staffTokens, employeeAuditSaveFailure,
            employeeMutationReadBarrier);
    }
    if (!catalogOnly && !customerOnly && !walletOnly && !employeesOnly && !gatewayOnly && !settlementOnly)
    {
        checks += await ComputerChecks.RunAsync(app.Services, client, staffTokens, customer.AccessToken);
        checks += await RealtimeChecks.RunAsync(app, client, staffTokens, customer.AccessToken, realtimeSaveFailure);
        checks += await ComputerManagementChecks.RunAsync(app, client, staffTokens, customer.AccessToken, realtimeSaveFailure);
        checks += SessionSchemaChecks.RunModel();
        await using var sessionSchemaScope = app.Services.CreateAsyncScope();
        checks += await SessionSchemaChecks.RunSqlAsync(sessionSchemaScope.ServiceProvider.GetRequiredService<ApplicationDbContext>());
        checks += await TournamentChecks.RunAsync(app.Services, client, staffTokens, customer.AccessToken);
    }
    if (!customerOnly && !walletOnly && !employeesOnly && !gatewayOnly && !settlementOnly)
        checks += await CatalogChecks.RunAsync(app.Services, app.GetTestServer(), client, staffTokens, customer.AccessToken);
    if (!catalogOnly && !walletOnly && !employeesOnly && !gatewayOnly && !settlementOnly)
        checks += await CustomerChecks.RunAsync(app.Services, client, staffTokens, customer.AccessToken);
    if (!catalogOnly && !customerOnly && !employeesOnly && !gatewayOnly && !settlementOnly && databaseFixture.Provider == "SQL Server")
    {
        checks += await CounterTopUpChecks.RunAsync(app, client, staffTokens, customer.AccessToken, realtimeSaveFailure);
        checks += await WalletLedgerChecks.RunAsync(app.Services);
    }
    if (!catalogOnly && !customerOnly && !walletOnly && !employeesOnly && !settlementOnly && databaseFixture.Provider == "SQL Server")
        checks += await ZaloPayPaymentChecks.RunAsync(app, client, staffTokens, customer.AccessToken, realtimeSaveFailure);
    if (!catalogOnly && !customerOnly && !walletOnly && !employeesOnly && !gatewayOnly && databaseFixture.Provider == "SQL Server")
        checks += await ZaloPaySettlementChecks.RunAsync(app, client, staffTokens, customer.AccessToken, realtimeSaveFailure);

    await CheckStatus("Expired token is rejected", HttpStatusCode.Unauthorized,
        await SendWithToken(HttpMethod.Get, "/api/auth/me",
            MintToken(admin.AccessToken, "CyberManagement", "CyberManagement.Client", DateTime.UtcNow.AddMinutes(-2))));
    await CheckStatus("Wrong issuer is rejected", HttpStatusCode.Unauthorized,
        await SendWithToken(HttpMethod.Get, "/api/auth/me",
            MintToken(admin.AccessToken, "WrongIssuer", "CyberManagement.Client", DateTime.UtcNow.AddMinutes(5))));
    await CheckStatus("Wrong audience is rejected", HttpStatusCode.Unauthorized,
        await SendWithToken(HttpMethod.Get, "/api/auth/me",
            MintToken(admin.AccessToken, "CyberManagement", "WrongAudience", DateTime.UtcNow.AddMinutes(5))));
    await CheckStatus("Stateless logout retains token until expiry as documented", HttpStatusCode.OK,
        await SendWithToken(HttpMethod.Get, "/api/auth/me", admin.AccessToken));

    await using (var scope = app.Services.CreateAsyncScope())
    {
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var technician = await database.Employees.SingleAsync(employee => employee.Username == "tech01");
        technician.IsActive = false;
        await database.SaveChangesAsync();
    }
    await CheckStatus("Disabled employee cannot log in", HttpStatusCode.Forbidden,
        await SendLogin("tech01", "Technician-check-password-2026!"));

    Console.WriteLine($"{checks} HTTP, persistence and contract checks passed ({databaseFixture.Provider}).");
}
finally
{
    client?.Dispose();
    try
    {
        if (started)
            await app.StopAsync();
    }
    finally
    {
        await databaseFixture.CleanupAsync();
    }
}

async Task<HttpResponseMessage> SendLogin(string username, string password) =>
    await client.PostAsJsonAsync("/api/auth/login", new { username, password });

async Task<HttpResponseMessage> SendCustomerLogin(string phone, string password) =>
    await client.PostAsJsonAsync("/api/auth/customer/login", new { phone, password });

async Task<LoginResponse> CheckLogin(string name, string username, string password)
{
    using var response = await SendLogin(username, password);
    if (response.StatusCode != HttpStatusCode.OK)
        throw new InvalidOperationException($"{name}: expected 200, received {(int)response.StatusCode}.");

    checks++;
    Console.WriteLine($"PASS {name}");
    return await response.Content.ReadFromJsonAsync<LoginResponse>()
        ?? throw new InvalidOperationException($"{name}: no response body.");
}

async Task<CustomerLoginResponse> CheckCustomerLogin(string name, string phone, string password)
{
    using var response = await SendCustomerLogin(phone, password);
    if (response.StatusCode != HttpStatusCode.OK)
        throw new InvalidOperationException($"{name}: expected 200, received {(int)response.StatusCode}.");

    checks++;
    Console.WriteLine($"PASS {name}");
    return await response.Content.ReadFromJsonAsync<CustomerLoginResponse>()
        ?? throw new InvalidOperationException($"{name}: no response body.");
}

async Task<HttpResponseMessage> SendWithToken(HttpMethod method, string path, string token)
{
    using var request = new HttpRequestMessage(method, path);
    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
    return await client.SendAsync(request);
}

async Task CheckStatus(string name, HttpStatusCode expected, HttpResponseMessage response)
{
    using (response)
    {
        if (response.StatusCode != expected)
        {
            throw new InvalidOperationException(
                $"{name}: expected {(int)expected}, received {(int)response.StatusCode}: " +
                await response.Content.ReadAsStringAsync());
        }

        checks++;
        Console.WriteLine($"PASS {name}");
    }
}

async Task CheckSeedIsolationAsync()
{
    await using var scope = app.Services.CreateAsyncScope();
    var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    var seeder = scope.ServiceProvider.GetRequiredService<IIdentitySeeder>();
    var existingRole = new Role { RoleName = "ExistingCustomRole", Description = "Outside seed catalog" };
    var existingPermission = new Permission { PermissionName = "existing.custom.permission", Description = "Outside seed catalog" };
    database.AddRange(existingRole, existingPermission);
    await database.SaveChangesAsync();
    var productPermission = await database.Permissions.SingleAsync(item => item.PermissionName == "product.view");
    var adminRole = await database.Roles.SingleAsync(role => role.RoleName == "Admin");
    database.RolePermissions.AddRange(
        new RolePermission { RoleId = existingRole.RoleId, PermissionId = productPermission.PermissionId },
        new RolePermission { RoleId = adminRole.RoleId, PermissionId = existingPermission.PermissionId });
    await database.SaveChangesAsync();

    var options = new IdentitySeedOptions(true, new Dictionary<string, string?>());
    await seeder.SeedAsync(options, CancellationToken.None);
    database.ChangeTracker.Clear();
    Check("Seed preserves permissions on roles outside its catalog",
        await database.RolePermissions.AnyAsync(item => item.RoleId == existingRole.RoleId
            && item.PermissionId == productPermission.PermissionId));
    Check("Seed still enforces the catalog for managed roles",
        !await database.RolePermissions.AnyAsync(item => item.RoleId == adminRole.RoleId
            && item.PermissionId == existingPermission.PermissionId));

    var counts = (await database.Roles.CountAsync(), await database.Permissions.CountAsync(),
        await database.RolePermissions.CountAsync(), await database.Employees.CountAsync());
    await seeder.SeedAsync(options, CancellationToken.None);
    Check("Repeated seed is idempotent",
        counts == (await database.Roles.CountAsync(), await database.Permissions.CountAsync(),
            await database.RolePermissions.CountAsync(), await database.Employees.CountAsync()));
}

void Check(string name, bool passed)
{
    if (!passed)
        throw new InvalidOperationException(name);
    checks++;
    Console.WriteLine($"PASS {name}");
}

string MintToken(string validToken, string issuer, string audience, DateTime expires)
{
    var handler = new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler();
    var original = handler.ReadJwtToken(validToken);
    var claims = original.Claims.Where(claim => claim.Type is not ("exp" or "nbf" or "iat" or "iss" or "aud"));
    var credentials = new Microsoft.IdentityModel.Tokens.SigningCredentials(
        new Microsoft.IdentityModel.Tokens.SymmetricSecurityKey(
            System.Text.Encoding.UTF8.GetBytes(app.Configuration["Authentication:Jwt:SigningKey"]!)),
        Microsoft.IdentityModel.Tokens.SecurityAlgorithms.HmacSha256);
    return handler.WriteToken(new System.IdentityModel.Tokens.Jwt.JwtSecurityToken(
        issuer: issuer, audience: audience, claims: claims,
        notBefore: DateTime.UtcNow.AddMinutes(-10), expires: expires, signingCredentials: credentials));
}
