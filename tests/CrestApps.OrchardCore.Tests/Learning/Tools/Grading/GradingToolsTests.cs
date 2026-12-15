using CrestApps.OrchardCore.AI.Records;
using CrestApps.OrchardCore.Learning;
using CrestApps.OrchardCore.Learning.Assessments;
using CrestApps.OrchardCore.Learning.Assessments.AITools;
using CrestApps.OrchardCore.Learning.Assessments.Core.Services;
using CrestApps.OrchardCore.Learning.Assessments.Models;
using CrestApps.OrchardCore.Learning.Assessments.Services;
using CrestApps.OrchardCore.Learning.Assessments.ViewModels;
using CrestApps.OrchardCore.Learning.Core.AI;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Tests.Learning.Coursework;
using Microsoft.Extensions.DependencyInjection;
using static CrestApps.OrchardCore.Tests.Learning.Tools.LearningToolTestKit;

namespace CrestApps.OrchardCore.Tests.Learning.Tools.Grading;

/// <summary>
/// The gradebook and the grading queue are read as their pages read them, within the caller's courses, and grade scales
/// are a writable record kind with the Grade scales page's rules.
/// </summary>
public sealed class GradingToolsTests
{
    private const string Course = CourseworkToolsTests.Course;
    private const string Work = CourseworkToolsTests.Work;

    [Fact]
    public async Task GetCourseGradebook_ShowsEveryLearnersGrade_OnAScale_OnlyForCoursesTheUserMaySee()
    {
        // Arrange
        await using var h = await CreateAsync();
        await h.EnrollAsync("ann", Course);
        var submitted = await h.SubmitAsync("ann", Work, "My essay");
        await h.GradeAsync(submitted.Submission.ItemId, "gina", points: 85);
        await h.RunAsync(async services =>
        {
            await services.GetRequiredService<GradeScaleEditor>().SaveAsync(Letters(), isNew: true);

            return true;
        });
        h.Courses.AddCourse("course2", part => part.Staff = [new CourseStaffMember { UserId = "sam", Role = LearningConstants.CourseStaffRoles.Instructor }], "Forklift");
        var sam = User("sam", LearningPermissions.ManageOwnCourses.Name);
        var viewer = User("viewer", LearningPermissions.ViewLearnerRecords.Name);

        // Act
        var gradebook = Parse(await InvokeAsync(h.Inner.Harness, new GetCourseGradebookTool(), viewer, new() { ["courseId"] = Course, ["scale"] = "letters" }));
        var badScale = await InvokeAsync(h.Inner.Harness, new GetCourseGradebookTool(), viewer, new() { ["courseId"] = Course, ["scale"] = "Stars" });
        var ownCourse = Parse(await InvokeAsync(h.Inner.Harness, new GetCourseGradebookTool(), sam, new() { ["courseId"] = "course2" }));
        var otherStaff = await InvokeAsync(h.Inner.Harness, new GetCourseGradebookTool(), sam, new() { ["courseId"] = Course });
        var onlyNamed = await InvokeAsync(h.Inner.Harness, new GetCourseGradebookTool(), User("sam"), new() { ["courseId"] = "course2" });
        var nobody = await InvokeAsync(h.Inner.Harness, new GetCourseGradebookTool(), User("eve"), new() { ["courseId"] = Course });
        var anonymous = await InvokeAsync(h.Inner.Harness, new GetCourseGradebookTool(), Anonymous, new() { ["courseId"] = Course });

        // Assert
        Assert.Equal("Letters", gradebook.GetProperty("scale").GetString());
        Assert.Equal(Work, Assert.Single(gradebook.GetProperty("items").EnumerateArray()).GetProperty("id").GetString());
        var learner = Assert.Single(gradebook.GetProperty("learners").EnumerateArray());
        Assert.Equal("Ann Lee", learner.GetProperty("learner").GetString());
        Assert.Equal(85, learner.GetProperty("gradePercent").GetDecimal());
        Assert.Equal("B", learner.GetProperty("grade").GetString());
        Assert.True(learner.GetProperty("passing").GetBoolean());
        Assert.StartsWith("Nothing was shown: 'Stars' is not a grade scale", Assert.IsType<string>(badScale), StringComparison.Ordinal);
        Assert.Equal("Forklift", ownCourse.GetProperty("course").GetString());
        Assert.StartsWith("Nothing was shown: the user may not see this course", Assert.IsType<string>(otherStaff), StringComparison.Ordinal);
        Assert.StartsWith("Nothing was shown: the user may not see gradebooks", Assert.IsType<string>(onlyNamed), StringComparison.Ordinal);
        Assert.StartsWith("Nothing was shown: the user may not see gradebooks", Assert.IsType<string>(nobody), StringComparison.Ordinal);
        Assert.Equal(LearningToolBase.SignInRequired, anonymous);
    }

