using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using CyberManagement.API;
using CyberManagement.API.Controller;
using CyberManagement.Application;
using CyberManagement.Application.DTOs.Identity;
using CyberManagement.Application.Interfaces.Services;
using CyberManagement.Application.Security;
using CyberManagement.Infrastructure;
using CyberManagement.Infrastructure.Persistance;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

// Kiểm thử bàn giao DB cho SCRUM-44: đối chiếu EF Migrations ↔ schema.dbml ↔ CyberManagement.sql,
// dựng DB SQL Server mới hoàn toàn từ migrations/SQL, chạy lặp seed idempotent và kiểm tra toàn bộ luồng đọc API.
internal static class DatabaseHandoffChecks
{
    public static async Task<int> RunAsync(string? connection)
    {
        var checks = 0;
        var assetsDir = Path.Combine(AppContext.BaseDirectory, "Assets");
        var dbmlText = await File.ReadAllTextAsync(Path.Combine(assetsDir, "schema.dbml"));
        var sqlText = await File.ReadAllTextAsync(Path.Combine(assetsDir, "CyberManagement.sql"));
        var menuSeedSql = await File.ReadAllTextAsync(Path.Combine(assetsDir, "NexoraMenuSeed.sql"));
        var demoSeedSql = await File.ReadAllTextAsync(Path.Combine(assetsDir, "DemoTrialSeed.sql"));

        // 1. Đối chiếu EF DesignTimeModel với schema.dbml và danh sách migration trong CyberManagement.sql (offline).
        string[] expectedMigrations;
        using (var designDb = new ApplicationDbContextFactory().CreateDbContext([]))
        {
            Check("EF model has zero pending changes vs migrations snapshot", !designDb.Database.HasPendingModelChanges());
            expectedMigrations = designDb.Database.GetMigrations().ToArray();
            Check($"EF migrations list contains {expectedMigrations.Length} migrations ending at AddPromotionConcurrencyVersion",
                expectedMigrations.Length == 29 && expectedMigrations[^1] == "20261205182443_AddPromotionConcurrencyVersion");

            var efTables = designDb.GetService<IDesignTimeModel>().Model.GetRelationalModel().Tables
                .ToDictionary(
                    t => t.Name,
                    t => t.Columns.Select(c => c.Name).ToHashSet(StringComparer.OrdinalIgnoreCase),
                    StringComparer.OrdinalIgnoreCase);
            Check("EF relational model contains exact 45 business tables", efTables.Count == 45);

            var dbmlTables = ParseDbmlTables(dbmlText);
            var missingInDbml = efTables.Keys.Except(dbmlTables.Keys, StringComparer.OrdinalIgnoreCase).ToArray();
            var extraInDbml = dbmlTables.Keys.Except(efTables.Keys, StringComparer.OrdinalIgnoreCase).ToArray();
            Check($"schema.dbml table set matches EF 45 tables (missing=[{string.Join(',', missingInDbml)}], extra=[{string.Join(',', extraInDbml)}])",
                missingInDbml.Length == 0 && extraInDbml.Length == 0);

            var columnDrifts = new List<string>();
            foreach (var (tableName, efColumns) in efTables)
            {
                if (!dbmlTables.TryGetValue(tableName, out var dbmlColumns)) continue;
                foreach (var missingCol in efColumns.Except(dbmlColumns, StringComparer.OrdinalIgnoreCase))
                    columnDrifts.Add($"{tableName}.{missingCol} (missing in DBML)");
                foreach (var extraCol in dbmlColumns.Except(efColumns, StringComparer.OrdinalIgnoreCase))
                    columnDrifts.Add($"{tableName}.{extraCol} (extra in DBML)");
            }
            Check($"schema.dbml columns match EF model 100% across all 45 tables (drifts=[{string.Join("; ", columnDrifts)}])",
                columnDrifts.Count == 0);

            var sqlMigrations = Regex.Matches(sqlText, @"VALUES\s*\(N'([^']+)',\s*N'[^']+'\)")
                .Select(m => m.Groups[1].Value)
                .ToArray();
            Check($"CyberManagement.sql applies all {expectedMigrations.Length} EF migrations in exact order",
                sqlMigrations.SequenceEqual(expectedMigrations, StringComparer.Ordinal));
        }

        if (string.IsNullOrWhiteSpace(connection))
            throw new InvalidOperationException("AUTH_CHECKS_SQL_CONNECTION is required to verify live SQL Server trial DB setup.");

        // 2. Chạy trực tiếp CyberManagement.sql trên một DB SQL Server rỗng mới hoàn toàn.
        var sqlDbName = $"CyberManagement_AuthChecks_Sql_{Guid.NewGuid():N}";
        var masterCs = new SqlConnectionStringBuilder(connection) { InitialCatalog = "master" }.ConnectionString;
        var sqlScriptCs = new SqlConnectionStringBuilder(connection) { InitialCatalog = sqlDbName }.ConnectionString;
        try
        {
            await ExecuteMasterAsync(masterCs, $"CREATE DATABASE [{sqlDbName}];");
            await ExecuteBatchesAsync(sqlScriptCs, sqlText);
            await using var conn = new SqlConnection(sqlScriptCs);
            await conn.OpenAsync();
            var tableCount = (int)(await ScalarAsync(conn,
                "SELECT COUNT(*) FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_TYPE = 'BASE TABLE' AND TABLE_NAME <> '__EFMigrationsHistory'"))!;
            var migrationCount = (int)(await ScalarAsync(conn, "SELECT COUNT(*) FROM dbo.__EFMigrationsHistory"))!;
            Check($"CyberManagement.sql executes cleanly on fresh empty SQL Server DB ({tableCount} business tables, {migrationCount} migrations)",
                tableCount == 45 && migrationCount == expectedMigrations.Length);
        }
        finally
        {
            await DropDatabaseQuietlyAsync(masterCs, sqlDbName);
        }

        // 3. Dựng DB thử mới bằng EF Migrations -> chạy lặp IdentitySeeder + NexoraMenuSeed + DemoTrialSeed -> kiểm tra toàn bộ luồng đọc API.
        var fixture = new AuthCheckDatabase(connection);
        const string password = "DbHandoff-check-only-2026!";
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = "Development",
            ApplicationName = typeof(CyberManagement.API.Program).Assembly.FullName
        });
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Authentication:Jwt:SigningKey"] = "database-handoff-checks-signing-key-at-least-32-bytes",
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
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                await fixture.InitializeAsync(db);

                var seeder = scope.ServiceProvider.GetRequiredService<IIdentitySeeder>();
                var seedOptions = new IdentitySeedOptions(true,
                    RolePermissionCatalog.Roles.ToDictionary(r => r.Name, _ => (string?)password));
                await seeder.SeedAsync(seedOptions, default);
                await seeder.SeedAsync(seedOptions, default);
                Check("IdentitySeeder is idempotent (5 roles, 5 staff accounts)",
                    await db.Roles.CountAsync() == 5 && await db.Employees.CountAsync() == 5);

                await db.Database.ExecuteSqlRawAsync(menuSeedSql);
                await db.Database.ExecuteSqlRawAsync(menuSeedSql);
                Check("NexoraMenuSeed.sql is idempotent (7 categories, 62 products)",
                    await db.Categories.CountAsync() == 7 && await db.Products.CountAsync() == 62);

                await db.Database.ExecuteSqlRawAsync(demoSeedSql);
                await db.Database.ExecuteSqlRawAsync(demoSeedSql);
                Check("DemoTrialSeed.sql is idempotent (2 rooms, 2 types, 6 PCs, 1 supplier, 2 vouchers, 6 Receive movements)",
                    await db.ComputerRooms.CountAsync() == 2
                    && await db.ComputerTypes.CountAsync() == 2
                    && await db.Computers.CountAsync() == 6
                    && await db.Suppliers.CountAsync() == 1
                    && await db.Promotions.CountAsync() == 2
                    && await db.InventoryTransactions.CountAsync() == 6
                    && await db.Products.CountAsync(p => p.Stock == 20) == 6);
            }

            app.UseExceptionHandler();
            app.UseAuthentication();
            app.UseAuthorization();
            app.MapControllers();
            await app.StartAsync();

            using var client = app.GetTestClient();
            using var loginResponse = await client.PostAsJsonAsync("/api/auth/login", new { username = "admin", password });
            Check("Seeded Admin logs in on fresh trial DB", loginResponse.StatusCode == HttpStatusCode.OK);
            var token = (await JsonDocument.ParseAsync(await loginResponse.Content.ReadAsStreamAsync()))
                .RootElement.GetProperty("accessToken").GetString()!;
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

            var computers = await GetJsonAsync(client, "/api/admin/computers");
            Check("GET /api/admin/computers reads 6 seeded PCs", computers.GetArrayLength() == 6);

            var categories = await GetJsonAsync(client, "/api/admin/categories");
            Check("GET /api/admin/categories reads 7 seeded categories", categories.GetArrayLength() == 7);

            var products = await GetJsonAsync(client, "/api/admin/products");
            Check("GET /api/admin/products reads 62 seeded menu items", products.GetArrayLength() == 62);

            var inventory = await GetJsonAsync(client, "/api/admin/inventory");
            Check("GET /api/admin/inventory reads 62 items with 6 stocked items",
                inventory.GetArrayLength() == 62
                && inventory.EnumerateArray().Count(x => x.GetProperty("stockQuantity").GetInt32() == 20) == 6);

            var movements = await GetJsonAsync(client, "/api/admin/inventory/movements");
            Check("GET /api/admin/inventory/movements reads 6 Receive movements", movements.GetArrayLength() == 6);

            var vouchers = await GetJsonAsync(client, "/api/admin/vouchers");
            Check("GET /api/admin/vouchers reads 2 active demo vouchers",
                vouchers.GetArrayLength() == 2
                && vouchers.EnumerateArray().Any(x => x.GetProperty("code").GetString() == "NEXORA10K"));

            var invoices = await GetJsonAsync(client, "/api/admin/invoices");
            Check("GET /api/admin/invoices returns empty list (no fabricated seed invoices)", invoices.GetArrayLength() == 0);

            var report = await GetJsonAsync(client, "/api/admin/reports");
            Check("GET /api/admin/reports returns 0 revenue with real seeded computer/stock counts",
                report.GetProperty("netRevenue").GetDecimal() == 0
                && report.GetProperty("topUpCollectedAmount").GetDecimal() == 0
                && report.GetProperty("operations").GetProperty("totalComputersCount").GetInt32() == 6
                && report.GetProperty("operations").GetProperty("stockReceiveUnits").GetInt32() == 120);

            var reconciliation = await GetJsonAsync(client, "/api/admin/reports/reconciliation");
            Check("GET /api/admin/reports/reconciliation is balanced on freshly seeded trial DB",
                reconciliation.GetProperty("isBalanced").GetBoolean());

            Console.WriteLine($"{checks} database handoff checks passed (model/DBML/SQL parity + fresh SQL Server trial DB + idempotent seeds + read APIs).");
            return checks;
        }
        finally
        {
            try { await app.StopAsync(); }
            finally { await fixture.CleanupAsync(); }
        }

        void Check(string name, bool passed)
        {
            if (!passed) throw new InvalidOperationException("DatabaseHandoffCheck FAILED: " + name);
            checks++;
            Console.WriteLine("PASS " + name);
        }
    }

    private static Dictionary<string, HashSet<string>> ParseDbmlTables(string dbml)
    {
        var tables = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        string? currentTable = null;
        var inIndexes = false;
        foreach (var rawLine in dbml.Split('\n'))
        {
            var line = rawLine.Trim();
            if (string.IsNullOrEmpty(line) || line.StartsWith("//", StringComparison.Ordinal)) continue;
            var tableMatch = Regex.Match(line, @"^Table\s+(?:dbo\.)?([A-Za-z0-9_]+)\s*\{");
            if (tableMatch.Success)
            {
                currentTable = tableMatch.Groups[1].Value;
                tables[currentTable] = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                inIndexes = false;
                continue;
            }
            if (currentTable is null) continue;
            if (line.StartsWith("indexes", StringComparison.OrdinalIgnoreCase) && line.Contains('{'))
            {
                inIndexes = true;
                continue;
            }
            if (line == "}")
            {
                if (inIndexes) inIndexes = false;
                else currentTable = null;
                continue;
            }
            if (inIndexes || line.StartsWith("Note:", StringComparison.OrdinalIgnoreCase)) continue;
            var colMatch = Regex.Match(line, @"^""?([A-Za-z0-9_]+)""?\s+");
            if (colMatch.Success)
                tables[currentTable].Add(colMatch.Groups[1].Value);
        }
        return tables;
    }

    private static async Task<JsonElement> GetJsonAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path);
        if (response.StatusCode != HttpStatusCode.OK)
            throw new InvalidOperationException($"GET {path} returned {response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        return (await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync())).RootElement.Clone();
    }

    private static async Task ExecuteMasterAsync(string masterConnectionString, string sql)
    {
        await using var conn = new SqlConnection(masterConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.CommandTimeout = 60;
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task ExecuteBatchesAsync(string connectionString, string script)
    {
        var batches = Regex.Split(script, @"^\s*GO\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase)
            .Select(b => b.Trim())
            .Where(b => b.Length > 0);
        await using var conn = new SqlConnection(connectionString);
        await conn.OpenAsync();
        foreach (var batch in batches)
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = batch;
            cmd.CommandTimeout = 60;
            await cmd.ExecuteNonQueryAsync();
        }
    }

    private static async Task<object?> ScalarAsync(SqlConnection conn, string sql)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        return await cmd.ExecuteScalarAsync();
    }

    private static async Task DropDatabaseQuietlyAsync(string masterConnectionString, string dbName)
    {
        try
        {
            SqlConnection.ClearAllPools();
            await ExecuteMasterAsync(masterConnectionString,
                $"IF DB_ID(N'{dbName}') IS NOT NULL BEGIN ALTER DATABASE [{dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{dbName}]; END");
            Console.WriteLine($"Removed isolated SQL-script check database: {dbName}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Warning: cleanup failed for {dbName}: {ex.Message}");
        }
    }
}
