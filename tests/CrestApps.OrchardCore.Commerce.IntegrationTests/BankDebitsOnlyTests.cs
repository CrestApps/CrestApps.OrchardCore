using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.BankDebits;
using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Transactions;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests;

/// <summary>
/// A site that turns on Pay by Bank Account and nothing else but another payment method.
/// </summary>
public sealed class BankDebitsOnlyTests
{
    [Fact]
    public async Task ACheckout_IsOpenedWithAnotherPaymentMethod()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;

        await using var host = await OrchardTestHost.StartAsync(new OrchardTestHostOptions
        {
            ApplicationAssembly = typeof(BankDebitsOnlyTests).Assembly,
            Name = "bank-debits-only",
            RunBackgroundTasks = false,
        });

        await host.SetupTenantAsync(ShellSettings.DefaultShellName, OrchardTestHost.BlankRecipe, [CheckoutConstants.Features.TestProvider, CheckoutBankDebitsConstants.Features.Area]);

        var transactionId = await host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var manager = services.GetRequiredService<ITransactionManager>();
            var transaction = await manager.NewAsync(cancellationToken: cancellationToken);

            transaction.Title = "A balance";
            transaction.Currency = "USD";
            transaction.Amount = 50m;
            await manager.CreateAsync(transaction, cancellationToken);

            return transaction.ItemId;
        });

        // Act
        var (all, available) = await host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var providers = services.GetRequiredService<ICheckoutPaymentProviderResolver>().GetProviders();
            var session = await services.GetRequiredService<ICheckoutEngine>().StartAsync(new StartCheckoutRequest
            {
                ReferenceType = TransactionsConstants.ReferenceTypes.Transaction,
                ReferenceId = transactionId,
            }, cancellationToken);
            var chosen = await CheckoutPaymentMethodSelector.GetAvailableAsync(providers, session, services.GetRequiredService<ITestPaymentAccess>(), cancellationToken);

            return (providers.Select(provider => provider.Key).ToArray(), chosen.Select(provider => provider.Key).ToArray());
        });

        // Assert: a bank account pays only for a payer who has one.
        Assert.Contains(CheckoutBankDebitsConstants.ProviderKey, all);
        Assert.DoesNotContain(CheckoutBankDebitsConstants.ProviderKey, available);
        Assert.NotEmpty(available);
    }
}
