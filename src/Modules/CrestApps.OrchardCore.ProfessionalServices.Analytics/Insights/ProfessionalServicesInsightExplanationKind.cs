using OrchardCore.Security.Permissions;
using System.Security.Claims;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.AI.Suggestions.Models;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using CrestApps.OrchardCore.Records;
using Microsoft.Extensions.Localization;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Insights;

/// <summary>
/// The AI explanation of an insight card: what its reasons say and a next step, drafted from the card's page and from the
/// AI tool alike. The draft waits in AI Suggestions; accepting it puts it on the card, and the card shows it to the people
/// who see every reason of the card. It changes a card everyone shares, so asking for it, accepting it and undoing it need
/// what dismissing the card needs (<see cref="ProfessionalServicesInsightAccess.CanManageAsync(ClaimsPrincipal, ProfessionalServicesInsight, CancellationToken)"/>).
/// </summary>
internal sealed class ProfessionalServicesInsightExplanationKind : AISuggestionKindBase
{
    /// <summary>The kind's name.</summary>
    public const string KindName = "ProfessionalServicesInsightExplanation";

    /// <summary>The record kind of an insight card.</summary>
    public const string SubjectKindName = "ProfessionalServicesInsight";

    /// <summary>The prompt template.</summary>
    public const string Template = "professional-services-insight-explanation";

    private static readonly LocalizationSource _displayName = LocalizationSource.Create<ProfessionalServicesInsightExplanationKind>("Explain this insight");

    private readonly ProfessionalServicesInsightService _insights;
    private readonly ProfessionalServicesInsightAccess _access;
    private readonly ProfessionalServicesInsightText _text;
    private readonly IAISuggestionService _suggestions;

    internal readonly IStringLocalizer S;

    public ProfessionalServicesInsightExplanationKind(
        ProfessionalServicesInsightService insights,
        ProfessionalServicesInsightAccess access,
        ProfessionalServicesInsightText text,
        IAISuggestionService suggestions,
        IStringLocalizer<ProfessionalServicesInsightExplanationKind> stringLocalizer)
    {
        _insights = insights;
        _access = access;
        _text = text;
        _suggestions = suggestions;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override string Name => KindName;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource DisplayName => _displayName;

    /// <inheritdoc/>
    public override string SubjectKind => SubjectKindName;

    /// <inheritdoc/>
    public override string ToolDescription => "Drafts an explanation and a next step for a professional services insight card (id): a spike in ticket volume or an agreement at risk, from the reasons the nightly detection found. The card shows it once the user accepts it.";

    /// <inheritdoc/>
    public override Permission ToolPermission => ProfessionalServicesAnalyticsPermissions.ManageProfessionalServicesInsights;

    /// <inheritdoc/>
    public override async Task<bool> CanSuggestAsync(AISuggestionContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        return context.User?.Identity?.IsAuthenticated == true
            && await FindAsync(context.SubjectId, context.User, cancellationToken) is not null;
    }

    /// <inheritdoc/>
    public override async Task<AISuggestionResult> SuggestAsync(AISuggestionContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.User?.Identity?.IsAuthenticated != true || await FindAsync(context.SubjectId, context.User, cancellationToken) is not { } insight)
        {
            return AISuggestionResult.Fail(S["The insight doesn't exist, or you may not change it."]);
        }

        return await _suggestions.SuggestAsync(new AISuggestionRequest
        {
            Kind = KindName,
            Subject = new RecordRef(SubjectKindName, insight.ItemId),
            UserId = context.User.FindFirstValue(ClaimTypes.NameIdentifier),
            TemplateId = Template,
            Input = Input(insight),
            Read = answer => Read(answer, S["The answer had no explanation in it."]),
        }, cancellationToken);
    }

    /// <inheritdoc/>
    public override async Task<AISuggestionApplyResult> AcceptAsync(AISuggestion suggestion, ClaimsPrincipal user, string text, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(suggestion);

        if (await FindAsync(suggestion.Subject.Id, user, cancellationToken) is not { } insight)
        {
            return AISuggestionApplyResult.Fail(S["The insight doesn't exist, or you may not change it."]);
        }

        // The text as drafted keeps its explanation and next step apart; a text the person changed is kept whole.
        var edited = !string.IsNullOrWhiteSpace(text) && !string.Equals(Normalize(text), Normalize(suggestion.Text), StringComparison.Ordinal);
        var explanation = edited ? text.Trim() : AISuggestionGuards.String(suggestion.Result, "explanation");
        var nextStep = edited ? null : AISuggestionGuards.String(suggestion.Result, "nextStep");

        await _insights.SetExplanationAsync(insight, explanation, nextStep, suggestion.ItemId, user.FindFirstValue(ClaimTypes.NameIdentifier), cancellationToken);

        return new AISuggestionApplyResult
        {
            Result = new JsonObject { ["insightId"] = insight.ItemId },
            Route = GetSubjectRoute(suggestion.Subject),
        };
    }

    /// <inheritdoc/>
    public override async Task<string> UndoAsync(AISuggestion suggestion, ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(suggestion);

        if (await FindAsync(suggestion.Subject.Id, user, cancellationToken) is not { } insight)
        {
            return S["The insight doesn't exist, or you may not change it."];
        }

        await _insights.RemoveExplanationAsync(insight, suggestion.ItemId, cancellationToken);

        return null;
    }

    /// <inheritdoc/>
    public override IDictionary<string, object> GetSubjectRoute(RecordRef subject)
        => new Dictionary<string, object>
        {
            ["area"] = ProfessionalServicesAnalyticsConstants.Feature,
            ["controller"] = "ProfessionalServicesInsights",
            ["action"] = "Index",
        };

    /// <summary>
    /// Reads the answer: the explanation, and the next step when there is one.
    /// </summary>
    internal static AISuggestionReading Read(string answer, string unreadable)
    {
        if (AISuggestionGuards.ReadJsonObject(answer) is not { } value || AISuggestionGuards.String(value, "explanation") is not { Length: > 0 } explanation)
        {
            return new AISuggestionReading { Error = unreadable };
        }

        var nextStep = AISuggestionGuards.String(value, "nextStep");

        return new AISuggestionReading
        {
            Result = new JsonObject { ["explanation"] = explanation, ["nextStep"] = nextStep },
            Text = string.IsNullOrEmpty(nextStep) ? explanation : explanation + "\n\n" + nextStep,
        };
    }

    private static string Normalize(string text)
        => (text ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal).Trim();

    // The card as the model reads it: its kind, record and reasons, each as its sentence.
    private string Input(ProfessionalServicesInsight insight)
        => AISuggestionGuards.ToInput(new
        {
            card = _text.Title(insight),
            kind = insight.Kind.ToString(),
            severity = insight.Severity.ToString(),
            asOf = insight.AsOf.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            reasons = insight.Reasons.Select(reason => new { code = reason.Code, text = _text.Reason(reason) }),
        });

    // The card, when the user may change it; they then see every reason of it.
    private async Task<ProfessionalServicesInsight> FindAsync(string id, ClaimsPrincipal user, CancellationToken cancellationToken)
        => await _insights.FindAsync(id, cancellationToken) is { } insight && await _access.CanManageAsync(user, insight, cancellationToken)
            ? insight
            : null;
}
