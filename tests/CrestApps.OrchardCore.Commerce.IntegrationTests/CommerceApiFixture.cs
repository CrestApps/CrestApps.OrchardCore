using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.Checkout.Handlers;
using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Environment.Shell;
using OrchardCore.Locking.Distributed;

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
    /// Gets the lock the site takes.
    /// </summary>
    public RefusableLock Locks { get; } = new();

    /// <summary>
    /// Gets what happens while a checkout is canceled.
    /// </summary>
    public CanceledCheckoutHook CanceledCheckouts { get; } = new();

    /// <summary>
    /// Gets what can keep an order from being canceled.
    /// </summary>
    public CanceledOrderHook CanceledOrders { get; } = new();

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
            ConfigureOrchard = builder => builder
                .ConfigureServices(services => services.AddSingleton<ICheckoutHandler>(CanceledCheckouts), order: int.MinValue)
                .ConfigureServices(services => services
                    .AddSingleton<IDistributedLock>(Locks)
                    .AddSingleton<IOrderEventHandler>(CanceledOrders), order: int.MaxValue)
                .ConfigureServices(services => services.AddScoped<ICheckoutHandler, BrokenCheckouts>())
                // The store's AI tools hash the shopper's network. The tests run them without the AI features that add it.
                .ConfigureServices(services => services.AddTenantRemoteAddressProtector()),
        });

        await _host.SetupTenantAsync(ShellSettings.DefaultShellName, OrchardTestHost.BlankRecipe, _features);

        // Otherwise a job after the site's start stores the key of the hashes while the recipe restarts the site, and both
        // can give a document the same id.
        await InTenantAsync(services => services.GetRequiredService<IKeyedHasher>().EnsureKeyAsync());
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

    /// <summary>
    /// Runs an operation in one of the tenants <see cref="CreateTenantAsync"/> set up.
    /// </summary>
    public Task<T> InTenantAsync<T>(TestTenant tenant, Func<IServiceProvider, Task<T>> operation)
        => _host.InTenantAsync(tenant.Name, operation);

    public Task<T> InTenantAsync<T>(Func<IServiceProvider, Task<T>> operation)
        => _host.InTenantAsync(ShellSettings.DefaultShellName, operation);

    public Task InTenantAsync(Func<IServiceProvider, Task> operation)
        => _host.InTenantAsync(ShellSettings.DefaultShellName, operation);

    /// <summary>
    /// Lists the payment issues of a checkout: its money that somebody has to look at.
    /// </summary>
    public Task<List<PaymentIssue>> ListIssuesAsync(string checkoutId)
        => InTenantAsync(async services => (await services.GetRequiredService<IPaymentIssueStore>().GetAllAsync(TestContext.Current.CancellationToken)).Where(issue => issue.ReferenceId == checkoutId).ToList());

    /// <summary>
    /// Sets up a blank tenant of its own for a class of tests, beside the sample store.
    /// </summary>
    /// <param name="recipe">The recipe with its content.</param>
    /// <param name="features">The features to enable.</param>
    /// <returns>The tenant.</returns>
    public async Task<TestTenant> CreateTenantAsync(JsonObject recipe, params string[] features)
    {
        var tenant = await _host.CreateTenantAsync(OrchardTestHost.BlankRecipe, features);

        await _host.RunRecipeAsync(tenant.Name, recipe);

        return tenant;
    }

    /// <summary>
    /// Creates a user of a tenant and a client signed in as them.
    /// </summary>
    /// <param name="tenant">The tenant.</param>
    /// <param name="userName">The user name.</param>
    /// <param name="role">The user's role.</param>
    /// <returns>The client.</returns>
    public async Task<HttpClient> CreateUserClientAsync(TestTenant tenant, string userName, string role)
    {
        await _host.InTenantAsync(tenant.Name, services => OrchardTestHost.CreateUserAsync(services, userName, role));

        return await _host.CreateClientAsync(tenant.BaseAddress, userName, cancellationToken: TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Creates a client of a tenant that isn't signed in.
    /// </summary>
    /// <param name="tenant">The tenant.</param>
    /// <returns>The client.</returns>
    public Task<HttpClient> CreateGuestClientAsync(TestTenant tenant)
        => _host.CreateClientAsync(tenant.BaseAddress, cancellationToken: TestContext.Current.CancellationToken);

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
