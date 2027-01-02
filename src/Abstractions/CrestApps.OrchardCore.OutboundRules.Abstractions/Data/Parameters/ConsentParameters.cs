using CrestApps.OrchardCore.Consent.Grants;

namespace CrestApps.OrchardCore.OutboundRules.Data.Parameters;

/// <summary>
/// The values of a rule of the family <see cref="OutboundRuleFamilies.Consent"/>.
/// </summary>
public sealed class ConsentParameters
{
    /// <summary>
    /// Gets or sets the weakest kind of consent the contact needs.
    /// </summary>
    public ConsentGrantKind Kind { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the wording has to name the technology, such as an artificial voice.
    /// </summary>
    public bool NamesTechnology { get; set; }

    /// <summary>
    /// Gets or sets how long an implied consent lasts, in months, by its basis. A basis that isn't named gives none.
    /// </summary>
    public Dictionary<string, int> ImpliedMonths { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}
