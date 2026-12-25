using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Invoicing.Services;

/// <summary>
/// A kind of billable item a module makes, such as approved time or rebillable expenses, by its
/// <see cref="Models.BillableItem.SourceType"/>: billing review names it in its source filter and a posting rule can
/// trust it.
/// </summary>
/// <param name="DisplayName">The name people see, such as "Time".</param>
/// <param name="Description">What the posting rule editor says about it, such as "approved time posted by time
/// approval"; <see langword="null"/> uses the name.</param>
public sealed record BillableItemSource(
    [property: JsonIgnore] LocalizationSource DisplayName,
    [property: JsonIgnore] LocalizationSource Description = null);

/// <summary>
/// The kinds of billable item the modules that are on make, by source type (<c>AddBillableItemSource</c>). Charges
/// entered by hand (<see cref="BillingReviewQuery.ManualSource"/>) are always a source.
/// </summary>
public sealed class BillableItemSourceOptions
{
    /// <summary>
    /// Gets the sources, by source type.
    /// </summary>
    public IDictionary<string, BillableItemSource> Sources { get; } = new Dictionary<string, BillableItemSource>(StringComparer.Ordinal);
}

/// <summary>
/// Registration of billable item sources.
/// </summary>
public static class BillableItemSourceExtensions
{
    /// <summary>
    /// Adds a kind of billable item a module makes, so billing review names it and posting rules can trust it.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="sourceType">The <see cref="Models.BillableItem.SourceType"/> of its items.</param>
    /// <param name="displayName">The name people see.</param>
    /// <param name="description">What a posting rule of the source approves, or <see langword="null"/>.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddBillableItemSource(this IServiceCollection services, string sourceType, LocalizationSource displayName, LocalizationSource description = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrEmpty(sourceType);
        ArgumentNullException.ThrowIfNull(displayName);

        services.Configure<BillableItemSourceOptions>(options => options.Sources[sourceType] = new BillableItemSource(displayName, description));

        return services;
    }
}
