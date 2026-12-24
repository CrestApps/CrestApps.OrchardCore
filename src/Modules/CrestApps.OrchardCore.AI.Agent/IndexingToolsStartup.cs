using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Agent.Indexing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Indexing.Core;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Agent;

/// <summary>
/// Registers the tools that list, read, save, synchronize, rebuild and delete search index profiles, when the Indexing
/// feature is on.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Indexing)]
public sealed class IndexingToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="IndexingToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public IndexingToolsStartup(IStringLocalizer<IndexingToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ListIndexProfilesTool>(ListIndexProfilesTool.TheName)
            .WithTitle(S["List index profiles"])
            .WithDescription(S["Lists the search index profiles (name, provider, type, index name, indexed content types, created date) with an optional name or provider filter, and the provider and type combinations available to create a new one. Use it to find an index before searching, querying or rebuilding it."])
            .WithCategory(S["Search management"])
            .AsRead()
            .RequirePermission(IndexingPermissions.ManageIndexes)
            .Selectable();

        services.AddCoreAITool<GetIndexProfileTool>(GetIndexProfileTool.TheName)
            .WithTitle(S["Get index profile"])
            .WithDescription(S["Returns one index profile with all its settings (content types, culture, latest or published, analyzer, default search fields) and the names of the indexed fields. Use it before writing a search query or changing the profile."])
            .WithCategory(S["Search management"])
            .AsRead()
            .RequirePermission(IndexingPermissions.ManageIndexes)
            .Selectable();

        services.AddCoreAITool<SaveIndexProfileTool>(SaveIndexProfileTool.TheName)
            .WithTitle(S["Save index profile"])
            .WithDescription(S["Creates an index profile for a provider and type (for example Lucene and Content) or updates an existing one by ID or name. Creating also creates the physical index and starts indexing in the background; the index name, provider and type cannot be changed afterwards."])
            .WithCategory(S["Search management"])
            .AsWrite()
            .RequirePermission(IndexingPermissions.ManageIndexes)
            .Selectable();

        services.AddCoreAITool<SynchronizeIndexProfileTool>(SynchronizeIndexProfileTool.TheName)
            .WithTitle(S["Synchronize index profile"])
            .WithDescription(S["Triggers a background synchronization of one or more indexes, or with `reset` re-indexes every item from the beginning while keeping the existing entries. Use it when search results are stale; use `rebuildIndexProfile` only when the index structure changed."])
            .WithCategory(S["Search management"])
            .AsWrite()
            .RequirePermission(IndexingPermissions.ManageIndexes)
            .Selectable();

        services.AddCoreAITool<RebuildIndexProfileTool>(RebuildIndexProfileTool.TheName)
            .WithTitle(S["Rebuild index profile"])
            .WithDescription(S["Deletes and recreates the physical index of one or more index profiles and re-indexes everything in the background. Search on those indexes returns incomplete results until indexing finishes."])
            .WithCategory(S["Search management"])
            .AsDestructive()
            .RequirePermission(IndexingPermissions.ManageIndexes)
            .Selectable();

        services.AddCoreAITool<DeleteIndexProfileTool>(DeleteIndexProfileTool.TheName)
            .WithTitle(S["Delete index profile"])
            .WithDescription(S["Deletes one or more index profiles together with their physical indexes. Check first that no saved query, the site search settings or a content picker uses the index."])
            .WithCategory(S["Search management"])
            .AsDestructive()
            .RequirePermission(IndexingPermissions.ManageIndexes)
            .Selectable();
    }
}
