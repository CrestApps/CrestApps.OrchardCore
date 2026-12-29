using OrchardCore.Rules;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// What a layer of a profile consists of, besides the name and description of its item. It is written as Orchard
/// Core exports a layer, so one of the site's own can be copied from an export.
/// </summary>
internal sealed class ThemeLayer
{
    /// <summary>
    /// Gets or sets the conditions that must all be met for the widgets of the layer to show. Without any they never do.
    /// </summary>
    public Rule LayerRule { get; set; }
}
