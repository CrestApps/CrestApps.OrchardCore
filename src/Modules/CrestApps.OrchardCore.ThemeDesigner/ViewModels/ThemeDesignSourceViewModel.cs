namespace CrestApps.OrchardCore.ThemeDesigner.ViewModels;

/// <summary>
/// The source text of a template or site resource, with a site resource's settings.
/// </summary>
public class ThemeDesignSourceViewModel
{
    public string Text { get; set; }

    public IReadOnlyList<KeyValuePair<string, string>> Settings { get; set; } = [];
}
