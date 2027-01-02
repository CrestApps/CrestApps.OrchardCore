using System.Text.Json.Nodes;
using CrestApps.Core.Services;
using CrestApps.Core.Support;
using CrestApps.Core.Templates.Services;
using CrestApps.OrchardCore.AI.Suggestions.Models;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Suggestions.Core.Services;

/// <summary>
/// The default <see cref="IAISuggestionService"/>: it renders the prompt template, asks the model with the secrets
/// taken out of the input, cleans the answer, lets the kind read it and keeps it as a pending suggestion.
/// </summary>
public sealed class DefaultAISuggestionService : IAISuggestionService
{
    private readonly ICatalogManager<AISuggestion> _manager;
    private readonly IAISuggestionModel _model;
    private readonly IEnumerable<IAISuggestionObserver> _observers;
    private readonly ITemplateService _templates;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultAISuggestionService"/> class.
    /// </summary>
    /// <param name="manager">The suggestion manager.</param>
    /// <param name="model">The model.</param>
    /// <param name="observers">The ai suggestion observers.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    /// <param name="templates">The template service, or <see langword="null"/> when its feature is off.</param>
    public DefaultAISuggestionService(
        ICatalogManager<AISuggestion> manager,
        IAISuggestionModel model,
        IEnumerable<IAISuggestionObserver> observers,
        IClock clock,
        ILogger<DefaultAISuggestionService> logger,
        IStringLocalizer<DefaultAISuggestionService> stringLocalizer,
        ITemplateService templates = null)
    {
        _manager = manager;
        _model = model;
        _observers = observers;
        _templates = templates;
        _clock = clock;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public Task<bool> IsAvailableAsync(CancellationToken cancellationToken = default)
        => _model.IsAvailableAsync(cancellationToken);

    /// <inheritdoc/>
    public async Task<AISuggestionResult> SuggestAsync(AISuggestionRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (string.IsNullOrEmpty(request.Kind) || request.Subject.IsEmpty || string.IsNullOrEmpty(request.UserId) || string.IsNullOrEmpty(request.TemplateId))
        {
            return AISuggestionResult.Fail(S["A suggestion needs a kind, a record, a user and a prompt template."]);
        }

        var model = request.Model ?? _model;

        if (!await model.IsAvailableAsync(cancellationToken))
        {
            return AISuggestionResult.Fail(S["No AI model is set up. An administrator sets one under 'Artificial intelligence'."]);
        }

        var systemPrompt = _templates is null ? null : await _templates.RenderAsync(request.TemplateId, request.Arguments, cancellationToken);

        if (string.IsNullOrWhiteSpace(systemPrompt))
        {
            _logger.LogError("The prompt template {TemplateId} of an AI suggestion could not be rendered.", request.TemplateId.SanitizeLogValue());

            return AISuggestionResult.Fail(S["The prompt of this suggestion is missing. An administrator can check the prompt templates."]);
        }

        AIModelAnswer answer;

        try
        {
            answer = await model.CompleteAsync(new AIModelPrompt
            {
                TemplateId = request.TemplateId,
                SystemPrompt = systemPrompt,
                Input = AISuggestionGuards.RedactSecrets(request.Input ?? string.Empty),
                DeploymentName = request.DeploymentName,
            }, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogError(exception, "The AI model failed to answer a {Kind} suggestion.", request.Kind.SanitizeLogValue());

            return AISuggestionResult.Fail(S["The AI model isn't available right now. Try again later."]);
        }

        if (!string.IsNullOrEmpty(answer?.Error))
        {
            return AISuggestionResult.Fail(answer.Error);
        }

        if (string.IsNullOrWhiteSpace(answer?.Text))
        {
            return AISuggestionResult.Fail(S["The AI model had nothing to suggest. Try again."]);
        }

        var text = Clean(answer.Text, request);
        var reading = request.Read is null ? new AISuggestionReading() : request.Read(text);

        if (reading is null || !string.IsNullOrEmpty(reading.Error))
        {
            return AISuggestionResult.Fail(reading?.Error ?? S["The AI model's answer couldn't be read. Try again."]);
        }

        var suggestion = await _manager.NewAsync(cancellationToken: cancellationToken);
        suggestion.Kind = request.Kind;
        suggestion.Subject = request.Subject;
        suggestion.UserId = request.UserId;
        suggestion.Status = AISuggestionStatus.Pending;
        suggestion.Model = answer.Model;
        suggestion.TemplateId = request.TemplateId;
        suggestion.Text = Clean(reading.Text, request) ?? text;
        suggestion.Result = reading.Result is null ? null : CleanNode(reading.Result, request) as JsonObject;
        suggestion.Confidence = reading.Confidence is { } confidence ? Math.Clamp(confidence, 0, 1) : null;
        suggestion.Sources = [.. request.Sources.Where(source => !source.IsEmpty).Distinct()];

        var validation = await _manager.ValidateAsync(suggestion, cancellationToken);

        if (!validation.Succeeded)
        {
            return AISuggestionResult.Fail(string.Join(" ", validation.Errors.Select(error => error.ErrorMessage)));
        }

        await _manager.CreateAsync(suggestion, cancellationToken: cancellationToken);

        foreach (var observer in _observers)
        {
            await observer.OnSuggestedAsync(suggestion, cancellationToken);
        }

        return new AISuggestionResult { Suggestion = suggestion };
    }

    /// <inheritdoc/>
    public async Task<AISuggestion> FindAsync(string suggestionId, CancellationToken cancellationToken = default)
        => string.IsNullOrEmpty(suggestionId) ? null : await _manager.FindByIdAsync(suggestionId, cancellationToken);

    /// <inheritdoc/>
    public async Task<AISuggestionResult> DecideAsync(string suggestionId, AISuggestionDecision decision, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(decision);

        if (await FindAsync(suggestionId, cancellationToken) is not { } suggestion)
        {
            return AISuggestionResult.Fail(S["The suggestion no longer exists."]);
        }

        var previous = suggestion.Status;

        if (!CanMove(previous, decision.Status))
        {
            return AISuggestionResult.Fail(S["The suggestion was already decided."]);
        }

        suggestion.Status = decision.Status;
        suggestion.DecidedUtc = _clock.UtcNow;
        suggestion.DecidedByUserId = decision.UserId;
        suggestion.Note = string.IsNullOrWhiteSpace(decision.Note) ? suggestion.Note : decision.Note.Trim();

        if (decision.Result is not null)
        {
            suggestion.Result = decision.Result;
        }

        await _manager.UpdateAsync(suggestion, cancellationToken: cancellationToken);

        foreach (var observer in _observers)
        {
            await observer.OnDecidedAsync(suggestion, previous, cancellationToken);
        }

        return new AISuggestionResult { Suggestion = suggestion };
    }

    /// <summary>
    /// Returns whether a suggestion may move from one state to another: a pending one is accepted, rejected or applied
    /// by a rule; an applied one is confirmed or undone; an accepted one is undone.
    /// </summary>
    /// <param name="from">The state it is in.</param>
    /// <param name="to">The state it would move to.</param>
    /// <returns><see langword="true"/> when the move is allowed.</returns>
    public static bool CanMove(AISuggestionStatus from, AISuggestionStatus to)
        => from switch
        {
            AISuggestionStatus.Pending => to is AISuggestionStatus.Accepted or AISuggestionStatus.Rejected or AISuggestionStatus.AutoApplied,
            AISuggestionStatus.AutoApplied => to is AISuggestionStatus.Accepted or AISuggestionStatus.Undone,
            AISuggestionStatus.Accepted => to is AISuggestionStatus.Undone,
            _ => false,
        };

    private static string Clean(string text, AISuggestionRequest request)
        => string.IsNullOrEmpty(text)
            ? text
            : AISuggestionGuards.RemoveTerms(AISuggestionGuards.RedactSecrets(text.Trim()), request.RemovedTerms, request.RemovedTermReplacement);

    // Every text of what the kind read goes through the same guardrails as the answer.
    private static JsonNode CleanNode(JsonNode node, AISuggestionRequest request)
    {
        switch (node)
        {
            case JsonObject value:
                foreach (var property in value.ToList())
                {
                    value[property.Key] = CleanNode(property.Value?.DeepClone(), request);
                }

                return value;
            case JsonArray array:
                for (var index = 0; index < array.Count; index++)
                {
                    array[index] = CleanNode(array[index]?.DeepClone(), request);
                }

                return array;
            case JsonValue text when text.TryGetValue<string>(out var value):
                return JsonValue.Create(Clean(value, request));
            default:
                return node;
        }
    }
}
