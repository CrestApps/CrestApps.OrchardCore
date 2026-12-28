using CrestApps.OrchardCore.ThemeDesigner.Models;

namespace CrestApps.OrchardCore.ThemeDesigner.ViewModels;

/// <summary>
/// What is live beside what the draft has.
/// </summary>
public class ThemeDesignCompareViewModel
{
    public ThemeDesignChangeKind Kind { get; set; }

    public string Name { get; set; }

    public ThemeDesignChangeStatus? Status { get; set; }

    public ThemeDesignSourceViewModel Live { get; set; }

    public ThemeDesignSourceViewModel Draft { get; set; }
}
