using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Suggestions.Models;
using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.AI.Suggestions.Services;

/// <summary>
/// Asks an AI model for a suggestion about one record and keeps it until a person decides. The caller builds the input
/// from what the user may see (it acts as the user and checks their permissions first); the service renders the prompt
/// template, asks the model, cleans the answer with <see cref="AISuggestionGuards"/>, lets the caller read it and keeps
/// it as a <see cref="AISuggestionStatus.Pending"/> suggestion.
/// </summary>
public interface IAISuggestionService
{
    /// <summary>
    /// Gets whether a model is set up.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="true"/> when suggestions can be asked for.</returns>
    Task<bool> IsAvailableAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Asks the model and keeps what it suggested.
    /// </summary>
    /// <param name="request">What to ask, for whom and about which record.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The suggestion, or why there is none.</returns>
    Task<AISuggestionResult> SuggestAsync(AISuggestionRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds a suggestion.
    /// </summary>
    /// <param name="suggestionId">The suggestion's id.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The suggestion, or <see langword="null"/>.</returns>
    Task<AISuggestion> FindAsync(string suggestionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records a decision: a pending suggestion is accepted, rejected or applied by a rule; an applied or accepted one
    /// is undone. The caller checks that the user may decide it.
    /// </summary>
    /// <param name="suggestionId">The suggestion's id.</param>
    /// <param name="decision">The decision.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The suggestion, or why it was not changed.</returns>
    Task<AISuggestionResult> DecideAsync(string suggestionId, AISuggestionDecision decision, CancellationToken cancellationToken = default);
}

/// <summary>
/// What to ask a model.
/// </summary>
public sealed class AISuggestionRequest
{
    /// <summary>
    /// Gets or sets the kind of suggestion, such as <c>TicketTriage</c>.
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets the record the suggestion is about.
    /// </summary>
    public RecordRef Subject { get; set; }

    /// <summary>
    /// Gets or sets the user the model acts for.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets the prompt template, a <c>Templates/Prompts/*.md</c> file of the module that asks.
    /// </summary>
    public string TemplateId { get; set; }

    /// <summary>
    /// Gets the template's arguments.
    /// </summary>
    public IDictionary<string, object> Arguments { get; } = new Dictionary<string, object>(StringComparer.Ordinal);

    /// <summary>
    /// Gets or sets the input the model reads: only records the user may see.
    /// </summary>
    public string Input { get; set; }

    /// <summary>
    /// Gets or sets the AI deployment to ask, or <see langword="null"/> for the site's utility or default deployment.
    /// </summary>
    public string DeploymentName { get; set; }

    /// <summary>
    /// Gets or sets the model to ask instead of the site's, for a record whose owner already decides which model reads
    /// it, such as a ticket desk's AI assistant; <see langword="null"/> asks the site's.
    /// </summary>
    public IAISuggestionModel Model { get; set; }

    /// <summary>
    /// Gets the records the input was built from, which the viewer may see.
    /// </summary>
    public IList<RecordRef> Sources { get; } = [];

    /// <summary>
    /// Gets words the answer must never hold, such as a customer's name in a knowledge article; they are removed.
    /// </summary>
    public IList<string> RemovedTerms { get; } = [];

    /// <summary>
    /// Gets or sets what replaces a removed term.
    /// </summary>
    public string RemovedTermReplacement { get; set; } = "[removed]";

    /// <summary>
    /// Gets or sets how the kind reads the cleaned answer; <see langword="null"/> keeps the text only.
    /// </summary>
    public Func<string, AISuggestionReading> Read { get; set; }
}

/// <summary>
/// What the kind read from an answer.
/// </summary>
public sealed class AISuggestionReading
{
    /// <summary>
    /// Gets or sets the suggestion as the kind reads it.
    /// </summary>
    public JsonObject Result { get; set; }

    /// <summary>
    /// Gets or sets the text to keep and show, or <see langword="null"/> for the answer as it was cleaned.
    /// </summary>
    public string Text { get; set; }

    /// <summary>
    /// Gets or sets how sure the model said it was, from 0 to 1.
    /// </summary>
    public decimal? Confidence { get; set; }

    /// <summary>
    /// Gets or sets why the answer couldn't be read, or <see langword="null"/>.
    /// </summary>
    public string Error { get; set; }
}

/// <summary>
/// A decision on a suggestion.
/// </summary>
public sealed class AISuggestionDecision
{
    /// <summary>
    /// Gets or sets the new state: <see cref="AISuggestionStatus.Accepted"/>, <see cref="AISuggestionStatus.Rejected"/>,
    /// <see cref="AISuggestionStatus.AutoApplied"/> or <see cref="AISuggestionStatus.Undone"/>.
    /// </summary>
    public AISuggestionStatus Status { get; set; }

    /// <summary>
    /// Gets or sets who decided; <see langword="null"/> for a rule.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets a note, such as why it was rejected.
    /// </summary>
    public string Note { get; set; }

    /// <summary>
    /// Gets or sets what was kept, when the person changed the suggestion before accepting it, or what a rule changed
    /// (the values it replaced, for undoing it); <see langword="null"/> keeps the result.
    /// </summary>
    public JsonObject Result { get; set; }
}

/// <summary>
/// A suggestion, or why there is none.
/// </summary>
public sealed class AISuggestionResult
{
    /// <summary>
    /// Gets the suggestion.
    /// </summary>
    public AISuggestion Suggestion { get; init; }

    /// <summary>
    /// Gets why there is none.
    /// </summary>
    public string Error { get; init; }

    /// <summary>
    /// Gets whether there is a suggestion.
    /// </summary>
    public bool Succeeded
        => Error is null && Suggestion is not null;

    /// <summary>
    /// A result without a suggestion.
    /// </summary>
    /// <param name="error">Why.</param>
    /// <returns>The result.</returns>
    public static AISuggestionResult Fail(string error)
        => new() { Error = error };
}
