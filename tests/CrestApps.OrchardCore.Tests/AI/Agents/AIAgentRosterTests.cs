using System.Reflection;
using System.Text.RegularExpressions;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Agents;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.AI.Agents;

/// <summary>
/// Every agent a feature adds is registered once, by a startup that needs the AI feature, with a name the model can call,
/// a display text, a description, instructions and at most 20 tools, every one of them a registered tool. Tool names from
/// other modules are strings, so this is what catches a typo or a renamed tool.
/// </summary>
public sealed partial class AIAgentRosterTests
{
    private static readonly Lazy<Roster> _roster = new(BuildRoster);

    [Fact]
    public void TheFeatures_AddEveryAgentOfTheRoster()
    {
        // Every module that adds an agent is loaded here, so a missing agent means a module was left out of the check.
        Assert.Equal(59, _roster.Value.Agents.Select(agent => agent.Definition.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void EveryAgent_IsAddedByOneStartup()
    {
        var duplicates = _roster.Value.Agents
            .GroupBy(agent => agent.Definition.Name, StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() > 1)
            .Select(group => $"{group.Key}: {string.Join(", ", group.Select(agent => agent.Startup.FullName))}")
            .ToArray();

        Assert.True(duplicates.Length == 0, "Agents added by more than one startup: " + string.Join("; ", duplicates));
    }

    [Fact]
    public void EveryAgent_HasACallableName_TextsAndInstructions()
    {
        var problems = new List<string>();

        foreach (var (definition, startup) in _roster.Value.Agents)
        {
            if (!AgentNamePattern().IsMatch(definition.Name))
            {
                problems.Add($"{definition.Name}: the name must be lowercase words joined by '-' and end in '-agent'.");
            }

            if (string.IsNullOrWhiteSpace(definition.DisplayText) || string.IsNullOrWhiteSpace(definition.Description) || string.IsNullOrWhiteSpace(definition.Instructions))
            {
                problems.Add($"{definition.Name} ({startup.Name}): a display text, a description and instructions are required.");
            }
        }

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    [Fact]
    public void EveryAgent_HasAtMostTwentyTools_AndEveryToolIsRegistered()
    {
        var problems = new List<string>();
        var tools = _roster.Value.Tools;

        foreach (var (definition, _) in _roster.Value.Agents)
        {
            if (definition.ToolNames.Count == 0 || definition.ToolNames.Count > AIAgentDefinition.MaxToolCount)
            {
                problems.Add($"{definition.Name}: {definition.ToolNames.Count} tools; an agent carries 1 to {AIAgentDefinition.MaxToolCount}.");
            }

            foreach (var toolName in definition.ToolNames.Where(toolName => !tools.TryGetTool(toolName, out _)))
            {
                problems.Add($"{definition.Name}: '{toolName}' is not a registered tool.");
            }
        }

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    [Fact]
    public void EveryTool_SitsBehindAnAgent_ExceptTheOnesLeftOutOnPurpose()
    {
        // The tools an AI call adds while it runs, the older look-alikes of tools the agents carry, and CrestApps.Core's
        // general helper that belongs on the assistant itself.
        string[] leftOut = ["endCall", "pressKeys", "collectSecureDigits", "transferToLiveAgent", "getContentItemById", "getUserInfo", "getRole", "current_date_time"];

        var inAgents = _roster.Value.Agents
            .SelectMany(agent => agent.Definition.ToolNames)
            .Select(toolName => _roster.Value.Tools.ResolveToolName(toolName) ?? toolName)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var orphans = _roster.Value.Tools.Tools
            .Where(tool => tool.Value.IsSelectable())
            .Select(tool => tool.Key)
            .Where(toolName => !inAgents.Contains(toolName) && !leftOut.Contains(toolName, StringComparer.OrdinalIgnoreCase))
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.True(orphans.Length == 0, "Tools no agent carries; add them to the agent of their area: " + string.Join(", ", orphans));
    }

    [Fact]
    public void EveryAgentStartup_NeedsTheAIFeature()
    {
        var problems = new List<string>();

        foreach (var startup in _roster.Value.Agents.Select(agent => agent.Startup).Distinct())
        {
            // The AI Agent module depends on the AI feature itself; every other module's agent startup requires it.
            if (startup.Assembly.GetName().Name == "CrestApps.OrchardCore.AI.Agent")
            {
                continue;
            }

            var required = startup.GetCustomAttributes<RequireFeaturesAttribute>(inherit: false).SelectMany(attribute => attribute.RequiredFeatureNames);

            if (!required.Contains(AIFeatureIds.Area))
            {
                problems.Add($"{startup.FullName} adds an agent without requiring {AIFeatureIds.Area}.");
            }
        }

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*-agent$")]
    private static partial Regex AgentNamePattern();

    private static Roster BuildRoster()
    {
        var tools = new AIToolDefinitionOptions();
        var agents = new List<(AIAgentDefinition Definition, Type Startup)>();

        foreach (var startupType in GetStartupTypes())
        {
            var services = new ServiceCollection();

            try
            {
                CreateStartup(startupType)?.ConfigureServices(services);
            }
            catch
            {
                // A startup that needs more than a localizer to run doesn't register tools or agents.
                continue;
            }

            foreach (var configure in services
                .Where(descriptor => descriptor.ServiceType == typeof(IConfigureOptions<AIToolDefinitionOptions>))
                .Select(descriptor => descriptor.ImplementationInstance)
                .OfType<IConfigureOptions<AIToolDefinitionOptions>>())
            {
                configure.Configure(tools);
            }

            var startupAgents = new AIAgentOptions();

            foreach (var configure in services
                .Where(descriptor => descriptor.ServiceType == typeof(IConfigureOptions<AIAgentOptions>))
                .Select(descriptor => descriptor.ImplementationInstance)
                .OfType<IConfigureOptions<AIAgentOptions>>())
            {
                configure.Configure(startupAgents);
            }

            agents.AddRange(startupAgents.Agents.Values.Select(definition => (definition, startupType)));
        }

        return new Roster(tools, agents);
    }

    private static StartupBase CreateStartup(Type startupType)
    {
        var constructors = startupType.GetConstructors();

        if (constructors.Length != 1)
        {
            return null;
        }

        var parameters = constructors[0].GetParameters();

        if (parameters.Any(parameter => !parameter.ParameterType.IsGenericType ||
            parameter.ParameterType.GetGenericTypeDefinition() != typeof(Microsoft.Extensions.Localization.IStringLocalizer<>)))
        {
            return null;
        }

        var arguments = parameters
            .Select(parameter => Activator.CreateInstance(typeof(PassThroughStringLocalizer<>).MakeGenericType(parameter.ParameterType.GetGenericArguments()[0])))
            .ToArray();

        return (StartupBase)constructors[0].Invoke(arguments);
    }

    private static IEnumerable<Type> GetStartupTypes()
    {
        foreach (var path in Directory.GetFiles(AppContext.BaseDirectory, "CrestApps.OrchardCore.*.dll"))
        {
            Assembly assembly;

            try
            {
                assembly = Assembly.Load(AssemblyName.GetAssemblyName(path));
            }
            catch
            {
                continue;
            }

            Type[] types;

            try
            {
                types = assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException ex)
            {
                types = [.. ex.Types.Where(type => type is not null)];
            }

            foreach (var type in types.Where(type => type.IsClass && !type.IsAbstract && typeof(StartupBase).IsAssignableFrom(type)))
            {
                yield return type;
            }
        }
    }

    private sealed record Roster(AIToolDefinitionOptions Tools, List<(AIAgentDefinition Definition, Type Startup)> Agents);
}
