using CrestApps.OrchardCore.AI.Suggestions.Models;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.AI.Suggestions.Workflows;

/// <summary>
/// Starts the suggestion events once each change is saved.
/// </summary>
internal sealed class AISuggestionWorkflowObserver : IAISuggestionObserver
{
    public Task OnSuggestedAsync(AISuggestion suggestion, CancellationToken cancellationToken = default)
    {
        Trigger(nameof(AISuggestionCreatedEvent), suggestion);

        return Task.CompletedTask;
    }

    public Task OnDecidedAsync(AISuggestion suggestion, AISuggestionStatus previous, CancellationToken cancellationToken = default)
    {
        var eventName = suggestion.Status switch
        {
            AISuggestionStatus.Accepted => nameof(AISuggestionAcceptedEvent),
            AISuggestionStatus.Rejected => nameof(AISuggestionRejectedEvent),
            AISuggestionStatus.AutoApplied => nameof(AISuggestionAutoAppliedEvent),
            AISuggestionStatus.Undone => nameof(AISuggestionUndoneEvent),
            _ => null,
        };

        if (eventName is not null)
        {
            Trigger(eventName, suggestion);
        }

        return Task.CompletedTask;
    }

    private static void Trigger(string eventName, AISuggestion suggestion)
    {
        var input = new Dictionary<string, object>
        {
            ["SuggestionId"] = suggestion.ItemId,
            ["Kind"] = suggestion.Kind,
            ["SubjectKind"] = suggestion.Subject.Kind,
            ["SubjectId"] = suggestion.Subject.Id,
            ["UserId"] = suggestion.UserId,
            ["Status"] = suggestion.Status.ToString(),
            ["Confidence"] = suggestion.Confidence,
            ["Model"] = suggestion.Model,
            ["DecidedByUserId"] = suggestion.DecidedByUserId,
        };

        ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IWorkflowManager>().TriggerEventAsync(eventName, input, suggestion.ItemId));
    }
}
