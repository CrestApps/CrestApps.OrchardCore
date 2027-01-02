using CrestApps.OrchardCore.Boards.Services;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.Boards.ViewModels;

/// <summary>
/// The list of boards.
/// </summary>
public class BoardsIndexViewModel
{
    /// <summary>
    /// Gets or sets the boards the user may open.
    /// </summary>
    [BindNever]
    public AdminListContext List { get; set; }

    /// <summary>
    /// Gets or sets the source the list is narrowed to, if any.
    /// </summary>
    [BindNever]
    public IBoardSource Source { get; set; }

    /// <summary>
    /// Gets or sets the sources the user may create boards of.
    /// </summary>
    [BindNever]
    public IList<IBoardSource> CreatableSources { get; set; } = [];
}
