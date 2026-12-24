using CrestApps.Core.AI.Tooling;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.AI.Core.Extensions;

/// <summary>
/// Marks AI tools safe for visitors who are not signed in.
/// </summary>
public static class AnonymousAIToolServiceCollectionExtensions
{
    /// <summary>
    /// Marks a registered AI tool safe for anonymous callers. It sets the same rule as
    /// <see cref="AIToolBuilder{TTool}.AnonymousSafe"/> on the tool's registration.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="toolName">The name the tool is registered under with <c>AddCoreAITool</c>.</param>
    /// <returns>The service collection.</returns>
    [Obsolete("Declare it where the tool is registered: services.AddCoreAITool<MyTool>(name).AnonymousSafe().")]
    public static IServiceCollection MarkAIToolAnonymousSafe(this IServiceCollection services, string toolName)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(toolName);

        // After every registration, so it doesn't matter whether the tool is registered before or after this call.
        services.PostConfigure<AIToolDefinitionOptions>(options =>
        {
            if (options.TryGetTool(toolName.Trim(), out var tool))
            {
                tool.AccessRule = AIToolAccessRule.AnonymousSafe;
            }
        });

        return services;
    }
}
