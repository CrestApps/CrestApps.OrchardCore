using Microsoft.AspNetCore.Mvc.ModelBinding;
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
