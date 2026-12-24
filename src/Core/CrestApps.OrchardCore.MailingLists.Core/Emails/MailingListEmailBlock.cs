namespace CrestApps.OrchardCore.MailingLists.Core.Emails;

/// <summary>
/// A block another feature added to a mailing list e-mail, as the templates see it (<c>{{ Blocks }}</c>), with its end
/// already in the site's time zone.
/// </summary>
public sealed class MailingListEmailBlock
{
    /// <summary>Gets or sets the title.</summary>
    public string Title { get; set; }

    /// <summary>Gets or sets the value shown large, such as a code.</summary>
    public string Highlight { get; set; }

    /// <summary>Gets or sets the text that explains it.</summary>
    public string Text { get; set; }

    /// <summary>Gets or sets until when it holds, in the site's time zone.</summary>
    public string Until { get; set; }

    /// <summary>Gets or sets the text of the button.</summary>
    public string LinkText { get; set; }

    /// <summary>Gets or sets where the button goes.</summary>
    public string LinkUrl { get; set; }
}
