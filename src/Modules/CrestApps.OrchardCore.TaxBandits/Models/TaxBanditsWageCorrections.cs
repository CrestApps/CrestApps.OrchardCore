using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Taxation.Models;

namespace CrestApps.OrchardCore.TaxBandits.Models;

/// <summary>
/// What amended Forms W-2 correct.
/// </summary>
/// <param name="Form">Form W-2, which has the boxes.</param>
/// <param name="People">Everyone on the filed or the amended forms.</param>
public sealed record TaxBanditsWageCorrections(TaxForm Form, IReadOnlyList<FormW2cPerson> People)
{
    /// <summary>
    /// Lists the people whose form is corrected.
    /// </summary>
    /// <param name="state">The state to correct, or <see langword="null"/> for the Social Security Administration.</param>
    /// <returns>The people.</returns>
    public IReadOnlyList<FormW2cPerson> For(string state)
        =>
        [
            .. People.Where(person => person.Before is not null && (state is null
                ? person.IsTaxIdChanged || person.IsNameChanged || person.ListBoxes(Form).Count > 0
                : PlacesOf(person, state).Any(place => place.IsChanged))),
        ];

    /// <summary>
    /// Lists the states with an amount that changes.
    /// </summary>
    /// <returns>The states' two letters, in order.</returns>
    public IReadOnlyList<string> ListStates()
        =>
        [
            .. People
                .Where(person => person.Before is not null)
                .SelectMany(person => person.ListPlaces())
                .Where(place => place.IsChanged)
                .Select(place => place.Known.Region?.ToUpperInvariant())
                .Where(region => region is { Length: 5 } && region.StartsWith("US-", StringComparison.Ordinal))
                .Select(region => region[3..])
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];

    /// <summary>
    /// Lists the taxes of a person in a state and its places.
    /// </summary>
    /// <param name="person">The person.</param>
    /// <param name="state">The state's two letters.</param>
    /// <returns>The taxes, changed or not.</returns>
    public static IReadOnlyList<FormW2cPlace> PlacesOf(FormW2cPerson person, string state)
    {
        ArgumentNullException.ThrowIfNull(person);

        return [.. person.ListPlaces().Where(place => string.Equals(place.Known.Region, $"US-{state}", StringComparison.OrdinalIgnoreCase))];
    }
}
