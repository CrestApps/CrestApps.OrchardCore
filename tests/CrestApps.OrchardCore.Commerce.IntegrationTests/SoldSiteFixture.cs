using CrestApps.OrchardCore.Payments.Models;
using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Testing;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests;

/// <summary>
/// A store that sells sites.
/// </summary>
public sealed class SoldSiteFixture : IAsyncLifetime
{
    /// <summary>
    /// Gets the host the store and the sites it sold run on.
    /// </summary>
    public OrchardTestHost Host { get; private set; }

    /// <inheritdoc/>
    public async ValueTask InitializeAsync()
    {
        Host = await OrchardTestHost.StartAsync(new OrchardTestHostOptions
        {
            ApplicationAssembly = typeof(SoldSiteFixture).Assembly,
            Name = "sold-sites",
        });

        await Host.SetupTenantAsync(ShellSettings.DefaultShellName, OrchardTestHost.BlankRecipe, SubscriptionConstants.Features.Tenants);
    }

    /// <summary>
    /// Creates a site and records it as sold with a subscription that is paid for.
    /// </summary>
    /// <returns>The site, and the id of the subscription it runs for.</returns>
    public async Task<(TestTenant Site, string SubscriptionId)> SellSiteAsync()
    {
        var site = await Host.CreateTenantAsync(OrchardTestHost.BlankRecipe);
        var subscriptionId = "subscription-" + site.Name;
        var jobId = "job-" + site.Name;
        var now = DateTime.UtcNow;

        await InStoreAsync(async services =>
        {
            await services.GetRequiredService<ITenantProvisioningJobStore>().CreateAsync(new TenantProvisioningJob
            {
                ItemId = jobId,
                TenantName = site.Name,
                SubscriptionId = subscriptionId,
                Status = TenantProvisioningStatus.Succeeded,
                CreatedUtc = now,
            }, TestContext.Current.CancellationToken);

            await services.GetRequiredService<ISubscriptionManager>().CreateAsync(new Subscription
            {
                ItemId = subscriptionId,
                Title = "Hosted site",
                Status = SubscriptionStatus.Active,
                Currency = "USD",
                BillingDuration = 1,
                DurationType = DurationType.Month,
                CurrentPeriodStartUtc = now,
                CurrentPeriodEndUtc = now.AddMonths(1),
                Entitlements =
                [
                    new SubscriptionEntitlement
                    {
                        Kind = SubscriptionConstants.EntitlementKinds.Tenant,
                        Value = site.Name,
                        Data = new Dictionary<string, string> { [SubscriptionConstants.EntitlementData.ProvisioningJobId] = jobId },
                    },
                ],
            }, TestContext.Current.CancellationToken);
        });

        return (site, subscriptionId);
    }

    /// <summary>
    /// Runs an operation in the store and saves what it changed.
    /// </summary>
    /// <param name="operation">The operation.</param>
    /// <returns>A task.</returns>
    public Task InStoreAsync(Func<IServiceProvider, Task> operation)
        => Host.InTenantAsync(ShellSettings.DefaultShellName, operation);

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (Host is not null)
        {
            await Host.DisposeAsync();
        }
    }
}
