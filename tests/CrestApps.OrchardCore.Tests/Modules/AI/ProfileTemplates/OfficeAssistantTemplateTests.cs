using System.Globalization;
using CrestApps.Core;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Services;
using CrestApps.Core.Templates.Parsing;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Models;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Services;
using CrestApps.OrchardCore.Tests.AI.Agents;
using CrestApps.OrchardCore.Tests.Architecture;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.Extensions.Logging.Abstractions;

namespace CrestApps.OrchardCore.Tests.Modules.AI.ProfileTemplates;

/// <summary>
/// The ready-made "Office assistant" profile (04-P0-10): a chat profile that carries the agents for a business's daily work
/// and only general instructions, because it is what the office evaluation measures. The agents belong to other modules and
/// are named as text, so a renamed or new agent shows up here instead of as work the assistant silently can't do.
/// </summary>
public sealed class OfficeAssistantTemplateTests
{
    private const string Id = "office-assistant";

    // The size limit of docs/engineering/ai/tool-coverage/02-agents.md. The orchestrator adds a few tools of its own, and
    // above 30 entries it no longer sends the model every agent, so what a run is offered would depend on the words of the
    // question.
    private const int MaxAgents = 25;

    /// <summary>
    /// The agents that are not part of a business's daily work, by the reason they are left out.
    /// </summary>
    private static readonly Dictionary<string, string[]> _leftOut = new()
    {
        ["runs or designs the site"] =
        [
            "admin-design-agent", "content-agent", "content-type-agent", "deployment-agent", "media-agent", "parent-tenants-agent",
            "search-agent", "security-agent", "seo-agent", "seo-page-agent", "site-configuration-agent", "site-structure-agent",
            "surveys-agent", "tenant-agent", "tenant-hierarchy-agent", "user-access-agent", "workflow-agent",
        ],
        ["sets up AI"] = ["ai-integrations-agent", "ai-knowledge-agent", "ai-models-agent", "ai-operations-agent", "ai-profiles-agent"],
        ["sets up a feature once, or connects other systems"] =
        [
            "calendar-setup-agent", "data-connectors-agent", "field-service-setup-agent", "omnichannel-setup-agent", "webhooks-agent",
        ],
        ["runs the contact center floor, which has an assistant of its own"] =
        [
            "contact-center-diagnostics-agent", "contact-center-setup-agent", "contact-center-supervisor-agent", "contact-center-workspace-agent",
            "workforce-planning-agent",
        ],
        ["designs reports, which the reports agent then runs"] = ["report-builder-agent"],
        ["works with the store's bookable products, which a store that sells them adds"] = ["bookings-agent"],
        ["plans technicians' routes, which no office task covers"] = ["dispatch-agent"],
        ["sets up statuses and sources and runs campaigns, while the sales agent does the daily work with leads"] = ["crm-agent"],
        ["does marketing, which no office task covers"] = ["marketing-agent"],
        ["serves visitors who are not signed in"] = ["shop-agent", "visitor-help-agent"],
        ["serves only the person's own data"] = ["learning-tutor-agent", "my-work-agent"],
    };

    [Fact]
    public void Template_ParsesAsAListedChatProfileThatNeedsChatAndAgents()
    {
        // Act
        var template = ParseTemplate();
        var metadata = template.GetOrCreate<ProfileTemplateMetadata>();

        // Assert
        Assert.Equal(AITemplateSources.Profile, template.Source);
        Assert.True(template.IsListable);
        Assert.Equal(AIProfileType.Chat, metadata.ProfileType);
        Assert.False(string.IsNullOrWhiteSpace(metadata.WelcomeMessage));
        Assert.True(template.TryGet<ProfileScenarioMetadata>(out var scenario));
        Assert.Equal([AIFeatureIds.Agent, "CrestApps.OrchardCore.AI.Chat"], scenario.RequiresFeatures);
        Assert.StartsWith("fa-solid fa-", scenario.Icon, StringComparison.Ordinal);
    }

