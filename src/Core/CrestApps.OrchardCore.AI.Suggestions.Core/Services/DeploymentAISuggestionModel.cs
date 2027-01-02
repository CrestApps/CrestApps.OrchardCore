using CrestApps.Core.AI.Clients;
using CrestApps.Core.AI.Completions;
using CrestApps.Core.AI.Deployments;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Resilience;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.AI.Suggestions.Core.Services;

/// <summary>
/// The default <see cref="IAISuggestionModel"/>: the site's utility AI deployment, or its default one, or the chat
/// deployment a request names. Every call is metered under <see cref="AISuggestionsConstants.UsagePurpose"/>.
/// </summary>
internal sealed class DeploymentAISuggestionModel : IAISuggestionModel
{
    private readonly IAIDeploymentManager _deployments;
    private readonly IAIClientFactory _clients;

    // The AI services are resolved on use: AI may be on without a connection.
    public DeploymentAISuggestionModel(IAIDeploymentManager deployments = null, IAIClientFactory clients = null)
    {
        _deployments = deployments;
        _clients = clients;
    }

    public async Task<bool> IsAvailableAsync(CancellationToken cancellationToken = default)
        => _deployments is not null
            && await _deployments.ResolveUtilityOrDefaultAsync() is not null;

    public async Task<AIModelAnswer> CompleteAsync(AIModelPrompt prompt, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(prompt);

        if (_deployments is null || _clients is null)
        {
            return null;
        }

        var deployment = !string.IsNullOrEmpty(prompt.DeploymentName)
            ? await _deployments.ResolveSlotAsync(AIDeploymentSlotNames.Chat, deploymentName: prompt.DeploymentName, cancellationToken: cancellationToken)
            : null;

        deployment ??= await _deployments.ResolveUtilityOrDefaultAsync();

        if (deployment is null)
        {
            return null;
        }

        var client = await _clients.CreateChatClientAsync(deployment, builder => builder
            .UseDefaultResilience()
            .UseUsageLabels(purpose: AISuggestionsConstants.UsagePurpose));

        var response = await client.GetResponseAsync(
            [
                new ChatMessage(ChatRole.System, prompt.SystemPrompt),
                new ChatMessage(ChatRole.User, prompt.Input ?? string.Empty),
            ],
            cancellationToken: cancellationToken);

        return new AIModelAnswer(response.Text?.Trim(), deployment.Name);
    }
}
