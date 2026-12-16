using OrchardCore.ContentManagement;
using System.Text;
using CrestApps.OrchardCore.Learning;
using CrestApps.OrchardCore.Learning.Core.AI;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Programs;
using CrestApps.OrchardCore.Learning.Programs.AITools;
using CrestApps.OrchardCore.Learning.Programs.Core;
using CrestApps.OrchardCore.Learning.Programs.Models;
using CrestApps.OrchardCore.Learning.Programs.Services;
using CrestApps.OrchardCore.Learning.Services;
using CrestApps.OrchardCore.Staff.Models;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Contents;
using static CrestApps.OrchardCore.Tests.Learning.Tools.LearningToolTestKit;

namespace CrestApps.OrchardCore.Tests.Learning.Tools.Programs;

/// <summary>
/// The Learning Programs tools act as the Required learning, Team learning and learning path pages do: for a signed-in
/// caller with the page's permission, through the services the pages use, with dates in the user's time zone.
/// </summary>
public sealed class ProgramsToolsTests
{
    private static readonly string _manageRequired = LearningProgramsPermissions.ManageRequiredLearning.Name;
    private static readonly string _exempt = LearningProgramsPermissions.ExemptFromRequiredLearning.Name;
    private static readonly string _team = LearningProgramsPermissions.ViewTeamLearning.Name;
    private static readonly string _learner = LearningPermissions.AccessLearning.Name;
    private static readonly string _edit = CommonPermissions.EditContent.Name;
    private static readonly string _publish = CommonPermissions.PublishContent.Name;
    private static readonly string _manageEnrollments = LearningPermissions.ManageEnrollments.Name;

    internal static readonly (string Name, bool RequiresApproval, Func<AIFunction> Create)[] Tools =
    [
        (ListRequiredLearningPeopleTool.TheName, false, () => new ListRequiredLearningPeopleTool()),
        (PreviewRequiredLearningTool.TheName, false, () => new PreviewRequiredLearningTool()),
        (RunRequiredLearningTool.TheName, true, () => new RunRequiredLearningTool()),
        (ExemptFromRequiredLearningTool.TheName, false, () => new ExemptFromRequiredLearningTool()),
        (RemoveRequiredLearningExemptionTool.TheName, true, () => new RemoveRequiredLearningExemptionTool()),
        (GetTeamRequiredLearningTool.TheName, false, () => new GetTeamRequiredLearningTool()),
        (ListLearningPathPeopleTool.TheName, false, () => new ListLearningPathPeopleTool()),
        (SaveLearningPathTool.TheName, false, () => new SaveLearningPathTool()),
        (StartLearningPathForUserTool.TheName, true, () => new StartLearningPathForUserTool()),
        (GetMyRequiredLearningTool.TheName, false, () => new GetMyRequiredLearningTool()),
        (StartMyLearningPathTool.TheName, false, () => new StartMyLearningPathTool()),
    ];

