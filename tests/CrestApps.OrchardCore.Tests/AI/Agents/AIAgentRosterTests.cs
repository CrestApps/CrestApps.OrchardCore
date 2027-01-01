using System.Reflection;
using System.Text.RegularExpressions;
using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Records;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.AI.Agents;

/// <summary>
/// Every agent a feature adds is registered once, by a startup that needs the AI Agent feature, with a name the model can call,
/// a display text, a description, instructions and at most 20 tools, every one of them a registered tool. Tool names from
/// other modules are strings, so this is what catches a typo or a renamed tool.
/// </summary>
public sealed partial class AIAgentRosterTests
{
    private static readonly Lazy<Roster> _roster = new(BuildRoster);

    /// <summary>
    /// Gets every AI tool the features of the solution register.
    /// </summary>
    internal static AIToolDefinitionOptions RegisteredTools => _roster.Value.Tools;

    /// <summary>
    /// Gets which tools the features make ask, or not ask, the person in a chat first.
    /// </summary>
    internal static AIToolApprovalOptions RegisteredApprovals => _roster.Value.Approvals;

    /// <summary>
    /// Gets the name of every agent the features of the solution add.
    /// </summary>
    internal static IReadOnlyList<string> RegisteredAgentNames
        => [.. _roster.Value.Agents.Select(agent => agent.Definition.Name).Distinct(StringComparer.OrdinalIgnoreCase)];

    /// <summary>
    /// Whether the site has an agent while these features are on: the agent's own feature is one of them, and so is the
    /// feature of at least one tool of its own.
    /// </summary>
    /// <param name="agentName">The name of the agent.</param>
    /// <param name="features">The IDs of the features that are on.</param>
    internal static bool IsListedWith(string agentName, IReadOnlyCollection<string> features)
        => _roster.Value.Agents.Any(agent =>
            string.Equals(agent.Definition.Name, agentName, StringComparison.OrdinalIgnoreCase) &&
            GetRequiredFeatures(agent.Startup).All(features.Contains) &&
            agent.Definition.ToolNames
                .Except(agent.Definition.SupportingToolNames, StringComparer.OrdinalIgnoreCase)
                .Any(tool => _roster.Value.StartupsOfTools[tool].Any(startup => GetRequiredFeatures(startup).All(features.Contains))));

    [Fact]
    public void TheFeatures_AddEveryAgentOfTheRoster()
    {
        // Every module that adds an agent is loaded here, so a missing agent means a module was left out of the check.
        Assert.Equal(62, RegisteredAgentNames.Count);
    }

