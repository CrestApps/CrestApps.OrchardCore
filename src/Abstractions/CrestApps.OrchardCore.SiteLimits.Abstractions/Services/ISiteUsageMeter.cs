using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.SiteLimits.Services;

/// <summary>
/// Counts one kind of thing a plan can limit. The module that owns the thing registers it with
/// <see cref="SiteLimitsServiceCollectionExtensions.AddSiteUsageMeter{TMeter}"/>.
/// </summary>
public interface ISiteUsageMeter
{
    /// <summary>
    /// Gets the kind of limit, as plans store it, such as <c>Staff</c>. Once released, it never changes.
    /// </summary>
    string Kind { get; }

    /// <summary>
    /// Gets the name people see, such as "Staff accounts".
    /// </summary>
    LocalizedString DisplayName { get; }

    /// <summary>
    /// Gets what is counted, and what happens at the limit.
    /// </summary>
    LocalizedString Description { get; }

    /// <summary>
    /// Counts what is used now.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task<long> MeasureAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Writes an amount as people read it, such as "3.2 GB".
    /// </summary>
    /// <param name="amount">The amount.</param>
    string Format(long amount)
        => amount.ToString("N0", System.Globalization.CultureInfo.CurrentCulture);
}
