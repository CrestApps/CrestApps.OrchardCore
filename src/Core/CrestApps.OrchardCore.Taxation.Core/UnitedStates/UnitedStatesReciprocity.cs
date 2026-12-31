using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Taxation.Core.UnitedStates;

/// <summary>
/// The agreements between states that leave the income tax on wages to the state a person lives in. Each comes from the
/// withholding guide or certificate of the state a person works in, or, where that one could not be read (Kentucky and
/// Michigan), from the guide of the state on the other side of the agreement; <c>tests/fixtures/tax</c> has the pages. An
/// agreement covers the state's tax, not a county's or a city's.
/// </summary>
public static class UnitedStatesReciprocity
{
    // The state of the work, the form its employer keeps, and the states whose residents it doesn't withhold on.
    private static readonly (string Work, string Certificate, string[] Homes)[] _agreements =
    [
        ("US-DC", "D-4A", ["US-MD", "US-VA"]),
        ("US-IA", "44-016", ["US-IL"]),
        ("US-IL", "IL-W-5-NR", ["US-IA", "US-KY", "US-MI", "US-WI"]),
        ("US-IN", "WH-47", ["US-KY", "US-MI", "US-OH", "US-PA", "US-WI"]),
        ("US-KY", null, ["US-IL", "US-IN", "US-MI", "US-OH", "US-VA", "US-WI", "US-WV"]),
        ("US-MD", "MW507", ["US-DC", "US-PA", "US-VA", "US-WV"]),
        ("US-MI", null, ["US-IL", "US-IN", "US-KY", "US-MN", "US-OH", "US-WI"]),
        ("US-MN", "MWR", ["US-MI", "US-ND"]),
        ("US-MT", "MW-4", ["US-ND"]),
        ("US-ND", "NDW-R", ["US-MN", "US-MT"]),
        ("US-NJ", "NJ-165", ["US-PA"]),
        ("US-OH", "IT 4", ["US-IN", "US-KY", "US-MI", "US-PA", "US-WV"]),
        ("US-PA", "REV-419", ["US-IN", "US-MD", "US-NJ", "US-OH", "US-VA", "US-WV"]),
        ("US-VA", "VA-4", ["US-DC", "US-KY", "US-MD", "US-PA", "US-WV"]),
        ("US-WI", "W-220", ["US-IL", "US-IN", "US-KY", "US-MI"]),
        ("US-WV", "WV IT-104NR", ["US-KY", "US-MD", "US-OH", "US-PA", "US-VA"]),
    ];

    /// <summary>
    /// Gets the agreements.
    /// </summary>
    public static IReadOnlyList<IncomeTaxReciprocity> All { get; } =
        [.. _agreements.SelectMany(state => state.Homes.Select(home => new IncomeTaxReciprocity(home, state.Work, state.Certificate)))];

    /// <summary>
    /// Registers the agreements.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddUnitedStatesReciprocity(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        return services.Configure<IncomeTaxReciprocityOptions>(options =>
        {
            foreach (var agreement in All.Where(agreement => !options.Agreements.Contains(agreement)))
            {
                options.Agreements.Add(agreement);
            }
        });
    }
}
