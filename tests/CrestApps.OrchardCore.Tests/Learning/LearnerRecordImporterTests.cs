using CrestApps.OrchardCore.Learning;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Learning;

/// <summary>
/// Past learning records are written as they were, and nobody hears about them.
/// </summary>
public sealed class LearnerRecordImporterTests
{
    private const string Source = "Moodle/lab";

    private static DateTime Now => LearningTestHarness.Now;

    [Fact]
    public async Task ACompletion_KeepsItsDatesAndGrade_SaysWhereItCameFrom_AndGetsANumber()
    {
        // Arrange
        var (harness, _, observer) = await LearningTestHarness.CreateAsync();
        await using var _1 = harness;
        var completed = new DateTime(2019, 3, 4, 5, 6, 7, DateTimeKind.Utc);

        // Act
        var result = await ImportAsync(harness, new Enrollment
        {
            UserId = "ana",
            CourseId = "course1",
            ImportedFrom = Source,
            Status = EnrollmentStatus.Completed,
            CreatedUtc = completed.AddDays(-9),
            CompletedUtc = completed,
            Grade = 81.5m,
            Passed = true,
        });

        // Assert
        var stored = await FindAsync(harness, result.Enrollment.ItemId);
        Assert.True(result.Created);
        Assert.Equal(completed, stored.CompletedUtc);
        Assert.Equal(completed.AddDays(-9), stored.CreatedUtc);
        Assert.Equal(Source, stored.Completion.ImportedFrom);
        Assert.Equal(completed, stored.Completion.CompletedUtc);
        Assert.Equal(81.5m, stored.Completion.Grade);
        Assert.Equal(Now, stored.ImportedUtc);
        Assert.StartsWith("E", stored.Number, StringComparison.Ordinal);
        Assert.True(CompletionEvidence.WasImported(stored));
        Assert.False(CompletionEvidence.SupportsIssuing(stored));
        Assert.True(CompletionEvidence.CountsTowardIssuing(stored));
        Assert.Empty(observer.Events);
    }

    [Fact]
    public async Task ARecordImportedAgain_IsUpdated_AndKeepsItsNumberAndWhatOthersWroteOnIt()
    {
        // Arrange
        var (harness, _, _) = await LearningTestHarness.CreateAsync();
        await using var _1 = harness;
        var first = (await ImportAsync(harness, Open("ana"), new EnrollmentProgress { Items = [new CourseItemProgress { ContentItemId = "a" }] })).Enrollment;
        await harness.RunAsync(async services =>
        {
            var store = services.GetRequiredService<EnrollmentStore>();
            var enrollment = await store.FindByIdAsync(first.ItemId);

            enrollment.Properties["Other"] = "kept";
            await store.SaveAsync(enrollment);
        });
        var again = Open("ana");
        again.ItemId = first.ItemId;
        again.ProgressPercent = 50;

        // Act
        var result = await ImportAsync(harness, again, new EnrollmentProgress { Items = [new CourseItemProgress { ContentItemId = "a" }, new CourseItemProgress { ContentItemId = "b" }] });

        // Assert
        var stored = await harness.RunAsync(services => services.GetRequiredService<EnrollmentStore>().ListByUserAsync("ana"));
        var progress = await harness.RunAsync(services => services.GetRequiredService<EnrollmentProgressStore>().FindByEnrollmentAsync(first.ItemId));
        Assert.False(result.Created);
        Assert.Equal(50, Assert.Single(stored).ProgressPercent);
        Assert.Equal(first.Number, stored[0].Number);
        Assert.Equal("kept", stored[0].Properties["Other"]?.ToString());
        Assert.Equal(["a", "b"], progress.Items.Select(item => item.ContentItemId));
        Assert.Equal("ana", progress.UserId);
    }

    [Fact]
    public async Task APeriodThatEnded_IsWrittenAsExpired_AndTheUpkeepTellsNobody()
    {
        // Arrange
        var (harness, _, observer) = await LearningTestHarness.CreateAsync();
        await using var _1 = harness;
        var ended = Open("ana");
        ended.Grants.Add(new EnrollmentGrant { Source = "Moodle", SourceId = "1", GrantedUtc = Now.AddDays(-90), AccessEndsUtc = Now.AddDays(-10) });

        // Act
        var result = await ImportAsync(harness, ended);
        await UpkeepAsync(harness);

        // Assert
        var stored = await FindAsync(harness, result.Enrollment.ItemId);
        Assert.Equal(EnrollmentStatus.Expired, stored.Status);
        Assert.Equal(Now.AddDays(-10), stored.AccessEndsUtc);
        Assert.Empty(observer.Events);
    }

