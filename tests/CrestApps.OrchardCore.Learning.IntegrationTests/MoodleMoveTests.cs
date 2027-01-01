using CrestApps.OrchardCore.ContentTransfer;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Core.Indexes;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Tests.Learning.Moodle;
using CrestApps.OrchardCore.Tests.Learning.Moodle.Moves;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using YesSql;

namespace CrestApps.OrchardCore.Learning.IntegrationTests;

/// <summary>
/// Whole Moodle sites of the lab moved to a running site.
/// </summary>
public sealed class MoodleMoveTests
{
    [Fact]
    public async Task ASite_ComesOverAndASecondRunChangesNothing()
    {
        // Arrange
        await using var site = await MoodleMoveSite.StartAsync("moodle-move");
        var source = await site.AddSourceAsync("4.5", "FORK-1", "FIRE");

        // Two accounts of the lab share an email address and its courses have a glossary, which only a person can decide on.
        var unanswered = await site.GetUnansweredAsync(source);
        Assert.Equal(["activity:glossary", "people:email"], unanswered.Select(key => string.Join(':', key.Split(':').Take(2))).Order(StringComparer.Ordinal));
        await site.AnswerAsync(source, unanswered.ToDictionary(key => key, key => key == "activity:glossary" ? "leave" : "merge"));

        // Act
        var dry = await site.MoveAsync(source, isDryRun: true);
        var first = await site.MoveAsync(source);
        var second = await site.MoveAsync(source);

        // Assert: a dry run tells what the run does, and nothing is done twice.
        Assert.Equal(MoodleMoveSite.Describe(first), MoodleMoveSite.Describe(dry));
        Assert.DoesNotContain(second, entry => entry.Outcome is ImportOutcome.Created or ImportOutcome.Updated or ImportOutcome.Failed);
        Assert.Equal(first.Select(Key).Order(StringComparer.Ordinal), second.Select(Key).Order(StringComparer.Ordinal));

        // Every activity has an outcome, and only the two kinds without an item here stay behind.
        var activities = first.Where(entry => entry.SourceKind == MoodleTables.CourseModules).ToList();
        Assert.Equal(14, activities.Count);
        Assert.Equal(2, activities.Count(entry => entry.Outcome == ImportOutcome.NotCarried));

        // Learners see the courses in their categories, and what Moodle hides is a draft.
        var (category, course, items) = await FindCourseAsync(site, "FORK-1");
        Assert.Equal("Vehicles", category);
        Assert.True(course.Published);
        Assert.Equal(["Hidden page"], items.Where(item => !item.Published).Select(item => item.DisplayText));
        Assert.Equal(12, items.Count + 2);

        foreach (var line in MoodleMoveSite.Describe(first, MoodleTables.Enrolments, MoodleTables.CourseModuleCompletions, MoodleTables.CourseCompletions)) { TestContext.Current.TestOutputHelper.WriteLine(line); }
        foreach (var line in await site.DescribeLearnersAsync()) { TestContext.Current.TestOutputHelper.WriteLine(line); }
    }

    [Fact]
    public async Task ABrokenBackupCostsOnlyItself_AndACourseImportedByHandIsAdopted()
    {
        // Arrange: one course is here already, as somebody brought it with Bulk Import.
        await using var site = await MoodleMoveSite.StartAsync("moodle-adopt");
        var source = await site.AddSourceAsync("4.5", "ALL", "FIRE", "SUB");
        var files = source.Files.ToDictionary(file => file.Course.ShortName, file => file.StoredPath, StringComparer.Ordinal);
        var byHand = await site.RunAsync(services => services.GetRequiredService<IContentTransferImporter>().ImportAsync(
            new ContentTransferImportRequest { ImportId = "by-hand", ContentType = LearningConstants.ContentTypes.Course, StoredFileName = files["FIRE"], UserId = site.AdminId },
            TestContext.Current.CancellationToken));
        Assert.True(byHand.IsCompleted, byHand.Error);
        var (_, adopted, _) = await FindCourseAsync(site, "FIRE");

        await site.RunAsync(async services =>
        {
            using var broken = new MemoryStream("This is no backup any more."u8.ToArray());

            return await services.GetRequiredService<IContentTransferFileStore>().CreateFileFromStreamAsync(files["ALL"], broken, overwrite: true);
        });

        // Act
        var outcomes = await site.MoveAsync(source, answerWith: key => key.StartsWith("activity:", StringComparison.Ordinal) ? "draft" : "merge");

        // Assert
        var courses = outcomes.Where(entry => entry.SourceKind == MoodleTables.Courses).ToDictionary(entry => entry.Label, StringComparer.Ordinal);
        Assert.Equal(ImportOutcome.Matched, courses["Fire safety"].Outcome);
        Assert.Equal(adopted.ContentItemId, courses["Fire safety"].Target.Id);
        Assert.Equal(ImportOutcome.Failed, courses["Every activity"].Outcome);
        Assert.Equal(ImportOutcome.Created, courses.Values.Single(entry => entry.Label is not ("Fire safety" or "Every activity")).Outcome);

        // The adopted course is as it was left, down to its version.
        var (_, after, _) = await FindCourseAsync(site, "FIRE");
        Assert.Equal(adopted.ContentItemVersionId, after.ContentItemVersionId);

        // The bank and the subsections are part of the course, which the report says for each.
        Assert.Contains(outcomes, entry => entry.SourceKind == MoodleTables.CourseModules && entry.Reason?.Code == MoodleReasons.PartOfCourse);
    }

