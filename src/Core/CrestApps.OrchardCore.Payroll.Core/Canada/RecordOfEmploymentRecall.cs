using CrestApps.Core;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Core.Canada;

/// <summary>
/// Whether the person of a record of employment is expected back.
/// </summary>
public enum RecordOfEmploymentRecall
{
    /// <summary>Nobody knows yet.</summary>
    Unknown,

    /// <summary>The person isn't coming back.</summary>
    NotReturning,

    /// <summary>The person is expected on a day.</summary>
    Date,
}
