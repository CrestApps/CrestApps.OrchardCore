using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.Banking.AchOrigination.ViewModels;

/// <summary>
/// The ACH files page: its filters and the files of the page.
/// </summary>
public class AchFilesIndexViewModel
{
    /// <summary>
    /// Gets or sets the file name searched for.
    /// </summary>
    public string Search { get; set; }

    /// <summary>
    /// Gets or sets the originator shown; all when empty.
    /// </summary>
    public string ProfileId { get; set; }

    /// <summary>
    /// Gets or sets the status shown; all when empty.
    /// </summary>
    public string Status { get; set; }

    /// <summary>
    /// Gets or sets the files of the page.
    /// </summary>
    [BindNever]
    public AdminListContext<AchOriginatedFile> List { get; set; }
}
