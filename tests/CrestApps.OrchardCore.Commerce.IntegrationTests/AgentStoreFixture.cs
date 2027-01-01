using CrestApps.OrchardCore.AgenticCommerce;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Customers.Core;
using CrestApps.OrchardCore.Orders.Core;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Transactions;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests;

/// <summary>
/// A store that sells in one currency, with products that leave theirs blank, which its own assistant and outside AI agents buy
/// from.
/// </summary>
public sealed class AgentStoreFixture : IAsyncLifetime
{
    public const string ProductType = "Souvenir";

    public OrchardTestHost Host { get; private set; }

    public async ValueTask InitializeAsync()
    {
        Host = await OrchardTestHost.StartAsync(new OrchardTestHostOptions
        {
            ApplicationAssembly = typeof(AgentStoreFixture).Assembly,
            Name = "agent-store",
            RunBackgroundTasks = false,
        });

        await Host.SetupTenantAsync(ShellSettings.DefaultShellName, OrchardTestHost.BlankRecipe,
        [
            OrderConstants.Features.Orders,
            CustomersConstants.Features.Customers,
            CheckoutConstants.Features.TestProvider,
            TransactionsConstants.Features.Area,
            AgenticCommerceConstants.Features.AgenticCommerce,
            AgenticCommerceConstants.Features.Acp,
        ]);

        await InTenantAsync(async services =>
        {
            await services.GetRequiredService<IContentDefinitionManager>().AlterTypeDefinitionAsync(ProductType, type => type
                .WithPart(nameof(ProductPart), part => part.WithSettings(new ProductPartSettings { DefaultCurrency = "USD" })));

            return true;
        });

        // The site makes its links from its routes, which its first request builds.
        using var client = await Host.CreateClientAsync();
        using var response = await client.GetAsync("Login");
    }

    public ValueTask DisposeAsync()
        => Host.DisposeAsync();

    public Task<T> InTenantAsync<T>(Func<IServiceProvider, Task<T>> operation)
        => Host.InTenantAsync(ShellSettings.DefaultShellName, operation);

    /// <summary>
    /// Adds a product at $153 that names no currency.
    /// </summary>
    public Task<string> CreateProductAsync()
        => InTenantAsync(async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            var product = await contentManager.NewAsync(ProductType);
            product.DisplayText = "Cuckoo clock";
            product.Alter<ProductPart>(part => part.Price = 153m);
            await contentManager.CreateAsync(product, VersionOptions.Published);

            return product.ContentItemId;
        });
}
