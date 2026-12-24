namespace CrestApps.OrchardCore.Omnichannel.Messaging.Services;

/// <summary>
/// What the workspace's search box narrows the inbox to.
/// </summary>
/// <param name="Term">The trimmed term, or <see langword="null"/> when nothing was typed.</param>
/// <param name="IsApplied">Whether the term is long enough for the inbox query to be narrowed by it.</param>
/// <param name="ContactIds">The contacts and leads whose name contains the term.</param>
/// <param name="AddressTerms">What the customer's address must contain.</param>
public sealed record MessagingInboxSearchTerms(
    string Term,
    bool IsApplied,
    IReadOnlyCollection<string> ContactIds,
    IReadOnlyCollection<string> AddressTerms);
