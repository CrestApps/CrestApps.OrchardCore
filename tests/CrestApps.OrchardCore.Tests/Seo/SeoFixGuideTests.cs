using CrestApps.OrchardCore.Seo.AI;
using CrestApps.OrchardCore.Seo.Audits;
using CrestApps.OrchardCore.Seo.Audits.Checks;
using CrestApps.OrchardCore.Seo.Models;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.Tests.AI.Agents;
using CrestApps.OrchardCore.Tests.Architecture;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Tests.Seo;

/// <summary>
/// The "fix all findings" flow: every audit check says who fixes it and with which tools, the tools it names are on the
/// SEO Expert, and a page's report sorts its findings into a fix plan.
/// </summary>
public sealed class SeoFixGuideTests
{
    private static readonly string[] _fixers = [SeoFixGuide.Assistant, SeoFixGuide.AssistantWithFacts, SeoFixGuide.Settings, SeoFixGuide.Person];

    [Fact]
    public void EveryCheckOfTheModule_HasAFix_AndTheGuideNamesNoOtherCheck()
    {
        // Arrange
        var checkIds = typeof(SeoFixGuide).Assembly.GetTypes()
            .Where(type => type.IsClass && !type.IsAbstract && typeof(ISeoCheck).IsAssignableFrom(type))
            .Select(type => ((ISeoCheck)Activator.CreateInstance(type, new PassThroughStringLocalizer<SeoCheckBase>())).Id)
            .ToList();

        // Assert
        Assert.NotEmpty(checkIds);
        Assert.Equal(checkIds.Order(StringComparer.Ordinal), SeoFixGuide.KnownCheckIds.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void EveryFix_SaysWhoFixesIt_AndTheAssistantsFixesNameATool()
    {
        foreach (var checkId in SeoFixGuide.KnownCheckIds)
        {
            // Act
            var fix = SeoFixGuide.Get(checkId);

            // Assert
            Assert.Contains(fix.By, _fixers);
            Assert.False(string.IsNullOrWhiteSpace(fix.How));

            if (fix.By == SeoFixGuide.Person)
            {
                Assert.Empty(fix.Tools);
            }
            else
            {
                Assert.NotEmpty(fix.Tools);
            }
        }
    }

    [Fact]
    public void ACheckTheGuideDoesNotKnow_NeedsAPerson()
    {
        // Act
        var fix = SeoFixGuide.Get("contoso.custom-check");

        // Assert
        Assert.Equal(SeoFixGuide.Person, fix.By);
        Assert.Empty(fix.Tools);
    }

    [Fact]
    public void EveryToolTheGuideNames_IsRegistered_AndTickedOnTheSeoExpert()
    {
        // Arrange
        var expertTools = ReadSeoExpertToolNames();
        var guideTools = SeoFixGuide.KnownCheckIds.SelectMany(id => SeoFixGuide.Get(id).Tools).Distinct(StringComparer.Ordinal).ToList();

        // Assert
        foreach (var tool in guideTools)
        {
            Assert.True(AIAgentRosterTests.RegisteredTools.TryGetTool(tool, out _), $"The fix guide names '{tool}', which is not registered.");
            Assert.Contains(tool, expertTools);
        }
    }

    [Fact]
    public void EveryToolOfTheSeoExpert_IsRegistered_AndNoneOfThemPublishes()
    {
        // Act
        var tools = ReadSeoExpertToolNames();

        // Assert
        Assert.Contains(AuditSeoPageTool.TheName, tools);
        Assert.Contains(SetContentItemSchemaOrgTool.TheName, tools);
        Assert.Contains(ConfigureAICrawlersTool.TheName, tools);

        foreach (var tool in tools)
        {
            Assert.True(AIAgentRosterTests.RegisteredTools.TryGetTool(tool, out _), $"The SEO Expert ticks '{tool}', which is not registered.");
        }

        Assert.DoesNotContain(tools, tool => tool.StartsWith("publish", StringComparison.OrdinalIgnoreCase) || tool.StartsWith("delete", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void TheReport_SortsTheFindingsIntoAFixPlan_AndGivesEachItsFix()
    {
        // Arrange
        var audit = new SeoPageAudit
        {
            ContentItemId = "4spring0sale0contoso",
            Url = "https://www.example.com/spring-sale",
            AuditedUtc = new DateTime(2026, 12, 18, 9, 0, 0, DateTimeKind.Utc),
            StatusCode = 200,
            Scores = new Dictionary<string, int?> { ["Seo"] = 64 },
            Checks =
            [
                Check("content.meta-description", SeoCheckStatus.Failed),
                Check("generative.statistics", SeoCheckStatus.Warning),
                Check("structured-data.publisher", SeoCheckStatus.Failed),
                Check("technical.https", SeoCheckStatus.Failed),
                Check("content.title", SeoCheckStatus.Passed),
            ],
        };

        // Act
        var json = AgentToolTestContext.ReadJson(System.Text.Json.JsonSerializer.Serialize(SeoAuditReport.Build(audit)));

        // Assert
        var plan = json.GetProperty("fixPlan");
        Assert.Equal("content.meta-description", plan.GetProperty("assistantCanFix")[0].GetString());
        Assert.Equal("generative.statistics", plan.GetProperty("needsFactsFromUser")[0].GetString());
        Assert.Equal("structured-data.publisher", plan.GetProperty("settingsChanges")[0].GetString());
        Assert.Equal("technical.https", plan.GetProperty("needsPerson")[0].GetString());

        var issues = json.GetProperty("issues").EnumerateArray().ToList();
        Assert.Equal(4, issues.Count);
        var description = issues.Single(issue => issue.GetProperty("checkId").GetString() == "content.meta-description");
        Assert.Equal("updateSeoMetadata", description.GetProperty("fix").GetProperty("tools")[0].GetString());
        Assert.Equal("content.title", json.GetProperty("passedChecks")[0].GetString());
    }

    [Fact]
    public void AnAuditThatFailed_SaysWhy()
    {
        // Act & Assert
        Assert.Contains("base URL", SeoAuditReport.GetError(new SeoPageAudit { Error = "NoBaseUrl" }), StringComparison.Ordinal);
        Assert.Null(SeoAuditReport.GetError(new SeoPageAudit()));
    }

    private static SeoPageAuditCheck Check(string id, SeoCheckStatus status)
        => new()
        {
            CheckId = id,
            Title = id,
            Status = status,
            Severity = SeoCheckSeverity.Major,
            Lenses = SeoLens.Seo,
            Message = "Contoso message",
            Recommendation = "Contoso recommendation",
        };

    private static List<string> ReadSeoExpertToolNames()
    {
        var path = Path.Combine(ProjectReferenceRulesTests.FindRepositoryRoot(), "src", "Modules", "CrestApps.OrchardCore.Seo", "Templates", "Profiles", "seo-expert.md");
        var line = File.ReadLines(path).Single(text => text.StartsWith("ToolNames:", StringComparison.Ordinal));

        return line["ToolNames:".Length..]
            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .ToList();
    }
}
