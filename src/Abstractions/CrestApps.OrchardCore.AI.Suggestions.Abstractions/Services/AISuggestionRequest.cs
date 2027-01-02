using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.AI.Suggestions.Services;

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
