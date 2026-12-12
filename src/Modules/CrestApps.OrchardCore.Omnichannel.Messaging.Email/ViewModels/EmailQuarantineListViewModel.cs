using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.ViewModels;

/// <summary>
/// The list of quarantined emails.
/// </summary>
public class EmailQuarantineListViewModel
{
    /// <summary>
    /// Gets or sets the search.
    /// </summary>
    public string Search { get; set; }

    /// <summary>
    /// Gets or sets how many emails match.
    /// </summary>
    public int TotalCount { get; set; }

    /// <summary>
    /// Gets or sets the rows, the filters and the pager the <c>admin-list</c> tag renders.
    /// </summary>
    [BindNever]
    public AdminListContext List { get; set; }
}

/// <summary>
/// The filters at the end of the quarantine list's toolbar.
/// </summary>
public class EmailQuarantineFiltersViewModel
{
    /// <summary>
    /// Gets or sets the id of the form the filters submit.
    /// </summary>
    public string FormId { get; set; }

    /// <summary>
    /// Gets or sets the statuses.
    /// </summary>
    public IList<SelectListItem> Statuses { get; set; } = [];

    /// <summary>
    /// Gets or sets the causes.
    /// </summary>
    public IList<SelectListItem> Causes { get; set; } = [];
}

/// <summary>
/// The settings of the email channel's workflow tasks; each task uses the ones it has.
/// </summary>
public class EmailTaskViewModel
{
    /// <summary>
    /// Gets or sets the quarantined email, by id (Liquid).
    /// </summary>
    public string QuarantineItemId { get; set; }
}

/// <summary>
/// The editor of an address's inbound sender throttle, on its Email tab.
/// </summary>
public class EmailInboundThrottleViewModel
{
    /// <summary>
    /// Gets or sets how many emails one sender may send in the window; zero turns the throttle off.
    /// </summary>
    public int MaxMessages { get; set; }

    /// <summary>
    /// Gets or sets the window, in minutes.
    /// </summary>
    public int WindowMinutes { get; set; }
}
