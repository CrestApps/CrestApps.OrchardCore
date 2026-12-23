using System.Collections.Concurrent;
using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Stripe.Core;
using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Environment.Shell;
using OrchardCore.Security;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests;

/// <summary>
/// A site with accounts, invoices, the test payment provider and Stripe, whose Stripe API calls are answered by
/// <see cref="StripeStandIn"/>.
/// </summary>
public sealed class AccountPaymentMethodsFixture : IAsyncLifetime
{
    private static readonly string[] _features =
    [
        UsersConstants.Feature.Account,
        AccountsConstants.MembersFeature,
        CheckoutConstants.Features.TestProvider,
        InvoicingConstants.Features.Area,
        StripeConstants.Feature.ModuleId,
        SubscriptionConstants.Features.Installments,
    ];

    private OrchardTestHost _host;

    /// <summary>
    /// Gets the stand-in for Stripe's API.
    /// </summary>
    public StripeStandIn Stripe { get; } = new();

    public async ValueTask InitializeAsync()
    {
        _host = await OrchardTestHost.StartAsync(new OrchardTestHostOptions
        {
            ApplicationAssembly = typeof(AccountPaymentMethodsFixture).Assembly,
            Name = "account-payments",
            Configuration =
            {
                ["OrchardCore:CrestApps_Stripe:IsLive"] = bool.FalseString,
                ["OrchardCore:CrestApps_Stripe:Test:PublishableKey"] = "pk_test_site",
                ["OrchardCore:CrestApps_Stripe:Test:SecretKey"] = "sk_test_site",
            },
            ConfigureOrchard = builder => builder.ConfigureServices(services => services
                .AddHttpClient(StripeConstants.HttpClientName)
                .ConfigurePrimaryHttpMessageHandler(() => new StripeStandInHandler(Stripe))),
        });

        await _host.SetupTenantAsync(ShellSettings.DefaultShellName, OrchardTestHost.BlankRecipe, _features);
    }

    public Task<T> InTenantAsync<T>(Func<IServiceProvider, Task<T>> operation)
        => _host.InTenantAsync(ShellSettings.DefaultShellName, operation);

    public Task InTenantAsync(Func<IServiceProvider, Task> operation)
        => _host.InTenantAsync(ShellSettings.DefaultShellName, operation);

    /// <summary>
    /// Signs a user in with the password every test user has.
    /// </summary>
    public Task<HttpClient> SignInAsync(string userName)
        => _host.CreateClientAsync(userName: userName, cancellationToken: TestContext.Current.CancellationToken);

    /// <summary>
    /// Creates an account with an admin, who manages its billing, and a plain member (a buyer), who doesn't.
    /// </summary>
    public async Task<TestAccount> CreateAccountAsync()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var (admin, buyer) = ("admin" + suffix, "buyer" + suffix);

        var id = await InTenantAsync(async services =>
        {
            var adminId = await OrchardTestHost.CreateUserAsync(services, admin);
            var buyerId = await OrchardTestHost.CreateUserAsync(services, buyer);
            var contentManager = services.GetRequiredService<IContentManager>();
            var account = await contentManager.NewAsync("Account");

            account.DisplayText = "Fabrikam " + suffix;
            account.Apply(new AccountMembersPart
            {
                Members =
                [
                    new AccountMember { UserId = adminId, UserName = admin, Email = admin + "@example.com", Role = AccountMemberRole.Admin },
                    new AccountMember { UserId = buyerId, UserName = buyer, Email = buyer + "@example.com", Role = AccountMemberRole.Member },
                ],
            });

            await contentManager.CreateAsync(account, VersionOptions.Published);

            return account.ContentItemId;
        });

