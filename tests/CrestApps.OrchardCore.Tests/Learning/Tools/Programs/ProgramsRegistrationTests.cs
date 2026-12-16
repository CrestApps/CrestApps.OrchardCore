using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Learning.Programs;
using CrestApps.OrchardCore.Learning.Programs.AITools;
using CrestApps.OrchardCore.Learning.Programs.Core;
using CrestApps.OrchardCore.Learning.Programs.Models;
using CrestApps.OrchardCore.Learning.Programs.Services;
using Microsoft.Extensions.DependencyInjection;
using static CrestApps.OrchardCore.Tests.Learning.Tools.LearningToolTestKit;

namespace CrestApps.OrchardCore.Tests.Learning.Tools.Programs;

/// <summary>
/// The Learning Programs tools are registered on the feature that owns each (Paths, Required Learning, Team Learning)
/// behind the AI Agent feature; required-learning rules are the writable <c>learningRequirement</c> record kind, whose
/// hooks check, save and delete through the Required learning services; learning-programs-agent carries 13 tools and the
/// lookups that find a course or a learning path by name.
/// </summary>
public sealed class ProgramsRegistrationTests
{
    private static readonly Type[] _startups = [typeof(PathsAIToolsStartup), typeof(RequiredLearningAIToolsStartup), typeof(TeamLearningAIToolsStartup)];

    public static TheoryData<string, bool> Tools
    {
        get
        {
            var data = new TheoryData<string, bool>();

            foreach (var (name, requiresApproval, _) in ProgramsToolsTests.Tools)
            {
                data.Add(name, requiresApproval);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Tools))]
    public void Tool_IsRegisteredWithItsTextsAndApproval(string toolName, bool requiresApproval)
    {
        // Act
        var tool = _startups.SelectMany(startup => GetTools(startup)).Single(candidate => candidate.Key == toolName).Value;

        // Assert
        Assert.False(string.IsNullOrWhiteSpace(tool.Title));
        Assert.NotEqual(toolName, tool.Title);
        Assert.False(string.IsNullOrWhiteSpace(tool.Description));
        Assert.Equal("Learning", tool.Category);
        Assert.True(tool.IsSelectable());
        Assert.Equal(requiresApproval, tool.RequiresApproval);
        Assert.Equal(toolName, ProgramsToolsTests.Tools.Single(candidate => candidate.Name == toolName).Create().Name);
    }

    [Fact]
    public void Startups_AreOnTheFeaturesThatOwnTheTools_BehindTheAIAgentFeature()
    {
        // Act
        var paths = GetTools(typeof(PathsAIToolsStartup));
        var required = GetTools(typeof(RequiredLearningAIToolsStartup));
        var team = GetTools(typeof(TeamLearningAIToolsStartup));

        // Assert
        Assert.Equal(ProgramsConstants.Features.Paths, GetFeatures(typeof(PathsAIToolsStartup)).Feature);
        Assert.Equal(ProgramsConstants.Features.RequiredLearning, GetFeatures(typeof(RequiredLearningAIToolsStartup)).Feature);
        Assert.Equal(ProgramsConstants.Features.TeamLearning, GetFeatures(typeof(TeamLearningAIToolsStartup)).Feature);
        Assert.Equal(ProgramsConstants.Features.RequiredLearning, GetFeatures(typeof(ProgramsAIAgentStartup)).Feature);
        Assert.All([.. _startups, typeof(ProgramsAIAgentStartup)], startup => Assert.Contains(AIFeatureIds.Agent, GetFeatures(startup).Required));
        Assert.Equal(5, paths.Count);
        Assert.Equal(5, required.Count);
        Assert.Equal(GetTeamRequiredLearningTool.TheName, Assert.Single(team.Keys));
    }

    [Fact]
    public void LearningRequirementKind_IsWritable_WithManageRequiredLearning()
    {
        // Act
        var kind = GetKinds(typeof(RequiredLearningAIToolsStartup))[LearningRequirementRecordKind.Name];

        // Assert
        Assert.Equal(typeof(LearningRequirement), kind.RecordType);
        Assert.True(kind.CanWrite);
        Assert.Equal(LearningProgramsPermissions.ManageRequiredLearning.Name, kind.Permission.Name);
        Assert.False(string.IsNullOrWhiteSpace(kind.Description));
        Assert.NotEqual(kind.Name, kind.Title);
    }

