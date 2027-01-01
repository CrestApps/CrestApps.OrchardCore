using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Agent.SiteBuilding;

/// <summary>
/// Calls an agent, and adds to its answer what of the chat's work visitors can't see on the site.
/// </summary>
internal sealed class SiteAgentFunction : DelegatingAIFunction
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SiteAgentFunction"/> class.
    /// </summary>
    /// <param name="agent">The agent.</param>
    public SiteAgentFunction(AIFunction agent)
        : base(agent)
    {
    }

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        // Read first: the calls of the agent replace it.
        var invocation = FunctionInvokingChatClient.CurrentContext;
        var result = await base.InvokeCoreAsync(arguments, cancellationToken);

        // An agent that waits for the person's approval isn't done, and its turn ends here.
        if (result is not string answer || invocation?.Terminate == true)
        {
            return result;
        }

        try
        {
            var review = await SiteWorkReview.ReadAsync(arguments.Services, cancellationToken);

            return review.Describe() is { } facts ? $"{answer}\n\n{facts}" : answer;
        }
        catch (Exception ex) when (ex is not OperationCanceledException && !ex.IsFatal())
        {
            // The answer of the agent counts, also when nothing can be said about the site, such as while it restarts.
            arguments.Services.GetService<ILogger<SiteAgentFunction>>()?.LogWarning(ex, "The site could not be read after the agent '{AgentName}' answered.", Name);

            return answer;
        }
    }
}
