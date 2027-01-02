using System.Text.Json;
using CrestApps.OrchardCore.AI.Calls;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;
using Testing = CrestApps.OrchardCore.Tests.Telephony.Doubles;

namespace CrestApps.OrchardCore.Tests.Agent;

/// <summary>
/// Runs in a tool's place in its test harness and answers with the sentence the approval card of the call shows.
/// </summary>
/// <typeparam name="TDescriber">The describer that writes the sentence.</typeparam>
/// <param name="toolName">The name of the tool.</param>
internal sealed class ToolCallSentence<TDescriber>(string toolName) : AIFunction
    where TDescriber : class, IAIToolCallDescriber
{
    /// <inheritdoc/>
    public override string Name => toolName;

    /// <inheritdoc/>
    public override JsonElement JsonSchema => JsonElement.Parse("""{"type":"object"}""");

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
        => await ActivatorUtilities.CreateInstance<TDescriber>(new WithDefaults(arguments.Services)).DescribeAsync(toolName, arguments, cancellationToken);

    // A harness that has no localizer or clock gets the plain ones.
    private sealed class WithDefaults(IServiceProvider services) : IServiceProvider
    {
        public object GetService(Type serviceType)
            => serviceType == typeof(IStringLocalizer<TDescriber>)
                ? new Testing.PassThroughStringLocalizer<TDescriber>()
                : services.GetService(serviceType) ?? (serviceType == typeof(ILocalClock) ? AgentToolTestContext.CreateServices().BuildServiceProvider().GetService(serviceType) : null);
    }
}
