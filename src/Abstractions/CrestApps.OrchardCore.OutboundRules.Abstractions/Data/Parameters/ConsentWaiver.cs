using CrestApps.OrchardCore.Consent.Grants;

namespace CrestApps.OrchardCore.OutboundRules.Data.Parameters;

/// <summary>
/// A consent that sets a rule aside, such as the written consent that exempts a call from a national registry.
/// </summary>
public sealed class ConsentWaiver
{
    /// <summary>
    /// Gets or sets the weakest kind of consent that does.
    /// </summary>
    public ConsentGrantKind Kind { get; set; }

    /// <summary>
    /// Gets or sets the basis an implied consent needs, such as <c>purchase</c>; empty for any.
    /// </summary>
    public string Basis { get; set; }

    /// <summary>
    /// Gets or sets how many months after it was given it still does; <see langword="null"/> while the consent lasts.
    /// </summary>
    public int? WithinMonths { get; set; }
}
