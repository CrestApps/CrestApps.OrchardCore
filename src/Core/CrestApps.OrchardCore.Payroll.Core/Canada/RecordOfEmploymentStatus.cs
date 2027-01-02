using CrestApps.Core;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Core.Canada;

/// <summary>
/// The status of a record of employment.
/// </summary>
public enum RecordOfEmploymentStatus
{
    /// <summary>Being prepared; it can still change.</summary>
    Draft,

    /// <summary>Sent to Service Canada; it is kept as it was sent.</summary>
    Issued,
}
