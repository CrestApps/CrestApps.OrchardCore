using CrestApps.OrchardCore.SiteLimits.Services;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Tests.SiteLimits;

/// <summary>
/// A meter whose count a test sets.
/// </summary>
internal sealed class CountingMeter : ISiteUsageMeter
{
    public string Kind { get; init; } = "Staff";

    public long Used { get; set; }

    public bool Fails { get; set; }

    public int Measured { get; private set; }

    public LocalizedString DisplayName
        => new(Kind, $"{Kind} accounts");

    public LocalizedString Description
        => new("Description", "Counted.");

    public Task<long> MeasureAsync(CancellationToken cancellationToken = default)
    {
        Measured++;

        return Fails ? throw new InvalidOperationException("The meter is broken.") : Task.FromResult(Used);
    }
}