    [Fact]
    public void EveryToolTheUpgradeLooksFor_IsARegisteredTool()
    {
        // The upgrade turns on AI Agent for a site that used these tools; a renamed tool would never be found.
        var missing = AIAgentUpgradeTools.Names.Where(name => !_roster.Value.Tools.TryGetTool(name, out _)).ToArray();

        Assert.True(missing.Length == 0, "Not registered: " + string.Join(", ", missing));
        Assert.Equal(56, AIAgentUpgradeTools.Names.Count);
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
            if (definition.ToolNames.Count == 0 || definition.ToolNames.Count > AIAgentOptions.DefaultMaxToolCount)
            {
                problems.Add($"{definition.Name}: {definition.ToolNames.Count} tools; an agent carries 1 to {AIAgentOptions.DefaultMaxToolCount}.");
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
        string[] leftOut = ["endCall", "pressKeys", "collectSecureDigits", "transferToLiveAgent", "getContentItemById", "getSampleContentItemForContentType", "getUserInfo", "getRole", "current_date_time"];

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
    public void EveryAgentStartup_NeedsTheAIAgentFeature()
    {
        var problems = _roster.Value.Agents
            .Select(agent => agent.Startup)
            .Distinct()
            .Where(startup => !NeedsTheAIAgentFeature(startup))
            .Select(startup => $"{startup.FullName} adds an agent without requiring {AIFeatureIds.Agent}.")
            .ToArray();

        Assert.True(problems.Length == 0, string.Join(Environment.NewLine, problems));
    }

    [Fact]
    public void EveryToolStartup_NeedsTheAIAgentFeature()
    {
        // These stay on their own AI features because they belong to the AI runtime, not to the admin assistant:
        // - the tools a live AI call adds while it runs (hang up, press keys, collect digits, transfer to a person);
        // - Core's chat tools the AI features add: reading uploaded documents, memory, MCP and A2A connections, data
        //   source retrieval, personas and tool instances.
        Type[] runtimeStartups =
        [
            typeof(global::CrestApps.OrchardCore.Omnichannel.Voice.Startup),
            typeof(global::CrestApps.OrchardCore.Omnichannel.Managements.AISubjectFlowStartup),
            typeof(global::CrestApps.OrchardCore.AI.Startup),
            typeof(global::CrestApps.OrchardCore.AI.PersonasStartup),
            typeof(global::CrestApps.OrchardCore.AI.ToolInstancesStartup),
            typeof(global::CrestApps.OrchardCore.AI.A2A.Startup),
            typeof(global::CrestApps.OrchardCore.AI.Mcp.Startup),
            typeof(global::CrestApps.OrchardCore.AI.Memory.Startup),
            typeof(global::CrestApps.OrchardCore.AI.DataSources.Startup),
            typeof(global::CrestApps.OrchardCore.AI.DataSources.DataSourcesToolInstancesStartup),
            typeof(global::CrestApps.OrchardCore.AI.Documents.Startup),
            typeof(global::CrestApps.OrchardCore.AI.Documents.OpenXml.Startup),
            typeof(global::CrestApps.OrchardCore.AI.Documents.Pdf.Startup),
        ];

        var problems = _roster.Value.ToolStartups
            .Where(startup => !runtimeStartups.Contains(startup) && !NeedsTheAIAgentFeature(startup))
            .Select(startup => $"{startup.FullName} adds AI tools or record kinds without requiring {AIFeatureIds.Agent}.")
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.True(problems.Length == 0, string.Join(Environment.NewLine, problems));
    }

    private static IEnumerable<string> GetRequiredFeatures(Type startup)
        => startup.GetCustomAttributes<RequireFeaturesAttribute>(inherit: false).SelectMany(attribute => attribute.RequiredFeatureNames);

    private static bool NeedsTheAIAgentFeature(Type startup)
    {
        // Every feature of the AI Agent module already depends on AI Agent; every other module's startup requires it.
        if (startup.Assembly.GetName().Name == AIFeatureIds.Agent)
        {
            return true;
        }

        return GetRequiredFeatures(startup).Contains(AIFeatureIds.Agent);
    }

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*-agent$")]
    private static partial Regex AgentNamePattern();

    private static Roster BuildRoster()
    {
        var tools = new AIToolDefinitionOptions();
        var agents = new List<(AIAgentDefinition Definition, Type Startup)>();
        var toolStartups = new List<Type>();
        var startupsOfTools = new List<(string Tool, Type Startup)>();
        var approvals = new AIToolApprovalOptions();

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

            var startupTools = new AIToolDefinitionOptions();

            foreach (var configure in services
                .Where(descriptor => descriptor.ServiceType == typeof(IConfigureOptions<AIToolDefinitionOptions>))
                .Select(descriptor => descriptor.ImplementationInstance)
                .OfType<IConfigureOptions<AIToolDefinitionOptions>>())
            {
                configure.Configure(tools);
                configure.Configure(startupTools);
            }

            foreach (var configure in services
                .Where(descriptor => descriptor.ServiceType == typeof(IConfigureOptions<AIToolApprovalOptions>))
                .Select(descriptor => descriptor.ImplementationInstance)
                .OfType<IConfigureOptions<AIToolApprovalOptions>>())
            {
                configure.Configure(approvals);
            }

            startupsOfTools.AddRange(startupTools.Tools.Keys.Select(tool => (tool, startupType)));

            // A record kind only serves the record tools, so it needs AI Agent as the tools do.
            if (startupTools.Tools.Count > 0 || services.Any(descriptor => descriptor.ServiceType == typeof(IConfigureOptions<AIRecordKindOptions>)))
            {
                toolStartups.Add(startupType);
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

        return new Roster(tools, agents, toolStartups, approvals, startupsOfTools.ToLookup(tool => tool.Tool, tool => tool.Startup, StringComparer.OrdinalIgnoreCase));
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

    private sealed record Roster(AIToolDefinitionOptions Tools, List<(AIAgentDefinition Definition, Type Startup)> Agents, List<Type> ToolStartups, AIToolApprovalOptions Approvals, ILookup<string, Type> StartupsOfTools);
}
