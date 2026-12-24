namespace CrestApps.OrchardCore.MailingLists.Services;

/// <summary>
/// A block another feature adds to the confirmation and welcome e-mails and to the confirmation page, such as a welcome
/// offer: a title, a highlighted value (such as a code), a text, until when it holds, and a link.
/// </summary>
public sealed class MailingListContentBlock
{
    /// <summary>
    /// Gets the title, such as "Your welcome offer".
    /// </summary>
    public string Title { get; init; }

    /// <summary>
    /// Gets the value shown large, such as a code.
    /// </summary>
    public string Highlight { get; init; }

    /// <summary>
    /// Gets a text that explains it.
    /// </summary>
    public string Text { get; init; }

    /// <summary>
    /// Gets until when it holds (UTC); shown in the site's time zone.
    /// </summary>
    public DateTime? UntilUtc { get; init; }

    /// <summary>
    /// Gets the text of the block's button.
    /// </summary>
    public string LinkText { get; init; }

    /// <summary>
    /// Gets where the block's button goes.
    /// </summary>
    public string LinkUrl { get; init; }
}
