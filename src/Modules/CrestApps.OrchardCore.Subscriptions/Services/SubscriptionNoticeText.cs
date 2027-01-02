namespace CrestApps.OrchardCore.Subscriptions.Services;

/// <summary>
/// The text of an e-mail to a subscriber, without its greeting.
/// </summary>
/// <param name="Subject">The subject.</param>
/// <param name="Lines">The paragraphs.</param>
/// <param name="Url">Where the link at the end leads; <see langword="null"/> for no link.</param>
/// <param name="LinkText">The text of the link.</param>
/// <param name="Values">The values a template of the e-mail can use besides the ones every notice has.</param>
internal sealed record SubscriptionNoticeText(
    string Subject,
    IEnumerable<string> Lines,
    string Url,
    string LinkText,
    IReadOnlyDictionary<string, string> Values = null);
