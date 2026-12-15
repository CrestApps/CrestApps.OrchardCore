using CrestApps.OrchardCore.Learning;
using CrestApps.OrchardCore.Learning.AITools;
using CrestApps.OrchardCore.Learning.Core.AI;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using YesSql.Indexes;
using YesSql.Sql;
using static CrestApps.OrchardCore.Tests.Learning.Tools.LearningToolTestKit;

namespace CrestApps.OrchardCore.Tests.Learning.Tools;

/// <summary>
/// The enrollment tools of learning-admin-agent act as the Enrollments pages do: for a signed-in caller with the page's
/// permission on the enrollment, through the enrollment and progress services, with dates in the user's time zone.
/// </summary>
public sealed class LearningAdminToolsTests
{
    private static readonly string _manage = LearningPermissions.ManageEnrollments.Name;
    private static readonly string _viewRecords = LearningPermissions.ViewLearnerRecords.Name;

    internal static readonly (string Name, bool RequiresApproval, Func<AIFunction> Create)[] Tools =
    [
        (ListEnrollmentsTool.TheName, false, () => new ListEnrollmentsTool()),
        (GetEnrollmentTool.TheName, false, () => new GetEnrollmentTool()),
        (EnrollLearnersTool.TheName, true, () => new EnrollLearnersTool()),
        (ApproveEnrollmentTool.TheName, true, () => new ApproveEnrollmentTool()),
        (RejectEnrollmentTool.TheName, true, () => new RejectEnrollmentTool()),
        (SetEnrollmentStatusTool.TheName, false, () => new SetEnrollmentStatusTool()),
        (ExtendEnrollmentTool.TheName, false, () => new ExtendEnrollmentTool()),
        (ApproveCourseCompletionTool.TheName, false, () => new ApproveCourseCompletionTool()),
        (ClearEnrollmentReviewTool.TheName, false, () => new ClearEnrollmentReviewTool()),
        (CompleteCourseItemForLearnerTool.TheName, false, () => new CompleteCourseItemForLearnerTool()),
        (GetLearnerRecordTool.TheName, false, () => new GetLearnerRecordTool()),
        (ListOverdueLearnersTool.TheName, false, () => new ListOverdueLearnersTool()),
        (ListLearnersExpiringSoonTool.TheName, false, () => new ListLearnersExpiringSoonTool()),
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
        var (harness, _, _) = await CreateAsync();
        await using var _ = harness;
        var enrollment = await EnrollAsync(harness, "ann", requiresApproval: true);
        var tool = Tools.Single(candidate => candidate.Name == toolName).Create();
        var arguments = new Dictionary<string, object>
        {
            ["enrollmentId"] = enrollment.ItemId,
            ["courseId"] = "course1",
            ["people"] = new[] { "bob" },
            ["person"] = "ann",
            ["status"] = "Suspended",
            ["reason"] = "Because",
            ["note"] = "Because",
            ["itemId"] = "item1",
            ["due"] = "2026-12-31",
        };

        // Act
        var anonymous = await InvokeAsync(harness, tool, Anonymous, arguments);
        var lacking = await InvokeAsync(harness, tool, User("eve"), arguments);
        var stored = await FindAsync(harness, enrollment.ItemId);
        var bob = await harness.RunAsync(services => services.GetRequiredService<IEnrollmentStore>().ListByUserAsync("bob"), commit: false);

        // Assert
        Assert.Equal(LearningToolBase.SignInRequired, anonymous);
        Assert.StartsWith("Nothing was", Assert.IsType<string>(lacking), StringComparison.Ordinal);
        Assert.Equal(EnrollmentStatus.Pending, stored.Status);
        Assert.Null(stored.DueUtc);
        Assert.Empty(bob);
    }

