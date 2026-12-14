using System.Text.Json.Nodes;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Models;
using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.AI.Suggestions.Models;

/// <summary>
/// What an AI model wrote for one record (a triage, a summary, a draft reply, time entries, receipt fields, an article
/// or a project plan), kept until a person accepts or rejects it. A suggestion a rule applied on its own, such as a
/// triage above its desk's confidence threshold, is recorded the same way with the model and the confidence, so it can
/// be audited and undone.
/// </summary>
public sealed class AISuggestion : CatalogItem, IAuditedModel
{
    /// <summary>
    /// Gets or sets the kind, an open value the module that asked for the suggestion owns, such as
    /// <c>TicketTriage</c>.
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets the record the suggestion is about, such as a ticket.
    /// </summary>
    public RecordRef Subject { get; set; }

    /// <summary>
    /// Gets or sets the user the model acted for: it saw only what this user may see.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets where the suggestion stands.
    /// </summary>
    public AISuggestionStatus Status { get; set; }

    /// <summary>
    /// Gets or sets how sure the model said it was, from 0 to 1, when the kind asks for it.
    /// </summary>
    public decimal? Confidence { get; set; }

    /// <summary>
    /// Gets or sets the model (deployment) that answered.
    /// </summary>
    public string Model { get; set; }

    /// <summary>
    /// Gets or sets the prompt template the model was given.
    /// </summary>
    public string TemplateId { get; set; }

    /// <summary>
    /// Gets or sets what the model answered, after the guardrails cleaned it.
    /// </summary>
    public string Text { get; set; }

    /// <summary>
    /// Gets or sets the suggestion as the kind read it (labels, fields, a plan), for the page that shows it and for
    /// undoing it.
    /// </summary>
    public JsonObject Result { get; set; }

    /// <summary>
    /// Gets or sets the records the model was given or cited (articles, solved tickets), which the viewer may see.
    /// </summary>
    public List<RecordRef> Sources { get; set; } = [];

    /// <summary>
    /// Gets or sets when a person decided it, or a rule applied it, in UTC.
    /// </summary>
    public DateTime? DecidedUtc { get; set; }

    /// <summary>
    /// Gets or sets who decided it; <see langword="null"/> when a rule applied it.
    /// </summary>
    public string DecidedByUserId { get; set; }

    /// <summary>
    /// Gets or sets a note on the decision, such as why it was rejected.
    /// </summary>
    public string Note { get; set; }

    /// <summary>
    /// Gets or sets when it was created, in UTC.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when it was last changed, in UTC.
    /// </summary>
    public DateTime? ModifiedUtc { get; set; }

    /// <summary>
    /// Gets or sets the user who created it.
    /// </summary>
    public string OwnerId { get; set; }

    /// <summary>
    /// Gets or sets the name of the user who created it.
    /// </summary>
    public string Author { get; set; }
}

/// <summary>
/// Where an AI suggestion stands.
/// </summary>
public enum AISuggestionStatus
{
    /// <summary>
    /// Written, waiting for a person.
    /// </summary>
    Pending,

    /// <summary>
    /// A person accepted it, maybe after changing it.
    /// </summary>
    Accepted,

    /// <summary>
    /// A person rejected it.
    /// </summary>
    Rejected,

    /// <summary>
    /// A rule applied it without a person, such as a triage above its desk's confidence threshold.
    /// </summary>
    AutoApplied,

    /// <summary>
    /// A person undid what was applied.
    /// </summary>
    Undone,
}
