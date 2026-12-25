using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.YesSql.Core.Records;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Registers the record link services.
/// </summary>
public static class RecordLinkServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="IRecordLinkService"/>, <see cref="IRecordLinkStore"/> and the record directory they read.
    /// The Resources module adds the collection, its index provider and its table; a module that makes links only
    /// registers its kinds with <see cref="RecordsServiceCollectionExtensions.AddRecordLinkKind"/>.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddRecordLinks(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddRecordDirectory();
        services.AddOptions<RecordLinkOptions>();
        services.TryAddScoped<IRecordLinkStore, YesSqlRecordLinkStore>();
        services.TryAddScoped<IRecordLinkService, RecordLinkService>();

        return services;
    }
}
