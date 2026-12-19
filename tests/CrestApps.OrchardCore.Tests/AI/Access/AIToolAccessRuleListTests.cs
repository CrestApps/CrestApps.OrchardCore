using System.IO;
using System.Text;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Core.Extensions;
using CrestApps.OrchardCore.Tests.AI.Agents;
using CrestApps.OrchardCore.Tests.Architecture;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.AI.Access;

/// <summary>
/// Keeps <c>docs/engineering/ai/tool-access-rules.md</c>, the list of every AI tool with its kind and the rule that says who
/// may call it, equal to the code. A change to a rule then shows up as a changed line in the review. Run the tests with the
/// environment variable <c>UPDATE_AI_TOOL_ACCESS_RULES</c> set to <c>1</c> to write the list again.
/// </summary>
public sealed class AIToolAccessRuleListTests
{
    /// <summary>
    /// The tools a visitor may call by default, because the Anonymous role holds their permission on a new site. Each one was
    /// reviewed: it shows a visitor nothing they could not see on the site.
    /// </summary>
    private static readonly string[] _openToVisitorsByPermission = ["ask", "getKnowledgeArticle", "getLinkForContentItem", "searchKnowledgeBase"];

    /// <summary>
    /// The tools that count as safe for visitors. The assistant may add them to a profile that visitors can reach, and a
    /// storefront may offer them to a visitor's browser agent. A tool counts when its rule lets anyone call it, an
    /// administrator can select it and it asks for no approval, so a change in CrestApps.Core can add one too. Review what
    /// a tool does for someone nobody knows before you add it.
    /// </summary>
    private static readonly string[] _safeForVisitors =
    [
        "addToStoreCart",
        "bookAppointment",
        "changeAppointment",
        "current_date_time",
        "dispatchWhereIsMyTechnician",
        "findAppointmentSlots",
        "getStoreCart",
        "getStoreProduct",
        "listAppointmentTypes",
        "listTimeZones",
        "searchStoreProducts",
        "startStoreCheckout",
    ];

    /// <summary>
    /// The tools of this repository that send something outside the site (External) and that anyone may call, visitors
    /// included, each with the reason it is safe. Approval is no protection here, because a visitor approves their own call.
    /// Review what the tool can send, and to whom, for someone nobody knows before you add one.
    /// </summary>
    private static readonly Dictionary<string, string> _externalOpenToAnyone = new(StringComparer.Ordinal)
    {
        ["sendEmail"] = "It checks whom it sends to itself: a caller with Send e-mail with AI tools writes to any address; anyone else sends nothing, because no conversation runs with an e-mail channel yet (the tool would write only to such a conversation's customer, with no copies). A policy can't do this yet, because CrestApps.Core refuses a visitor before a policy runs.",
        ["sendSmsMessage"] = "It checks whom it sends to itself: a caller with Send SMS with AI tools texts any number; anyone else, a visitor on a phone call or a text conversation included, only that conversation's customer, at the number the conversation has. A policy can't do this yet, because CrestApps.Core refuses a visitor before a policy runs.",
    };

    /// <summary>
    /// Tools of CrestApps.Core that let anyone call them and that nobody can select. They show that the list of tools
    /// that count as safe for visitors is made with the framework's tools registered.
    /// </summary>
    private static readonly string[] _frameworkTools =
    [
        "create_pdf",
        "create_word_document",
        "generate_chart",
        "generate_image",
        "listAvailableAgents",
        "mcp_invoke",
        "save_user_memory",
        "search_documents",
    ];

    /// <summary>
    /// Tools whose kind was corrected: the calendar tools e-mail the attendees, the data connection tools call the
    /// connected system, and the tenant and feature tools change what the site or a tenant can do.
    /// </summary>
    [Theory]
    [InlineData("createCalendarEvent", AIToolKind.External)]
    [InlineData("updateCalendarEvent", AIToolKind.External)]
    [InlineData("moveCalendarEvent", AIToolKind.External)]
    [InlineData("cancelCalendarEvent", AIToolKind.External)]
    [InlineData("testDataConnection", AIToolKind.External)]
    [InlineData("refreshConnectedDataSet", AIToolKind.External)]
    [InlineData("createTenant", AIToolKind.Security)]
    [InlineData("enableTenant", AIToolKind.Security)]
    [InlineData("enableSiteFeature", AIToolKind.Security)]
    public void TheTool_HasTheKindOfWhatItDoes(string toolName, AIToolKind kind)
    {
        // Act
        Assert.True(AIAgentRosterTests.RegisteredTools.Tools.TryGetValue(toolName, out var tool), toolName);

        // Assert
        Assert.Equal(kind, tool.Kind);
    }

