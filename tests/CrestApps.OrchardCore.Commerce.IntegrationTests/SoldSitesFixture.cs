using System.Net;
using System.Net.Http.Json;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Testing;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests;

/// <summary>
/// The site of <see cref="SoldSiteStore"/>, whose customers buy through its checkout over HTTP. Background tasks run when a
/// test says so.
/// </summary>
public sealed class SoldSitesFixture : IAsyncLifetime
{
    /// <summary>
    /// The user name of the administrator a buyer enters for the new site. The password is the test login's.
    /// </summary>
    public const string SiteAdministrator = "owner";

    /// <summary>
    /// Gets the host the store runs on.
    /// </summary>
    public OrchardTestHost Host { get; private set; }

    public async ValueTask InitializeAsync()
    {
        Host = await OrchardTestHost.StartAsync(new OrchardTestHostOptions
        {
            ApplicationAssembly = typeof(SoldSitesFixture).Assembly,
            Name = "sold-sites",
            RunBackgroundTasks = false,
        });

        await Host.SetupTenantAsync(ShellSettings.DefaultShellName, OrchardTestHost.BlankRecipe, SoldSiteStore.Features);
        await SoldSiteStore.SeedAsync(Host);
    }

    /// <summary>
    /// Creates a customer and signs them in.
    /// </summary>
    /// <returns>The customer's client.</returns>
    public async Task<HttpClient> CreateCustomerAsync()
    {
        var name = "customer" + Guid.NewGuid().ToString("N")[..8];

        await InStoreAsync(services => OrchardTestHost.CreateUserAsync(services, name));

        return await Host.CreateClientAsync(userName: name, cancellationToken: TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Buys a site through the store's own checkout, as a browser does, and pays for it.
    /// </summary>
    /// <param name="customer">The customer's client.</param>
    /// <param name="payLater">Whether the customer promises to pay instead.</param>
    /// <returns>The site's provisioning job, not run yet.</returns>
    public async Task<TenantProvisioningJob> BuySiteAsync(HttpClient customer, bool payLater = false)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var siteName = "site" + Guid.NewGuid().ToString("N")[..8];

        // The plan's sign-up button starts the checkout.
        var signup = await customer.GetStringAsync($"Subscription/Signup/{SoldSiteStore.PlanId}", cancellationToken);
        var step = await CheckoutBrowser.PostAsync(customer, TestForm.Read(signup, "/Subscription/Signup/"));

        // The new-site step.
        var form = TestForm.Read(await customer.GetStringAsync(step, cancellationToken), "/Checkout/");
        CheckoutBrowser.Set(form.Fields, "TenantName", siteName);
        CheckoutBrowser.Set(form.Fields, "TenantTitle", "Site of a test");
        CheckoutBrowser.Set(form.Fields, "AdminUsername", SiteAdministrator);
        CheckoutBrowser.Set(form.Fields, "AdminEmail", SiteAdministrator + "@example.com");
        CheckoutBrowser.Set(form.Fields, "AdminPassword", TestSiteLogin.Password);
        CheckoutBrowser.Set(form.Fields, "ConfirmPassword", TestSiteLogin.Password);
        var payment = await CheckoutBrowser.PostAsync(customer, form);
        Assert.EndsWith("/Payment", payment.ToString(), StringComparison.Ordinal);

        // The payment, begun and confirmed by the page's script.
        var checkoutId = payment.ToString().Split('/')[^2];
        await CheckoutBrowser.PostJsonAsync(customer, $"checkout/{checkoutId}/payment/begin", new { providerKey = payLater ? "pay-later" : "test", returnUrl = $"/Checkout/Confirmation/{checkoutId}", cancelUrl = $"/Checkout/{checkoutId}/Payment" });
        await CheckoutBrowser.PostJsonAsync(customer, $"checkout/{checkoutId}/payment/status", new { });

        using var confirmation = await customer.GetAsync($"Checkout/Confirmation/{checkoutId}", cancellationToken);
        Assert.Equal(HttpStatusCode.OK, confirmation.StatusCode);

        var job = await InStoreAsync(services => services.GetRequiredService<ITenantProvisioningJobStore>().GetByCheckoutSessionAsync(checkoutId, cancellationToken));

        Assert.Equal((siteName, payLater ? TenantProvisioningStatus.AwaitingPayment : TenantProvisioningStatus.Pending), (job?.TenantName, job?.Status));

        return job;
    }

    public Task<TenantProvisioningJob> FindJobAsync(string jobId)
        => InStoreAsync(async services => await services.GetRequiredService<ITenantProvisioningJobStore>().FindByIdAsync(jobId, TestContext.Current.CancellationToken));

    public Task<Subscription> FindSubscriptionAsync(string subscriptionId)
        => InStoreAsync(async services => await services.GetRequiredService<ISubscriptionManager>().FindByIdAsync(subscriptionId, TestContext.Current.CancellationToken));

    public Task<T> InStoreAsync<T>(Func<IServiceProvider, Task<T>> operation)
        => Host.InTenantAsync(ShellSettings.DefaultShellName, operation);

    public async ValueTask DisposeAsync()
    {
        if (Host is not null)
        {
            await Host.DisposeAsync();
        }
    }
}
