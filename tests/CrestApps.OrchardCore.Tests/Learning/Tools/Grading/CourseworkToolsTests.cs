using CrestApps.OrchardCore.Learning;
using CrestApps.OrchardCore.Learning.Assessments;
using CrestApps.OrchardCore.Learning.Core.AI;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Coursework.AITools;
using CrestApps.OrchardCore.Learning.Coursework.Models;
using CrestApps.OrchardCore.Learning.Coursework.Services;
using CrestApps.OrchardCore.Tests.Learning.Coursework;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Handlers;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Contents;
using static CrestApps.OrchardCore.Tests.Learning.Tools.LearningToolTestKit;

namespace CrestApps.OrchardCore.Tests.Learning.Tools.Grading;

/// <summary>
/// The coursework tools grade as the coursework grading pages do (graders of the learner's course, never their own work,
/// Override grades to change a grade), let the signed-in learner read their own feedback and hand in typed work, and
/// change a coursework item's settings with its editor's rules.
/// </summary>
public sealed class CourseworkToolsTests
{
    internal const string Course = "course1";
    internal const string Work = "essay1";

    private static readonly string _grade = AssessmentPermissions.GradeAssessments.Name;
    private static readonly string _override = AssessmentPermissions.OverrideGrades.Name;
    private static readonly string _learner = LearningPermissions.AccessLearning.Name;