    [Fact]
    public async Task ListEnrollments_FiltersByStatusAndPerson_WithLocalTimes()
    {
        // Arrange
        var (harness, _, _) = await CreateAsync();
        await using var _ = harness;
        await EnrollAsync(harness, "ann", due: new DateTime(2026, 12, 1, 22, 0, 0, DateTimeKind.Utc));
        await EnrollAsync(harness, "bob", requiresApproval: true);
        var viewer = User("viewer", LearningPermissions.ViewEnrollments.Name);

        // Act
        var all = Parse(await InvokeAsync(harness, new ListEnrollmentsTool(), viewer));
        var pending = Parse(await InvokeAsync(harness, new ListEnrollmentsTool(), viewer, new() { ["status"] = "Pending" }));
        var ann = Parse(await InvokeAsync(harness, new ListEnrollmentsTool(), viewer, new() { ["person"] = "ann@contoso.com" }));
        var badStatus = await InvokeAsync(harness, new ListEnrollmentsTool(), viewer, new() { ["status"] = "Done" });

        // Assert
        Assert.Equal(2, all.GetProperty("total").GetInt32());
        Assert.Equal(TimeZoneId, all.GetProperty("timeZone").GetString());
        Assert.Equal("Bob Ray", Assert.Single(pending.GetProperty("enrollments").EnumerateArray()).GetProperty("learner").GetString());
        var row = Assert.Single(ann.GetProperty("enrollments").EnumerateArray());
        Assert.Equal("Ann Lee", row.GetProperty("learner").GetString());
        Assert.Equal("Safety", row.GetProperty("course").GetString());
        Assert.Equal("2026-12-01 17:00", row.GetProperty("due").GetString());
        Assert.StartsWith("Nothing was listed", Assert.IsType<string>(badStatus), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ListEnrollments_ShowsCourseStaffTheirCourses_OnlyWithManageOwnCourses()
    {
        // Arrange
        var (harness, courses, _) = await CreateAsync();
        await using var _ = harness;
        await EnrollAsync(harness, "ann");
        courses.Get("course1").Alter<CoursePart>(part => part.Staff = [new CourseStaffMember { UserId = "sam", Role = LearningConstants.CourseStaffRoles.Instructor }]);

        // Act
        var teacher = Parse(await InvokeAsync(harness, new ListEnrollmentsTool(), User("sam", LearningPermissions.ManageOwnCourses.Name)));
        var onlyNamed = await InvokeAsync(harness, new ListEnrollmentsTool(), User("sam"));
        var elsewhere = await InvokeAsync(harness, new ListEnrollmentsTool(), User("eve", LearningPermissions.ManageOwnCourses.Name));

        // Assert
        Assert.Equal("Ann Lee", Assert.Single(teacher.GetProperty("enrollments").EnumerateArray()).GetProperty("learner").GetString());
        Assert.StartsWith("Nothing was listed: the user may not see enrollments", Assert.IsType<string>(onlyNamed), StringComparison.Ordinal);
        Assert.StartsWith("Nothing was listed: the user may not see enrollments", Assert.IsType<string>(elsewhere), StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetEnrollment_ShowsItemProgressHistoryAndTheReviewActions_ToAManager()
    {
        // Arrange
        var (harness, _, _) = await CreateAsync(services => services.AddSingleton<IEnrollmentReviewActionProvider>(new FixedReviewActions()));
        await using var _ = harness;
        var enrollment = await EnrollAsync(harness, "ann");
        await harness.RunAsync(services => services.GetRequiredService<ILearnerProgressService>().CompleteItemAsync(enrollment, "item1", "staff", "Done in class"));
        await harness.RunAsync(async services =>
        {
            var store = services.GetRequiredService<EnrollmentStore>();
            var stored = await store.FindByIdAsync(enrollment.ItemId);
            stored.Review = new EnrollmentReview { Reason = "ScoreChanged", ItemId = "item1", FlaggedUtc = LearningTestHarness.Now };
            await store.SaveAsync(stored);
        });

        // Act
        var asManager = Parse(await InvokeAsync(harness, new GetEnrollmentTool(), User("admin", _manage), new() { ["enrollmentId"] = enrollment.Number }));
        var asViewer = Parse(await InvokeAsync(harness, new GetEnrollmentTool(), User("viewer", _viewRecords), new() { ["enrollmentId"] = enrollment.ItemId }));
        var missing = await InvokeAsync(harness, new GetEnrollmentTool(), User("admin", _manage), new() { ["enrollmentId"] = "nope" });

        // Assert
        var item = asManager.GetProperty("items").EnumerateArray().First(row => row.GetProperty("itemId").GetString() == "item1");
        Assert.Equal("Completed", item.GetProperty("state").GetString());
        Assert.Equal("Done in class", item.GetProperty("completionReason").GetString());
        Assert.Equal("Revoke the certificate", Assert.Single(asManager.GetProperty("reviewActions").EnumerateArray()).GetProperty("text").GetString());
        Assert.True(asManager.GetProperty("enrollment").GetProperty("needsReview").GetBoolean());
        Assert.Contains("revokeCertificateFromReview", asManager.GetProperty("reviewNote").GetString(), StringComparison.Ordinal);
        Assert.Empty(asViewer.GetProperty("reviewActions").EnumerateArray());
        Assert.False(asViewer.GetProperty("canManage").GetBoolean());
        Assert.StartsWith("Nothing was found", Assert.IsType<string>(missing), StringComparison.Ordinal);
    }

    [Fact]
    public async Task EnrollLearners_EnrollsEachPersonWithAManualGrant_AndReportsSomeoneUnknown()
    {
        // Arrange
        var (harness, _, _) = await CreateAsync();
        await using var _ = harness;

        // Act
        var result = Parse(await InvokeAsync(harness, new EnrollLearnersTool(), User("admin", _manage), new()
        {
            ["courseId"] = "course1",
            ["people"] = new[] { "ann", "bob@contoso.com", "zed" },
            ["accessEnds"] = "2026-12-31",
        }));
        var ann = await harness.RunAsync(services => services.GetRequiredService<IEnrollmentStore>().ListByUserAsync("ann"), commit: false);
        var bob = await harness.RunAsync(services => services.GetRequiredService<IEnrollmentStore>().ListByUserAsync("bob"), commit: false);

        // Assert
        var results = result.GetProperty("results").EnumerateArray().ToArray();
        Assert.True(results[0].GetProperty("enrolled").GetBoolean());
        Assert.True(results[1].GetProperty("enrolled").GetBoolean());
        Assert.False(results[2].GetProperty("enrolled").GetBoolean());
        var enrollment = Assert.Single(ann);
        Assert.Equal(EnrollmentStatus.Active, enrollment.Status);
        Assert.Equal(LearningConstants.EnrollmentSources.Manual, Assert.Single(enrollment.Grants).Source);
        Assert.Equal("Manual:admin", enrollment.Grants[0].SourceId);

        // The end of 31 December in New York.
        Assert.Equal(new DateTime(2027, 1, 1, 4, 59, 0, DateTimeKind.Utc), enrollment.AccessEndsUtc);
        Assert.Single(bob);
    }

    [Fact]
    public async Task ApproveAndRejectEnrollment_DecideAPendingRequest_AndADeclineNeedsAReason()
    {
        // Arrange
        var (harness, _, _) = await CreateAsync();
        await using var _ = harness;
        var ann = await EnrollAsync(harness, "ann", requiresApproval: true);
        var bob = await EnrollAsync(harness, "bob", requiresApproval: true);
        var admin = User("admin", _manage);

        // Act
        var approved = Parse(await InvokeAsync(harness, new ApproveEnrollmentTool(), admin, new() { ["enrollmentId"] = ann.ItemId }));
        var noReason = await InvokeAsync(harness, new RejectEnrollmentTool(), admin, new() { ["enrollmentId"] = bob.ItemId });
        var rejected = Parse(await InvokeAsync(harness, new RejectEnrollmentTool(), admin, new() { ["enrollmentId"] = bob.ItemId, ["reason"] = "The class is full." }));

        // Assert
        Assert.Equal("Active", approved.GetProperty("enrollment").GetProperty("status").GetString());
        Assert.Equal(EnrollmentStatus.Active, (await FindAsync(harness, ann.ItemId)).Status);
        Assert.Equal("Nothing was changed: Give a reason for this change.", noReason);
        Assert.Equal("The enrollment is rejected.", rejected.GetProperty("message").GetString());
        Assert.NotEqual(EnrollmentStatus.Pending, (await FindAsync(harness, bob.ItemId)).Status);
    }

    [Fact]
    public async Task SetEnrollmentStatus_SuspendsWithTheReason_AndRefusesAStatusItCannotSet()
    {
        // Arrange
        var (harness, _, _) = await CreateAsync();
        await using var _ = harness;
        var enrollment = await EnrollAsync(harness, "ann");
        var admin = User("admin", _manage);

        // Act
        var pending = await InvokeAsync(harness, new SetEnrollmentStatusTool(), admin, new() { ["enrollmentId"] = enrollment.ItemId, ["status"] = "Pending", ["reason"] = "x" });
        var suspended = Parse(await InvokeAsync(harness, new SetEnrollmentStatusTool(), admin, new() { ["enrollmentId"] = enrollment.ItemId, ["status"] = "Suspended", ["reason"] = "On leave" }));
        var stored = await FindAsync(harness, enrollment.ItemId);

        // Assert
        Assert.StartsWith("Nothing was changed", Assert.IsType<string>(pending), StringComparison.Ordinal);
        Assert.Equal("Suspended", suspended.GetProperty("enrollment").GetProperty("status").GetString());
        Assert.Equal(EnrollmentStatus.Suspended, stored.Status);
        Assert.Equal("On leave", stored.History.Last().Reason);
        Assert.Equal("admin", stored.History.Last().Actor);
    }

    [Fact]
    public async Task ExtendEnrollment_TakesTheDatesInTheUsersTimeZone()
    {
        // Arrange
        var (harness, _, _) = await CreateAsync();
        await using var _ = harness;
        // An unlimited grant stays unlimited even when a dated extension is added.
        var enrollment = await EnrollAsync(harness, "ann", accessEnds: LearningTestHarness.Now.AddDays(30));
        var admin = User("admin", _manage);

        // Act
        var none = await InvokeAsync(harness, new ExtendEnrollmentTool(), admin, new() { ["enrollmentId"] = enrollment.ItemId, ["reason"] = "x" });
        var bad = await InvokeAsync(harness, new ExtendEnrollmentTool(), admin, new() { ["enrollmentId"] = enrollment.ItemId, ["due"] = "next Friday", ["reason"] = "x" });
        var extended = Parse(await InvokeAsync(harness, new ExtendEnrollmentTool(), admin, new() { ["enrollmentId"] = enrollment.ItemId, ["accessEnds"] = "2027-01-15T17:00", ["due"] = "2026-12-20T09:30", ["reason"] = "Sick leave" }));
        var stored = await FindAsync(harness, enrollment.ItemId);

        // Assert
        Assert.StartsWith("Nothing was changed", Assert.IsType<string>(none), StringComparison.Ordinal);
        Assert.StartsWith("Nothing was changed", Assert.IsType<string>(bad), StringComparison.Ordinal);
        Assert.Equal(new DateTime(2027, 1, 15, 22, 0, 0, DateTimeKind.Utc), stored.AccessEndsUtc);
        Assert.Equal(new DateTime(2026, 12, 20, 14, 30, 0, DateTimeKind.Utc), stored.DueUtc);
        Assert.Equal("2026-12-20 09:30", extended.GetProperty("enrollment").GetProperty("due").GetString());
    }

    [Fact]
    public async Task CompleteCourseItemForLearner_MarksTheItemCompleteWithTheReason()
    {
        // Arrange
        var (harness, _, _) = await CreateAsync();
        await using var _ = harness;
        var enrollment = await EnrollAsync(harness, "ann");
        var admin = User("admin", _manage);

        // Act
        var missing = await InvokeAsync(harness, new CompleteCourseItemForLearnerTool(), admin, new() { ["enrollmentId"] = enrollment.ItemId, ["itemId"] = "nope", ["reason"] = "x" });
        var done = Parse(await InvokeAsync(harness, new CompleteCourseItemForLearnerTool(), admin, new() { ["enrollmentId"] = enrollment.ItemId, ["itemId"] = "item1", ["reason"] = "Shown in class" }));
        var progress = await harness.RunAsync(services => services.GetRequiredService<ILearnerProgressService>().GetAsync(enrollment.ItemId), commit: false);

        // Assert
        Assert.StartsWith("Nothing was changed", Assert.IsType<string>(missing), StringComparison.Ordinal);
        Assert.StartsWith("The item is marked complete", done.GetProperty("message").GetString(), StringComparison.Ordinal);
        Assert.Equal(CourseItemState.Completed, progress.Find("item1").State);
        Assert.Equal("Shown in class", progress.Find("item1").CompletionReason);
        Assert.Equal("admin", progress.Find("item1").CompletedBy);
    }

    [Fact]
    public async Task ApproveCourseCompletion_GivesTheStaffApproval_AndCompletesTheCourse()
    {
        // Arrange
        var (harness, courses, _) = await CreateAsync();
        await using var _ = harness;
        courses.AddCourse("course2", part => part.CompletionCriteria = [new LearningRuleSettings { Name = LearningRuleNames.StaffApproval }], "Forklift");
        courses.AddItem("course2", "item2");
        var enrollment = await EnrollAsync(harness, "ann", courseId: "course2");
        await harness.RunAsync(services => services.GetRequiredService<ILearnerProgressService>().CompleteItemAsync(enrollment, "item2", "admin", "Done"));
        var admin = User("admin", _manage);

        // Act
        var before = Parse(await InvokeAsync(harness, new GetEnrollmentTool(), admin, new() { ["enrollmentId"] = enrollment.ItemId }));
        var approved = Parse(await InvokeAsync(harness, new ApproveCourseCompletionTool(), admin, new() { ["enrollmentId"] = enrollment.ItemId }));
        var again = await InvokeAsync(harness, new ApproveCourseCompletionTool(), admin, new() { ["enrollmentId"] = enrollment.ItemId });

        // Assert
        Assert.True(before.GetProperty("needsStaffApproval").GetBoolean());
        Assert.Equal("The completion is approved and the course is completed.", approved.GetProperty("message").GetString());
        Assert.Equal(EnrollmentStatus.Completed, (await FindAsync(harness, enrollment.ItemId)).Status);
        Assert.StartsWith("Nothing was approved", Assert.IsType<string>(again), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ClearEnrollmentReview_ClearsTheFlagWithTheNote()
    {
        // Arrange
        var (harness, _, _) = await CreateAsync();
        await using var _ = harness;
        var enrollment = await EnrollAsync(harness, "ann");
        await harness.RunAsync(async services =>
        {
            var store = services.GetRequiredService<EnrollmentStore>();
            var stored = await store.FindByIdAsync(enrollment.ItemId);
            stored.Review = new EnrollmentReview { Reason = "ScoreChanged", FlaggedUtc = LearningTestHarness.Now };
            await store.SaveAsync(stored);
        });
        var admin = User("admin", _manage);

        // Act
        var noNote = await InvokeAsync(harness, new ClearEnrollmentReviewTool(), admin, new() { ["enrollmentId"] = enrollment.ItemId });
        var cleared = Parse(await InvokeAsync(harness, new ClearEnrollmentReviewTool(), admin, new() { ["enrollmentId"] = enrollment.ItemId, ["note"] = "Certificate kept" }));
        var stored = await FindAsync(harness, enrollment.ItemId);

        // Assert
        Assert.StartsWith("Nothing was changed", Assert.IsType<string>(noNote), StringComparison.Ordinal);
        Assert.False(cleared.GetProperty("enrollment").GetProperty("needsReview").GetBoolean());
        Assert.False(stored.NeedsReview);
        Assert.Equal("Certificate kept", stored.Review.ClearNote);
        Assert.Equal("admin", stored.Review.ClearedBy);
    }

    [Fact]
    public async Task GetLearnerRecord_ListsThePersonsCourses_AndOverdueLearnersListsTheLateOnes()
    {
        // Arrange
        var (harness, courses, _) = await CreateAsync();
        await using var _ = harness;
        courses.AddCourse("course2", title: "Forklift");
        await EnrollAsync(harness, "ann", due: LearningTestHarness.Now.AddDays(-3));
        await EnrollAsync(harness, "ann", courseId: "course2");
        var viewer = User("viewer", _viewRecords);

        // Act
        var record = Parse(await InvokeAsync(harness, new GetLearnerRecordTool(), viewer, new() { ["person"] = "ann" }));
        var unknown = await InvokeAsync(harness, new GetLearnerRecordTool(), viewer, new() { ["person"] = "zed" });
        var overdue = Parse(await InvokeAsync(harness, new ListOverdueLearnersTool(), viewer));
        var expiring = await InvokeAsync(harness, new ListLearnersExpiringSoonTool(), viewer);

        // Assert
        Assert.Equal(2, record.GetProperty("total").GetInt32());
        Assert.Equal(2, record.GetProperty("open").GetInt32());
        Assert.Equal(new[] { "Safety", "Forklift" }.Order(), record.GetProperty("courses").EnumerateArray().Select(course => course.GetProperty("course").GetString()).Order());
        Assert.StartsWith("Nothing was found", Assert.IsType<string>(unknown), StringComparison.Ordinal);
        var late = Assert.Single(overdue.GetProperty("learners").EnumerateArray());
        Assert.Equal("Ann Lee", late.GetProperty("learner").GetString());
        Assert.Equal("Safety", late.GetProperty("course").GetString());
        Assert.Equal("No learner within the user's scope is on this list.", expiring);
    }

    internal static async Task<(CalendarTestHarness Harness, InMemoryCourses Courses, LearningPeople Users)> CreateAsync(
        Action<IServiceCollection> configure = null,
        Func<ISchemaBuilder, Task> extraSchema = null,
        IIndexProvider[] extraIndexProviders = null)
    {
        LearningPeople users = null;
        var (harness, courses, _) = await LearningTestHarness.CreateAsync(services =>
        {
            users = AddToolServices(services);
            services.AddScoped<EnrollmentListService>();
            services.AddScoped<LearningRefusalText>();
            services.AddScoped<LearnerRecordSummaryService>();
            services.AddScoped<LearnerRecordsLister>();
            configure?.Invoke(services);
        }, extraSchema, extraIndexProviders);

        users.Set("ann", "Ann Lee", "ann@contoso.com");
        users.Set("bob", "Bob Ray", "bob@contoso.com");
        courses.AddCourse("course1", title: "Safety");
        courses.AddItem("course1", "item1");

        return (harness, courses, users);
    }

    internal static async Task<Enrollment> EnrollAsync(CalendarTestHarness harness, string userId, string courseId = "course1", bool requiresApproval = false, DateTime? due = null, DateTime? accessEnds = null)
    {
        var result = await harness.RunAsync(services => services.GetRequiredService<IEnrollmentService>().EnrollAsync(new EnrollmentRequest
        {
            UserId = userId,
            CourseId = courseId,
            Source = LearningConstants.EnrollmentSources.Manual,
            SourceId = "seed-" + userId + "-" + courseId,
            RequiresApproval = requiresApproval,
            DueUtc = due,
            AccessEndsUtc = accessEnds,
            Actor = "seed",
        }));

        Assert.True(result.Succeeded, result.ErrorCode);

        return result.Enrollment;
    }

    internal static Task<Enrollment> FindAsync(CalendarTestHarness harness, string enrollmentId)
        => harness.RunAsync(services => services.GetRequiredService<IEnrollmentStore>().FindByIdAsync(enrollmentId), commit: false);

    private sealed class FixedReviewActions : IEnrollmentReviewActionProvider
    {
        public Task<IEnumerable<EnrollmentReviewAction>> GetActionsAsync(Enrollment enrollment, CancellationToken cancellationToken = default)
            => Task.FromResult<IEnumerable<EnrollmentReviewAction>>([new EnrollmentReviewAction { Text = "Revoke the certificate", Url = "/admin/x" }]);
    }
}
