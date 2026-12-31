using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Testing;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests;

/// <summary>
/// One real Orchard Core host for the commerce API suite: the Default tenant set up blank, given the online store
/// sample (products with stock, shipping zones, coupons) and the commerce API features, and driven over HTTP on a
/// loopback port the way a phone app or headless storefront would.
/// </summary>
public sealed class CommerceApiFixture : IAsyncLifetime
{
    private static readonly string[] _features =
    [
        "OrchardCore.Recipes",
        "CrestApps.OrchardCore.Checkout.TestProvider",
        "CrestApps.OrchardCore.Products.Api",
        "CrestApps.OrchardCore.Carts.Api",
        "CrestApps.OrchardCore.Inventory.Api",
        "CrestApps.OrchardCore.Checkout.Api",
        "CrestApps.OrchardCore.Orders.Api",
        "CrestApps.OrchardCore.Customers.Api",
        "CrestApps.OrchardCore.Shipping.Api",
        "CrestApps.OrchardCore.Commerce.Webhooks",
        "CrestApps.OrchardCore.Commerce.StoreProfile",
        "CrestApps.OrchardCore.AgenticCommerce",
        "CrestApps.OrchardCore.AgenticCommerce.Acp",
        "CrestApps.OrchardCore.AgenticCommerce.Ucp",
    ];

    /// <summary>
    /// The SKU of <see cref="AgentsProductId"/>, which is what an agent buys it by.
    /// </summary>
    public const string AgentsSku = "AGENT-TESTS";

    private OrchardTestHost _host;

    /// <summary>
    /// Gets the id of the product the tests buy that go through an agent or the assistant. It never sells out: the sample's
    /// own products are scarce, and the other tests need what is left of them.
    /// </summary>
    public string AgentsProductId { get; private set; }

    public IShellHost ShellHost => _host.ShellHost;

    public Uri BaseAddress => _host.BaseAddress;

    /// <summary>
    /// Gets the password of the tenant's administrator.
    /// </summary>
    public const string Password = TestSiteLogin.Password;

    public async ValueTask InitializeAsync()
    {
        _host = await OrchardTestHost.StartAsync(new OrchardTestHostOptions
        {
            ApplicationAssembly = typeof(CommerceApiFixture).Assembly,
            Name = "commerce",
        });

        await _host.SetupTenantAsync(ShellSettings.DefaultShellName, OrchardTestHost.BlankRecipe, _features);
        await InTenantAsync(services => OrchardTestHost.RunHarvestedRecipeAsync(services, "ProductListingStore"));

        using var client = CreateClient();
        var sampleId = await GuestCheckoutApiTests.FindPurchasableAsync(client);

        AgentsProductId = await InTenantAsync(async services =>
        {
            var contents = services.GetRequiredService<IContentManager>();
            var product = await contents.CloneAsync(await contents.GetAsync(sampleId));

            product.DisplayText = "Agents' product";
            product.Alter<ProductPart>(part => part.Sku = AgentsSku);
            product.Alter<InventoryPart>(part => part.TrackInventory = false);

            await contents.UpdateAsync(product);
            await contents.PublishAsync(product);

            return product.ContentItemId;
        });
    }

    /// <summary>
    /// Runs an operation in the tenant, with an HTTP context, as one of its background jobs would.
    /// </summary>
    public Task<HttpClient> CreateAdminClientAsync(CancellationToken cancellationToken)
        => _host.CreateClientAsync(userName: TestSiteLogin.UserName, password: Password, cancellationToken: cancellationToken);

    /// <summary>
    /// Creates a client that acts as a visitor's browser: it keeps cookies, isn't signed in and doesn't follow redirects.
    /// </summary>
    public Task<HttpClient> CreateBrowserClientAsync(CancellationToken cancellationToken)
        => _host.CreateClientAsync(cancellationToken: cancellationToken);

