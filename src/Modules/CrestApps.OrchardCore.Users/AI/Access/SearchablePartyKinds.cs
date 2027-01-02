namespace CrestApps.OrchardCore.Users.AI.Access;

/// <summary>
/// The kinds of people and organizations the caller of <see cref="FindPartyTool"/> may search, which its access rule worked
/// out, so a search without a kind covers those and no others.
/// </summary>
/// <param name="Kinds">The kinds.</param>
internal sealed record SearchablePartyKinds(IReadOnlyList<string> Kinds);
