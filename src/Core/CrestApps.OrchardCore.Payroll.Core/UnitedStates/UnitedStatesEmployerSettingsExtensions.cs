using CrestApps.Core;
using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Core.UnitedStates;

/// <summary>
/// Reads an employer's <see cref="UnitedStatesEmployerSettings"/>.
/// </summary>
public static class UnitedStatesEmployerSettingsExtensions
{
    /// <summary>
    /// Gets an employer's United States settings, or empty ones.
    /// </summary>
    /// <param name="employer">The employer.</param>
    /// <returns>The settings.</returns>
    public static UnitedStatesEmployerSettings GetUnitedStatesSettings(this Employer employer)
        => employer is not null && employer.TryGet<UnitedStatesEmployerSettings>(out var settings) && settings is not null ? settings : new UnitedStatesEmployerSettings();
}
