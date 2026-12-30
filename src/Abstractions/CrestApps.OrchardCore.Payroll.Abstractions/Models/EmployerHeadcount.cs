using System.Text.Json.Serialization;
using CrestApps.Core;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Addresses.Models;

namespace CrestApps.OrchardCore.Payroll.Models;

/// <summary>
/// How many people an employer has in a jurisdiction from a day on, counted the way the agency counts them.
/// </summary>
public sealed class EmployerHeadcount
{
    /// <summary>
    /// Gets or sets the jurisdiction, such as US-WA, or a country for the whole business.
    /// </summary>
    public string Jurisdiction { get; set; }

    /// <summary>
    /// Gets or sets the first pay date the number applies to.
    /// </summary>
    public DateOnly EffectiveFrom { get; set; }

    /// <summary>
    /// Gets or sets the number of people.
    /// </summary>
    public int Employees { get; set; }
}
