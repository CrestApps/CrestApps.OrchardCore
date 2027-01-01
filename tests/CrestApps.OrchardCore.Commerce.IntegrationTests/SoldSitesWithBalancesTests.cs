using CrestApps.OrchardCore.Checkout.Handlers;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests;

/// <summary>
/// A store that sells sites and takes every kind of balance: gift cards, store credit, points, accounts and booking deposits.
/// Giving up a sold site asks each what it is, and some of them use services that tell the sold sites of a payment.
/// </summary>
public sealed class SoldSitesWithBalancesTests
{
    [Fact]
    public async Task TheServicesOfSoldSites_AreCreated_WithEveryKindOfBalanceOn()
    {
        // Arrange
        await using var host = await OrchardTestHost.StartAsync(new OrchardTestHostOptions
        {
            ApplicationAssembly = typeof(SoldSitesWithBalancesTests).Assembly,
            Name = "sold-sites-balances",
            RunBackgroundTasks = false,
        });

        await host.SetupTenantAsync(ShellSettings.DefaultShellName, OrchardTestHost.BlankRecipe,
        [
            .. SoldSiteStore.Features,
            "CrestApps.OrchardCore.Accounts.B2B",
            "CrestApps.OrchardCore.Bookings",
            "CrestApps.OrchardCore.Customers.StoreCredit",
            "CrestApps.OrchardCore.Customers.Loyalty",
            "CrestApps.OrchardCore.Orders.GiftCards",
        ]);

        await host.InTenantAsync(ShellSettings.DefaultShellName, services =>
        {
            // Act
            Assert.NotNull(services.GetRequiredService<TenantProvisioningPaymentRelease>());
            Assert.NotNull(services.GetRequiredService<ITenantProvisioningService>());
            Assert.NotEmpty(services.GetServices<ISubscriptionLifecycleHandler>());
            Assert.NotEmpty(services.GetServices<ICheckoutHandler>());
            Assert.NotEmpty(services.GetServices<ITransactionEventHandler>());

            // Assert
            var balances = services.GetServices<ICheckoutTenderProvider>().ToArray();

            Assert.Equal(5, balances.Length);
            Assert.Equal(["account-terms", "booking-balance"], balances.Where(balance => balance.DefersPayment).Select(balance => balance.Key).Order(StringComparer.Ordinal));

            return Task.CompletedTask;
        });
    }
}
