using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.FileStorage;
using CrestApps.OrchardCore.Learning.Coursework;
using CrestApps.OrchardCore.Learning.Coursework.Core.Indexes;
using CrestApps.OrchardCore.Learning.Coursework.Core.Services;
using CrestApps.OrchardCore.Learning.Coursework.Models;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Tests.Learning.Moodle;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Users.Indexes;
using OrchardCore.Users.Models;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Learning.IntegrationTests;

/// <summary>
/// The work people handed in on a Moodle site moved to a running site, with its files, grades and feedback.
/// </summary>
public sealed class MoodleCourseworkMoveTests
{
    private static readonly string[] _kinds = [MoodleTables.Submissions, MoodleTables.SubmissionGrades, MoodleLedgerKinds.TeamWork, MoodleLedgerKinds.ExtensionNotes];

    [Theory]
    [InlineData("4.1")]
    [InlineData("4.5")]
    [InlineData("5.3")]
    public async Task EveryWorkOfTheLab_IsKept_WithItsFilesAndFeedback(string version)
    {
        // Arrange
        await using var site = await MoodleMoveSite.StartAsync("moodle-coursework");
        var source = await site.AddSourceAsync(version, "FORK-1");
        using var expected = JsonDocument.Parse(await File.ReadAllTextAsync(MoodleLabBackups.ExpectedPath, TestContext.Current.CancellationToken));

        // Act
        var predicted = await site.MoveAsync(source, isDryRun: true, answerWith: AnswerWith);
        var moved = await site.MoveAsync(source);
        var again = await site.MoveAsync(source);
        var compared = await site.CompareAsync(source);

        // Assert
        var works = await GetWorkAsync(site);
        Assert.Equal(
            expected.RootElement.GetProperty("submissions").EnumerateArray()
                .Where(work => work.GetProperty("status").GetString() == "submitted")
                .Select(work => $"{work.GetProperty("person").GetString()} {work.GetProperty("timemodified").GetDateTime().ToUniversalTime():yyyy-MM-dd HH:mm} {Hashes(work, "files")} {Hashes(work, "feedbackFiles")}".TrimEnd()),
            works.Select(work => $"{work.Person} {work.Submission.SubmittedUtc.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)} {string.Join(" ", work.Hashes)}".TrimEnd()));

        var (ada, bruno) = (works[0].Submission, works[1].Submission);
        Assert.Equal((SubmissionStatus.Graded, 87.5m, "The report of ada.", "Good. Mind the tires.", false), (ada.Status, ada.Score, ada.Text, ada.Feedback, ada.Late));
        Assert.Equal((SubmissionStatus.Submitted, null, true, 5), (bruno.Status, bruno.Score, bruno.Late, bruno.DaysLate));
        Assert.Equal("ada report.txt", Assert.Single(ada.Files).FileName);
        Assert.Equal("marked.txt", Assert.Single(ada.FeedbackFiles).FileName);
        Assert.NotNull(ada.GraderId);

        // The draft of Dora has nothing in it.
        Assert.Equal(
            ["assign_grades 1: Matched PartOfSubmission", "assign_submission 1: Created", "assign_submission 2: Created", "assign_submission 3: NotCarried NothingHandedIn"],
            MoodleMoveSite.Describe(moved, _kinds).Order(StringComparer.Ordinal));
        Assert.Equal(MoodleMoveSite.Describe(predicted, _kinds), MoodleMoveSite.Describe(moved, _kinds));
        Assert.All(again.Where(entry => entry.SourceKind == MoodleTables.Submissions && entry.SourceId != "3"), entry => Assert.Equal(ImportOutcome.Unchanged, entry.Outcome));
        Assert.Equal([ImportOutcome.Unchanged, ImportOutcome.Unchanged], compared.Where(entry => entry.SourceKind == MoodleTables.Submissions && entry.SourceId != "3").Select(entry => entry.Outcome));
    }

