using CrestApps.OrchardCore.Banking.EftOrigination.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.Banking.EftOrigination.ViewModels;

/// <summary>
/// The page that corrects the number of an originator's next file.
/// </summary>
public class EftFileNumberViewModel
{
    /// <summary>
    /// Gets or sets the number of the next file.
    /// </summary>
    public int NextNumber { get; set; }

    /// <summary>
    /// Gets or sets the number of the last file, if there was one.
    /// </summary>
    [BindNever]
    public int? LastNumber { get; set; }

    /// <summary>
    /// Gets or sets the originator.
    /// </summary>
    [BindNever]
    public EftOriginatorProfile Originator { get; set; }

    /// <summary>
    /// Gets or sets the editor of the page's fields.
    /// </summary>
    [BindNever]
    public IShape Editor { get; set; }
}
