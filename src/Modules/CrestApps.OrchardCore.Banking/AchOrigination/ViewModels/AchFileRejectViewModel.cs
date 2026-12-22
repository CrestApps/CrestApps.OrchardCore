using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.Banking.AchOrigination.ViewModels;

/// <summary>
/// The page that records that the bank refused a file or that it was never sent.
/// </summary>
public class AchFileRejectViewModel
{
    /// <summary>
    /// Gets or sets why.
    /// </summary>
    public string Reason { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the person asked the bank and it did not process the file. Asked of every
    /// file but a waiting one that nobody downloaded.
    /// </summary>
    public bool NotProcessed { get; set; }

    /// <summary>
    /// Gets or sets the file.
    /// </summary>
    [BindNever]
    public AchOriginatedFile File { get; set; }

    /// <summary>
    /// Gets or sets the editor of the page's fields.
    /// </summary>
    [BindNever]
    public IShape Editor { get; set; }
}
