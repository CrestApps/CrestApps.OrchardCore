using CrestApps.OrchardCore.Agreements.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Agreements.ViewModels;

/// <summary>
/// Why someone changes an agreement in force, and from when. Its fields have the names of <see cref="AgreementAmendment"/>,
/// so what is wrong with them is shown next to them.
/// </summary>
public class AgreementAmendmentViewModel
{
    /// <summary>Gets or sets why the agreement is changed; empty when nothing is said.</summary>
    public string Reason { get; set; }

    /// <summary>Gets or sets the day the change takes effect, today or before; empty for today.</summary>
    public DateOnly? EffectiveDate { get; set; }

    /// <summary>Gets or sets the agreement's day, the last one a change may take effect on.</summary>
    [BindNever]
    public DateOnly Today { get; set; }
}