    [Fact]
    public async Task NoticesWhoseDayHasPassed_AreNotSent_AndTheOthersStillAre()
    {
        // Arrange
        var (harness, _, observer) = await LearningTestHarness.CreateAsync();
        await using var _1 = harness;
        var late = Open("late");
        late.DueUtc = Now.AddDays(-5);
        late.LastActivityUtc = Now.AddDays(-100);
        var soon = Open("soon");
        soon.DueUtc = Now.AddDays(1);
        soon.Grants.Add(new EnrollmentGrant { Source = "Moodle", SourceId = "1", AccessEndsUtc = Now.AddDays(4) });
        var later = Open("later");
        later.DueUtc = Now.AddDays(20);
        later.LastActivityUtc = Now.AddDays(-2);
        var carried = new List<Enrollment>();

        foreach (var enrollment in new[] { late, soon, later })
        {
            carried.Add((await ImportAsync(harness, enrollment)).Enrollment);
        }

        // Act
        await UpkeepAsync(harness);
        var atOnce = observer.Events.ToArray();
        await MoveDatesAsync(harness, carried[2].ItemId, TimeSpan.FromDays(18));
        await UpkeepAsync(harness);

        // Assert
        Assert.Empty(atOnce);
        Assert.Equal(["DueSoon:" + carried[2].ItemId, "Inactive:" + carried[2].ItemId], observer.Events.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task ManyCarriedOverdueEnrollments_DontKeepANewOneFromBeingTold()
    {
        // Arrange: more than the upkeep reads in one page, all overdue for longer than the new one.
        var (harness, courses, observer) = await LearningTestHarness.CreateAsync();
        await using var _1 = harness;
        courses.AddCourse("course1");
        courses.AddItem("course1", "lesson");

        await harness.RunAsync(async services =>
        {
            var importer = services.GetRequiredService<ILearnerRecordImporter>();

            for (var person = 0; person < 130; person++)
            {
                var enrollment = Open("person" + person);
                enrollment.DueUtc = Now.AddDays(-50);
                await importer.ImportAsync(new LearnerRecordImport { Enrollment = enrollment });
            }
        });
        var here = await harness.RunAsync(services => services.GetRequiredService<IEnrollmentService>().EnrollAsync(new EnrollmentRequest { UserId = "new", CourseId = "course1", Source = LearningConstants.EnrollmentSources.Manual, DueUtc = Now.AddHours(-1) }));

        // Act
        await UpkeepAsync(harness);
        await UpkeepAsync(harness);

        // Assert
        Assert.Equal(["Overdue:" + here.Enrollment.ItemId], observer.Events.Where(name => name.StartsWith("Overdue", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task ALearnerWhoFinishesHere_HasACompletionOfThisSite()
    {
        // Arrange
        var (harness, courses, observer) = await LearningTestHarness.CreateAsync();
        await using var _1 = harness;
        courses.AddCourse("course1");
        courses.AddItem("course1", "lesson");
        var open = Open("ana");
        open.Grants.Add(new EnrollmentGrant { Source = "Moodle", SourceId = "7", GrantedUtc = open.CreatedUtc });
        var carried = (await ImportAsync(harness, open)).Enrollment;

        // Act
        await harness.RunAsync(async services =>
        {
            var enrollment = await services.GetRequiredService<IEnrollmentStore>().FindByIdAsync(carried.ItemId);

            return await services.GetRequiredService<ILearnerProgressService>().RecordAccessAsync(enrollment, "lesson", 0);
        });

        // Assert
        var stored = await FindAsync(harness, carried.ItemId);
        Assert.Equal(EnrollmentStatus.Completed, stored.Status);
        Assert.Equal(Source, stored.ImportedFrom);
        Assert.False(CompletionEvidence.WasImported(stored));
        Assert.True(CompletionEvidence.SupportsIssuing(stored));
        Assert.Contains("Completed", observer.Events);
    }

    [Fact]
    public async Task ARecordWithoutALearnerOrACourse_IsRefused()
    {
        // Arrange
        var (harness, _, _) = await LearningTestHarness.CreateAsync();
        await using var _1 = harness;

        // Act & Assert
        await Assert.ThrowsAsync<ArgumentException>(() => ImportAsync(harness, new Enrollment { CourseId = "course1" }));
        await Assert.ThrowsAsync<ArgumentException>(() => ImportAsync(harness, new Enrollment { UserId = "ana" }));
    }

    private static Enrollment Open(string userId)
        => new() { UserId = userId, CourseId = "course1", ImportedFrom = Source, Status = EnrollmentStatus.Active, CreatedUtc = Now.AddDays(-120) };

    private static Task<LearnerRecordImportResult> ImportAsync(CalendarTestHarness harness, Enrollment enrollment, EnrollmentProgress progress = null)
        => harness.RunAsync(services => services.GetRequiredService<ILearnerRecordImporter>().ImportAsync(new LearnerRecordImport { Enrollment = enrollment, Progress = progress }));

    private static Task<Enrollment> FindAsync(CalendarTestHarness harness, string id)
        => harness.RunAsync(async services => await services.GetRequiredService<EnrollmentStore>().FindByIdAsync(id));

    private static Task UpkeepAsync(CalendarTestHarness harness)
        => harness.RunAsync(services => services.GetRequiredService<LearningUpkeep>().RunAsync());

    // The same as letting time pass: the clock of the harness stands still.
    private static Task MoveDatesAsync(CalendarTestHarness harness, string id, TimeSpan time)
        => harness.RunAsync(async services =>
        {
            var store = services.GetRequiredService<EnrollmentStore>();
            var enrollment = await store.FindByIdAsync(id);

            enrollment.DueUtc -= time;
            enrollment.LastActivityUtc -= time;
            await store.SaveAsync(enrollment);
        });
}
