using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.YesSql.Core.Retention;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Data;

namespace CrestApps.OrchardCore.ContentTransfer.Ledger;

/// <summary>
/// Registration helpers for the import ledger.
/// </summary>
public static class ImportLedgerServiceCollectionExtensions
{
    /// <summary>
    /// Registers the ledger, the runs, their export and the deletion of old dry runs.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddImportLedger(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(ImportLedgerConstants.CollectionName));
        services.AddIndexProvider<ImportLedgerEntryIndexProvider>();
        services.AddIndexProvider<ImportLedgerAliasIndexProvider>();
        services.AddIndexProvider<ImportRunIndexProvider>();
        services.TryAddScoped<IImportLedger, ImportLedger>();
        services.TryAddScoped<IImportRunStore, ImportRunStore>();
        services.TryAddScoped<IImportLedgerExporter, ImportLedgerExporter>();
        services.AddExternalRecordSource<ImportLedgerRecordSource>();
        services.AddRetentionPolicy<ImportLedgerRetentionPolicy>();

        return services;
    }

    /// <summary>
    /// Registers the words an importer's codes are shown with.
    /// </summary>
    /// <typeparam name="TText">The words.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddImportLedgerText<TText>(this IServiceCollection services)
        where TText : class, IImportLedgerText
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IImportLedgerText, TText>());

        return services;
    }
}
