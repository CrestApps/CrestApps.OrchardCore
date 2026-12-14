using CrestApps.Core.Handlers;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AccountingSync;
using CrestApps.OrchardCore.AccountingSync.Core.Services;
using CrestApps.OrchardCore.AccountingSync.Models;
using CrestApps.OrchardCore.AccountingSync.Services;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Webhooks;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Registers the accounting sync services.
/// </summary>
public static class AccountingSyncCoreServiceCollectionExtensions
{
    /// <summary>
    /// Adds the accounting sync: the mappings, the sync log on a leased work queue, the exporters, the payment importer,
    /// the observer that queues issued invoices and credit notes, and the provider inbox handler of the webhooks. The
    /// queue registers the index provider of its leases; the caller registers the mapping and log index providers.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddAccountingSyncCore(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddLeasedWorkQueue<AccountingSyncEntry>(options =>
        {
            options.CollectionName = AccountingSyncConstants.LogCollectionName;

            // The queue is the sync log: a completed entry stays, as the record that the document went out once.
            options.RemoveCompletedItems = false;
            options.MaxAttempts = 10;
        });

        services.TryAddScoped<AccountingMappingStore>();
        services.TryAddScoped<AccountingSyncEntryStore>();
        services.TryAddScoped<IAccountingMappingManager, AccountingMappingManager>();
        services.TryAddScoped<ICatalogManager<AccountingMapping>>(serviceProvider => serviceProvider.GetRequiredService<IAccountingMappingManager>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<AccountingMapping>, AccountingMappingHandler>());
        services.TryAddScoped<IAccountingSyncService, DefaultAccountingSyncService>();
        services.TryAddScoped<AccountingSyncProcessor>();
        services.TryAddScoped<AccountingDocumentExporter>();
        services.TryAddScoped<AccountingPaymentImporter>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IInvoiceObserver, AccountingInvoiceObserver>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IProviderWebhookInboxHandler, AccountingWebhookInboxHandler>());

        return services;
    }
}
