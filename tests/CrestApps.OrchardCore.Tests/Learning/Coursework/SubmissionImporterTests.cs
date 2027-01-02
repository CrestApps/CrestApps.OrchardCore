using CrestApps.OrchardCore.Learning.Coursework.Models;
using CrestApps.OrchardCore.Learning.Coursework.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Learning.Coursework;

public sealed class SubmissionImporterTests
{
    [Fact]
    public async Task ImportAsync_WritesTheWorkWithItsFiles_AndLeavesTheProgressAlone()
    {
        // Arrange
        await using var harness = await CourseworkTestHarness.CreateAsync();
        harness.Courses.AddCourse("course1");
        harness.AddCoursework("course1", "essay");
        var enrollment = await harness.EnrollAsync("learner1", "course1");

        // Act
        var result = await ImportAsync(harness, Work(enrollment.ItemId), "essay.pdf");

        // Assert
        Assert.True(result.Created);
        var stored = await harness.FindAsync(result.Submission.ItemId);
        Assert.Equal((90m, SubmissionStatus.Graded, "Moodle"), (stored.Score, stored.Status, stored.ImportedFrom));
        Assert.NotNull(stored.ImportedUtc);
        Assert.Equal("essay.pdf", Assert.Single(stored.Files).FileName);
        Assert.Equal(enrollment.Status, (await harness.FindEnrollmentAsync(enrollment.ItemId)).Status);
    }

    [Fact]
    public async Task ImportAsync_Again_ReplacesTheWorkAndItsFiles()
    {
        // Arrange
        await using var harness = await CourseworkTestHarness.CreateAsync();
        harness.Courses.AddCourse("course1");
        harness.AddCoursework("course1", "essay");
        var enrollment = await harness.EnrollAsync("learner1", "course1");
        var first = await ImportAsync(harness, Work(enrollment.ItemId), "draft.pdf");
        var changed = Work(enrollment.ItemId);
        changed.ItemId = first.Submission.ItemId;
        changed.Score = 95m;

        // Act
        var again = await ImportAsync(harness, changed, "final.pdf", "notes.txt");

        // Assert
        Assert.False(again.Created);
        var stored = await harness.FindAsync(first.Submission.ItemId);
        Assert.Equal(95m, stored.Score);
        Assert.Equal(["final.pdf", "notes.txt"], stored.Files.Select(file => file.FileName));
    }

    [Fact]
    public async Task ImportAsync_FilesOfTheFeedback_AreKeptApartFromTheWork()
    {
        // Arrange
        await using var harness = await CourseworkTestHarness.CreateAsync();
        harness.Courses.AddCourse("course1");
        harness.AddCoursework("course1", "essay");
        var enrollment = await harness.EnrollAsync("learner1", "course1");

        // Act
        var result = await harness.RunAsync(services => services.GetRequiredService<ISubmissionImporter>().ImportAsync(new SubmissionImport
        {
            Submission = Work(enrollment.ItemId),
            Files = [Give("essay.pdf")],
            FeedbackFiles = [Give("marked.pdf")],
        }));

        // Assert
        var stored = await harness.FindAsync(result.Submission.ItemId);
        Assert.Equal(("essay.pdf", "marked.pdf"), (Assert.Single(stored.Files).FileName, Assert.Single(stored.FeedbackFiles).FileName));
    }

    private static SubmissionFileImport Give(string name)
        => new() { FileName = name, OpenAsync = _ => Task.FromResult<Stream>(new MemoryStream(new byte[3])) };

    private static Submission Work(string enrollmentId)
        => new()
        {
            EnrollmentId = enrollmentId,
            UserId = "learner1",
            CourseId = "course1",
            CourseworkId = "essay",
            Status = SubmissionStatus.Graded,
            Score = 90m,
            SubmittedUtc = new DateTime(2025, 2, 3, 10, 0, 0, DateTimeKind.Utc),
            ImportedFrom = "Moodle",
        };

    private static Task<SubmissionImportResult> ImportAsync(CourseworkTestHarness harness, Submission submission, params string[] files)
        => harness.RunAsync(services => services.GetRequiredService<ISubmissionImporter>().ImportAsync(new SubmissionImport
        {
            Submission = submission,
            Files = [.. files.Select(Give)],
        }));
}
