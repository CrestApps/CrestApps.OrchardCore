using CrestApps.Core.AI;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.AI.Agent.Contents;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.AI.Access;

/// <summary>
/// Reads the rule an AI tool declares, for the tests of the modules.
/// </summary>
internal static class AIToolAccessTestServices
{
    private static readonly IAIToolCallAuthorizer _authorizer = GetAuthorizer();

    /// <summary>
    /// Registers a tool and returns its definition.
    /// </summary>
    /// <typeparam name="TTool">The tool type.</typeparam>
    /// <param name="name">The name of the tool.</param>
    /// <param name="declare">Declares the rule.</param>
    /// <returns>The definition.</returns>
    public static AIToolDefinitionEntry Register<TTool>(string name, Action<AIToolBuilder<TTool>> declare)
        where TTool : AITool
    {
        var services = new ServiceCollection();

        declare(services.AddCoreAITool<TTool>(name));

        using var provider = services.BuildServiceProvider();

        return provider.GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value.Tools[name];
    }

    /// <summary>
    /// Fails unless the feature that registers the tool declares that the caller needs the permission.
    /// </summary>
    /// <param name="permission">The permission.</param>
    /// <param name="toolName">The name of the tool.</param>
    public static void AssertNeeds(Permission permission, string toolName)
    {
        Assert.True(Agents.AIAgentRosterTests.RegisteredTools.TryGetTool(toolName, out var tool), $"The tool '{toolName}' is not registered.");

        var requirement = Assert.IsType<PermissionRequirement>(tool.AccessRule?.Requirement);

        Assert.Equal(permission.Name, requirement.Permission.Name);
    }

    /// <summary>
    /// Runs the rule a tool declares, as CrestApps.Core does right before a call.
    /// </summary>
    /// <param name="toolName">The name of the tool.</param>
    /// <param name="services">The services of the call, which hold the caller.</param>
    /// <param name="arguments">The arguments of the call.</param>
    /// <returns>The decision.</returns>
    public static async Task<AIToolAccessDecision> DecideAsync(string toolName, IServiceProvider services, Dictionary<string, object> arguments = null)
    {
        Assert.True(Agents.AIAgentRosterTests.RegisteredTools.TryGetTool(toolName, out var tool), $"The tool '{toolName}' is not registered.");

        var callArguments = new AIFunctionArguments(arguments ?? [])
        {
            Services = services,
        };

        var context = new AIToolAccessContext(tool, services.GetRequiredService<IUserAccessor>().User, callArguments, services);

        return await _authorizer.AuthorizeAsync(context, TestContext.Current.CancellationToken);
    }

    private static IAIToolCallAuthorizer GetAuthorizer()
    {
        var services = new ServiceCollection();

        services.AddCoreAIToolServices<DeleteContentTool>(DeleteContentTool.TheName);

        return services.BuildServiceProvider().GetRequiredService<IAIToolCallAuthorizer>();
    }
}
