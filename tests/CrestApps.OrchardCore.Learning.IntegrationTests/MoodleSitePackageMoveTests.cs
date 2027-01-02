using CrestApps.OrchardCore.ContentTransfer;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle.Core;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Records;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Learning.IntegrationTests;

/// <summary>
/// The move of a whole Moodle site from the package the exporter wrote of it.
/// </summary>
public sealed class MoodleSitePackageMoveTests
{
    [Theory]
    [InlineData("4.1")]
    [InlineData("4.5")]
    [InlineData("5.3")]
    public async Task AWholeSite_ComesOverOnce_AndIsTheSameAsMoodle(string version)
    {
        // Arrange
        await using var site = await MoodleMoveSite.StartAsync("moodle-package", [".txt"]);
        var source = await site.AddPackageAsync(version);

        // Act
        var first = await site.MoveAsync(source, answerWith: Answer);
        var second = await site.MoveAsync(source);
        var found = await site.CompareAsync(source);

        // Assert
        Assert.DoesNotContain(first, entry => entry.Outcome is ImportOutcome.Failed or ImportOutcome.Conflict);
        Assert.Empty(MoodleMoveSite.Describe(second.Where(entry => entry.Outcome is ImportOutcome.Created or ImportOutcome.Updated or ImportOutcome.Failed)));
        Assert.Empty(MoodleMoveSite.Describe(found.Where(entry => entry.Outcome is ImportOutcome.Conflict or ImportOutcome.Failed)));
        Assert.Contains(first, entry => entry.SourceKind == MoodleTables.Courses && entry.Outcome == ImportOutcome.Created);

        // A package has what no course backup has: everybody of the site, and the categories without a course.
        Assert.Equal(
            await CountAsync(source, MoodleTables.Users),
            first.Count(entry => entry.SourceKind == MoodleTables.Users));

        // What was lent to the importer of courses is gone.
        Assert.Empty(await site.RunAsync(async services => await services.GetRequiredService<IContentTransferFileStore>()
            .GetDirectoryContentAsync(includeSubDirectories: true)
            .Where(entry => !entry.IsDirectory)
            .Select(entry => entry.Path)
            .ToListAsync()));

        Task<long> CountAsync(MoodleSource moved, string table)
            => site.RunAsync(async services =>
            {
                await using var records = (await services.GetRequiredService<MoodleSourceWorkspaces>().OpenAsync(moved, TestContext.Current.CancellationToken)).Source;

                return await records.CountAsync(table, TestContext.Current.CancellationToken);
            });
    }

    private static string Answer(string key)
        => key.StartsWith("activity:", StringComparison.Ordinal) ? "draft" : "merge";
}
