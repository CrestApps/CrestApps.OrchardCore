using CrestApps.Core.AI.Chat.Models;

namespace CrestApps.OrchardCore.AI.Chat.Settings;

/// <summary>
/// Represents the AI chat admin widget settings.
/// </summary>
public sealed class AIChatAdminWidgetSettings
{
    public const string DefaultPrimaryColor = "#41b670";
    public const int DefaultMaxSessions = 10;
    public const int MinMaxSessions = 1;
    public const int MaxMaxSessions = 50;
    public const int DefaultMessageCount = AIChatSessionMessagePage.DefaultMessageCount;
    public const int MinMessageCount = 1;
    public const int MaxMessageCount = AIChatSessionMessagePage.MaxMessageCount;

    /// <summary>
    /// Gets or sets the AI profile ID to use for the admin widget.
    /// </summary>
    public string ProfileId { get; set; }

    /// <summary>
    /// Gets a value indicating whether the admin widget is enabled.
    /// </summary>
    public bool IsEnabled => !string.IsNullOrWhiteSpace(ProfileId);

    /// <summary>
    /// Gets or sets the maximum number of previous sessions to display in the widget history.
    /// </summary>
    public int MaxSessions { get; set; } = DefaultMaxSessions;

    /// <summary>
    /// Gets or sets how many messages the widget loads at a time: the newest ones when it opens, and about as many older
    /// ones each time the user scrolls up.
    /// </summary>
    public int MessageCount { get; set; } = DefaultMessageCount;

    /// <summary>
    /// Gets or sets the primary color used by the admin chat widget.
    /// </summary>
    public string PrimaryColor { get; set; } = DefaultPrimaryColor;

    /// <summary>
    /// Gets or sets how the widget is shown: a floating window, or a full-height panel docked to the edge of the screen.
    /// </summary>
    public AIChatAdminWidgetDisplayMode DisplayMode { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the widget tells the AI which page the user is on with each message:
    /// the page title and address, the text the user selected, the content item being edited and the site.
    /// </summary>
    public bool SendPageContext { get; set; } = true;
}
