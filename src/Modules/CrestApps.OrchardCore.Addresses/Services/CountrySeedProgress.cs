using System.Text.Json;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;

namespace CrestApps.OrchardCore.Addresses.Services;

/// <summary>
/// How far <see cref="CountrySeedStep"/> got, kept in the step's cursor between its runs.
/// </summary>
internal sealed class CountrySeedProgress
{
    // A country that keeps failing is tried again once an hour at most.
    private const int MaxRunsToSkip = 60;

    /// <summary>
    /// Gets or sets the codes of the countries left to seed, the next one first.
    /// </summary>
    public IReadOnlyCollection<string> Remaining { get; set; } = [.. CountryProvider.GetCountries().Select(country => country.Code)];

    /// <summary>
    /// Gets or sets how many countries in a row failed since the last one that was seeded.
    /// </summary>
    public int FailedRuns { get; set; }

    /// <summary>
    /// Gets or sets how many runs to let pass before the next try.
    /// </summary>
    public int RunsToSkip { get; set; }

    /// <summary>
    /// Reads the progress of a step, which has every country left when it has not run yet.
    /// </summary>
    /// <param name="context">What the step keeps.</param>
    /// <returns>The progress.</returns>
    public static CountrySeedProgress Read(ResumableStepContext context)
        => string.IsNullOrEmpty(context.Cursor)
            ? new CountrySeedProgress()
            : JsonSerializer.Deserialize<CountrySeedProgress>(context.Cursor);

    /// <summary>
    /// Keeps the progress for the next run.
    /// </summary>
    /// <param name="context">What the step keeps.</param>
    public void Write(ResumableStepContext context)
        => context.Cursor = JsonSerializer.Serialize(this);

    /// <summary>
    /// Counts a run that ended at a country that failed. Once every country left has failed since the last one that was
    /// seeded, each wait is twice as long as the one before.
    /// </summary>
    /// <param name="seededAny">Whether the run seeded a country before that.</param>
    public void Fail(bool seededAny)
    {
        FailedRuns = seededAny ? 1 : FailedRuns + 1;

        var waits = Math.Max(0, FailedRuns - Remaining.Count);
        RunsToSkip = waits > 5 ? MaxRunsToSkip : (1 << waits) - 1;
    }

    /// <summary>
    /// Returns the countries left to seed.
    /// </summary>
    /// <returns>The countries.</returns>
    public IEnumerable<CountryInfo> GetRemainingCountries()
        => CountryProvider.GetCountries().IntersectBy(Remaining, country => country.Code, StringComparer.Ordinal);
}