    [Fact]
    public async Task TheWorkOfATeam_ReachesEachMember_AndCountsOnce()
    {
        // Arrange: Ada and Bruno are the "Morning shift", and Ada's work is that of the team.
        await using var site = await MoodleMoveSite.StartAsync("moodle-teams");
        var source = await site.AddSourceAsync(("FORK-1", await MoodleLabBackups.ChangeAsync("5.3", "FORK-1", "activities/assign_3/assign.xml", text => MakeTeam(text))));

        // Act
        var moved = await site.MoveAsync(source, answerWith: AnswerWith);
        var compared = await site.CompareAsync(source);

        // Assert
        var works = await GetWorkAsync(site);
        Assert.Equal(["ada 87.5 The report of ada.", "bruno - The report of ada."], works.Select(work => $"{work.Person} {work.Submission.Score?.ToString("0.#", CultureInfo.InvariantCulture) ?? "-"} {work.Submission.Text}"));
        Assert.All(works, work => Assert.Contains("49aa83890b0e2aecdc3ead40361e9f0f33af80af", work.Hashes));
        Assert.NotEqual(works[0].Submission.Files[0].FileId, works[1].Submission.Files[0].FileId);
        Assert.Equal(
            ["assign_grades 1: Matched PartOfSubmission", "assign_submission 1: Matched PartOfTeamWork", "assign_submission 2: Matched PartOfTeamWork", "assign_submission 3: Matched PartOfTeamWork", "assign_team_work 1-3: Created", "assign_team_work 1-4: Created"],
            MoodleMoveSite.Describe(moved, _kinds).Order(StringComparer.Ordinal));
        Assert.All(compared.Where(entry => entry.SourceKind == MoodleLedgerKinds.TeamWork), entry => Assert.Equal(ImportOutcome.Unchanged, entry.Outcome));
    }

    private static string AnswerWith(string key)
        => key.StartsWith("activity:", StringComparison.Ordinal) ? "leave" : "merge";

    private static string MakeTeam(string text)
    {
        var start = text.IndexOf("<submission id=\"1\">", StringComparison.Ordinal);
        var end = text.IndexOf("</submission>", start, StringComparison.Ordinal);
        var work = text[start..end]
            .Replace("<userid>3</userid>", "<userid>0</userid>", StringComparison.Ordinal)
            .Replace("<groupid>0</groupid>", "<groupid>1</groupid>", StringComparison.Ordinal);

        return (text[..start] + work + text[end..]).Replace("<teamsubmission>0</teamsubmission>", "<teamsubmission>1</teamsubmission>", StringComparison.Ordinal);
    }

    private static string Hashes(JsonElement work, string files)
        => string.Join(",", work.GetProperty(files).EnumerateArray().Select(file => file.GetProperty("hash").GetString()));

    private static Task<List<FoundWork>> GetWorkAsync(MoodleMoveSite site)
        => site.RunAsync(async services =>
        {
            var session = services.GetRequiredService<ISession>();
            var store = services.GetRequiredService<IProtectedFileStore<CourseworkFiles>>();
            var users = (await session.Query<User, UserIndex>().ListAsync(TestContext.Current.CancellationToken)).ToDictionary(user => user.UserId, user => user.UserName);
            var found = new List<FoundWork>();

            foreach (var submission in await session.Query<Submission, SubmissionIndex>(collection: CourseworkConstants.CollectionName).ListAsync(TestContext.Current.CancellationToken))
            {
                var hashes = new List<string>();

                foreach (var files in new[] { submission.Files, submission.FeedbackFiles }.Where(files => files.Count > 0))
                {
                    foreach (var file in files)
                    {
                        await using var content = await store.OpenAsync(file.FileId, TestContext.Current.CancellationToken);
#pragma warning disable CA5350 // Moodle names its files by this hash.
                        hashes.Add(Convert.ToHexStringLower(await SHA1.HashDataAsync(content, TestContext.Current.CancellationToken)));
#pragma warning restore CA5350
                    }
                }

                found.Add(new FoundWork(users[submission.UserId], submission, hashes));
            }

            return found.OrderBy(work => work.Person, StringComparer.Ordinal).ToList();
        });

    private sealed record FoundWork(string Person, Submission Submission, IReadOnlyList<string> Hashes);
}
