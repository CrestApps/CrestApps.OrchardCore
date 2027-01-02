namespace CrestApps.OrchardCore.Rates.Models;

/// <summary>
/// Where a rate card stands.
/// </summary>
public enum RateCardStatus
{
    /// <summary>Being prepared: it prices nothing.</summary>
    Draft,

    /// <summary>In force in its dates.</summary>
    Active,

    /// <summary>No longer used: it prices nothing.</summary>
    Retired,
}
