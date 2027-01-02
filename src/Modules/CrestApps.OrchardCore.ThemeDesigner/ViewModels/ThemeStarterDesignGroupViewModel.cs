using CrestApps.OrchardCore.ThemeDesigner.Models;

namespace CrestApps.OrchardCore.ThemeDesigner.ViewModels;

/// <summary>
/// The parameters of a starter design that share a card.
/// </summary>
public class ThemeStarterDesignGroupViewModel
{
    public IReadOnlyList<ThemeStarterDesignParameter> Parameters { get; set; }

    public ThemeStarterDesignViewModel Form { get; set; }
}