    [Fact]
    public async Task ListGradingQueue_ListsTheWorkWaiting_InTheGradersCourses_NeverTheirOwn()
    {
        // Arrange
        await using var h = await CreateAsync();
        await h.EnrollAsync("ann", Course);
        await h.EnrollAsync("gina", Course);
        await h.SubmitAsync("ann", Work, "Ann's essay");
        await h.SubmitAsync("gina", Work, "Gina's essay");

        // Act
        var queue = Parse(await InvokeAsync(h.Inner.Harness, new ListGradingQueueTool(), User("gina", AssessmentPermissions.GradeAssessments.Name)));
        var nobody = await InvokeAsync(h.Inner.Harness, new ListGradingQueueTool(), User("eve"));
        var anonymous = await InvokeAsync(h.Inner.Harness, new ListGradingQueueTool(), Anonymous);

        // Assert
        var item = Assert.Single(queue.GetProperty("items").EnumerateArray());
        Assert.Equal("Ann Lee", item.GetProperty("learner").GetString());
        Assert.Equal("Safety", item.GetProperty("course").GetString());
        Assert.Equal("2026-11-02 07:00", item.GetProperty("submitted").GetString());
        Assert.StartsWith("Nothing was listed: the user grades no course", Assert.IsType<string>(nobody), StringComparison.Ordinal);
        Assert.Equal(LearningToolBase.SignInRequired, anonymous);
    }

    [Fact]
    public async Task GradeScaleKind_ValidatesSavesListsAndDeletes_WithTheGradeScalesPagesRules()
    {
        // Arrange
        await using var h = await CreateAsync();
        var noZero = new GradeScale { Name = "Partial", Bands = [new GradeBand { MinPercent = 50, Label = "Pass", Passing = true }] };
        var sameStart = new GradeScale { Name = "Twice", Bands = [new GradeBand { MinPercent = 0, Label = "F" }, new GradeBand { MinPercent = 0, Label = "E" }] };

        // Act
        var noName = await h.RunAsync(services => GradeScaleRecordKind.ValidateAsync(services, new GradeScale { Bands = Letters().Bands }, default).AsTask());
        var partial = await h.RunAsync(services => GradeScaleRecordKind.ValidateAsync(services, noZero, default).AsTask());
        var twice = await h.RunAsync(services => GradeScaleRecordKind.ValidateAsync(services, sameStart, default).AsTask());
        var letters = Letters();
        var valid = await h.RunAsync(services => GradeScaleRecordKind.ValidateAsync(services, letters, default).AsTask());
        await h.RunAsync(async services =>
        {
            await GradeScaleRecordKind.SaveAsync(services, letters, true, default);

            return true;
        });
        var duplicate = await h.RunAsync(services => GradeScaleRecordKind.ValidateAsync(services, Letters(), default).AsTask());
        var listed = await h.RunAsync(services => GradeScaleRecordKind.ListAsync(services, new AIRecordQuery { Text = "lett" }, default).AsTask());
        var deleted = await h.RunAsync(async services => await GradeScaleRecordKind.DeleteAsync(services, await GradeScaleRecordKind.FindAsync(services, letters.ItemId, default), default));
        var afterDelete = await h.RunAsync(services => GradeScaleRecordKind.FindAsync(services, letters.ItemId, default).AsTask());

        // Assert
        Assert.False(noName.Succeeded);
        Assert.False(partial.Succeeded);
        Assert.Contains(partial.Errors, error => error.ErrorMessage.Contains("down to 0%", StringComparison.Ordinal));
        Assert.Contains(twice.Errors, error => error.ErrorMessage.Contains("same percentage", StringComparison.Ordinal));
        Assert.True(valid.Succeeded);
        Assert.False(duplicate.Succeeded);
        Assert.Contains(duplicate.Errors, error => error.ErrorMessage == "Another scale has this name.");
        Assert.Equal("Letters", Assert.Single(listed.Entries).Name);
        Assert.True(deleted);
        Assert.Null(afterDelete);
    }

    [Fact]
    public void GradeScaleEditor_TurnsTheRowsIntoBands_AsThePageDoes()
    {
        // Act
        var bands = GradeScaleEditor.ToBands(
        [
            new GradeBandRowViewModel { MinPercent = 50, Label = " Pass ", Passing = true },
            new GradeBandRowViewModel { MinPercent = 120, Label = "Top", Passing = true },
            new GradeBandRowViewModel { MinPercent = 0, Label = "Fail" },
            new GradeBandRowViewModel { MinPercent = null, Label = "Ignored" },
            new GradeBandRowViewModel { MinPercent = 70, Label = " " },
        ]);

        // Assert
        Assert.Equal(["Top", "Pass", "Fail"], bands.Select(band => band.Label));
        Assert.Equal(100, bands[0].MinPercent);
    }

    internal static GradeScale Letters()
        => new()
        {
            Name = "Letters",
            Bands =
            [
                new GradeBand { MinPercent = 90, Label = "A", Passing = true },
                new GradeBand { MinPercent = 80, Label = "B", Passing = true },
                new GradeBand { MinPercent = 60, Label = "C", Passing = true },
                new GradeBand { MinPercent = 0, Label = "F", Passing = false },
            ],
        };

    internal static Task<CourseworkTestHarness> CreateAsync()
        => CourseworkToolsTests.CreateAsync(configureServices: services =>
        {
            services.AddScoped<GradebookReader>();
            services.AddScoped<GradeScaleEditor>();
        });
}
