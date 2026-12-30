using CrestApps.Core;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.SensitiveData;

namespace CrestApps.OrchardCore.Payroll.Models;

/// <summary>
/// Where a person lived from a day on.
/// </summary>
public sealed class PayrollResidence
{
    /// <summary>
    /// Gets or sets the first day the person lived there; the earliest date for the address they had before the first move
    /// on file.
    /// </summary>
    public DateOnly FirstDay { get; set; }

    /// <summary>
    /// Gets or sets the address.
    /// </summary>
    public Address Address { get; set; }
}
