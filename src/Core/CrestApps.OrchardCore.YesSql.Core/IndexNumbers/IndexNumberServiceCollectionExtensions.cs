using CrestApps.OrchardCore.YesSql.Core.IndexNumbers;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Lets a feature read index rows that hold amounts and other numbers with decimals.
/// </summary>
public static class IndexNumberServiceCollectionExtensions
{
    /// <summary>
    /// Makes index rows with <see cref="decimal"/>, <see cref="double"/> or <see cref="float"/> columns readable on SQLite,
    /// where one column can hold whole numbers and numbers with decimals as different types and reading both threw. Call it
    /// in every startup that registers the provider of such an index; calling it again changes nothing.
    /// </summary>
    /// <param name="services">The tenant's services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddIndexNumberReading(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        IndexNumberReader.Register();

        return services;
    }
}
