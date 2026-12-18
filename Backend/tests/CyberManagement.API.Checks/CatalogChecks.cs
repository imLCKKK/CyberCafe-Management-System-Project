using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using CyberManagement.Application.DTOs.Catalog;
using CyberManagement.Infrastructure.Persistance;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

internal static class CatalogChecks
{
    public static async Task<int> RunAsync(IServiceProvider services, TestServer server, HttpClient client,
        IReadOnlyDictionary<string, string> tokens, string customerToken)
    {
        var checks = 0;
        var admin = tokens["Admin"];
        var categoryBody = new { name = "CATALOG_TEST", isActive = true };
        foreach (var path in new[] { "/api/admin/products", "/api/admin/categories", "/api/menu" })
            await Status("Anonymous read " + path, HttpStatusCode.Unauthorized, await Send(HttpMethod.Get, path, null));
        foreach (var path in new[] { "/api/admin/products", "/api/admin/categories" })
        {
            await Status("Customer admin read " + path, HttpStatusCode.Forbidden, await Send(HttpMethod.Get, path, customerToken));
            foreach (var (role, token) in tokens)
                await Status(role + " catalog read", role == "Technician" ? HttpStatusCode.Forbidden : HttpStatusCode.OK,
                    await Send(HttpMethod.Get, path, token));
        }
        foreach (var token in tokens.Values)
            await Status("Employee cannot use customer menu", HttpStatusCode.Forbidden, await Send(HttpMethod.Get, "/api/menu", token));

        using var created = await Send(HttpMethod.Post, "/api/admin/categories", admin, categoryBody);
        await Status("Create category", HttpStatusCode.Created, created);
        var category = (await created.Content.ReadFromJsonAsync<CategoryDto>())!;
        object ProductBody(decimal price = 30000, bool active = true, int? categoryId = null) =>
            new { name = "TEST_Mì bò", categoryId = categoryId ?? category.Id, currentPrice = price, isActive = active };
        const string imageUrl = "/food/mi-xao-bo-v1.640.jpg";
        using var productResponse = await Send(HttpMethod.Post, "/api/admin/products", admin,
            new { name = "TEST_Mì bò", categoryId = category.Id, currentPrice = 30000, isActive = true, imageUrl = $" {imageUrl} " });
        await Status("Create product", HttpStatusCode.Created, productResponse);
        var product = (await productResponse.Content.ReadFromJsonAsync<ProductDto>())!;
        Check("New product starts with zero stock", product.StockQuantity == 0);
        Check("Create trims image URL", product.ImageUrl == imageUrl);

        foreach (var path in new[] { "/api/admin/categories", "/api/admin/products" })
        {
            var body = path.EndsWith("products") ? ProductBody() : categoryBody;
            var id = path.EndsWith("products") ? product.Id : category.Id;
            foreach (var (role, token) in tokens.Where(p => p.Key is not ("Admin" or "Manager")))
            {
                await Status(role + " cannot create", HttpStatusCode.Forbidden, await Send(HttpMethod.Post, path, token, body));
                await Status(role + " cannot update", HttpStatusCode.Forbidden, await Send(HttpMethod.Put, $"{path}/{id}", token, body));
                await Status(role + " cannot delete", HttpStatusCode.Forbidden, await Send(HttpMethod.Delete, $"{path}/{id}", token));
            }
            await Status("Customer cannot write", HttpStatusCode.Forbidden, await Send(HttpMethod.Post, path, customerToken, body));
            await Status("Anonymous cannot write", HttpStatusCode.Unauthorized, await Send(HttpMethod.Post, path, null, body));
        }
        foreach (var price in new[] { -1m, 0.5m, 1_000_000_000m })
            await Status("Invalid VND price " + price, HttpStatusCode.BadRequest,
                await Send(HttpMethod.Post, "/api/admin/products", admin, ProductBody(price)));
        foreach (var invalid in new[] { "javascript:alert(1)", "data:image/png;base64,AAA", "file:///photo.jpg", "//example.test/image.jpg", "/food\\image.jpg", "/food/a\nb.jpg", "food/image.jpg", "https://user:password@example.test/image.jpg", "/" + new string('x', 500) })
            await Status("Invalid image URL", HttpStatusCode.BadRequest, await Send(HttpMethod.Post, "/api/admin/products", admin,
                new { name = "Bad image", categoryId = category.Id, currentPrice = 30000, isActive = true, imageUrl = invalid }));
        await Status("Unknown category", HttpStatusCode.Conflict, await Send(HttpMethod.Post, "/api/admin/products", admin, ProductBody(categoryId: int.MaxValue)));
        await Status("Invalid category ID", HttpStatusCode.BadRequest, await Send(HttpMethod.Post, "/api/admin/products", admin, ProductBody(categoryId: 0)));
        await Status("Missing required price", HttpStatusCode.BadRequest, await Send(HttpMethod.Post, "/api/admin/products", admin,
            new { name = "Missing price", categoryId = category.Id, isActive = true }));
        await Status("Price cannot be null", HttpStatusCode.BadRequest, await Send(HttpMethod.Post, "/api/admin/products", admin,
            new { name = "Null price", categoryId = category.Id, currentPrice = (decimal?)null, isActive = true }));
        await Status("Cannot inject stock", HttpStatusCode.BadRequest, await Send(HttpMethod.Put, $"/api/admin/products/{product.Id}", admin,
            new { name = "Injected", categoryId = category.Id, currentPrice = 1, isActive = true, stockQuantity = 999 }));
        foreach (var name in new[] { " ", new string('x', 151) })
            await Status("Invalid name", HttpStatusCode.BadRequest, await Send(HttpMethod.Post, "/api/admin/categories", admin, new { name, isActive = true }));
        await Status("Missing product", HttpStatusCode.NotFound, await Send(HttpMethod.Put, "/api/admin/products/2147483647", admin, ProductBody()));
        await Status("Missing category", HttpStatusCode.NotFound, await Send(HttpMethod.Delete, "/api/admin/categories/2147483647", admin));

        // Fresh request/scope, with the same product IDs used by inventory and menu.
        await using (var scope = services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            (await db.Products.SingleAsync(p => p.ProductId == product.Id)).Stock = 7;
            await db.SaveChangesAsync();
        }
        await using (var customer = await RealtimeTestPeer.ConnectAsync(server, customerToken))
        {
            await Status("Manager edits price", HttpStatusCode.OK, await Send(HttpMethod.Put, $"/api/admin/products/{product.Id}", tokens["Manager"], ProductBody(35000)));
            await ExpectMenuChanged(customer, "a price update");
        }
        var menu = await Menu();
        Check("Menu uses persisted price and inventory", menu.Products.Single(p => p.Id == product.Id) is { CurrentPrice: 35000, StockQuantity: 7 });
        Check("An older caller can edit price without clearing image", menu.Products.Single(p => p.Id == product.Id).ImageUrl == imageUrl);
        using var adminReload = await Send(HttpMethod.Get, "/api/admin/products", admin);
        var reloaded = (await adminReload.Content.ReadFromJsonAsync<ProductDto[]>())!.Single(p => p.Id == product.Id);
        Check("Reload uses SQL price, name and stock", reloaded.CurrentPrice == 35000 && reloaded.StockQuantity == 7 && reloaded.Name == "TEST_Mì bò");
        Check("Admin reload includes persisted image", reloaded.ImageUrl == imageUrl);
        await Status("Explicit null clears image", HttpStatusCode.OK, await Send(HttpMethod.Put, $"/api/admin/products/{product.Id}", admin,
            new { name = "TEST_Mì bò", categoryId = category.Id, currentPrice = 35000, isActive = true, imageUrl = (string?)null }));
        Check("Menu reload observes cleared image", (await Menu()).Products.Single(p => p.Id == product.Id).ImageUrl is null);
        await Status("Restore image", HttpStatusCode.OK, await Send(HttpMethod.Put, $"/api/admin/products/{product.Id}", admin,
            new { name = "TEST_Mì bò", categoryId = category.Id, currentPrice = 35000, isActive = true, imageUrl }));
        await using var menuObserver = await RealtimeTestPeer.ConnectAsync(server, customerToken);
        await Status("Disable product", HttpStatusCode.NoContent, await Send(HttpMethod.Delete, $"/api/admin/products/{product.Id}", admin));
        await ExpectMenuChanged(menuObserver, "disabling a product");
        Check("Disabled product is absent from menu", !(await Menu()).Products.Any(p => p.Id == product.Id));
        await Status("Re-enable zero-price product", HttpStatusCode.OK, await Send(HttpMethod.Put, $"/api/admin/products/{product.Id}", admin, ProductBody(0)));
        await ExpectMenuChanged(menuObserver, "re-enabling a product");
        Check("Zero-price product remains selectable", (await Menu()).Products.Any(p => p.Id == product.Id && p.CurrentPrice == 0));
        await Status("Disable category", HttpStatusCode.NoContent, await Send(HttpMethod.Delete, $"/api/admin/categories/{category.Id}", admin));
        await ExpectMenuChanged(menuObserver, "disabling a category");
        menu = await Menu();
        Check("Disabled category hides its products", !menu.Categories.Any(c => c.Id == category.Id) && !menu.Products.Any(p => p.Id == product.Id));
        await Status("Cannot assign inactive category", HttpStatusCode.Conflict, await Send(HttpMethod.Post, "/api/admin/products", admin, ProductBody()));
        await Status("Manager reactivates category", HttpStatusCode.OK, await Send(HttpMethod.Put, $"/api/admin/categories/{category.Id}", tokens["Manager"], categoryBody));
        await ExpectMenuChanged(menuObserver, "re-enabling a category");
        Check("Category reactivation restores active products", (await Menu()).Products.Any(p => p.Id == product.Id));
        await using (var scope = services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Check("Catalog operations preserve stock and historical row", await db.Products.AnyAsync(p => p.ProductId == product.Id && p.Stock == 7));
            Check("Image is stored on the same SQL product row", await db.Products.AnyAsync(p => p.ProductId == product.Id && p.ImageUrl == imageUrl));
            Check("Invalid requests did not insert products", await db.Products.CountAsync(p => p.CategoryId == category.Id) == 1);
        }
        return checks;

        async Task ExpectMenuChanged(RealtimeTestPeer customer, string operation)
        {
            var notification = await customer.NextAsync();
            Check($"Customer receives MenuChanged after {operation}",
                notification.GetProperty("target").GetString() == "MenuChanged"
                && notification.GetProperty("arguments")[0].GetProperty("entityId").GetInt32() == 0);
        }

        async Task<MenuDto> Menu()
        {
            using var response = await Send(HttpMethod.Get, "/api/menu", customerToken);
            await Status("Customer reads menu", HttpStatusCode.OK, response);
            return (await response.Content.ReadFromJsonAsync<MenuDto>())!;
        }
        async Task<HttpResponseMessage> Send(HttpMethod method, string path, string? token, object? body = null)
        {
            using var request = new HttpRequestMessage(method, path);
            if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (body is not null) request.Content = JsonContent.Create(body);
            return await client.SendAsync(request);
        }
        async Task Status(string name, HttpStatusCode expected, HttpResponseMessage response)
        {
            if (response.StatusCode != expected) throw new Exception($"{name}: expected {expected}, got {response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
            Check(name, true);
        }
        void Check(string name, bool passed)
        {
            if (!passed) throw new Exception("Catalog check failed: " + name);
            checks++;
            Console.WriteLine("PASS Catalog: " + name);
        }
    }
}
