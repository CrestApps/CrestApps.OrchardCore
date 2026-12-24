namespace CrestApps.OrchardCore.MailingLists.Services;

/// <summary>
/// What member observers add to the confirmation and welcome e-mails and to the confirmation page: values the e-mail
/// templates read as <c>{{ Values.Name }}</c>, and blocks shown in the default e-mails and on the page.
/// </summary>
public sealed class MailingListMessageAdditions
{
    /// <summary>
    /// Gets the values, by name.
    /// </summary>
    public IDictionary<string, string> Values { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets the blocks, in the order they are shown.
    /// </summary>
    public IList<MailingListContentBlock> Blocks { get; } = [];

    /// <summary>
    /// Gets whether nothing was added.
    /// </summary>
    public bool IsEmpty
        => Values.Count == 0 && Blocks.Count == 0;
}
