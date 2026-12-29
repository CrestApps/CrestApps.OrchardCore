using Microsoft.AspNetCore.Mvc.ModelBinding;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.ThemeDesigner.ViewModels;

/// <summary>
/// An editor another module owns, inside the editor of an item.
/// </summary>
public class ThemeNestedEditorViewModel
{
    [BindNever]
    public IShape Editor { get; set; }
}
