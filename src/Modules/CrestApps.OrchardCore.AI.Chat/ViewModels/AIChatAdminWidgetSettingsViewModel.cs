using CrestApps.OrchardCore.AI.Chat.Settings;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.AI.Chat.ViewModels;

/// <summary>
/// Represents the view model for AI chat admin widget settings.
/// </summary>
public class AIChatAdminWidgetSettingsViewModel
{
    /// <summary>
    /// Gets or sets the profile id.
    /// </summary>
    public string ProfileId { get; set; }

    /// <summary>
    /// Gets or sets the max sessions.
    /// </summary>
    public int MaxSessions { get; set; }

    /// <summary>
    /// Gets or sets how many messages the widget loads at a time.
    /// </summary>
    public int MessageCount { get; set; }

    /// <summary>
    /// Gets or sets the primary color.
    /// </summary>
    public string PrimaryColor { get; set; }

    /// <summary>
    /// Gets or sets how the widget is shown.
    /// </summary>
    public AIChatAdminWidgetDisplayMode DisplayMode { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the widget sends the page context with each message.
    /// </summary>
    public bool SendPageContext { get; set; }

    /// <summary>
    /// Gets or sets the profiles.
    /// </summary>
    [BindNever]
    public IEnumerable<SelectListItem> Profiles { get; set; } = [];
}
