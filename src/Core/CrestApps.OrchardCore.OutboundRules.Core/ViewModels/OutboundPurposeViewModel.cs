using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.OutboundRules.Core.ViewModels;

/// <summary>
/// The field that asks what calls and texts are for. The shape <c>OutboundPurpose_Edit</c> shows it.
/// </summary>
public class OutboundPurposeViewModel
{
    /// <summary>
    /// Gets or sets the purpose, one of the consent purposes a person can choose.
    /// </summary>
    public string ContactPurpose { get; set; }

    /// <summary>
    /// Gets or sets the purposes the person can pick from.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> Purposes { get; set; } = [];

    /// <summary>
    /// Gets or sets a value indicating whether the person may choose anything else than marketing.
    /// </summary>
    [BindNever]
    public bool CanClaim { get; set; }

    /// <summary>
    /// Gets or sets the attributes the field's row carries, such as those a page's script reads.
    /// </summary>
    [BindNever]
    public IDictionary<string, string> RowAttributes { get; set; } = new Dictionary<string, string>();
}
