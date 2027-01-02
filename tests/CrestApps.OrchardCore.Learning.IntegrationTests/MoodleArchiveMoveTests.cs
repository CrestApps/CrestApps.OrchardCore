using System.Globalization;
using System.Net;
using System.Text;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.FileStorage;
using CrestApps.OrchardCore.Learning.Moodle;
using CrestApps.OrchardCore.Learning.Moodle.Core.Archives;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.PersonalData;
using CrestApps.OrchardCore.Tests.Learning.Moodle.Moves;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Users;
using OrchardCore.Users.Models;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Learning.IntegrationTests;

/// <summary>
/// The forums, glossaries, wikis and other activities of a Moodle site kept in the archive of a running site.
/// </summary>
public sealed class MoodleArchiveMoveTests
{
    private static readonly byte[] _picture = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");
    private static readonly string[] _kinds =
    [
        MoodleTables.ForumDiscussions,
        MoodleTables.GlossaryEntries,
        MoodleTables.WikiPages,
        MoodleTables.DatabaseRecords,
        MoodleLedgerKinds.ArchivedActivities,
        MoodleTables.Comments,
    ];

    private static readonly Dictionary<string, string> _keep = new() { ["archive"] = "keep" };

    [Fact]
    public async Task WhatPeopleWrote_IsKeptToBeRead()
    {
        // Arrange
        await using var site = await MoodleMoveSite.StartAsync("moodle-archive");
        var source = CreateSource();

        await CarryAsync(site, source, MoodleTables.Users);
        var courses = await site.AddCoursesAsync(source, "20");

        // Act
        var predicted = await CarryAllAsync(site, source, isDryRun: true);
        var before = await ListAsync(site);
        var moved = await CarryAllAsync(site, source);
        var items = await ListAsync(site);
        var again = await CarryAllAsync(site, source);
        var differences = await CompareAsync(site, source);

        // Assert
        Assert.Empty(before);
        Assert.Equal(
            [
                "forum_discussions 1:Created:InArchive",
                "forum_discussions 2:NotCarried:ParentNotBrought",
                "glossary_entries 5:Created:InArchive",
                "wiki_pages 6:Created:InArchive",
                "data_records 7:Created:InArchiveWithoutFiles",
                "archive_activities 205:Created:InArchive",
                "archive_activities 206:Created:InArchive",
                "archive_activities 207:Created:InArchive",
                "comments 10:NotCarried:KindNotMoved",
            ],
            moved);
        Assert.Equal(moved.Select(line => line.Replace("InArchiveWithoutFiles", "InArchive", StringComparison.Ordinal)), predicted);
        Assert.Equal(moved.Select(line => line.Contains(":Created", StringComparison.Ordinal) ? line[..line.IndexOf(":Created", StringComparison.Ordinal)] + ":Unchanged" : line), again);
        Assert.Equal(
            [
                "archive_activities 205 Unchanged",
                "archive_activities 206 Unchanged",
                "archive_activities 207 Unchanged",
                "data_records 7 Conflict",
                "forum_discussions 1 Unchanged",
                "forum_discussions 2 NotCarried",
                "glossary_entries 5 Unchanged",
                "wiki_pages 6 Unchanged",
            ],
            differences.Order(StringComparer.Ordinal));
        Assert.All(items, item => Assert.Equal(courses["20"], item.CourseId));
        Assert.Equal(items.Count, (await ListAsync(site)).Count);

        var topic = items.Single(item => item.Kind == MoodleArchiveKinds.Forum);
        Assert.Equal("Load limits", topic.Title);
        Assert.Equal("Questions", topic.ActivityTitle);
        Assert.Equal(new DateTime(2025, 2, 12, 12, 0, 0, DateTimeKind.Utc), topic.WrittenUtc);
        Assert.Equal(["31", "32", "33"], topic.Posts.Select(post => post.Id));
        Assert.Equal([null, "31", "32"], topic.Posts.Select(post => post.ParentId));
        Assert.Contains("How much?", topic.Posts[0].Html, StringComparison.Ordinal);
        Assert.Contains("@@PLUGINFILE@@/sign.png", topic.Posts[0].Html, StringComparison.Ordinal);
        Assert.DoesNotContain("script", topic.Posts[0].Html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("onerror", topic.Posts[0].Html, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(["sign.png:image/png", "notes.html:"], topic.Posts[0].Files.Select(file => $"{file.FileName}:{file.ImageType}"));
        Assert.NotNull(topic.Posts[0].UserId);
        Assert.Null(topic.Posts[2].UserId);
        Assert.True(topic.Posts[2].IsOfPerson);

        Assert.Equal(["5", "comment-9"], items.Single(item => item.Kind == MoodleArchiveKinds.Glossary).Posts.Select(post => post.Id));
        Assert.Contains("@@PLUGINFILE@@/sign.png", items.Single(item => item.Kind == MoodleArchiveKinds.Wiki).Posts[0].Html, StringComparison.Ordinal);

        var entry = items.Single(item => item.Kind == MoodleArchiveKinds.Database);
        Assert.Equal("Toyota 8FG", entry.Title);
        Assert.Contains("<dt>Fuel</dt><dd>Gas, Electric</dd>", entry.Posts[0].Html, StringComparison.Ordinal);

        Assert.Equal(["Before", "After"], items.Single(item => item.Kind == MoodleArchiveKinds.Book).Posts.Select(post => post.Title));
        Assert.Equal(["One", "Two"], items.Single(item => item.Kind == MoodleArchiveKinds.Lesson).Posts.Select(post => post.Title));
        Assert.Equal(["Rules.pdf"], items.Single(item => item.Kind == MoodleArchiveKinds.Folder).Posts[0].Files.Select(file => file.FileName));
    }

    [Fact]
    public async Task WhenItIsNotWanted_NothingIsKept()
    {
        // Arrange
        await using var site = await MoodleMoveSite.StartAsync("moodle-archive-none");
        var source = CreateSource();

        await site.AddCoursesAsync(source, "20");

        // Act
        var moved = await CarryAllAsync(site, source, new() { ["archive"] = "none" });

        // Assert
        Assert.All(moved.Where(line => !line.StartsWith(MoodleTables.Comments, StringComparison.Ordinal)), line => Assert.EndsWith(":NotCarried:ChosenNot", line, StringComparison.Ordinal));
        Assert.Empty(await ListAsync(site));
    }

    [Fact]
    public async Task ThePages_AreForTheStaffOfTheCourse()
    {
        // Arrange
        await using var site = await MoodleMoveSite.StartAsync("moodle-archive-pages");
        var source = CreateSource();

        await CarryAsync(site, source, MoodleTables.Users);
        await site.AddCoursesAsync(source, "20");
        await CarryAllAsync(site, source);
        var topic = (await ListAsync(site)).Single(item => item.Kind == MoodleArchiveKinds.Forum);
        var (picture, page) = (topic.Posts[0].Files[0], topic.Posts[0].Files[1]);
        using var admin = await site.CreateAdminClientAsync();
        using var visitor = await site.CreateClientAsync();

        // Act
        var all = await GetAsync(admin, "Admin/learning/moodle-archive");
        var found = await GetAsync(admin, "Admin/learning/moodle-archive?search=PALLETS");
        var byKind = await GetAsync(admin, "Admin/learning/moodle-archive?kind=glossary");
        var details = await GetAsync(admin, "Admin/learning/moodle-archive/" + topic.ItemId);
        using var shown = await admin.GetAsync($"Admin/learning/moodle-archive/{topic.ItemId}/files/{picture.FileId}", TestContext.Current.CancellationToken);
        using var saved = await admin.GetAsync($"Admin/learning/moodle-archive/{topic.ItemId}/files/{page.FileId}", TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains("Load limits", all, StringComparison.Ordinal);
        Assert.Contains("Toyota 8FG", all, StringComparison.Ordinal);
        Assert.Contains("Load limits", found, StringComparison.Ordinal);
        Assert.DoesNotContain("Toyota 8FG", found, StringComparison.Ordinal);
        Assert.Contains("Mast", byKind, StringComparison.Ordinal);
        Assert.DoesNotContain("Load limits", byKind, StringComparison.Ordinal);
        Assert.Contains($"/files/{picture.FileId}", details, StringComparison.Ordinal);
        Assert.Contains("A person who did not come along from Moodle", details, StringComparison.Ordinal);
        Assert.DoesNotContain("PLUGINFILE", details, StringComparison.Ordinal);

        Assert.Equal("image/png", shown.Content.Headers.ContentType?.MediaType);
        Assert.Null(shown.Content.Headers.ContentDisposition);
        Assert.Equal(_picture, await shown.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken));
        Assert.Equal("application/octet-stream", saved.Content.Headers.ContentType?.MediaType);
        Assert.Equal("attachment", saved.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal("nosniff", saved.Headers.GetValues("X-Content-Type-Options").Single());

        foreach (var address in new[] { "Admin/learning/moodle-archive", $"Admin/learning/moodle-archive/{topic.ItemId}", $"Admin/learning/moodle-archive/{topic.ItemId}/files/{picture.FileId}" })
        {
            using var refused = await visitor.GetAsync(address, TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.Redirect, refused.StatusCode);
        }
    }

    [Fact]
    public async Task ErasingAPerson_RemovesTheirTextsAndFilesOnly()
    {
        // Arrange
        await using var site = await MoodleMoveSite.StartAsync("moodle-archive-erase");
        var source = CreateSource();

        await CarryAsync(site, source, MoodleTables.Users);
        await site.AddCoursesAsync(source, "20");
        await CarryAllAsync(site, source);
        var fileId = (await ListAsync(site)).Single(item => item.Kind == MoodleArchiveKinds.Forum).Posts[0].Files[0].FileId;

        // Act
        await site.RunAsync(async services =>
        {
            var ada = ((User)await services.GetRequiredService<UserManager<IUser>>().FindByNameAsync("ada")).UserId;
            var context = new PersonalDataAnonymizeContext(new PersonalDataSubject(ada), "Erased", new PersonalDataAnonymizeResult());

            foreach (var contributor in services.GetServices<IPersonalDataContributor>().Where(contributor => contributor.GetType().Name == "MoodleArchivePersonalDataContributor"))
            {
                await contributor.AnonymizeAsync(context, TestContext.Current.CancellationToken);
            }

            return ada;
        });

        // Assert
        var items = await ListAsync(site);
        var topic = items.Single(item => item.Kind == MoodleArchiveKinds.Forum);
        Assert.Null(topic.Title);
        Assert.True(topic.Posts[0].IsRemoved);
        Assert.Null(topic.Posts[0].Html);
        Assert.Empty(topic.Posts[0].Files);
        Assert.Contains("2.5 tonnes", topic.Posts[1].Html, StringComparison.Ordinal);
        Assert.Null(await site.RunAsync(services => services.GetRequiredService<IProtectedFileStore<MoodleArchiveFiles>>().FindAsync(fileId, TestContext.Current.CancellationToken)));
        Assert.Contains("Stack low", items.Single(item => item.Kind == MoodleArchiveKinds.Wiki).Posts[0].Html, StringComparison.Ordinal);

        // A later move doesn't bring them back.
        await CarryAllAsync(site, source);
        Assert.Null((await ListAsync(site)).Single(item => item.Kind == MoodleArchiveKinds.Forum).Posts[0].Html);
    }

    private static StubRecordSource CreateSource()
    {
        var first = Seconds(new DateTime(2025, 2, 12, 12, 0, 0, DateTimeKind.Utc));
        var later = Seconds(new DateTime(2025, 2, 13, 12, 0, 0, DateTimeKind.Utc));
        var source = new StubRecordSource()
            .AddPerson("3", "ada", "ada@lab.test", ("firstname", "Ada"), ("lastname", "Lovelace"))
            .AddPerson("4", "bruno", "bruno@lab.test", ("firstname", "Bruno"), ("lastname", "Silva"));
        var picture = source.AddFile(_picture);
        var page = source.AddFile(Encoding.UTF8.GetBytes("<script>alert(1)</script>"));
        var rules = source.AddFile("%PDF-1.4 rules"u8.ToArray());

        return source
            .Add(MoodleTables.CourseModules, "201", ("course", "20"), ("modulename", "forum"), ("name", "Questions"), ("visible", "1"))
            .Add(MoodleTables.Forums, "1", ("name", "Questions"), ("course", "20"), ("courseid", "20"), ("coursemoduleid", "201"), ("contextid", "301"), ("intro", string.Empty))
            .Add(MoodleTables.ForumDiscussions, "1", ("name", "Load limits"), ("userid", "3"), ("courseid", "20"), ("coursemoduleid", "201"))
            .Add(MoodleTables.ForumDiscussions, "2", ("name", "Elsewhere"), ("userid", "3"), ("courseid", "99"), ("coursemoduleid", "999"))
            .Add(MoodleTables.ForumPosts, "31", ("discussion", "1"), ("parent", "0"), ("userid", "3"), ("created", first), ("subject", "Load limits"), ("messageformat", "1"), ("message", "<p>How much? <img src=\"@@PLUGINFILE@@/sign.png\" onerror=\"alert(1)\"><script>alert(1)</script></p>"))
            .Add(MoodleTables.ForumPosts, "32", ("discussion", "1"), ("parent", "31"), ("userid", "4"), ("created", later), ("subject", "Re: Load limits"), ("messageformat", "1"), ("message", "<p>2.5 tonnes on two pallets</p>"))
            .Add(MoodleTables.ForumPosts, "33", ("discussion", "1"), ("parent", "32"), ("userid", "88"), ("created", later), ("subject", "Re: Load limits"), ("messageformat", "2"), ("message", "Thanks"))
            .Add(MoodleTables.GlossaryEntries, "5", ("concept", "Mast"), ("definition", "<p>It lifts</p>"), ("definitionformat", "1"), ("userid", "4"), ("timecreated", first), ("courseid", "20"), ("coursemoduleid", "202"))
            .Add(MoodleTables.WikiPages, "6", ("title", "Stacking"), ("cachedcontent", "<p>Stack low <img src=\"https://moodle.test/pluginfile.php/303/mod_wiki/attachments/8/sign.png\"></p>"), ("userid", "3"), ("subwikiid", "8"), ("timemodified", first), ("courseid", "20"), ("coursemoduleid", "203"))
            .Add(MoodleTables.DatabaseFields, "1", ("name", "Model"), ("type", "text"))
            .Add(MoodleTables.DatabaseFields, "2", ("name", "Fuel"), ("type", "checkbox"))
            .Add(MoodleTables.DatabaseRecords, "7", ("userid", "4"), ("timecreated", first), ("courseid", "20"), ("coursemoduleid", "204"))
            .Add(MoodleTables.DatabaseContents, "71", ("recordid", "7"), ("fieldid", "1"), ("content", "Toyota 8FG"))
            .Add(MoodleTables.DatabaseContents, "72", ("recordid", "7"), ("fieldid", "2"), ("content", "Gas##Electric"))
            .Add(MoodleTables.Books, "1", ("name", "Handbook"), ("courseid", "20"), ("coursemoduleid", "205"), ("contextid", "305"))
            .Add(MoodleTables.BookChapters, "52", ("bookid", "1"), ("pagenum", "2"), ("title", "After"), ("content", "<p>Park it</p>"), ("contentformat", "1"))
            .Add(MoodleTables.BookChapters, "51", ("bookid", "1"), ("pagenum", "1"), ("title", "Before"), ("content", "<p>Check it</p>"), ("contentformat", "1"))
            .Add(MoodleTables.Lessons, "1", ("name", "Ramps"), ("courseid", "20"), ("coursemoduleid", "206"), ("contextid", "306"))
            .Add(MoodleTables.LessonPages, "62", ("lessonid", "1"), ("prevpageid", "61"), ("nextpageid", "0"), ("title", "Two"), ("contents", "<p>Down</p>"), ("contentsformat", "1"))
            .Add(MoodleTables.LessonPages, "61", ("lessonid", "1"), ("prevpageid", "0"), ("nextpageid", "62"), ("title", "One"), ("contents", "<p>Up</p>"), ("contentsformat", "1"))
            .Add(MoodleTables.Folders, "1", ("name", "Papers"), ("courseid", "20"), ("coursemoduleid", "207"), ("contextid", "307"))
            .Add(MoodleTables.Comments, "9", ("commentarea", "glossary_entry"), ("itemid", "5"), ("userid", "3"), ("content", "And tilts"), ("format", "0"), ("timecreated", later))
            .Add(MoodleTables.Comments, "10", ("commentarea", "submission_comments"), ("itemid", "5"), ("userid", "3"), ("content", "Done?"), ("courseid", "20"))
            .Add(MoodleTables.Files, "1", File("mod_forum", "post", "31", "301", "sign.png", picture))
            .Add(MoodleTables.Files, "2", File("mod_forum", "attachment", "31", "301", "notes.html", page))
            .Add(MoodleTables.Files, "3", File("mod_wiki", "attachments", "8", "303", "sign.png", picture))
            .Add(MoodleTables.Files, "4", File("mod_wiki", "attachments", "8", "303", "unused.png", picture))
            .Add(MoodleTables.Files, "5", File("mod_folder", "content", "0", "307", "Rules.pdf", rules))
            .Add(MoodleTables.Files, "6", File("mod_data", "content", "71", "304", "lost.pdf", new string('0', 40)))
            .Add(MoodleTables.Files, "7", File("mod_folder", "content", "0", "307", ".", rules));
    }

    private static (string, string)[] File(string component, string area, string itemId, string contextId, string name, string hash)
        => [("component", component), ("filearea", area), ("itemid", itemId), ("contextid", contextId), ("filename", name), ("filepath", "/"), ("contenthash", hash)];

    private static string Seconds(DateTime utc)
        => new DateTimeOffset(utc).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);

    private static Task<IReadOnlyList<string>> CarryAsync(MoodleMoveSite site, StubRecordSource source, string kind, bool isDryRun = false, string runId = null, Dictionary<string, string> answers = null)
        => site.RunAsync(services => MoodleCarrying.CarryAsync(services, kind, source, answers ?? _keep, isDryRun, userId: site.AdminId, runId: runId));

    private static async Task<List<string>> CarryAllAsync(MoodleMoveSite site, StubRecordSource source, Dictionary<string, string> answers = null, bool isDryRun = false)
    {
        var lines = new List<string>();
        var runId = "all-" + Guid.NewGuid().ToString("N")[..8];

        foreach (var kind in _kinds)
        {
            lines.AddRange((await CarryAsync(site, source, kind, isDryRun, runId, answers)).Select(line => $"{kind} {line}"));
        }

        return lines;
    }

    private static Task<List<MoodleArchiveItem>> ListAsync(MoodleMoveSite site)
        => site.RunAsync(async services => (await services.GetRequiredService<ISession>().Query<MoodleArchiveItem>(collection: MoodleConstants.ArchiveCollectionName).ListAsync(TestContext.Current.CancellationToken)).ToList());

    private static Task<List<string>> CompareAsync(MoodleMoveSite site, StubRecordSource source)
        => site.RunAsync(async services =>
        {
            var lines = new List<string>();
            var context = new MoodleCarryContext(new ImportRun { ItemId = "compare", SourceSystem = source.SiteKey }, source.Reopen(), new MoodleAnswers(), services.GetRequiredService<IImportLedger>()) { IsComparison = true };

            foreach (var checker in services.GetServices<IMoodleRecordChecker>().Where(checker => _kinds.Contains(checker.Kind)))
            {
                var records = new List<MoodleRecord>();

                await foreach (var record in checker.ReadAsync(context, TestContext.Current.CancellationToken))
                {
                    records.Add(record);
                }

                var plans = await checker.PlanAsync(context, records, TestContext.Current.CancellationToken);
                lines.AddRange(plans.Select(plan => $"{checker.Kind} {plan.Record.Id} {plan.Outcome}"));
            }

            return lines;
        });

    private static async Task<string> GetAsync(HttpClient client, string address)
        => WebUtility.HtmlDecode(await client.GetStringAsync(address, TestContext.Current.CancellationToken));
}