        return new TestAccount(id, "Fabrikam " + suffix, admin, buyer);
    }

    /// <summary>
    /// Takes a permission from the Authenticated role, as a site that turned the feature on before the permission existed
    /// has it, or gives it back.
    /// </summary>
    public Task SetAuthenticatedPermissionAsync(string permission, bool granted)
        => InTenantAsync(async services =>
        {
            var roles = services.GetRequiredService<RoleManager<IRole>>();
            var role = await roles.FindByNameAsync("Authenticated");
            var claim = (await roles.GetClaimsAsync(role)).FirstOrDefault(candidate => candidate.Type == Permissions.ClaimType && candidate.Value == permission);

            if (granted && claim is null)
            {
                await roles.AddClaimAsync(role, new Claim(Permissions.ClaimType, permission));
            }
            else if (!granted && claim is not null)
            {
                await roles.RemoveClaimAsync(role, claim);
            }
        });

    public async ValueTask DisposeAsync()
    {
        if (_host is not null)
        {
            await _host.DisposeAsync();
        }
    }

    private static class Permissions
    {
        public const string ClaimType = "Permission";
    }
}

/// <summary>
/// An account of one test: its admin manages its billing, its buyer doesn't.
/// </summary>
public sealed record TestAccount(string Id, string Name, string Admin, string Buyer);

/// <summary>
/// What Stripe's API holds and was asked in a test: customers, setups on Stripe's own page, and charges.
/// </summary>
public sealed class StripeStandIn
{
    /// <summary>
    /// Gets the setups begun, by id, with the form each was begun with.
    /// </summary>
    public ConcurrentDictionary<string, Dictionary<string, string>> Setups { get; } = [];

    /// <summary>
    /// Gets the customers made, by id, with the form each was made with.
    /// </summary>
    public ConcurrentDictionary<string, Dictionary<string, string>> Customers { get; } = [];

    /// <summary>
    /// Gets the charges taken, by id, with the form each was asked with.
    /// </summary>
    public ConcurrentDictionary<string, Dictionary<string, string>> Charges { get; } = [];

    /// <summary>
    /// Gets the card kept by each setup the person finished at Stripe's page.
    /// </summary>
    public ConcurrentDictionary<string, string> FinishedSetups { get; } = [];

    /// <summary>
    /// Gets the charge taken for each idempotency key: asked again with the same key, Stripe answers with the same charge.
    /// </summary>
    public ConcurrentDictionary<string, string> ChargeKeys { get; } = [];

    /// <summary>
    /// Gets the payment methods whose charges are taken without the answer reaching the site.
    /// </summary>
    public ConcurrentDictionary<string, bool> LostAnswers { get; } = [];
}

/// <summary>
/// Answers the Stripe API calls this suite makes, in Stripe's format, from a <see cref="StripeStandIn"/>.
/// </summary>
internal sealed class StripeStandInHandler : HttpMessageHandler
{
    private readonly StripeStandIn _stripe;

