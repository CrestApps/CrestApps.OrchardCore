using CrestApps.OrchardCore.Learning.Moodle.Core;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Tests.Learning.Moodle.SitePackages;

namespace CrestApps.OrchardCore.Tests.Learning.Moodle;

/// <summary>
/// What counts as a change of a course, on two packages of one Moodle site with a week of work between them.
/// </summary>
public sealed class MoodleContentHashTests
{
    [Fact]
    public async Task AWeekLater_OnlyWhatAnAuthorChanged_HasAnotherHash()
    {
        // Arrange
        using var earlier = new TempFolder();
        using var later = new TempFolder();

        // Act
        var before = await HashAsync("5.3", earlier.Path);
        var after = await HashAsync("5.3-week", later.Path);

        // Assert
        Assert.Equal(
            [
                "- FORK-1/url Maker's manual",
                "+ FORK-1/page New this week",
                "~ FORK-1",
                "~ FORK-1/page Before you drive",
                "~ FORK-1/quiz Forklift quiz",
            ],
            before.Keys.Except(after.Keys).Select(key => "- " + key)
                .Concat(after.Keys.Except(before.Keys).Select(key => "+ " + key))
                .Concat(before.Where(pair => after.TryGetValue(pair.Key, out var hash) && hash != pair.Value).Select(pair => "~ " + pair.Key).Order(StringComparer.Ordinal)));
    }

    [Fact]
    public void AnActivity_KeepsItsHash_WhenOnlyPeoplesRecordsAreNew()
    {
        // Arrange
        var backup = new MoodleBackup();
        var activity = new MoodleActivity { ModuleId = "5", ModuleName = "choice" };
        activity.Records["option"] = [new Dictionary<string, string> { ["id"] = "1", ["text"] = "Monday" }];
        var before = MoodleContentHash.OfActivity(backup, activity);

        // Act
        activity.Records["answer"] = [new Dictionary<string, string> { ["id"] = "7", ["userid"] = "3", ["optionid"] = "1" }];
        activity.Files.Add(new MoodleFile { Component = "mod_choice", FileArea = "attachment", ItemId = "7", ContentHash = "aa" });

        // Assert
        Assert.Equal(before, MoodleContentHash.OfActivity(backup, activity));

        activity.Records["option"][0]["text"] = "Tuesday";
        Assert.NotEqual(before, MoodleContentHash.OfActivity(backup, activity));
    }

    private static async Task<Dictionary<string, string>> HashAsync(string version, string folder)
    {
        var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
        await using var source = (await MoodleLabSitePackages.OpenAsync(version, folder)).Source;

        await foreach (var course in source.ReadAsync(MoodleTables.Courses, TestContext.Current.CancellationToken))
        {
            if ((await source.ReadCourseAsync(course.Id, TestContext.Current.CancellationToken)).Backup is not { } backup)
            {
                continue;
            }

            hashes[backup.Course.ShortName] = MoodleContentHash.OfCourse(backup);

            foreach (var activity in backup.Activities)
            {
                hashes[$"{backup.Course.ShortName}/{activity.ModuleName} {activity.Name}"] = MoodleContentHash.OfActivity(backup, activity);
            }
        }

        return hashes;
    }
}
