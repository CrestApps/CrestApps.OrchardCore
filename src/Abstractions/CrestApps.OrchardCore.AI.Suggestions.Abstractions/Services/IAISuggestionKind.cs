using OrchardCore.Security.Permissions;
using System.Security.Claims;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.AI.Suggestions.Models;
using CrestApps.OrchardCore.Records;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.AI.Suggestions.Services;

/// <summary>
/// A kind of suggestion, registered by the module that owns the record it is about (a ticket triage by Tickets, a
/// receipt reading by Expenses). The kind gathers what the user may see, asks <see cref="IAISuggestionService"/>, and
/// applies an accepted suggestion as the user; the suggestions page, its list and the AI tool are shared.
/// </summary>
public interface IAISuggestionKind
{
    /// <summary>
    /// Gets the kind's value, kept on <see cref="AISuggestion.Kind"/>; it never changes.
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Gets what people see.
    /// </summary>
    [JsonIgnore]
    LocalizationSource DisplayName { get; }

    /// <summary>
    /// Gets the record kind a suggestion of this kind is about, such as <c>Ticket</c>.
    /// </summary>
    string SubjectKind { get; }

    /// <summary>
    /// Gets how the AI tool of this kind describes itself to a model.
    /// </summary>
    string ToolDescription { get; }

    /// <summary>
    /// Gets the extra parameters of the AI tool, as JSON schema properties (the record's id is always <c>id</c>), or an
    /// empty string.
    /// </summary>
    string ToolParameters { get; }

    /// <summary>
    /// Gets the label of the text a person gives when they ask on a record's page (it reaches the kind as the
    /// <c>input</c> value), such as the text of a receipt, or <see langword="null"/> when the kind needs none.
    /// </summary>
    [JsonIgnore]
    LocalizationSource InputLabel { get; }

    /// <summary>
    /// Writes a suggestion for a record, as the user: it returns an error when the user may not see the record or act
    /// on it, unless <see cref="AISuggestionContext.CheckAccess"/> is off.
    /// </summary>
    /// <param name="context">The record, the user and the extra values.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The suggestion, or why there is none.</returns>
    Task<AISuggestionResult> SuggestAsync(AISuggestionContext context, CancellationToken cancellationToken = default);

    /// <summary>
    /// Determines whether the user may ask for a suggestion about the record, with the check the record's page makes
    /// (see the record and act on it). The AI tool of the kind asks before every call, so the tool never runs for a
    /// record the caller may not use. The kind's own rules (a solved ticket, a draft expense report) are checked when
    /// it suggests.
    /// </summary>
    /// <param name="context">The record, the user and the extra values.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="true"/> when the user may ask. The answer is the same for a record that does not exist and
    /// one the user may not use.</returns>
    Task<bool> CanSuggestAsync(AISuggestionContext context, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the permission a person needs to be offered the AI tool of this kind, such as on an AI profile's
    /// capabilities: the main permission of the record's page. Each call still checks the record with
    /// <see cref="CanSuggestAsync"/>.
    /// </summary>
    [JsonIgnore]
    Permission ToolPermission { get; }

    /// <summary>
    /// Applies an accepted suggestion as the user: it creates the draft (an article, a plan, time entries) or fills
    /// the record. Nothing is sent or published.
    /// </summary>
    /// <param name="suggestion">The suggestion.</param>
    /// <param name="user">The user who accepts it.</param>
    /// <param name="text">The text as the user changed it, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Where to go next, or why it could not be applied.</returns>
    Task<AISuggestionApplyResult> AcceptAsync(AISuggestion suggestion, ClaimsPrincipal user, string text, CancellationToken cancellationToken = default);

    /// <summary>
    /// Undoes what was applied: puts back the values the suggestion replaced.
    /// </summary>
    /// <param name="suggestion">The applied suggestion.</param>
    /// <param name="user">The user who undoes it.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="null"/> when it was undone, else why not.</returns>
    Task<string> UndoAsync(AISuggestion suggestion, ClaimsPrincipal user, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the route values of the page of a record, or <see langword="null"/>.
    /// </summary>
    /// <param name="subject">The record.</param>
    /// <returns>The area, controller, action and id, or <see langword="null"/>.</returns>
    IDictionary<string, object> GetSubjectRoute(RecordRef subject);
}

/// <summary>
/// The record and the user of a suggestion request.
/// </summary>
public sealed class AISuggestionContext
{
    /// <summary>
    /// Gets or sets the record's id.
    /// </summary>
    public string SubjectId { get; set; }

    /// <summary>
    /// Gets or sets the user who asks; the kind acts as them.
    /// </summary>
    public ClaimsPrincipal User { get; set; }

    /// <summary>
    /// Gets the extra values, such as the day of time suggestions or a receipt's attachment.
    /// </summary>
    public IDictionary<string, string> Values { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets or sets whether the kind checks that the user may see the record and act on it, and reads only what they may
    /// see, as the record's page does. On by default, the AI tool of a kind included: its access rule
    /// (<see cref="IAISuggestionKind.CanSuggestAsync"/>) decided the caller may ask, and the kind still reads only what
    /// they may see. Turn it off only for a request made by the site itself, such as a workflow's.
    /// </summary>
    public bool CheckAccess { get; set; } = true;

    /// <summary>
    /// Gets or sets whether a rule may apply the suggestion on its own when the kind allows it (a triage above its
    /// desk's threshold).
    /// </summary>
    public bool AllowAutoApply { get; set; }
}

/// <summary>
/// What applying a suggestion did.
/// </summary>
public sealed class AISuggestionApplyResult
{
    /// <summary>
    /// Gets why it was not applied, or <see langword="null"/>.
    /// </summary>
    public string Error { get; init; }

    /// <summary>
    /// Gets the route values of the page to open next (the draft that was made), or <see langword="null"/>.
    /// </summary>
    public IDictionary<string, object> Route { get; init; }

    /// <summary>
    /// Gets what was applied, kept on the suggestion (ids of the drafts, values replaced), or <see langword="null"/>.
    /// </summary>
    public System.Text.Json.Nodes.JsonObject Result { get; init; }

    /// <summary>
    /// Gets whether it was applied.
    /// </summary>
    public bool Succeeded
        => Error is null;

    /// <summary>
    /// A result for a suggestion that was not applied.
    /// </summary>
    /// <param name="error">Why.</param>
    /// <returns>The result.</returns>
    public static AISuggestionApplyResult Fail(string error)
        => new() { Error = error };
}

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

/// <summary>
/// Registers suggestion kinds.
/// </summary>
public static class AISuggestionKindServiceCollectionExtensions
{
    /// <summary>
    /// Adds a suggestion kind, also as itself.
    /// </summary>
    /// <typeparam name="TKind">The kind.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddAISuggestionKind<TKind>(this IServiceCollection services)
        where TKind : class, IAISuggestionKind
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddScoped<TKind>();
        services.AddScoped<IAISuggestionKind>(provider => provider.GetRequiredService<TKind>());

        return services;
    }
}