    [Fact]
    public void TheList_MatchesTheRegisteredTools()
    {
        // Arrange
        var path = Path.Combine(ProjectReferenceRulesTests.FindRepositoryRoot(), "docs", "engineering", "ai", "tool-access-rules.md");
        var expected = WriteList();

        if (Environment.GetEnvironmentVariable("UPDATE_AI_TOOL_ACCESS_RULES") == "1")
        {
            File.WriteAllText(path, expected);
        }

        // Act
        var actual = File.ReadAllText(path).ReplaceLineEndings("\n").Split('\n');
        var wanted = expected.Split('\n');
        var changes = wanted.Except(actual).Select(line => "+ " + line)
            .Concat(actual.Except(wanted).Select(line => "- " + line))
            .ToArray();

        // Assert
        Assert.True(changes.Length == 0,
            "docs/engineering/ai/tool-access-rules.md does not match the registered tools. Check that each change is meant, then run this test with UPDATE_AI_TOOL_ACCESS_RULES=1 to write the list again:"
            + Environment.NewLine + string.Join(Environment.NewLine, changes));
    }

    [Fact]
    public void EveryTool_SaysWhoMayCallIt()
    {
        // Act
        var tools = AIAgentRosterTests.RegisteredTools.GetToolsWithoutAccessRule();

        // Assert
        Assert.True(tools.Count == 0,
            "These AI tools do not say who may call them, so they do not run. Declare RequirePermission(...), RequirePolicy<T>(), RequirePermission(SignedInUserRequirement.Instance) or AnonymousSafe() where the tool is registered: "
            + string.Join(", ", tools));
    }

    [Fact]
    public void EveryTool_SaysWhatItDoes()
    {
        // Act
        var tools = GetOwnTools()
            .Where(tool => tool.Kind == AIToolKind.Unspecified)
            .Select(tool => tool.Name)
            .ToArray();

        // Assert
        Assert.True(tools.Length == 0, "Add AsRead(), AsWrite(), AsDestructive(), AsExternal() or AsSecurity() to: " + string.Join(", ", tools));
    }

    [Fact]
    public async Task AToolVisitorsMayCallByDefault_WasReviewed()
    {
        // Arrange
        var visitorPermissions = await GetDefaultVisitorPermissionsAsync();

        // Act
        var open = GetOwnTools()
            .Where(tool => tool.AccessRule?.Requirement is PermissionRequirement requirement && IsHeld(requirement.Permission, visitorPermissions))
            .Select(tool => tool.Name)
            .ToArray();

        // Assert
        Assert.Contains("QueryNLWeb", visitorPermissions);
        Assert.True(open.Order(StringComparer.Ordinal).SequenceEqual(_openToVisitorsByPermission.Order(StringComparer.Ordinal)),
            $"The Anonymous role holds the permission of these tools on a new site, so every visitor may call them: {string.Join(", ", open)}. When the answer depends on the record, declare a policy. Otherwise add the tool to {nameof(_openToVisitorsByPermission)} after checking what it shows.");
    }

    private static bool IsHeld(Permission permission, HashSet<string> held)
    {
        return held.Contains(permission.Name) || permission.ImpliedBy?.Any(implying => implying is not null && IsHeld(implying, held)) == true;
    }

    [Fact]
    public void AToolThatCountsAsSafeForVisitors_WasReviewed()
    {
        // Arrange
        var tools = AIAgentRosterTests.RegisteredTools;

        // Act
        var safe = tools.Tools.Keys
            .Where(tools.IsSafeForVisitors)
            .Order(StringComparer.Ordinal)
            .ToArray();

        // Assert
        Assert.All(_frameworkTools, name => Assert.True(tools.Tools.TryGetValue(name, out var tool) && tool.AccessRule?.IsAnonymousSafe == true, name));
        Assert.True(safe.SequenceEqual(_safeForVisitors),
            $"These tools count as safe for visitors: {string.Join(", ", safe)}. Change {nameof(_safeForVisitors)} after checking what each new one does for a visitor.");
    }

