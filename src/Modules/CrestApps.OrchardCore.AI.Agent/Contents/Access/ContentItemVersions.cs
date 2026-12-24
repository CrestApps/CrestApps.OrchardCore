using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.AI.Agent.Contents.Access;

/// <summary>
/// The stored versions of one content item.
/// </summary>
/// <param name="Current">The latest version, else the published one, else the newest one.</param>
/// <param name="All">Every version the caller may see, the newest first.</param>
internal sealed record ContentItemVersions(ContentItem Current, IReadOnlyList<ContentItem> All);