    public StripeStandInHandler(StripeStandIn stripe)
    {
        _stripe = stripe;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var path = request.RequestUri.AbsolutePath;
        var id = path[(path.LastIndexOf('/') + 1)..];
        var form = request.Content is null
            ? []
            : QueryHelpers.ParseQuery(await request.Content.ReadAsStringAsync(cancellationToken)).ToDictionary(pair => pair.Key, pair => pair.Value.ToString(), StringComparer.Ordinal);
        var isPost = request.Method == HttpMethod.Post;

        if (isPost && path == "/v1/customers")
        {
            var customerId = "cus_" + Guid.NewGuid().ToString("N");
            _stripe.Customers[customerId] = form;

            return Ok(new JsonObject { ["id"] = customerId, ["object"] = "customer" });
        }

        if (path.StartsWith("/v1/customers/", StringComparison.Ordinal) && _stripe.Customers.ContainsKey(id))
        {
            return Ok(new JsonObject { ["id"] = id, ["object"] = "customer" });
        }

        if (isPost && path == "/v1/checkout/sessions")
        {
            var setupId = "cs_test_" + Guid.NewGuid().ToString("N");
            _stripe.Setups[setupId] = form;

            return Ok(Setup(setupId, form));
        }

        if (path.StartsWith("/v1/checkout/sessions/", StringComparison.Ordinal) && _stripe.Setups.TryGetValue(id, out var setup))
        {
            return Ok(Setup(id, setup));
        }

        if (path.StartsWith("/v1/payment_methods/", StringComparison.Ordinal))
        {
            return Ok(new JsonObject
            {
                ["id"] = id,
                ["object"] = "payment_method",
                ["type"] = "card",
                ["card"] = new JsonObject { ["brand"] = "visa", ["last4"] = "1881", ["exp_month"] = 12, ["exp_year"] = 2040 },
            });
        }

        if (isPost && path == "/v1/payment_intents")
        {
            var newId = "pi_" + Guid.NewGuid().ToString("N");
            var chargeId = request.Headers.TryGetValues("Idempotency-Key", out var keys)
                ? _stripe.ChargeKeys.GetOrAdd(keys.First(), newId)
                : newId;

            _stripe.Charges.TryAdd(chargeId, form);

            if (_stripe.LostAnswers.ContainsKey(form.GetValueOrDefault("payment_method", string.Empty)))
            {
                throw new HttpRequestException("The answer never arrived.");
            }

            return Ok(Charge(chargeId, _stripe.Charges[chargeId]));
        }

        // Stripe's search finds a new charge about a minute later, so in a test it finds none.
        if (path == "/v1/payment_intents/search")
        {
            return Ok(new JsonObject { ["object"] = "search_result", ["data"] = new JsonArray(), ["has_more"] = false, ["url"] = path });
        }

        if (path.StartsWith("/v1/payment_intents/", StringComparison.Ordinal) && _stripe.Charges.TryGetValue(id, out var charge))
        {
            return Ok(Charge(id, charge));
        }

        return Json(HttpStatusCode.NotFound, new JsonObject
        {
            ["error"] = new JsonObject { ["type"] = "invalid_request_error", ["code"] = "resource_missing", ["message"] = $"No such object: {request.Method} {path}" },
        });
    }

    private JsonObject Setup(string id, Dictionary<string, string> form)
    {
        var card = _stripe.FinishedSetups.GetValueOrDefault(id);
        var metadata = new JsonObject();

        foreach (var (key, value) in form.Where(pair => pair.Key.StartsWith("metadata[", StringComparison.Ordinal)))
        {
            metadata[key["metadata[".Length..^1]] = value;
        }

        return new JsonObject
        {
            ["id"] = id,
            ["object"] = "checkout.session",
            ["mode"] = form["mode"],
            ["status"] = card is null ? "open" : "complete",
            ["url"] = "https://checkout.stripe.com/c/pay/" + id,
            ["customer"] = form["customer"],
            ["metadata"] = metadata,
            ["setup_intent"] = new JsonObject
            {
                ["id"] = "seti_" + id,
                ["object"] = "setup_intent",
                ["status"] = card is null ? "requires_payment_method" : "succeeded",
                ["usage"] = "off_session",
                ["customer"] = form["customer"],
                ["payment_method"] = card,
            },
        };
    }

    private static JsonObject Charge(string id, Dictionary<string, string> form)
    {
        var amount = long.Parse(form["amount"], System.Globalization.CultureInfo.InvariantCulture);

        return new JsonObject
        {
            ["id"] = id,
            ["object"] = "payment_intent",
            ["status"] = "succeeded",
            ["amount"] = amount,
            ["amount_received"] = amount,
            ["currency"] = form["currency"].ToLowerInvariant(),
            ["customer"] = form["customer"],
            ["payment_method"] = form["payment_method"],
            ["livemode"] = false,
        };
    }

    private static HttpResponseMessage Ok(JsonObject body)
        => Json(HttpStatusCode.OK, body);

    private static HttpResponseMessage Json(HttpStatusCode status, JsonObject body)
        => new(status) { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };
}
