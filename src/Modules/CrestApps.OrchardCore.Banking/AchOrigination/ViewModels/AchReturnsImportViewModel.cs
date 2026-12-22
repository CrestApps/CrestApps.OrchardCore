using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.Banking.AchOrigination.ViewModels;

/// <summary>
/// The page that imports the bank's file of returns and notices of change.
/// </summary>
public class AchReturnsImportViewModel
{
    /// <summary>
    /// Gets or sets the file.
    /// </summary>
    public IFormFile File { get; set; }

    /// <summary>
    /// Gets or sets the text of the file, pasted.
    /// </summary>
    public string Text { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the notices of change correct the bank accounts at once.
    /// </summary>
    public bool ApplyNotices { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the user may correct bank accounts.
    /// </summary>
    [BindNever]
    public bool CanApplyNotices { get; set; }

    /// <summary>
    /// Gets or sets what the import did.
    /// </summary>
    [BindNever]
    public AchReturnImportResult Result { get; set; }

    /// <summary>
    /// Gets or sets the editor of the page's fields.
    /// </summary>
    [BindNever]
    public IShape Editor { get; set; }
}