    public static TheoryData<string> ToolNames
    {
        get
        {
            var data = new TheoryData<string>();

            foreach (var (name, _, _) in Tools)
            {
                data.Add(name);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(ToolNames))]
    public async Task Tool_RefusesSomeoneWhoIsNotSignedIn_OrLacksThePagesPermission_AndChangesNothing(string toolName)
    {
        // Arrange
        await using var h = await ProgramsToolHarness.CreateAsync();
        var rule = await SaveRuleAsync(h, ["ana", "ben"]);
        await RunRuleAsync(h, rule);
        AddPath(h, "path1", allowSelfStart: false, "c1");
        var tool = Tools.Single(candidate => candidate.Name == toolName).Create();
        var arguments = new Dictionary<string, object>
        {
            ["requirementId"] = rule.ItemId,
            ["person"] = "ana",
            ["reason"] = "Because",
            ["pathId"] = "path1",
            ["allowSelfStart"] = true,
        };

        // Act
        var anonymous = await InvokeAsync(h.Harness, tool, Anonymous, arguments);
        var lacking = await InvokeAsync(h.Harness, tool, User("eve"), arguments);
        var assignments = await AssignmentsAsync(h, rule);

        // Assert
        Assert.Equal(LearningToolBase.SignInRequired, anonymous);
        Assert.StartsWith("Nothing was", Assert.IsType<string>(lacking), StringComparison.Ordinal);
        Assert.All(assignments, assignment => Assert.Equal(RequiredLearningState.Required, assignment.State));
        Assert.False(h.Programs.Path("path1").Get<LearningPathPart>(nameof(LearningPathPart)).AllowSelfStart);
    }

    [Fact]
    public async Task PreviewRunAndListPeople_ShowWhoARuleCovers_AndRunRequiresIt()
    {
        // Arrange
        await using var h = await ProgramsToolHarness.CreateAsync();
        var rule = await SaveRuleAsync(h, ["ana", "ben"], due: new DateOnly(2026, 12, 1));
        var admin = User("admin", _manageRequired);

        // Act
        var before = Parse(await InvokeAsync(h.Harness, new PreviewRequiredLearningTool(), admin, new() { ["requirementId"] = "Safety basics" }));
        var run = Parse(await InvokeAsync(h.Harness, new RunRequiredLearningTool(), admin, new() { ["requirementId"] = rule.ItemId }));
        var after = Parse(await InvokeAsync(h.Harness, new PreviewRequiredLearningTool(), admin, new() { ["requirementId"] = rule.ItemId }));
        var people = Parse(await InvokeAsync(h.Harness, new ListRequiredLearningPeopleTool(), admin, new() { ["requirementId"] = rule.ItemId, ["state"] = "Required" }));
        var unknown = await InvokeAsync(h.Harness, new RunRequiredLearningTool(), admin, new() { ["requirementId"] = "nope" });
        var badState = await InvokeAsync(h.Harness, new ListRequiredLearningPeopleTool(), admin, new() { ["requirementId"] = rule.ItemId, ["state"] = "Late" });

        // Assert
        Assert.Equal(2, before.GetProperty("covered").GetInt32());
        Assert.Equal(0, before.GetProperty("alreadyRequired").GetInt32());
        Assert.Equal(2, run.GetProperty("added").GetInt32());
        Assert.Equal(2, after.GetProperty("alreadyRequired").GetInt32());
        Assert.Equal(2, people.GetProperty("total").GetInt32());
        Assert.Equal("c1", people.GetProperty("requires").GetString());
        var ana = people.GetProperty("people").EnumerateArray().Single(person => person.GetProperty("person").GetString() == "Ana Ruiz");
        Assert.Equal("Required", ana.GetProperty("state").GetString());

        // The end of the fixed due date's day is stored; it shows in New York time.
        Assert.StartsWith("2026-1", ana.GetProperty("due").GetString(), StringComparison.Ordinal);
        Assert.Equal(TimeZoneId, people.GetProperty("timeZone").GetString());
        Assert.StartsWith("Nothing was run", Assert.IsType<string>(unknown), StringComparison.Ordinal);
        Assert.StartsWith("Nothing was listed", Assert.IsType<string>(badState), StringComparison.Ordinal);
        Assert.Equal(2, (await h.Programs.EnrollmentsAsync("ana", "c1")).Count + (await h.Programs.EnrollmentsAsync("ben", "c1")).Count);
    }

    [Fact]
    public async Task ExemptAndRemoveExemption_ChangeTheState_AndRemovingDeletesTheEvidenceFile()
    {
        // Arrange
        await using var h = await ProgramsToolHarness.CreateAsync();
        var rule = await SaveRuleAsync(h, ["ana", "ben"]);
        await RunRuleAsync(h, rule);
        var assignments = await AssignmentsAsync(h, rule);
        var ben = assignments.Single(assignment => assignment.UserId == "ben");
        var officer = User("officer", _exempt);

        // Ben's exemption came from the page, with an evidence file.
        var withFile = await h.Harness.RunAsync(services => services.GetRequiredService<RequiredLearningAdmin>().ExemptAsync(ben.ItemId, "Certified elsewhere", "officer", "cert.pdf", new MemoryStream(Encoding.UTF8.GetBytes("pdf"))));

        // Act
        var noReason = await InvokeAsync(h.Harness, new ExemptFromRequiredLearningTool(), officer, new() { ["requirementId"] = rule.ItemId, ["person"] = "ana" });
        var exempt = Parse(await InvokeAsync(h.Harness, new ExemptFromRequiredLearningTool(), officer, new() { ["requirementId"] = "Safety basics", ["person"] = "ana@contoso.com", ["reason"] = "On long leave" }));
        var notCovered = await InvokeAsync(h.Harness, new ExemptFromRequiredLearningTool(), officer, new() { ["requirementId"] = rule.ItemId, ["person"] = "cid", ["reason"] = "x" });
        var removed = Parse(await InvokeAsync(h.Harness, new RemoveRequiredLearningExemptionTool(), officer, new() { ["assignmentId"] = ben.ItemId }));
        var again = await InvokeAsync(h.Harness, new RemoveRequiredLearningExemptionTool(), officer, new() { ["assignmentId"] = ben.ItemId });
        var after = await AssignmentsAsync(h, rule);

        // Assert
        Assert.True(withFile.Succeeded);
        Assert.Equal("Nothing was changed: say why the person is exempt.", noReason);
        Assert.Equal("Exempt", exempt.GetProperty("state").GetString());
        Assert.StartsWith("Nothing was changed: the rule", Assert.IsType<string>(notCovered), StringComparison.Ordinal);
        Assert.Equal("Required", removed.GetProperty("state").GetString());
        Assert.Equal("Nothing was changed: the person is not exempt from this rule.", again);
        var ana = after.Single(assignment => assignment.UserId == "ana");
        Assert.Equal(RequiredLearningState.Exempt, ana.State);
        Assert.Equal("On long leave", ana.Exemption.Reason);
        Assert.Null(ana.Exemption.EvidenceFileId);
        Assert.Equal(RequiredLearningState.Required, after.Single(assignment => assignment.UserId == "ben").State);
        Assert.Equal([withFile.Assignment.Exemption.EvidenceFileId], h.Evidence.Deleted);
    }

    [Fact]
    public async Task GetTeamRequiredLearning_ListsEveryReport_WithOverdueFirst()
    {
        // Arrange
        await using var h = await ProgramsToolHarness.CreateAsync();
        h.Staff["boss"] = new StaffMember { ItemId = "s-boss", UserId = "boss", DisplayName = "Bo Sanders" };
        h.Reports["s-boss"] = [new StaffMember { ItemId = "s-ana", UserId = "ana", DisplayName = "Ana Ruiz", JobTitle = "Driver" }, new StaffMember { ItemId = "s-ben", UserId = "ben", DisplayName = "Ben Cole" }];
        var rule = await SaveRuleAsync(h, ["ana", "ben"], dueDays: 5);
        await RunRuleAsync(h, rule);
        await h.Programs.CompleteCourseAsync("ana", "c1");
        h.Programs.Clock.UtcNow = h.Programs.Clock.UtcNow.AddDays(10);
        await h.Programs.RunAsync(services => services.GetRequiredService<IRequiredLearningService>().SendRemindersAsync());

        // Act
        var team = Parse(await InvokeAsync(h.Harness, new GetTeamRequiredLearningTool(), User("boss", _team)));
        var notStaff = await InvokeAsync(h.Harness, new GetTeamRequiredLearningTool(), User("cid", _team));

        // Assert
        var people = team.GetProperty("people").EnumerateArray().ToArray();
        Assert.Equal("Ben Cole", people[0].GetProperty("person").GetString());
        Assert.Equal(1, people[0].GetProperty("overdue").GetInt32());
        Assert.Equal("Overdue", people[0].GetProperty("items")[0].GetProperty("state").GetString());
        Assert.Equal("Ana Ruiz", people[1].GetProperty("person").GetString());
        Assert.Equal("Completed", people[1].GetProperty("items")[0].GetProperty("state").GetString());
        Assert.StartsWith("Nothing was found", Assert.IsType<string>(notStaff), StringComparison.Ordinal);
    }

    [Fact]
    public async Task SaveLearningPath_ReplacesTheSets_PublishesByDefault_AndRefusesWhatTheEditorRefuses()
    {
        // Arrange
        await using var h = await ProgramsToolHarness.CreateAsync();
        AddPath(h, "path1", allowSelfStart: false, "c1");
        var author = User("author", _edit);
        var sets = new object[]
        {
            new Dictionary<string, object> { ["title"] = "Basics", ["courseIds"] = new[] { "c1", "c2" }, ["join"] = "All" },
            new Dictionary<string, object> { ["title"] = "Choice", ["connector"] = "Then", ["join"] = "AtLeast", ["minimumCount"] = 1, ["courseIds"] = new[] { "c2", "c3" } },
        };

        // Act
        var notAllowed = await InvokeAsync(h.Harness, new SaveLearningPathTool(), User("eve"), new() { ["pathId"] = "path1", ["sets"] = sets });
        var unknownCourse = await InvokeAsync(h.Harness, new SaveLearningPathTool(), author, new() { ["pathId"] = "path1", ["sets"] = new object[] { new Dictionary<string, object> { ["title"] = "X", ["courseIds"] = new[] { "nope" } } }, ["publish"] = false });
        var badCount = await InvokeAsync(h.Harness, new SaveLearningPathTool(), author, new() { ["pathId"] = "path1", ["sets"] = new object[] { new Dictionary<string, object> { ["title"] = "X", ["join"] = "AtLeast", ["minimumCount"] = 5, ["courseIds"] = new[] { "c1" } } }, ["publish"] = false });
        var publishWithoutRight = await InvokeAsync(h.Harness, new SaveLearningPathTool(), author, new() { ["pathId"] = "path1", ["sets"] = sets, ["publish"] = true });
        var draftsAfterRefusals = h.DraftsOpened.Count;
        var draftWithoutRight = Parse(await InvokeAsync(h.Harness, new SaveLearningPathTool(), author, new() { ["pathId"] = "path1", ["sets"] = sets }));
        var saved = Parse(await InvokeAsync(h.Harness, new SaveLearningPathTool(), author, new() { ["pathId"] = "path1", ["sets"] = sets, ["allowSelfStart"] = true, ["publish"] = false }));
        var published = Parse(await InvokeAsync(h.Harness, new SaveLearningPathTool(), User("lead", _edit, _publish), new() { ["pathId"] = "path1", ["allowSelfStart"] = false }));
        var part = h.Programs.Path("path1").Get<LearningPathPart>(nameof(LearningPathPart));

        // Assert
        Assert.Equal(LearningToolBase.Denied(CommonPermissions.EditContent), notAllowed);
        Assert.Equal("Nothing was saved: these are not published courses: nope.", unknownCourse);
        Assert.StartsWith("Nothing was saved: The set 'X' asks for between 1 and 1 courses.", Assert.IsType<string>(badCount), StringComparison.Ordinal);
        Assert.Equal(LearningToolBase.Denied(CommonPermissions.PublishContent), publishWithoutRight);
        Assert.Equal(0, draftsAfterRefusals);
        Assert.Equal(["path1", "path1", "path1"], h.DraftsOpened);
        Assert.StartsWith("The learning path is saved as a draft, because the user may not publish learning paths", draftWithoutRight.GetProperty("message").GetString(), StringComparison.Ordinal);
        Assert.False(draftWithoutRight.GetProperty("published").GetBoolean());
        Assert.StartsWith("The learning path is saved as a draft; publish it", saved.GetProperty("message").GetString(), StringComparison.Ordinal);
        Assert.Equal(2, saved.GetProperty("stages").GetArrayLength());
        Assert.Equal("The learning path is saved and published.", published.GetProperty("message").GetString());
        Assert.Equal(["Basics", "Choice"], part.Sets.Select(set => set.Title));
        Assert.Equal(LearningPathSetJoin.AtLeast, part.Sets[1].Join);
        Assert.Equal(1, part.Sets[1].MinimumCount);
        Assert.False(part.AllowSelfStart);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SaveLearningPath_KeepsTheChangeInADraftWithOtherEdits_UnlessAskedToPublishAPathThatNeverWas(bool hasPublishedVersion)
    {
        // Arrange
        await using var h = await ProgramsToolHarness.CreateAsync();
        AddPath(h, "path1", allowSelfStart: false, "c1");
        h.Programs.Path("path1").Published = false;
        h.Programs.Path("path1").ContentItemVersionId = "draft";

        if (hasPublishedVersion)
        {
            AddPath(h, "path1-published", allowSelfStart: false, "c1");
            h.Programs.Path("path1-published").ContentItemVersionId = "live";
        }

        var lead = User("lead", _edit, _publish);

        // Act
        var saved = Parse(await InvokeAsync(h.Harness, new SaveLearningPathTool(), lead, new() { ["pathId"] = "path1", ["allowSelfStart"] = true }));
        var publishedByDefault = h.Published.Count;
        var asked = await InvokeAsync(h.Harness, new SaveLearningPathTool(), lead, new() { ["pathId"] = "path1", ["allowSelfStart"] = true, ["publish"] = true });

        // Assert
        Assert.False(saved.GetProperty("published").GetBoolean());
        Assert.StartsWith("The learning path is saved in its draft", saved.GetProperty("message").GetString(), StringComparison.Ordinal);
        Assert.Equal(0, publishedByDefault);

        if (hasPublishedVersion)
        {
            Assert.StartsWith("Nothing was saved: the learning path has unpublished changes", Assert.IsType<string>(asked), StringComparison.Ordinal);
            Assert.Empty(h.Published);
        }
        else
        {
            Assert.True(Parse(asked).GetProperty("published").GetBoolean());
            Assert.Equal(["path1"], h.Published);
        }
    }

    [Fact]
    public async Task SaveLearningPath_WithATitleAndNoPathId_CreatesAPublishedPath_OrADraftForSomeoneWhoMayNotPublish()
    {
        // Arrange
        await using var h = await ProgramsToolHarness.CreateAsync();
        var lead = User("lead", _edit, _publish);
        var author = User("author", _edit);
        var sets = new object[] { new Dictionary<string, object> { ["title"] = "Basics", ["courseIds"] = new[] { "c1" } } };

        // Act
        var neither = await InvokeAsync(h.Harness, new SaveLearningPathTool(), lead, new() { ["sets"] = sets });
        var publishWithoutRight = await InvokeAsync(h.Harness, new SaveLearningPathTool(), author, new() { ["title"] = "Starter", ["sets"] = sets, ["publish"] = true });
        var refusedCount = h.Created.Count;
        var created = Parse(await InvokeAsync(h.Harness, new SaveLearningPathTool(), lead, new() { ["title"] = "Kitchen Starter", ["sets"] = sets, ["allowSelfStart"] = true }));
        var draft = Parse(await InvokeAsync(h.Harness, new SaveLearningPathTool(), author, new() { ["title"] = "Starter", ["sets"] = sets }));
        var path = h.Created[0];
        var draftPath = h.Created[1];
        var part = path.Get<LearningPathPart>(nameof(LearningPathPart));

        // Assert
        Assert.StartsWith("Nothing was saved: give the pathId", Assert.IsType<string>(neither), StringComparison.Ordinal);
        Assert.Equal(LearningToolBase.Denied(CommonPermissions.PublishContent), publishWithoutRight);
        Assert.Equal(0, refusedCount);
        Assert.Equal(2, h.Created.Count);
        Assert.Equal("The learning path is created as a draft, because the user may not publish learning paths; someone who may publish must publish it.", draft.GetProperty("message").GetString());
        Assert.Equal(draftPath.ContentItemId, draft.GetProperty("pathId").GetString());
        Assert.False(draftPath.Published);
        Assert.Equal("Starter", draftPath.DisplayText);
        Assert.Equal("The learning path is created and published.", created.GetProperty("message").GetString());
        Assert.Equal(path.ContentItemId, created.GetProperty("pathId").GetString());
        Assert.Equal(ProgramsConstants.LearningPathContentType, path.ContentType);
        Assert.True(path.Published);
        Assert.Equal("Kitchen Starter", path.DisplayText);
        Assert.Equal("lead", path.Owner);
        Assert.Equal(["Basics"], part.Sets.Select(set => set.Title));
        Assert.True(part.AllowSelfStart);
    }

    [Fact]
    public async Task StartLearningPathForUser_AndListLearningPathPeople_StartAPersonAndListThem()
    {
        // Arrange
        await using var h = await ProgramsToolHarness.CreateAsync();
        AddPath(h, "path1", allowSelfStart: false, "c1");
        var admin = User("admin", _edit, _manageEnrollments);

        // Act
        var unknown = await InvokeAsync(h.Harness, new StartLearningPathForUserTool(), admin, new() { ["pathId"] = "path1", ["person"] = "zed" });
        var started = Parse(await InvokeAsync(h.Harness, new StartLearningPathForUserTool(), admin, new() { ["pathId"] = "path1", ["person"] = "ana" }));
        var again = Parse(await InvokeAsync(h.Harness, new StartLearningPathForUserTool(), admin, new() { ["pathId"] = "path1", ["person"] = "ana" }));
        var people = Parse(await InvokeAsync(h.Harness, new ListLearningPathPeopleTool(), admin, new() { ["pathId"] = "path1" }));
        var editorOnly = await InvokeAsync(h.Harness, new ListLearningPathPeopleTool(), User("editor", _edit), new() { ["pathId"] = "path1" });

        // Assert
        Assert.StartsWith("Nothing was done: no single person", Assert.IsType<string>(unknown), StringComparison.Ordinal);
        Assert.StartsWith("The person is on the path", started.GetProperty("message").GetString(), StringComparison.Ordinal);
        Assert.Equal("The person was already on the path.", again.GetProperty("message").GetString());
        var ana = Assert.Single(people.GetProperty("people").EnumerateArray());
        Assert.Equal("Ana Ruiz", ana.GetProperty("person").GetString());
        Assert.Equal("InProgress", ana.GetProperty("state").GetString());
        Assert.Equal(1, ana.GetProperty("stage").GetInt32());
        Assert.StartsWith("Nothing was listed", Assert.IsType<string>(editorOnly), StringComparison.Ordinal);
        Assert.Single(await h.Programs.EnrollmentsAsync("ana", "c1"));
    }

    [Fact]
    public async Task LearnerTools_ShowTheLearnersOwnRequiredLearningAndPaths_AndStartOnlyASelfStartPathWithOpenCourses()
    {
        // Arrange
        await using var h = await ProgramsToolHarness.CreateAsync();
        h.Programs.Inner.Courses.AddCourse("open1", part => part.EnrollmentMode = EnrollmentMode.Open);
        h.Programs.Inner.Courses.AddItem("open1", "open1-lesson");
        AddPath(h, "self", allowSelfStart: true, "open1");
        AddPath(h, "closed", allowSelfStart: true, "c1");
        AddPath(h, "staff", allowSelfStart: false, "open1");
        var rule = await SaveRuleAsync(h, ["ana", "ben"]);
        await RunRuleAsync(h, rule);
        var ana = User("ana", _learner, CommonPermissions.ViewContent.Name);

        // Act
        var notSelf = await InvokeAsync(h.Harness, new StartMyLearningPathTool(), ana, new() { ["pathId"] = "staff" });
        var closed = await InvokeAsync(h.Harness, new StartMyLearningPathTool(), ana, new() { ["pathId"] = "closed" });
        var started = Parse(await InvokeAsync(h.Harness, new StartMyLearningPathTool(), ana, new() { ["pathId"] = "self" }));
        var mine = Parse(await InvokeAsync(h.Harness, new GetMyRequiredLearningTool(), ana));
        var cid = await InvokeAsync(h.Harness, new GetMyRequiredLearningTool(), User("cid", _learner));

        // Assert
        Assert.StartsWith("Nothing was done: the path was not found", Assert.IsType<string>(notSelf), StringComparison.Ordinal);
        Assert.StartsWith("Nothing was done: this path holds a course", Assert.IsType<string>(closed), StringComparison.Ordinal);
        Assert.StartsWith("You are on the path", started.GetProperty("message").GetString(), StringComparison.Ordinal);
        var required = Assert.Single(mine.GetProperty("required").EnumerateArray());
        Assert.Equal("c1", required.GetProperty("name").GetString());
        Assert.Equal("Required", required.GetProperty("state").GetString());
        var path = Assert.Single(mine.GetProperty("paths").EnumerateArray());
        Assert.Equal("self", path.GetProperty("id").GetString());
        Assert.Equal("Nothing is required of the learner, and they are on no learning path.", cid);
        Assert.Single(await h.Programs.EnrollmentsAsync("ana", "open1"));
    }

    internal static Task<LearningRequirement> SaveRuleAsync(ProgramsToolHarness h, string[] userIds, DateOnly? due = null, int? dueDays = null)
        => h.Programs.RunAsync(async services =>
        {
            var rule = new LearningRequirement
            {
                Name = "Safety basics",
                TargetKind = ProgramsConstants.TargetKinds.Course,
                TargetId = "c1",
                UserIds = [.. userIds],
                DueRule = due is not null ? RequiredLearningDueRule.FixedDate : dueDays is not null ? RequiredLearningDueRule.DaysAfterRequired : RequiredLearningDueRule.None,
                DueDate = due,
                DueDays = dueDays ?? 0,
            };

            Assert.Empty(await services.GetRequiredService<IRequiredLearningService>().SaveAsync(rule));

            return rule;
        });

    internal static Task RunRuleAsync(ProgramsToolHarness h, LearningRequirement rule)
        => h.Programs.RunAsync(services => services.GetRequiredService<IRequiredLearningService>().RunAsync(rule.ItemId, "admin"));

    internal static Task<IReadOnlyList<RequiredLearningAssignment>> AssignmentsAsync(ProgramsToolHarness h, LearningRequirement rule)
        => h.Programs.RunAsync(async services => (await services.GetRequiredService<IRequiredLearningService>().PageAsync(rule.ItemId, null, 0, 50)).Items);

    internal static void AddPath(ProgramsToolHarness h, string id, bool allowSelfStart, params string[] courseIds)
    {
        h.Programs.AddPath(id, new LearningPathCourseSet { Id = id + "-set", Title = "Set", Join = LearningPathSetJoin.All, CourseIds = [.. courseIds] });
        h.Programs.Path(id).Alter<LearningPathPart>(part => part.AllowSelfStart = allowSelfStart);
    }
}