    [Fact]
    public void AnExternalToolAnyoneMayCall_WasReviewed()
    {
        // Act
        var open = GetOwnTools()
            .Where(tool => tool.Kind == AIToolKind.External && tool.AccessRule?.IsAnonymousSafe == true)
            .Select(tool => tool.Name)
            .Order(StringComparer.Ordinal)
            .ToArray();

        // Assert
        Assert.True(open.SequenceEqual(_externalOpenToAnyone.Keys.Order(StringComparer.Ordinal)),
            $"These tools send something outside the site and anyone may call them: {string.Join(", ", open)}. A visitor approves their own call, so give such a tool a permission or a policy, or add it to {nameof(_externalOpenToAnyone)} with the reason it can't be misused.");
    }

    private static IEnumerable<AIToolDefinitionEntry> GetOwnTools()
    {
        return AIAgentRosterTests.RegisteredTools.Tools.Values
            .Where(tool => tool.ToolType.Assembly.GetName().Name.StartsWith("CrestApps.OrchardCore", StringComparison.Ordinal))
            .OrderBy(tool => tool.Name, StringComparer.Ordinal);
    }

    private static string WriteList()
    {
        var list = new StringBuilder();

        list.Append("# Who may call each AI tool\n\n");
        list.Append("`AIToolAccessRuleListTests` writes this list and fails when it differs from the code. See [Who may call a tool](../../../src/CrestApps.Docs/docs/ai/tools.md#who-may-call-a-tool) for what the rules mean. A tool without a rule does not run.\n\n");
        list.Append("| Tool | Module | Kind | Who may call it |\n| --- | --- | --- | --- |\n");

        foreach (var tool in AIAgentRosterTests.RegisteredTools.Tools.Values.OrderBy(tool => tool.Name, StringComparer.Ordinal))
        {
            var module = tool.ToolType.Assembly.GetName().Name.Replace("CrestApps.OrchardCore.", string.Empty, StringComparison.Ordinal);

            list.Append($"| `{tool.Name}` | {module} | {(tool.Kind == AIToolKind.Unspecified ? "-" : tool.Kind)} | {Describe(tool.AccessRule)} |\n");
        }

        return list.ToString();
    }

    private static string Describe(AIToolAccessRule rule)
    {
        return rule switch
        {
            null => "not declared",
            { IsAnonymousSafe: true } => "Anyone",
            { Requirement: PermissionRequirement requirement } => $"Permission `{requirement.Permission.Name}`",
            { Requirement: SignedInUserRequirement } => "Any signed-in user",
            { Requirement: { } requirement } => requirement.GetType().Name,
            { RequiresSignedInUser: true } => "Any signed-in principal (CrestApps.Core rule, an API key passes)",
            _ => $"Policy `{rule.PolicyType.Name}`",
        };
    }

    private static async Task<HashSet<string>> GetDefaultVisitorPermissionsAsync()
    {
        // Orchard Core's Roles and Contents features grant these on a new site.
        var permissions = new HashSet<string>(StringComparer.Ordinal) { "ViewContent", "ViewMediaContent" };

        foreach (var path in Directory.GetFiles(AppContext.BaseDirectory, "CrestApps.OrchardCore.*.dll"))
        {
            Type[] types;

            try
            {
                types = System.Reflection.Assembly.Load(System.Reflection.AssemblyName.GetAssemblyName(path)).GetTypes();
            }
            catch (System.Reflection.ReflectionTypeLoadException ex)
            {
                types = [.. ex.Types.Where(type => type is not null)];
            }

            foreach (var type in types.Where(type => type.IsClass && !type.IsAbstract && typeof(IPermissionProvider).IsAssignableFrom(type) && type.GetConstructor(Type.EmptyTypes) is not null))
            {
                var provider = (IPermissionProvider)Activator.CreateInstance(type);

                foreach (var stereotype in provider.GetDefaultStereotypes().Where(stereotype => stereotype.Name == OrchardCoreConstants.Roles.Anonymous))
                {
                    permissions.UnionWith(stereotype.Permissions.Select(permission => permission.Name));
                }

                await Task.CompletedTask;
            }
        }

        return permissions;
    }
}
