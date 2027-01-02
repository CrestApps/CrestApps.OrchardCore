using CrestApps.OrchardCore.SiteBackups.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.SiteBackups.ViewModels;

/// <summary>
/// The weekly try on the settings page.
/// </summary>
public class SiteDrillSettingsViewModel
{
    /// <summary>
    /// Gets or sets whether one site is restored to a scratch place each week.
    /// </summary>
    public bool TryWeekly { get; set; }

    /// <summary>
    /// Gets or sets the newest try, or <see langword="null"/>.
    /// </summary>
    [BindNever]
    public SiteRestore Newest { get; set; }

    /// <summary>
    /// Gets or sets why it failed, in words.
    /// </summary>
    [BindNever]
    public string Problem { get; set; }
}
