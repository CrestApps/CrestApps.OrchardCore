using OrchardCore.Security.Permissions;
using System.Security.Claims;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.AI.Suggestions.Models;
using CrestApps.OrchardCore.Records;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.AI.Suggestions.Services;

/// <summary>
/// A base for suggestion kinds: nothing to undo and no extra tool parameters.
/// </summary>
public abstract class AISuggestionKindBase : IAISuggestionKind
{
    /// <inheritdoc/>
    public abstract string Name { get; }

    /// <inheritdoc/>
    [JsonIgnore]
    public abstract LocalizationSource DisplayName { get; }

    /// <inheritdoc/>
    public abstract string SubjectKind { get; }

    /// <inheritdoc/>
    public abstract string ToolDescription { get; }

    /// <inheritdoc/>
    public virtual string ToolParameters
        => string.Empty;

    /// <inheritdoc/>
    [JsonIgnore]
    public virtual LocalizationSource InputLabel
        => null;

    /// <inheritdoc/>
    public abstract Task<AISuggestionResult> SuggestAsync(AISuggestionContext context, CancellationToken cancellationToken = default);

    /// <inheritdoc/>
    public abstract Task<bool> CanSuggestAsync(AISuggestionContext context, CancellationToken cancellationToken = default);

    /// <inheritdoc/>
    [JsonIgnore]
    public abstract Permission ToolPermission { get; }

    /// <inheritdoc/>
    public abstract Task<AISuggestionApplyResult> AcceptAsync(AISuggestion suggestion, ClaimsPrincipal user, string text, CancellationToken cancellationToken = default);

    /// <inheritdoc/>
    public virtual Task<string> UndoAsync(AISuggestion suggestion, ClaimsPrincipal user, CancellationToken cancellationToken = default)
        => Task.FromResult("This suggestion can't be undone here.");

    /// <inheritdoc/>
    public abstract IDictionary<string, object> GetSubjectRoute(RecordRef subject);
}