    internal static readonly (string Name, bool RequiresApproval, Func<AIFunction> Create)[] Tools =
    [
        (ListCourseworkSubmissionsTool.TheName, false, () => new ListCourseworkSubmissionsTool()),
        (GetCourseworkSubmissionTool.TheName, false, () => new GetCourseworkSubmissionTool()),
        (GradeCourseworkSubmissionTool.TheName, true, () => new GradeCourseworkSubmissionTool()),
        (ReturnCourseworkSubmissionTool.TheName, true, () => new ReturnCourseworkSubmissionTool()),
        (StartCourseworkSignOffTool.TheName, false, () => new StartCourseworkSignOffTool()),
        (GetMyCourseworkFeedbackTool.TheName, false, () => new GetMyCourseworkFeedbackTool()),
        (SubmitMyCourseworkTool.TheName, false, () => new SubmitMyCourseworkTool()),
        (SaveCourseworkSettingsTool.TheName, false, () => new SaveCourseworkSettingsTool()),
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
    public async Task Tool_RefusesSomeoneWhoIsNotSignedIn_OrWithoutThePagesPermission_AndChangesNothing(string toolName)
    {
        // Arrange
        await using var h = await CreateAsync();
        await h.EnrollAsync("ann", Course);
        var submitted = await h.SubmitAsync("ann", Work, "My essay");
        var tool = Tools.Single(candidate => candidate.Name == toolName).Create();
        var arguments = new Dictionary<string, object>
        {
            ["courseworkId"] = Work,
            ["submissionId"] = submitted.Submission.ItemId,
            ["points"] = 80,
            ["feedback"] = "Fine",
            ["person"] = "ann",
            ["text"] = "Another answer",
            ["maxPoints"] = 5,
        };

        // Act
        var anonymous = await InvokeAsync(h.Inner.Harness, tool, Anonymous, arguments);
        var lacking = await InvokeAsync(h.Inner.Harness, tool, User("eve"), arguments);
        var stored = await h.FindAsync(submitted.Submission.ItemId);

        // Assert
        Assert.Equal(LearningToolBase.SignInRequired, anonymous);
        Assert.StartsWith("Nothing was", Assert.IsType<string>(lacking), StringComparison.Ordinal);
        Assert.Equal(SubmissionStatus.Submitted, stored.Status);
        Assert.Null(stored.Score);
    }

    [Fact]
    public async Task GraderTools_ListReadAndGradeTheWork_AndARegradeNeedsOverrideGradesAndAReason()
    {
        // Arrange
        await using var h = await CreateAsync();
        await h.EnrollAsync("ann", Course);
        var submitted = await h.SubmitAsync("ann", Work, "My essay", ("essay.pdf", 100));
        var id = submitted.Submission.ItemId;
        var grader = User("gina", _grade);

        // Act
        var list = Parse(await InvokeAsync(h.Inner.Harness, new ListCourseworkSubmissionsTool(), grader, new() { ["courseworkId"] = Work }));
        var read = Parse(await InvokeAsync(h.Inner.Harness, new GetCourseworkSubmissionTool(), grader, new() { ["submissionId"] = id }));
        var graded = Parse(await InvokeAsync(h.Inner.Harness, new GradeCourseworkSubmissionTool(), grader, new() { ["submissionId"] = id, ["points"] = 80, ["feedback"] = "Clear argument." }));
        var regradeWithoutOverride = await InvokeAsync(h.Inner.Harness, new GradeCourseworkSubmissionTool(), grader, new() { ["submissionId"] = id, ["points"] = 90, ["reason"] = "Recount" });
        var regradeWithoutReason = await InvokeAsync(h.Inner.Harness, new GradeCourseworkSubmissionTool(), User("gina", _grade, _override), new() { ["submissionId"] = id, ["points"] = 90 });
        var regraded = Parse(await InvokeAsync(h.Inner.Harness, new GradeCourseworkSubmissionTool(), User("gina", _grade, _override), new() { ["submissionId"] = id, ["points"] = 90, ["reason"] = "Recount" }));
        var stored = await h.FindAsync(id);

        // Assert
        var row = Assert.Single(list.GetProperty("submissions").EnumerateArray());
        Assert.Equal("Ann Lee", row.GetProperty("learner").GetString());
        Assert.Equal("Submitted", row.GetProperty("status").GetString());
        Assert.Equal("My essay", read.GetProperty("text").GetString());
        Assert.Equal("essay.pdf", Assert.Single(read.GetProperty("files").EnumerateArray()).GetProperty("name").GetString());
        Assert.True(read.GetProperty("canGrade").GetBoolean());
        Assert.Equal("Graded", graded.GetProperty("submission").GetProperty("status").GetString());
        Assert.StartsWith("Nothing was graded: The work is already graded", Assert.IsType<string>(regradeWithoutOverride), StringComparison.Ordinal);
        Assert.StartsWith("Nothing was graded: Say why", Assert.IsType<string>(regradeWithoutReason), StringComparison.Ordinal);
        Assert.Equal("Graded", regraded.GetProperty("submission").GetProperty("status").GetString());
        Assert.Equal(90, stored.Points);
        Assert.Equal("Recount", Assert.Single(stored.History).Reason);
        Assert.Equal("Clear argument.", stored.History[0].Feedback);
    }

    [Fact]
    public async Task ReturnCourseworkSubmission_SendsTheWorkBack_AndTheLearnerReadsTheFeedbackAndHandsInAgain()
    {
        // Arrange
        await using var h = await CreateAsync();
        await h.EnrollAsync("ann", Course);
        var submitted = await h.SubmitAsync("ann", Work, "My essay");
        var ann = User("ann", _learner);

        // Act
        var returned = Parse(await InvokeAsync(h.Inner.Harness, new ReturnCourseworkSubmissionTool(), User("gina", _grade), new() { ["submissionId"] = submitted.Submission.ItemId, ["feedback"] = "Add your sources." }));
        var feedback = Parse(await InvokeAsync(h.Inner.Harness, new GetMyCourseworkFeedbackTool(), ann, new() { ["courseworkId"] = Work }));
        var again = Parse(await InvokeAsync(h.Inner.Harness, new SubmitMyCourseworkTool(), ann, new() { ["courseworkId"] = Work, ["text"] = "My essay, with sources" }));
        var stored = await h.FindAsync(submitted.Submission.ItemId);

        // Assert
        Assert.Equal("Returned", returned.GetProperty("submission").GetProperty("status").GetString());
        Assert.Equal(SubmissionStatus.Returned, stored.Status);
        var latest = feedback.GetProperty("submissions")[0];
        Assert.Equal("Add your sources.", latest.GetProperty("feedback").GetString());
        Assert.True(feedback.GetProperty("canSubmit").GetBoolean());
        Assert.Equal("Your work was handed in.", again.GetProperty("message").GetString());
        Assert.Equal(2, again.GetProperty("attempt").GetInt32());
    }

    [Fact]
    public async Task LearnerTools_ActOnlyForTheSignedInLearner_AndRefuseWorkHandedInTwice()
    {
        // Arrange
        await using var h = await CreateAsync();
        await h.EnrollAsync("ann", Course);
        await h.SubmitAsync("ann", Work, "Ann's essay");
        var bob = User("bob", _learner);

        // Act
        var bobFeedback = await InvokeAsync(h.Inner.Harness, new GetMyCourseworkFeedbackTool(), bob, new() { ["courseworkId"] = Work });
        var bobSubmits = await InvokeAsync(h.Inner.Harness, new SubmitMyCourseworkTool(), bob, new() { ["courseworkId"] = Work, ["text"] = "Bob's essay" });
        var annAgain = await InvokeAsync(h.Inner.Harness, new SubmitMyCourseworkTool(), User("ann", _learner), new() { ["courseworkId"] = Work, ["text"] = "Again" });
        var annFeedback = Parse(await InvokeAsync(h.Inner.Harness, new GetMyCourseworkFeedbackTool(), User("ann", _learner), new() { ["courseworkId"] = Work }));

        // Assert
        Assert.Equal("Nothing was found: the learner is not enrolled in this coursework's course.", bobFeedback);
        Assert.StartsWith("Nothing was handed in: You need an active enrollment", Assert.IsType<string>(bobSubmits), StringComparison.Ordinal);
        Assert.StartsWith("Nothing was handed in: You already handed this work in", Assert.IsType<string>(annAgain), StringComparison.Ordinal);
        var only = Assert.Single(annFeedback.GetProperty("submissions").EnumerateArray());
        Assert.Equal("Submitted", only.GetProperty("status").GetString());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, only.GetProperty("feedback").ValueKind);
    }

