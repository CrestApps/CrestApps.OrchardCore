using OrchardCore.ContentManagement;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.ThemeDesigner.ViewModels;

/// <summary>
/// A widget of a profile on a page of the site. The alternates <c>ThemeProfileWidget__[ContentType]</c> and
/// <c>ThemeProfileWidget__Zone__[Zone]</c> change what is around it.
/// </summary>
public class ThemeProfileWidgetViewModel : ShapeViewModel
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ThemeProfileWidgetViewModel"/> class.
    /// </summary>
    public ThemeProfileWidgetViewModel()
        : base("ThemeProfileWidget")
    {
    }

    /// <summary>
    /// Gets or sets the name of the widget.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets whether the name renders as a heading.
    /// </summary>
    public bool ShowName { get; set; }

    /// <summary>
    /// Gets or sets the zone.
    /// </summary>
    public string Zone { get; set; }

    /// <summary>
    /// Gets or sets the content.
    /// </summary>
    public ContentItem Widget { get; set; }

    /// <summary>
    /// Gets or sets the shape of the content.
    /// </summary>
    public IShape Content { get; set; }
}
