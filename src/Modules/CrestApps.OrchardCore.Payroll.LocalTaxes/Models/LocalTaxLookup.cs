using CrestApps.OrchardCore.Geo.Models;

namespace CrestApps.OrchardCore.Payroll.LocalTaxes.Models;

/// <summary>
/// What a lookup of a person's addresses found.
/// </summary>
/// <param name="Home">The home's areas, or <see langword="null"/> when it wasn't found.</param>
/// <param name="Work">The place of work's areas, or <see langword="null"/> when it wasn't found.</param>
/// <param name="Suggestions">The codes of the certificates.</param>
/// <param name="Rules">The taxes of a city or county of its own at one of the addresses.</param>
public sealed record LocalTaxLookup(AddressAreaMatch Home, AddressAreaMatch Work, IReadOnlyList<LocalTaxSuggestion> Suggestions, IReadOnlyList<LocalTaxRuleAtAddress> Rules);
