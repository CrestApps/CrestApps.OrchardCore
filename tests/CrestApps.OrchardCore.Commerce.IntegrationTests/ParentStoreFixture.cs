using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.TenantHierarchy;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.TenantHierarchy.Services;
using CrestApps.OrchardCore.Testing;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests;

/// <summary>
/// A store in a parent tenant, whose plan sells child tenants. Background tasks run when a test runs them.
/// </summary>
public class ParentStoreFixture : IAsyncLifetime
{
    /// <summary>
    /// The name and the first part of the address of the tenant that sells sites.
    /// </summary>
    public const string Store = "seller";

    /// <summary>
    /// Gets the host.
    /// </summary>
    public OrchardTestHost Host { get; private set; }

    /// <summary>
    /// Gets the address of the store.
    /// </summary>
    public Uri Address { get; private set; }

    /// <inheritdoc/>
    public async ValueTask InitializeAsync()
    {
        var options = new OrchardTestHostOptions
        {
            ApplicationAssembly = typeof(ParentStoreFixture).Assembly,
            Name = "parent-store",
            RunBackgroundTasks = false,
            ConfigureOrchard = orchardCore => orchardCore.AddTenantHierarchy(),
        };
        options.Configuration["TenantHierarchy:Scheme"] = "http";
        options.Configuration["TenantHierarchy:PlatformDomain"] = "localhost";

        Host = await OrchardTestHost.StartAsync(options);
        await Host.SetupTenantAsync(ShellSettings.DefaultShellName, OrchardTestHost.BlankRecipe, TenantHierarchyConstants.Features.Platform, "OrchardCore.Tenants.FeatureProfiles");
        await SoldSiteStore.SeedFeatureProfileAsync(Host);

        await Host.AddTenantAsync(Store, null, Store + ".localhost");
        Address = (await Host.SetupTenantAsync(Store, OrchardTestHost.BlankRecipe)).BaseAddress;
        await Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var policy = new ParentTenantPolicy { FeatureProfiles = ["sold-site"], MaxChildren = 100 };
            var (made, errors) = await services.GetRequiredService<TenantHierarchyPlatformService>().MakeParentAsync(Store, Store, "Seller", policy);
            Assert.True(made.Succeeded, $"{made.Error} {string.Join(' ', errors.Values)}");
        });
        await FillStoreAsync();
        await SetMailAsync(isOn: true);
    }

    /// <summary>
    /// Turns on what the store needs, and gives it its plans.
    /// </summary>
    protected virtual async Task FillStoreAsync()
    {
        await Host.EnableFeaturesAsync(Store, CheckoutConstants.Features.TestProvider, SubscriptionConstants.Features.Tenants, "CrestApps.OrchardCore.PayLater", "OrchardCore.Email.Smtp");
        await SoldSiteStore.SeedPlanAsync(Host, Store);
    }

    /// <summary>
    /// Turns the store's outgoing mail on, into a folder, or off.
    /// </summary>
    /// <param name="isOn">Whether mail can be sent.</param>
    public async Task SetMailAsync(bool isOn)
    {
        await Host.RunRecipeAsync(Store, new JsonObject
        {
            ["name"] = "Mail",
            ["steps"] = new JsonArray(new JsonObject
            {
                ["name"] = "Settings",
                ["EmailSettings"] = new JsonObject { ["DefaultProviderName"] = isOn ? "SMTP" : null },
                ["SmtpSettings"] = new JsonObject
                {
                    ["IsEnabled"] = isOn,
                    ["DefaultSender"] = "store@example.com",
                    ["DeliveryMethod"] = "SpecifiedPickupDirectory",
                    ["PickupDirectoryLocation"] = "outbox",
                },
            }),
        });

        // The mail settings are read when the tenant starts, as they are after a change in the admin.
        await Host.ShellHost.ReleaseShellContextAsync(Host.GetSettings(Store));
    }

    /// <summary>
    /// Signs a new customer in to the store.
    /// </summary>
    public async Task<HttpClient> CreateCustomerAsync()
    {
        var name = "customer" + Guid.NewGuid().ToString("N")[..8];

        await InStoreAsync(services => OrchardTestHost.CreateUserAsync(services, name));

        return await Host.CreateClientAsync(Address, name, cancellationToken: TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Fills in the new-site step.
    /// </summary>
    /// <param name="customer">The customer's browser.</param>
    /// <param name="address">The first part of the site's address.</param>
    /// <param name="planId">The id of the plan.</param>
    /// <returns>The id of the checkout, which is at its payment step.</returns>
    public static async Task<string> ChooseSiteAsync(HttpClient customer, string address, string planId = SoldSiteStore.PlanId)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var signup = await customer.GetStringAsync($"Subscription/Signup/{planId}", cancellationToken);
        var step = await CheckoutBrowser.PostAsync(customer, TestForm.Read(signup, "/Subscription/Signup/"));
        var form = TestForm.Read(await customer.GetStringAsync(step, cancellationToken), "/Checkout/");

        Assert.DoesNotContain(form.Fields, field => field.Key.Contains("Password", StringComparison.OrdinalIgnoreCase));

        CheckoutBrowser.Set(form.Fields, "SiteTitle", "Riverside Training");
        CheckoutBrowser.Set(form.Fields, "Address", address);
        CheckoutBrowser.Set(form.Fields, "AdminName", "Ann Owner");
        CheckoutBrowser.Set(form.Fields, "AdminEmail", address + "@example.com");

        if (form.Fields.Any(field => field.Key.EndsWith(".Accept", StringComparison.Ordinal)))
        {
            CheckoutBrowser.Set(form.Fields, "Accept", "true");
        }

        var payment = await CheckoutBrowser.PostAsync(customer, form);
        Assert.EndsWith("/Payment", payment.ToString(), StringComparison.Ordinal);

        return payment.ToString().Split('/')[^2];
    }

    /// <summary>
    /// Begins the payment of a checkout.
    /// </summary>
    /// <param name="customer">The customer's browser.</param>
    /// <param name="checkoutId">The id of the checkout.</param>
    /// <param name="payLater">Whether the customer promises to pay later.</param>
    /// <returns>What the payment page is told.</returns>
    public static async Task<(HttpStatusCode Status, string Body)> BeginPaymentAsync(HttpClient customer, string checkoutId, bool payLater = false)
    {
        using var response = await customer.PostAsJsonAsync(
            $"checkout/{checkoutId}/payment/begin",
            new { providerKey = payLater ? "pay-later" : "test", returnUrl = $"/Checkout/Confirmation/{checkoutId}", cancelUrl = $"/Checkout/{checkoutId}/Payment" },
            TestContext.Current.CancellationToken);

        return (response.StatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// Buys a site.
    /// </summary>
    /// <param name="customer">The customer's browser.</param>
    /// <param name="address">The first part of its address.</param>
    /// <param name="payLater">Whether the customer promises to pay later.</param>
    /// <returns>The job that creates it.</returns>
    public async Task<TenantProvisioningJob> BuySiteAsync(HttpClient customer, string address, bool payLater = false)
    {
        var checkoutId = await ChooseSiteAsync(customer, address);
        var (status, body) = await BeginPaymentAsync(customer, checkoutId, payLater);
        Assert.True(status == HttpStatusCode.OK, body);

        return await FinishAsync(customer, checkoutId);
    }

    /// <summary>
    /// Confirms a payment that has begun.
    /// </summary>
    /// <param name="customer">The customer's browser.</param>
    /// <param name="checkoutId">The id of the checkout.</param>
    /// <returns>The job that creates the site.</returns>
    public async Task<TenantProvisioningJob> FinishAsync(HttpClient customer, string checkoutId)
    {
        await CheckoutBrowser.PostJsonAsync(customer, $"checkout/{checkoutId}/payment/status", new { });
        using var confirmation = await customer.GetAsync($"Checkout/Confirmation/{checkoutId}", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, confirmation.StatusCode);

        return await InStoreAsync(services => services.GetRequiredService<ITenantProvisioningJobStore>().GetByCheckoutSessionAsync(checkoutId, TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// Runs the task that builds the sites that were paid for, once.
    /// </summary>
    public Task RunProvisioningAsync()
        => SoldSiteStore.RunProvisioningAsync(Host, Store);

    /// <summary>
    /// Returns a job as it is stored now.
    /// </summary>
    /// <param name="jobId">The id of the job.</param>
    public Task<TenantProvisioningJob> FindJobAsync(string jobId)
        => InStoreAsync(async services => await services.GetRequiredService<ITenantProvisioningJobStore>().FindByIdAsync(jobId, TestContext.Current.CancellationToken));

    /// <summary>
    /// Returns the child tenant a checkout paid for.
    /// </summary>
    /// <param name="job">The job.</param>
    public Task<ChildTenantInfo> FindChildAsync(TenantProvisioningJob job)
        => InStoreAsync(services => services.GetRequiredService<IChildTenantProvisioner>().FindByCreationKeyAsync("Checkout:" + job.CheckoutSessionId, TestContext.Current.CancellationToken));

    /// <summary>
    /// Runs an operation in the store.
    /// </summary>
    /// <typeparam name="T">The type of its result.</typeparam>
    /// <param name="operation">The operation.</param>
    public Task<T> InStoreAsync<T>(Func<IServiceProvider, Task<T>> operation)
        => Host.InTenantAsync(Store, operation);

    /// <summary>
    /// Counts the e-mails sent to an address.
    /// </summary>
    /// <param name="email">The address.</param>
    public int CountEmails(string email)
    {
        var outbox = Path.Combine(Host.ContentRootPath, "Sites", Store, "Emails", "outbox");

        return Directory.Exists(outbox) ? Directory.EnumerateFiles(outbox, "*.eml").Count(file => File.ReadAllText(file).Contains(email, StringComparison.Ordinal)) : 0;
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (Host is not null)
        {
            await Host.DisposeAsync();
        }

        GC.SuppressFinalize(this);
    }
}
