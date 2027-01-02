using System.Text.Json.Nodes;
using CrestApps.OrchardCore.ContentFields.Taxonomies;
using CrestApps.OrchardCore.KnowledgeBase.Indexes;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.KnowledgeBase.Lifecycle;

/// <summary>
/// Reads whether an article's category is governed: the category or one above it carries
/// <see cref="KnowledgeCategoryGovernancePart.RequiresApproval"/>.
/// </summary>
public class KnowledgeArticleGovernance
{
    private readonly IServiceProvider _services;

    /// <summary>
    /// Initializes a new instance of the <see cref="KnowledgeArticleGovernance"/> class.
    /// </summary>
    /// <param name="services">The services; the content manager is resolved when used, as a content handler uses this
    /// class and the content manager is built from the content handlers.</param>
    public KnowledgeArticleGovernance(IServiceProvider services)
    {
        _services = services;
    }

    /// <summary>
    /// Returns whether publishing an article needs approval.
    /// </summary>
    /// <param name="article">The article.</param>
    /// <returns>Whether its category, or one above it, is governed.</returns>
    public virtual async Task<bool> IsGovernedAsync(ContentItem article)
    {
        var termId = KnowledgeArticleIndexProvider.CategoryOf(article);

        if (string.IsNullOrEmpty(termId)
            || ((JsonObject)article.Content)?[article.ContentType]?[KnowledgeBaseConstants.CategoryField]?["TaxonomyContentItemId"]?.GetValue<string>() is not { Length: > 0 } taxonomyId
            || await _services.GetRequiredService<IContentManager>().GetAsync(taxonomyId, VersionOptions.Published) is not { } taxonomy)
        {
            return false;
        }

        var tree = TaxonomyTermTree.From(taxonomy);
        var node = tree.Nodes.FirstOrDefault(candidate => candidate.Id == termId);

        if (node is null)
        {
            return false;
        }

        var byId = tree.Nodes.ToDictionary(candidate => candidate.Id, StringComparer.Ordinal);

        foreach (var id in new[] { node.Id }.Concat(node.AncestorIds ?? []))
        {
            if (byId.GetValueOrDefault(id)?.Content?[KnowledgeLifecycleConstants.GovernancePartName]?["RequiresApproval"] is JsonValue value
                && value.TryGetValue<bool>(out var requiresApproval)
                && requiresApproval)
            {
                return true;
            }
        }

        return false;
    }
}
