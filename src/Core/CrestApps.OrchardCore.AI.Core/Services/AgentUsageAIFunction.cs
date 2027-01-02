using CrestApps.OrchardCore.AI.Core.Models;
using Microsoft.Extensions.AI;

namespace CrestApps.OrchardCore.AI.Core.Services;

/// <summary>
/// The tool that runs an AI agent, with everything the agent uses counted as the agent's own usage rather than as the
/// usage of the profile that called it.
/// </summary>
internal sealed class AgentUsageAIFunction : DelegatingAIFunction
{
    private readonly AIAgentUsage _agent;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgentUsageAIFunction"/> class.
    /// </summary>
    /// <param name="innerFunction">The tool that runs the agent.</param>
    /// <param name="agent">The agent.</param>
    public AgentUsageAIFunction(AIFunction innerFunction, AIAgentUsage agent)
        : base(innerFunction)
    {
        _agent = agent;
    }

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        using var usageScope = AIAgentUsageScope.Begin(_agent);

        return await base.InvokeCoreAsync(arguments, cancellationToken);
    }
}
