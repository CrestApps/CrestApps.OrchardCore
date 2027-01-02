using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.AccountingSync.ViewModels;

public class AccountingMappingViewModel
{
    public string ProviderName { get; set; }

    public string Kind { get; set; }

    public string LocalId { get; set; }

    public string LocalName { get; set; }

    public string ExternalId { get; set; }

    public string ExternalName { get; set; }

    /// <summary>
    /// Gets or sets the customer picked as the site record (<c>Kind:Id</c> of a party).
    /// </summary>
    public string PickedCustomerId { get; set; }

    /// <summary>
    /// Gets or sets the package record picked for each kind of mapping; the one of the mapping's kind is kept.
    /// </summary>
    public Dictionary<string, string> PickedExternalIds { get; set; } = [];

    [BindNever]
    public IList<SelectListItem> Providers { get; set; } = [];

    [BindNever]
    public IList<SelectListItem> Kinds { get; set; } = [];

    /// <summary>
    /// Gets or sets a value indicating whether the chosen package is set up and can be searched.
    /// </summary>
    [BindNever]
    public bool CanPickFromPackage { get; set; }
}
