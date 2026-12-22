using CrestApps.OrchardCore.FollowUps.Models;

namespace CrestApps.OrchardCore.FollowUps.Services;

/// <summary>
/// A notice a kind's handler sends the follow-up's recipient through <see cref="IFollowUpNoticeSender"/>.
/// </summary>
public sealed class FollowUpNotice
{
    /// <summary>
    /// Gets or sets the follow-up.
    /// </summary>
    public FollowUp FollowUp { get; set; }

    /// <summary>
    /// Gets or sets the subject line.
    /// </summary>
    public string Subject { get; set; }

    /// <summary>
    /// Gets or sets a one-line summary, the notification's summary.
    /// </summary>
    public string Summary { get; set; }

    /// <summary>
    /// Gets or sets the text of the notice.
    /// </summary>
    public string Text { get; set; }

    /// <summary>
    /// Gets or sets the HTML of an e-mail notice; optional.
    /// </summary>
    public string Html { get; set; }

    /// <summary>
    /// Gets or sets the page the notice links to, application-relative (<c>~/...</c>) for a site user; optional.
    /// </summary>
    public string Url { get; set; }
}
