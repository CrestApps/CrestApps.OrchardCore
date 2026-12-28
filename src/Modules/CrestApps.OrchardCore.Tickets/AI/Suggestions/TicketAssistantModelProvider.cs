using CrestApps.OrchardCore.AI.Suggestions.Services;
using CrestApps.OrchardCore.Tickets.Core.AI;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tickets.AI.Suggestions;

/// <summary>
/// The model of a ticket's suggestions: the AI assistant of its desk (<see cref="TicketAssistant"/>), with the desk's AI
/// profile. A desk without an assistant has none.
/// </summary>
internal sealed class TicketAssistantModelProvider : ITicketAIModelProvider
{
    private readonly TicketAssistant _assistant;

    public TicketAssistantModelProvider(TicketAssistant assistant)
    {
        _assistant = assistant;
    }

    public async Task<IAISuggestionModel> FindAsync(ContentItem ticket, CancellationToken cancellationToken = default)
        => await _assistant.SettingsAsync(ticket) is null ? null : new TicketAssistantModel(_assistant, ticket);

    private sealed class TicketAssistantModel : IAISuggestionModel
    {
        private readonly TicketAssistant _assistant;
        private readonly ContentItem _ticket;

        public TicketAssistantModel(TicketAssistant assistant, ContentItem ticket)
        {
            _assistant = assistant;
            _ticket = ticket;
        }

        public Task<bool> IsAvailableAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(true);

        public async Task<AIModelAnswer> CompleteAsync(AIModelPrompt prompt, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(prompt);

            var answer = await _assistant.AskAsync(_ticket, prompt.SystemPrompt, prompt.Input, cancellationToken);

            return new AIModelAnswer(answer.Text, answer.Model) { Error = answer.Error };
        }
    }
}
