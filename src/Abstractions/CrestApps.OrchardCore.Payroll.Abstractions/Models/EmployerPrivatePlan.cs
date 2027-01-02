using System.Text.Json.Serialization;
using CrestApps.Core;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Addresses.Models;

namespace CrestApps.OrchardCore.Payroll.Models;

/// <summary>
/// A private plan an agency approved in place of its program: the program's contributions aren't taken while it lasts.
/// </summary>
public sealed class EmployerPrivatePlan
{
    /// <summary>
    /// Gets or sets the program, as the rule names it, such as US-CT-PFML, or the code of a tax.
    /// </summary>
    public string Program { get; set; }

    /// <summary>
    /// Gets or sets the approval, such as its number, or the insurer.
    /// </summary>
    public string Approval { get; set; }

    /// <summary>
    /// Gets or sets the first pay date it covers.
    /// </summary>
    public DateOnly EffectiveFrom { get; set; }

    /// <summary>
    /// Gets or sets the last pay date it covers, or <see langword="null"/>.
    /// </summary>
    public DateOnly? EffectiveTo { get; set; }
}
