using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Subscriptions.ViewModels;

/// <summary>
/// The checkout step in which the buyer of a parent tenant's site names it and says who runs it.
/// </summary>
public class ChildTenantStepViewModel
{
    /// <summary>
    /// Gets or sets the name visitors see.
    /// </summary>
    public string SiteTitle { get; set; }

    /// <summary>
    /// Gets or sets the first part of the address.
    /// </summary>
    public string Address { get; set; }

    /// <summary>
    /// Gets or sets the name of the person who runs the site.
    /// </summary>
    public string AdminName { get; set; }

    /// <summary>
    /// Gets or sets the address the invitation goes to.
    /// </summary>
    public string AdminEmail { get; set; }

    /// <summary>
    /// Gets or sets what goes before the first part of the address.
    /// </summary>
    [BindNever]
    public string AddressStart { get; set; }

    /// <summary>
    /// Gets or sets what follows the first part of the address.
    /// </summary>
    [BindNever]
    public string AddressEnd { get; set; }
}