    [Fact]
    public async Task StartCourseworkSignOff_OpensASignOffForAPracticalCheck_ThatIsThenGraded()
    {
        // Arrange
        await using var h = await CreateAsync(part => part.SubmissionType = CourseworkSubmissionType.SignOff);
        await h.EnrollAsync("ann", Course);
        var grader = User("gina", _grade);

        // Act
        var unknown = await InvokeAsync(h.Inner.Harness, new StartCourseworkSignOffTool(), grader, new() { ["courseworkId"] = Work, ["person"] = "zed" });
        var opened = Parse(await InvokeAsync(h.Inner.Harness, new StartCourseworkSignOffTool(), grader, new() { ["courseworkId"] = Work, ["person"] = "ann@contoso.com" }));
        var id = opened.GetProperty("submission").GetProperty("id").GetString();
        var graded = Parse(await InvokeAsync(h.Inner.Harness, new GradeCourseworkSubmissionTool(), grader, new() { ["submissionId"] = id, ["points"] = 100, ["feedback"] = "Safe lift." }));
        var stored = await h.FindAsync(id);

        // Assert
        Assert.StartsWith("Nothing was opened", Assert.IsType<string>(unknown), StringComparison.Ordinal);
        Assert.True(opened.GetProperty("submission").GetProperty("signOff").GetBoolean());
        Assert.Equal("Graded", graded.GetProperty("submission").GetProperty("status").GetString());
        Assert.True(stored.SignOff);
        Assert.Equal("ann", stored.UserId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SaveCourseworkSettings_ChangesOnlyTheGivenSettings_AndPublishesOnlyForSomeoneWhoMayPublish(bool mayPublish)
    {
        // Arrange
        var contentManager = new Mock<IContentManager>();
        ContentItem coursework = null;
        contentManager.Setup(manager => manager.GetAsync(Work, It.IsAny<VersionOptions>())).ReturnsAsync(() => coursework);
        contentManager.Setup(manager => manager.ValidateAsync(It.IsAny<ContentItem>())).ReturnsAsync(new ContentValidateResult());
        contentManager.Setup(manager => manager.PublishAsync(It.IsAny<ContentItem>())).ReturnsAsync(true);
        await using var h = await CreateAsync(configureServices: services =>
        {
            services.RemoveAll<IContentManager>();
            services.AddSingleton(contentManager.Object);
            services.AddSingleton(Mock.Of<IContentDefinitionManager>());
            services.AddScoped<CourseContentSaver>();
        });
        coursework = h.Courses.Get(Work);
        var editor = mayPublish
            ? User("author", CommonPermissions.EditContent.Name, CommonPermissions.PublishContent.Name)
            : User("author", CommonPermissions.EditContent.Name);

        // Act
        var tooMany = await InvokeAsync(h.Inner.Harness, new SaveCourseworkSettingsTool(), editor, new() { ["courseworkId"] = Work, ["maxFiles"] = 0 });
        var badType = await InvokeAsync(h.Inner.Harness, new SaveCourseworkSettingsTool(), editor, new() { ["courseworkId"] = Work, ["submissionType"] = "Video" });
        var saved = Parse(await InvokeAsync(h.Inner.Harness, new SaveCourseworkSettingsTool(), editor, new()
        {
            ["courseworkId"] = Work,
            ["due"] = "2026-12-20T17:00",
            ["submissionType"] = "Text",
            ["maxPoints"] = 50,
        }));
        var part = coursework.Get<CourseworkPart>(nameof(CourseworkPart));

        // Assert
        Assert.StartsWith("Nothing was saved: The most files must be between 1 and", Assert.IsType<string>(tooMany), StringComparison.Ordinal);
        Assert.StartsWith("Nothing was saved: 'Video' is not", Assert.IsType<string>(badType), StringComparison.Ordinal);
        Assert.Equal("2026-12-20 17:00", saved.GetProperty("due").GetString());
        Assert.Equal(new DateTime(2026, 12, 20, 22, 0, 0, DateTimeKind.Utc), part.DueUtc);
        Assert.Equal(CourseworkSubmissionType.Text, part.SubmissionType);
        Assert.Equal(50, part.MaxPoints);

        // What was not given keeps its value.
        Assert.Equal(2, part.MaxFiles);
        Assert.Equal([".pdf", ".docx"], part.AllowedExtensions);
        contentManager.Verify(manager => manager.UpdateAsync(coursework), Times.Once());
        contentManager.Verify(manager => manager.GetAsync(Work, It.Is<VersionOptions>(options => options.IsDraftRequired)), Times.Once());
        contentManager.Verify(manager => manager.PublishAsync(coursework), mayPublish ? Times.Once() : Times.Never());
        contentManager.Verify(manager => manager.SaveDraftAsync(coursework), mayPublish ? Times.Never() : Times.Once());
        Assert.Equal(mayPublish, saved.GetProperty("message").GetString().Contains("saved and published", StringComparison.Ordinal));
    }

    internal static async Task<CourseworkTestHarness> CreateAsync(Action<CourseworkPart> configure = null, Action<IServiceCollection> configureServices = null)
    {
        LearningPeople people = null;
        var h = await CourseworkTestHarness.CreateAsync(services =>
        {
            people = AddToolServices(services);
            services.AddScoped<CourseworkLearnerResolver>();
            services.AddScoped<CourseworkLearnerPanel>();
            services.AddScoped<CourseworkSettingsEditor>();
            services.AddScoped<CourseworkGrading>();
            services.AddScoped<CourseworkErrorText>();
            configureServices?.Invoke(services);
        });

        people.Set("ann", "Ann Lee", "ann@contoso.com");
        people.Set("bob", "Bob Ray", "bob@contoso.com");
        people.Set("gina", "Gina Grader", "gina@contoso.com");
        h.Courses.AddCourse(Course, title: "Safety");

        // A lesson nobody opens keeps the course open: a completed enrollment takes no more work.
        h.Courses.AddItem(Course, "lesson1");
        h.AddCoursework(Course, Work, part =>
        {
            part.SubmissionType = CourseworkSubmissionType.TextAndFiles;
            part.AllowedExtensions = [".pdf", ".docx"];
            part.MaxFileSizeMb = 2;
            part.MaxFiles = 2;
            part.MaxPoints = 100;
            configure?.Invoke(part);
        });

        return h;
    }
}
