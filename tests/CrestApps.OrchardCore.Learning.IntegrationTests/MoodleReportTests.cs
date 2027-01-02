using System.Diagnostics;
using System.Net;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Reports;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Tests.Learning.Moodle;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Learning.IntegrationTests;

/// <summary>
/// The report of a move from Moodle, read the way a person reads it: from its pages and its download.
/// </summary>
public sealed class MoodleReportTests
{
    [Theory]
    [InlineData("4.1")]
    [InlineData("4.5")]
    [InlineData("5.3")]
    public async Task TheDownload_HasEveryRecordOfTheBackupsOnce_WithAReasonForWhatStays(string version)
    {
        // Arrange
        await using var site = await MoodleMoveSite.StartAsync("moodle-report");
        var courses = MoodleLabBackups.CoursesOf(version);
        var run = (await site.MoveAsync(await site.AddSourceAsync(version, courses), answerWith: AnswerWith))[0].RunId;
        using var admin = await site.CreateAdminClientAsync();

        // Act
        var (exitCode, output) = await CheckAsync(
            await admin.GetStringAsync($"Admin/learning/moodle/runs/{run}/records/download?extension=.csv", TestContext.Current.CancellationToken),
            courses.Select(course => MoodleLabBackups.PathOf(version, course)));

        // Assert
        Assert.True(exitCode == 0, output);
        Assert.Contains("ok    grade_grades: 33 in Moodle, 33 in the report", output);
    }

    [Fact]
    public async Task ThePages_SayWhatCameOver_AndKeepWhatWasDone()
    {
        // Arrange
        await using var site = await MoodleMoveSite.StartAsync("moodle-report-pages");
        var source = await site.AddSourceAsync("5.3", "FORK-1", "FIRE", "VAN", "ALL");
        var entries = await site.MoveAsync(source, answerWith: AnswerWith);
        var run = entries[0].RunId;
        using var admin = await site.CreateAdminClientAsync();

        // Act
        var page = await admin.GetStringAsync($"Admin/learning/moodle/runs/{run}/report", TestContext.Current.CancellationToken);
        var summary = await admin.GetStringAsync($"Admin/learning/moodle/runs/{run}/summary", TestContext.Current.CancellationToken);
        var records = await admin.GetStringAsync($"Admin/learning/moodle/runs/{run}/records?kind=user&outcome=Matched", TestContext.Current.CancellationToken);
        var file = await admin.GetAsync($"Admin/learning/moodle/runs/{run}/records/download?extension=.csv&kind=user", TestContext.Current.CancellationToken);
        var refused = await admin.GetAsync($"Admin/learning/moodle/runs/{run}/records/download?extension=.exe", TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains("data-moodle-kind=\"quiz_attempts\"", page);
        Assert.Contains("Every one of them is in the report", summary);
        Assert.Contains("Another account with the same email is the same person", records);
        Assert.DoesNotContain("Fire safety</a>", records);
        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.NotFound), (file.StatusCode, refused.StatusCode));

        // What is checked off stays so for the next run, and comes back when that finds more.
        var todo = entries.First(entry => entry.Reason?.Code == MoodleReasons.NotImported);
        var key = MoodleTodo.CreateKey(todo.SourceKind, todo.Reason.Code, todo.GroupId);
        Assert.Equal(HttpStatusCode.NoContent, await MarkAsync(admin, run, page, key));
        Assert.Equal(HttpStatusCode.Conflict, await MarkAsync(admin, run, page, "user|Unheard|"));
        Assert.Equal([key], await GetDoneAsync(site, run));

        var again = (await site.MoveAsync(source))[0].RunId;
        Assert.Equal([key], await GetDoneAsync(site, again));
    }

    private static string AnswerWith(string key)
        => key.StartsWith("activity:", StringComparison.Ordinal) ? "leave" : "merge";

    private static async Task<HttpStatusCode> MarkAsync(HttpClient admin, string run, string page, string key)
    {
        using var response = await admin.PostAsync(
            $"Admin/learning/moodle/runs/{run}/report/mark",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = LearningSiteFixture.Token(page),
                ["key"] = key,
                ["isDone"] = "true",
            }),
            TestContext.Current.CancellationToken);

        return response.StatusCode;
    }

    private static Task<List<string>> GetDoneAsync(MoodleMoveSite site, string runId)
        => site.RunAsync(async services =>
        {
            var run = await services.GetRequiredService<IImportRunStore>().FindByIdAsync(runId, TestContext.Current.CancellationToken);
            var review = await services.GetRequiredService<IMoodleReviewService>().FindAsync(run.SourceSystem[(run.SourceSystem.IndexOf('/', StringComparison.Ordinal) + 1)..], TestContext.Current.CancellationToken);

            return services.GetRequiredService<MoodleReportBuilder>()
                .Build([.. run.Totals], run.Groups, [MoodleTables.Users], review).Todos
                .SelectMany(group => group.Items)
                .Where(item => item.Mark is not null)
                .Select(item => item.Key)
                .ToList();
        });

    private static async Task<(int ExitCode, string Output)> CheckAsync(string csv, IEnumerable<string> backups)
    {
        var report = Path.GetTempFileName();

        try
        {
            await File.WriteAllTextAsync(report, csv, TestContext.Current.CancellationToken);

            var start = new ProcessStartInfo("python3") { RedirectStandardOutput = true, RedirectStandardError = true };

            foreach (var argument in backups.Prepend(report).Prepend(MoodleLabBackups.ReportCheckPath).Prepend("-I"))
            {
                start.ArgumentList.Add(argument);
            }

            using var process = Process.Start(start);
            var output = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
            var errors = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
            await process.WaitForExitAsync(TestContext.Current.CancellationToken);

            return (process.ExitCode, await output + await errors);
        }
        finally
        {
            File.Delete(report);
        }
    }
}
