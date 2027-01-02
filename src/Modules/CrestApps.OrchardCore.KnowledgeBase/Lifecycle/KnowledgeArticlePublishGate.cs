namespace CrestApps.OrchardCore.KnowledgeBase.Lifecycle;

/// <summary>
/// The articles of the request that may publish or be retired: one approved to publish (the approval publishes it), one
/// being imported, one being retired. Kept for the request.
/// </summary>
public sealed class KnowledgeArticlePublishGate
{
    private readonly HashSet<string> _approved = new(StringComparer.Ordinal);
    private readonly HashSet<string> _retiring = new(StringComparer.Ordinal);
    private readonly HashSet<string> _importing = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IReadOnlyList<string>> _superseded = new(StringComparer.Ordinal);

    /// <summary>
    /// Lets an article publish in this request although its category is governed.
    /// </summary>
    /// <param name="contentItemId">The article.</param>
    public void Approve(string contentItemId) => _approved.Add(contentItemId);

    /// <summary>
    /// Gets whether an article may publish although its category is governed.
    /// </summary>
    /// <param name="contentItemId">The article.</param>
    /// <returns>Whether it may.</returns>
    public bool IsApproved(string contentItemId) => _approved.Contains(contentItemId);

    /// <summary>
    /// Marks an article as being imported, so it publishes as it was imported although its category is governed.
    /// </summary>
    /// <param name="contentItemId">The article.</param>
    public void BeginImport(string contentItemId) => _importing.Add(contentItemId);

    /// <summary>
    /// Ends the import of an article.
    /// </summary>
    /// <param name="contentItemId">The article.</param>
    public void EndImport(string contentItemId) => _importing.Remove(contentItemId);

    /// <summary>
    /// Gets whether an article is being imported.
    /// </summary>
    /// <param name="contentItemId">The article.</param>
    /// <returns>Whether it is.</returns>
    public bool IsImporting(string contentItemId) => _importing.Contains(contentItemId);

    /// <summary>
    /// Marks an article as being retired, so its unpublishing retires it.
    /// </summary>
    /// <param name="contentItemId">The article.</param>
    public void Retire(string contentItemId) => _retiring.Add(contentItemId);

    /// <summary>
    /// Gets whether an article is being retired.
    /// </summary>
    /// <param name="contentItemId">The article.</param>
    /// <returns>Whether it is.</returns>
    public bool IsRetiring(string contentItemId) => _retiring.Contains(contentItemId);

    /// <summary>
    /// Notes the requests pending about an article that publishes without them, to withdraw once it is published.
    /// </summary>
    /// <param name="contentItemId">The article.</param>
    /// <param name="requestIds">The requests.</param>
    public void Supersede(string contentItemId, IReadOnlyList<string> requestIds) => _superseded[contentItemId] = requestIds;

    /// <summary>
    /// Takes the requests noted for an article, leaving none.
    /// </summary>
    /// <param name="contentItemId">The article.</param>
    /// <returns>The requests.</returns>
    public IReadOnlyList<string> TakeSuperseded(string contentItemId)
        => _superseded.Remove(contentItemId, out var requestIds) ? requestIds : [];
}
