using CrestApps.Core;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Core.Canada;

/// <summary>
/// The insurable hours and earnings of one pay period of a record of employment.
/// </summary>
public sealed class RecordOfEmploymentPeriod
{
    /// <summary>Gets or sets the first day.</summary>
    public DateOnly Start { get; set; }

    /// <summary>Gets or sets the last day.</summary>
    public DateOnly End { get; set; }

    /// <summary>Gets or sets the insurable hours.</summary>
    public decimal Hours { get; set; }

    /// <summary>Gets or sets the insurable earnings.</summary>
    public decimal Earnings { get; set; }
}
