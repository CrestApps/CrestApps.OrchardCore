using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.KnowledgeBase.Models;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.KnowledgeBase.Lifecycle;

/// <summary>
/// Fingerprints what an approver of an article reviews: its title and all its content, the parts and fields a site added
/// to the type included, so none of them is published unreviewed. Only what the site itself keeps on the article is left
/// out: its state, the review reminder already sent and the readers' answers.
/// </summary>
internal static class KnowledgeArticleFingerprint
{
    private static readonly (string Part, string Property)[] _bookkeeping =
    [
        (KnowledgeLifecycleConstants.PartName, nameof(KnowledgeArticleLifecyclePart.State)),
        (KnowledgeLifecycleConstants.PartName, nameof(KnowledgeArticleLifecyclePart.ReviewReminderSentFor)),
        (KnowledgeBaseConstants.PartName, nameof(KnowledgeArticlePart.HelpfulCount)),
        (KnowledgeBaseConstants.PartName, nameof(KnowledgeArticlePart.NotHelpfulCount)),
    ];

    /// <summary>
    /// Returns the fingerprint of an article. An article read back from the database gives the one it had when it was
    /// saved, whatever the order of its properties.
    /// </summary>
    /// <param name="article">The article.</param>
    /// <returns>The fingerprint.</returns>
    public static string Compute(ContentItem article)
    {
        ArgumentNullException.ThrowIfNull(article);

        // Written as it is stored, so a value set in memory and the same value read back are alike.
        var content = JsonNode.Parse(((JsonObject)article.Content).ToJsonString(JOptions.Default)).AsObject();

        foreach (var (part, property) in _bookkeeping)
        {
            (content[part] as JsonObject)?.Remove(property);
        }

        return JsonFingerprint.Compute(new { article.DisplayText, Content = Ordered(content) });
    }

    // Properties by name, without those that have no value: a missing property and an empty one say the same.
    private static JsonNode Ordered(JsonNode node)
        => node switch
        {
            JsonObject properties => new JsonObject(properties
                .Where(property => property.Value is not null)
                .OrderBy(property => property.Key, StringComparer.Ordinal)
                .Select(property => KeyValuePair.Create(property.Key, Ordered(property.Value)))),
            JsonArray items => new JsonArray([.. items.Select(Ordered)]),
            _ => node?.DeepClone(),
        };
}
