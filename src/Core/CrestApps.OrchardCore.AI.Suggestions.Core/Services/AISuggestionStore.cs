using CrestApps.OrchardCore.AI.Suggestions.Core.Indexes;
using CrestApps.OrchardCore.AI.Suggestions.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using YesSql;

namespace CrestApps.OrchardCore.AI.Suggestions.Core.Services;

/// <summary>
/// Keeps suggestions in the AI Suggestions collection.
/// </summary>
public sealed class AISuggestionStore : DocumentCatalog<AISuggestion, AISuggestionIndex>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AISuggestionStore"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public AISuggestionStore(ISession session)
        : base(session)
    {
        CollectionName = AISuggestionsConstants.CollectionName;
    }

    /// <summary>
    /// Lists the suggestions a scope allows, filtered and a page at a time, newest first, in the database.
    /// </summary>
    /// <param name="scope">The scope.</param>
    /// <param name="query">The filter and page.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The suggestions and how many match.</returns>
    public async Task<(IReadOnlyList<AISuggestion> Suggestions, int Count)> ListAsync(AISuggestionScope scope, AISuggestionQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(query);

        if (scope.IsEmpty)
        {
            return ([], 0);
        }

        var userId = scope.UserId;
        var suggestions = scope.All
            ? Session.Query<AISuggestion, AISuggestionIndex>(collection: CollectionName)
            : Session.Query<AISuggestion, AISuggestionIndex>(index => index.UserId == userId, collection: CollectionName);

        if (!string.IsNullOrEmpty(query.Kind))
        {
            var kind = query.Kind;
            suggestions = suggestions.Where(index => index.Kind == kind);
        }

        if (query.Status is { } status)
        {
            var name = status.ToString();
            suggestions = suggestions.Where(index => index.Status == name);
        }

        if (!query.Subject.IsEmpty)
        {
            var subjectKind = query.Subject.Kind;
            var subjectId = query.Subject.Id;
            suggestions = suggestions.Where(index => index.SubjectKind == subjectKind && index.SubjectId == subjectId);
        }

        var count = await suggestions.CountAsync(cancellationToken);
        var page = await suggestions
            .OrderByDescending(index => index.CreatedUtc)
            .ThenByDescending(index => index.Id)
            .Skip(Math.Max(0, query.Skip))
            .Take(Math.Clamp(query.Take, 1, 200))
            .ListAsync(cancellationToken);

        return (await LoadedAsync(page), count);
    }
}