    [Fact]
    public void Template_NamesOnlyRegisteredAgents_EachOnce_AndFewEnoughToOfferAll()
    {
        // Act
        var agents = GetAgentNames();

        // Assert
        Assert.Empty(agents.Except(AIAgentRosterTests.RegisteredAgentNames, StringComparer.Ordinal));
        Assert.Equal(agents.Length, agents.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.InRange(agents.Length, 1, MaxAgents);
    }

    [Fact]
    public void EveryAgent_IsOnTheOfficeAssistant_OrLeftOutWithAReason()
    {
        // Arrange
        var agents = GetAgentNames();
        var leftOut = _leftOut.Values.SelectMany(names => names).ToArray();

        // Act
        var undecided = AIAgentRosterTests.RegisteredAgentNames.Except(agents).Except(leftOut).Order(StringComparer.Ordinal).ToArray();
        var both = agents.Intersect(leftOut).Order(StringComparer.Ordinal).ToArray();
        var unknown = leftOut.Except(AIAgentRosterTests.RegisteredAgentNames).Order(StringComparer.Ordinal).ToArray();

        // Assert
        Assert.True(undecided.Length == 0, $"Add these agents to {Id}.md when office staff use them in their daily work, or leave them out here with the reason: {string.Join(", ", undecided)}");
        Assert.True(both.Length == 0, $"These agents are on the office assistant and left out: {string.Join(", ", both)}");
        Assert.True(unknown.Length == 0, $"No feature adds these agents any more: {string.Join(", ", unknown)}");
    }

    [Fact]
    public void Template_TicksNoToolOfItsOwn_AndSetsNoModelParameter()
    {
        // Act
        var metadata = ParseTemplate().GetOrCreate<ProfileTemplateMetadata>();

        // Assert: a profile never gets both an agent and that agent's tools, and some models refuse a temperature.
        Assert.True(metadata.ToolNames is null or { Length: 0 });
        Assert.Null(metadata.Temperature);
        Assert.Null(metadata.TopP);
        Assert.Null(metadata.MaxOutputTokens);
    }

    [Fact]
    public void Instructions_AreGeneral_AndNameNoAgentOrTool()
    {
        // Arrange: a sentence about one agent or tool would tune what the evaluation is there to measure. A tool named with
        // one common word, such as "ask", can't be told from the text.
        var prompt = ParseTemplate().GetOrCreate<ProfileTemplateMetadata>().SystemMessage;

        // Act
        var named = AIAgentRosterTests.RegisteredAgentNames
            .Concat(AIAgentRosterTests.RegisteredTools.Tools.Keys.Where(name => name.Any(character => !char.IsAsciiLetterLower(character))))
            .Where(name => prompt.Contains(name, StringComparison.OrdinalIgnoreCase))
            .ToArray();

        // Assert
        Assert.Empty(named);
        Assert.Contains("Look before you change anything", prompt, StringComparison.Ordinal);
        Assert.Contains("Make only the changes the person asks for", prompt, StringComparison.Ordinal);
        Assert.Contains("names exactly which one", prompt, StringComparison.Ordinal);
        Assert.Contains("item by item", prompt, StringComparison.Ordinal);
        Assert.Contains("Do not invent", prompt, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("en-US")]
    [InlineData("ar-SA")]
    [InlineData("fa-IR")]
    [InlineData("th-TH")]
    public async Task Instructions_TellTheModelTheDate_InTheSitesTimeZone(string culture)
    {
        // Arrange: nothing else tells the model the date, so "last month" would mean nothing to it. It is already the 8th
        // in UTC, and still the evening of the 7th in Chicago. Some cultures name the months of another calendar.
        var previousCulture = CultureInfo.CurrentUICulture;
        var clock = LiquidTestClocks.In("America/Chicago", new DateTimeOffset(2026, 12, 8, 3, 0, 0, TimeSpan.Zero));
        var renderer = new AIProfileTextRenderer(clock, NullLogger<AIProfileTextRenderer>.Instance);
        var prompt = ParseTemplate().GetOrCreate<ProfileTemplateMetadata>().SystemMessage;

        // Act
        string text;

        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo(culture);
            text = await renderer.RenderAsync(prompt, null);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previousCulture;
        }

        // Assert
        Assert.Matches(@"Today is \S+, 2026-12-07\.", text);
        Assert.DoesNotContain("{{", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Template_BuildsAChatProfileWithTheAgentsTicked()
    {
        // Arrange
        var profile = new AIProfile();

        // Act
        AIProfileTemplateApplicator.Apply(profile, ParseTemplate());

        // Assert
        Assert.Equal(AIProfileType.Chat, profile.Type);
        Assert.Equal(GetAgentNames(), profile.GetOrCreate<AgentInvocationMetadata>().Names);
        Assert.False(profile.Has<ProfileScenarioMetadata>());
    }

    private static string[] GetAgentNames()
        => ParseTemplate().GetOrCreate<ProfileTemplateMetadata>().AgentNames;

    private static AIProfileTemplate ParseTemplate()
    {
        var path = Path.Combine(ProjectReferenceRulesTests.FindRepositoryRoot(), "src", "Modules", AIFeatureIds.Agent, "Templates", "Profiles", Id + ".md");
        var parseResult = new DefaultMarkdownTemplateParser().Parse(File.ReadAllText(path));
        var template = AIProfileTemplateParser.Parse(Id, parseResult);

        ProfileScenarioMetadataReader.Apply(template, parseResult.Metadata);
        ProfileTemplateDefaultsReader.Apply(template, parseResult.Metadata);

        return template;
    }
}
