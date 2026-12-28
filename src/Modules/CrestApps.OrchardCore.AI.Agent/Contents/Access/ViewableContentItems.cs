using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.AI.Agent.Contents.Access;

/// <summary>
/// The content items a call may read, each in the version its caller may see: the one item the call names, or every item
/// of the type when it names none.
/// </summary>
/// <param name="Items">The content items.</param>
internal sealed record ViewableContentItems(IReadOnlyList<ContentItem> Items);
