using CrestApps.Core.AI.Models;
using Microsoft.Extensions.AI;

namespace CrestApps.OrchardCore.AI.A2A.Services;

/// <summary>
/// The run of an agent for an A2A request, as a function the access check can wrap.
/// </summary>
internal sealed class OrchardCoreA2AAgentRun : AIFunction
{
    private readonly AIProfile _agent;
    private readonly Func<CancellationToken, Task<string>> _run;

    /// <summary>
    /// Initializes a new instance of the <see cref="OrchardCoreA2AAgentRun"/> class.
    /// </summary>
    /// <param name="agent">The agent.</param>
    /// <param name="run">Runs the agent and returns its answer.</param>
    public OrchardCoreA2AAgentRun(AIProfile agent, Func<CancellationToken, Task<string>> run)
    {
        _agent = agent;
        _run = run;
    }

    /// <inheritdoc/>
    public override string Name => _agent.Name;

    /// <inheritdoc/>
    public override string Description => _agent.Description ?? string.Empty;

    /// <summary>
    /// Gets whether the agent ran.
    /// </summary>
    public bool Ran { get; private set; }

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        Ran = true;

        return await _run(cancellationToken);
    }
}