    /// <summary>
    /// Creates a customer, with no role, and a client that acts as the browser they are signed in with.
    /// </summary>
    public async Task<(string UserId, HttpClient Browser)> CreateCustomerAsync(CancellationToken cancellationToken)
    {
        var userName = "customer" + Guid.NewGuid().ToString("N")[..8];
        var userId = await InTenantAsync(services => OrchardTestHost.CreateUserAsync(services, userName));

        return (userId, await _host.CreateClientAsync(userName: userName, cancellationToken: cancellationToken));
    }

    public Task<T> InTenantAsync<T>(Func<IServiceProvider, Task<T>> operation)
        => _host.InTenantAsync(ShellSettings.DefaultShellName, operation);

    public Task InTenantAsync(Func<IServiceProvider, Task> operation)
        => _host.InTenantAsync(ShellSettings.DefaultShellName, operation);

    /// <summary>
    /// Creates a client of the commerce API: a guest until it's given a bearer token. It keeps the guest tokens the API
    /// hands back, the way an app keeps them between calls.
    /// </summary>
    public ApiClient CreateClient()
        => new(new HttpClient { BaseAddress = new Uri(BaseAddress, "api/commerce/v1/") });

    public async ValueTask DisposeAsync()
    {
        if (_host is not null)
        {
            await _host.DisposeAsync();
        }
    }
}

/// <summary>
/// A client of the commerce API that keeps the guest cart and checkout tokens it's handed.
/// </summary>
public sealed class ApiClient : IDisposable
{
    private readonly HttpClient _http;

    public ApiClient(HttpClient http)
    {
        _http = http;
    }

    public string CartToken { get; set; }

    public string CheckoutToken { get; set; }

    public string Bearer { get; set; }

    public Task<ApiResponse> GetAsync(string path)
        => SendAsync(HttpMethod.Get, path, body: null);

    public Task<ApiResponse> PostAsync(string path, object body = null, string idempotencyKey = null)
        => SendAsync(HttpMethod.Post, path, body, idempotencyKey);

    public Task<ApiResponse> PutAsync(string path, object body)
        => SendAsync(HttpMethod.Put, path, body);

    public Task<ApiResponse> PatchAsync(string path, object body)
        => SendAsync(HttpMethod.Patch, path, body);

    public Task<ApiResponse> DeleteAsync(string path)
        => SendAsync(HttpMethod.Delete, path, body: null);

    public async Task<ApiResponse> SendAsync(HttpMethod method, string path, object body, string idempotencyKey = null)
    {
        using var request = new HttpRequestMessage(method, path);

        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        if (CartToken is not null)
        {
            request.Headers.Add("X-Cart-Token", CartToken);
        }

        if (CheckoutToken is not null)
        {
            request.Headers.Add("X-Checkout-Token", CheckoutToken);
        }

        if (idempotencyKey is not null)
        {
            request.Headers.Add("Idempotency-Key", idempotencyKey);
        }

        if (Bearer is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Bearer);
        }

        using var response = await _http.SendAsync(request, TestContext.Current.CancellationToken);

        if (response.Headers.TryGetValues("X-Cart-Token", out var cart))
        {
            CartToken = cart.First();
        }

        if (response.Headers.TryGetValues("X-Checkout-Token", out var checkout))
        {
            CheckoutToken = checkout.First();
        }

        var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        return new ApiResponse((int)response.StatusCode, string.IsNullOrEmpty(text) ? null : JsonNode.Parse(text), text);
    }

    public void Dispose()
        => _http.Dispose();
}

/// <summary>
/// An answer of the API: its status and its JSON.
/// </summary>
public sealed record ApiResponse(int Status, JsonNode Json, string Text)
{
    public override string ToString()
        => $"{Status} {Text}";
}

[CollectionDefinition(Name)]
public sealed class CommerceApiCollection : ICollectionFixture<CommerceApiFixture>
{
    public const string Name = "Commerce API";
}
