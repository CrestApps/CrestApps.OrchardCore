namespace CrestApps.OrchardCore.Testing.Simulation;

/// <summary>
/// An email a test site would have sent.
/// </summary>
public sealed record RecordedEmail
{
    /// <summary>
    /// Gets the recipients, as the site wrote them.
    /// </summary>
    public string To { get; init; }

    /// <summary>
    /// Gets the recipients in copy.
    /// </summary>
    public string Cc { get; init; }

    /// <summary>
    /// Gets the recipients in blind copy.
    /// </summary>
    public string Bcc { get; init; }

    /// <summary>
    /// Gets the sender.
    /// </summary>
    public string From { get; init; }

    /// <summary>
    /// Gets the subject.
    /// </summary>
    public string Subject { get; init; }

    /// <summary>
    /// Gets the HTML body.
    /// </summary>
    public string HtmlBody { get; init; }

    /// <summary>
    /// Gets the plain text body.
    /// </summary>
    public string TextBody { get; init; }

    /// <summary>
    /// Gets the names of the attached files.
    /// </summary>
    public IReadOnlyList<string> Attachments { get; init; } = [];

    /// <summary>
    /// Gets the body: the HTML one, or the text one when there is no HTML.
    /// </summary>
    public string Body => string.IsNullOrEmpty(HtmlBody) ? TextBody : HtmlBody;
}
