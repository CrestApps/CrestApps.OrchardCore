using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Core.Models;
using CrestApps.OrchardCore.AI.Core.Services;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Records;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.AI.Chat.Services;

/// <summary>
/// A published content item with an <see cref="AIProfilePart"/>, such as an AI chat widget, puts its profile in front of
/// site visitors. Reads every published item of the content types that carry the part.
/// </summary>
internal sealed class PublishedContentAIProfileReachProvider : IAIProfileReachProvider
{
    private readonly IContentDefinitionManager _contentDefinitionManager;
    private readonly ISession _session;

    /// <summary>
    /// Initializes a new instance of the <see cref="PublishedContentAIProfileReachProvider"/> class.
    /// </summary>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    /// <param name="session">The YesSql session.</param>
    public PublishedContentAIProfileReachProvider(IContentDefinitionManager contentDefinitionManager, ISession session)
    {
        _contentDefinitionManager = contentDefinitionManager;
        _session = session;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<string>> GetReachAsync(AIProfile profile, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(profile?.ItemId))
        {
            return [];
        }

        var partNamesByType = (await _contentDefinitionManager.ListTypeDefinitionsAsync())
            .Select(type => (type.Name, PartNames: type.Parts
                .Where(part => part.PartDefinition?.Name == nameof(AIProfilePart))
                .Select(part => part.Name)
                .ToArray()))
            .Where(type => type.PartNames.Length > 0)
            .ToDictionary(type => type.Name, type => type.PartNames, StringComparer.Ordinal);

        if (partNamesByType.Count == 0)
        {
            return [];
        }

        var typeNames = partNamesByType.Keys.ToArray();
        var items = await _session.Query<ContentItem, ContentItemIndex>(index => index.Published && index.ContentType.IsIn(typeNames)).ListAsync(cancellationToken);

        return items.Any(item => partNamesByType.TryGetValue(item.ContentType, out var partNames) &&
            partNames.Any(partName => string.Equals(item.Get<AIProfilePart>(partName)?.ProfileId, profile.ItemId, StringComparison.Ordinal)))
            ? ["a published content item, such as a chat widget, shows it to visitors"]
            : [];
    }
}