    [Fact]
    public void LearningProgramsAgent_CarriesThirteenTools_IncludingTheRecordTools()
    {
        // Act
        var agent = GetAgents(typeof(ProgramsAIAgentStartup))[ProgramsAIAgentStartup.AgentName];

        // Assert
        Assert.Equal("Learning Programs Agent", agent.DisplayText);
        Assert.Equal(16, agent.ToolNames.Count);
        Assert.All(["findCourses", "listContentItems", "getContentItemById"], name => Assert.Contains(name, agent.ToolNames));
        Assert.Contains("use listContentItems with the content type LearningPath", agent.Instructions, StringComparison.Ordinal);
        Assert.All(ProgramsToolsTests.Tools.Where(tool => tool.Name is not GetMyRequiredLearningTool.TheName and not StartMyLearningPathTool.TheName), tool => Assert.Contains(tool.Name, agent.ToolNames));
        Assert.All(["listRecords", "getRecord", "saveRecord", "deleteRecord"], name => Assert.Contains(name, agent.ToolNames));
        Assert.Contains(LearningRequirementRecordKind.Name, agent.Instructions, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LearningRequirementKind_ValidatesSavesAndDeletes_ThroughTheRequiredLearningServices()
    {
        // Arrange
        await using var h = await ProgramsToolHarness.CreateAsync();
        var existing = await ProgramsToolsTests.SaveRuleAsync(h, ["ana", "ben"]);
        await ProgramsToolsTests.RunRuleAsync(h, existing);
        var ben = (await ProgramsToolsTests.AssignmentsAsync(h, existing)).Single(assignment => assignment.UserId == "ben");
        var exempt = await h.Harness.RunAsync(services => services.GetRequiredService<RequiredLearningAdmin>().ExemptAsync(ben.ItemId, "Elsewhere", "admin", "proof.pdf", new MemoryStream([1, 2, 3])));

        // Act
        var invalid = await h.Harness.RunAsync(async services => await LearningRequirementRecordKind.ValidateAsync(services, new LearningRequirement { TargetKind = ProgramsConstants.TargetKinds.Course, TargetId = "c1" }, CancellationToken.None));
        var created = await h.Harness.RunAsync(async services =>
        {
            var rule = await LearningRequirementRecordKind.NewAsync(services, CancellationToken.None);
            var errors = await services.GetRequiredService<RequiredLearningAdmin>().ApplyAsync(rule, new RequiredLearningInput("Forklift", true, ProgramsConstants.TargetKinds.Course, "c2", null, "ana, cid", RequiredLearningDueRule.DaysAfterRequired, null, 14, "7, 1", 3));

            Assert.Empty(errors);
            Assert.True((await LearningRequirementRecordKind.ValidateAsync(services, rule, CancellationToken.None)).Succeeded);
            await LearningRequirementRecordKind.SaveAsync(services, rule, true, CancellationToken.None);

            return rule;
        });
        var badValues = await h.Harness.RunAsync(services => services.GetRequiredService<RequiredLearningAdmin>().ApplyAsync(new LearningRequirement(), new RequiredLearningInput("X", true, ProgramsConstants.TargetKinds.Course, "c1", null, "zed", RequiredLearningDueRule.None, null, 0, "seven", null)));
        var listed = await h.Harness.RunAsync(async services => await LearningRequirementRecordKind.ListAsync(services, new CrestApps.OrchardCore.AI.Records.AIRecordQuery { Text = "fork" }, CancellationToken.None));
        var deleted = await h.Harness.RunAsync(async services => await LearningRequirementRecordKind.DeleteAsync(services, existing, CancellationToken.None));
        var gone = await h.Harness.RunAsync(async services => await LearningRequirementRecordKind.FindAsync(services, existing.ItemId, CancellationToken.None));
        var projection = System.Text.Json.JsonSerializer.SerializeToElement(LearningRequirementRecordKind.Project(created));

        // Assert
        Assert.False(invalid.Succeeded);
        Assert.Equal(["ana", "cid"], created.UserIds);
        Assert.Equal([7, 1], created.ReminderDays);
        Assert.Equal(2, badValues.Count);
        Assert.Equal("Forklift", Assert.Single(listed.Entries).Name);
        Assert.True(deleted);
        Assert.Null(gone);
        Assert.Equal([exempt.Assignment.Exemption.EvidenceFileId], h.Evidence.Deleted);
        Assert.Equal("DaysAfterRequired", projection.GetProperty("dueRule").GetString());
        Assert.Equal(14, projection.GetProperty("dueDays").GetInt32());
    }
}
