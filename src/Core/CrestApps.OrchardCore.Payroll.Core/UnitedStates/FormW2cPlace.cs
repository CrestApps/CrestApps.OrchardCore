using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Core.UnitedStates;

/// <summary>
/// A state or local tax of a person as it was filed and as it should have been.
/// </summary>
/// <param name="Key">The place: its jurisdiction, with its code when it has one.</param>
/// <param name="Before">The amounts filed, or <see langword="null"/> for none.</param>
/// <param name="Now">The correct amounts, or <see langword="null"/> for none.</param>
public sealed record FormW2cPlace(string Key, PayrollFilingJurisdictionAmount Before, PayrollFilingJurisdictionAmount Now)
{
    /// <summary>
    /// Gets the place.
    /// </summary>
    public PayrollFilingJurisdictionAmount Known
        => Now ?? Before;

    /// <summary>
    /// Gets a value indicating whether an amount changes.
    /// </summary>
    public bool IsChanged
        => (Before?.Wages ?? 0) != (Now?.Wages ?? 0) || (Before?.Tax ?? 0) != (Now?.Tax ?? 0);
}
