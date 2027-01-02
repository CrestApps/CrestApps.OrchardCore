using CrestApps.Core.AI.Tooling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrestApps.OrchardCore.AI.Calls;

/// <summary>
/// Registers the describers of AI tool calls.
/// </summary>
public static class AIToolCallDescriberServiceCollectionExtensions
{
    /// <summary>
    /// Describes the calls of tools on the approval card. Call it where the tools are registered. A name no tool is
    /// registered under is left out.
    /// </summary>
    /// <typeparam name="TDescriber">The describer. It is created for each request and can take services.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <param name="toolNames">The names of the tools it describes.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddAIToolCallDescriber<TDescriber>(this IServiceCollection services, params string[] toolNames)
        where TDescriber : class, IAIToolCallDescriber
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(toolNames);

        services.TryAddScoped<TDescriber>();

        // The tools are registered by options of their own, in any order.
        return services.PostConfigure<AIToolDefinitionOptions>(options =>
        {
            foreach (var toolName in toolNames)
            {
                if (options.TryGetTool(toolName, out var tool))
                {
                    tool.ApprovalSummaryWriter = (arguments, cancellationToken) => arguments.Services.GetRequiredService<TDescriber>().DescribeAsync(toolName, arguments, cancellationToken);
                }
            }
        });
    }
}