    [Fact]
    public async Task CategoriesWithOneName_StayApart()
    {
        // Arrange
        await using var site = await MoodleMoveSite.StartAsync("moodle-categories");
        var source = new StubRecordSource()
            .Add(MoodleTables.CourseCategories, "4", ("name", "Vehicles"), ("parent", "2"))
            .Add(MoodleTables.CourseCategories, "5", ("name", "Vehicles"), ("parent", "3"))
            .Add(MoodleTables.CourseCategories, "6", ("name", "Vehicles"), ("parent", "3"))
            .Add(MoodleTables.CourseCategories, "2", ("name", "Office"), ("parent", "0"))
            .Add(MoodleTables.CourseCategories, "3", ("name", "Safety"), ("parent", "0"));

        // Every category has a scope of its own, as in a run.
        var dry = await site.RunAsync(services => MoodleCarrying.CarryAsync(services, MoodleTables.CourseCategories, source, isDryRun: true));
        var order = dry.Select(outcome => outcome.Split(':')[0]).ToList();
        async Task<List<string>> CarryAsync()
        {
            var outcomes = new List<string>();

            foreach (var id in order)
            {
                outcomes.AddRange(await site.RunAsync(services => MoodleCarrying.CarryAsync(services, MoodleTables.CourseCategories, source, only: [id])));
            }

            return outcomes;
        }

        // Act
        var first = await CarryAsync();
        var second = await CarryAsync();

        source.Add(MoodleTables.CourseCategories, "5", ("name", "Trucks"), ("parent", "3"));
        var renamed = await CarryAsync();

        // Assert
        Assert.Equal(["2:Created", "3:Created", "4:Created", "5:Created", "6:Created"], first.Order(StringComparer.Ordinal));
        Assert.Equal(first, dry);
        Assert.All(second, outcome => Assert.EndsWith(":Unchanged", outcome, StringComparison.Ordinal));
        Assert.Contains("5:Updated", renamed);

        var paths = await site.RunAsync(async services =>
        {
            var tree = await services.GetRequiredService<CourseCategoryService>().GetTreeAsync();

            return tree.Nodes.Select(node => tree.GetPathText(node.Id)).Order(StringComparer.Ordinal).ToList();
        });
        Assert.Equal(5, paths.Count);
        Assert.Contains(paths, path => path.StartsWith("Safety", StringComparison.Ordinal) && path.EndsWith("Trucks", StringComparison.Ordinal));
        Assert.Contains(paths, path => path.StartsWith("Office", StringComparison.Ordinal) && path.EndsWith("Vehicles", StringComparison.Ordinal));
    }

    private static string Key(ImportLedgerEntry entry)
        => $"{entry.SourceKind} {entry.SourceId}";

    private static async Task<(string Category, ContentItem Course, List<ContentItem> Items)> FindCourseAsync(MoodleMoveSite site, string shortName)
    {
        var source = (await MoodleLabBackups.ReadAsync("4.5", shortName)).CourseSource;

        return await site.RunAsync(async services =>
        {
            var session = services.GetRequiredService<ISession>();
            var found = await session.QueryIndex<LearningSourceIndex>(index => index.SourceIdentifier == source && index.ContentType == LearningConstants.ContentTypes.Course).FirstOrDefaultAsync();
            var contents = services.GetRequiredService<IContentManager>();
            var course = await contents.GetAsync(found.ContentItemId, VersionOptions.Latest);
            var categories = services.GetRequiredService<CourseCategoryService>();
            var tree = await categories.GetTreeAsync();
            var categoryId = await categories.GetCategoryIdsAsync(course) is [var first, ..] ? first : null;
            var items = await contents.GetAsync(course.Get<CourseOutlinePart>(nameof(CourseOutlinePart)).Sections.SelectMany(section => section.Items).Select(item => item.ContentItemId), VersionOptions.Latest);

            return (categoryId is null ? null : tree.Find(categoryId)?.Name, course, items.ToList());
        });
    }
}
