using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.AI.Agent.Contents.Access;

/// <summary>
/// What an ID or a handle names: a content item, or a home page that is not one. It holds only the versions the caller may
/// see.
/// </summary>
/// <param name="Latest">
/// The latest version of the content item the caller may see: the published one when they may not see drafts.
/// </param>
/// <param name="Published">The published version of the content item, when there is one.</param>
/// <param name="Handle">The handle that was given, when the item was not named by its ID.</param>
/// <param name="MatchedBy">What the handle was matched by.</param>
/// <param name="JsonPath">Where the home page is in the content item, when it is an item contained in it.</param>
/// <param name="Localizations">
/// The versions of the item's translations the caller may see, or <see langword="null"/> when the call does not ask for them.
/// </param>
internal sealed record ContentItemMatch(
    ContentItem Latest,
    ContentItem Published,
    string Handle = null,
    string MatchedBy = null,
    string JsonPath = null,
    IReadOnlyList<ContentItem> Localizations = null)
{
    /// <summary>
    /// Gets the latest version, else the published one, or <see langword="null"/> when the home page is not a content item.
    /// </summary>
    public ContentItem Current => Latest ?? Published;
}
