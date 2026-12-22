using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.Banking.AchOrigination.ViewModels;

/// <summary>
/// The ACH returns page: its filters and the returns and notices of the page.
/// </summary>
public class AchReturnsIndexViewModel
{
    /// <summary>
    /// Gets or sets the name, trace number or code searched for.
    /// </summary>
    public string Search { get; set; }

    /// <summary>
    /// Gets or sets the kind shown; all when empty.
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets the status shown; all when empty.
    /// </summary>
    public string Status { get; set; }

    /// <summary>
    /// Gets or sets the file whose returns are shown; all when empty.
    /// </summary>
    public string FileId { get; set; }

    /// <summary>
    /// Gets or sets the returns and notices of the page.
    /// </summary>
    [BindNever]
    public AdminListContext<AchReturnItem> List { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the user may import a file.
    /// </summary>
    [BindNever]
    public bool CanImport { get; set; }
}
