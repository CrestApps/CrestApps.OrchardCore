using CrestApps.Core;
using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Core.UnitedStates;

/// <summary>
/// What the federal forms need to know of an employer that no pay statement holds, stored on the employer.
/// </summary>
public sealed class UnitedStatesEmployerSettings
{
    /// <summary>
    /// Gets or sets the years the Internal Revenue Service told the employer to file Form 944 once a year in place of
    /// Form 941 each quarter.
    /// </summary>
    public IList<int> Form944Years { get; set; } = [];
}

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
