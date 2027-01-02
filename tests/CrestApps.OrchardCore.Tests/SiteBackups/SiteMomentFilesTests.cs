using CrestApps.OrchardCore.SiteBackups.Core.Services;
using CrestApps.OrchardCore.SiteBackups.Models;

namespace CrestApps.OrchardCore.Tests.SiteBackups;

/// <summary>
/// A site restored to a moment between two backups gets each file as it was then, as well as anything tells it.
/// </summary>
public sealed class SiteMomentFilesTests : IDisposable
{
    private static readonly DateTime _moment = new(2027, 1, 20, 12, 0, 0, DateTimeKind.Utc);

    private readonly string _folder = Directory.CreateTempSubdirectory("ca-files-").FullName;

    public void Dispose()
        => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void EachFile_IsTheNewestThatIsNotFromAfterTheMoment()
    {
        // Arrange
        var before = Manifest(("kept", -48), ("replaced-after", -48), ("replaced-before", -48), ("deleted", -48));
        var after = Manifest(("kept", -48), ("replaced-after", 2), ("replaced-before", -1), ("added-before", -2), ("added-after", 3));
        var live = new[] { Live("kept", -48), Live("replaced-before", -1), Live("only-here", -3), Live("new", 5) };

        // Act
        var (stored, current) = SiteMomentFiles.Choose(before, after, live, _moment);

        // Assert
        Assert.Equal(
            [("added-before", -2d), ("deleted", -48d), ("kept", -48d), ("replaced-after", -48d), ("replaced-before", -1d)],
            stored.Select(file => (file.Path, (file.ModifiedUtc - _moment).TotalHours)).Order());
        Assert.Equal(["only-here"], current.Select(file => file.Path));
    }

    [Fact]
    public void WithoutABackupBefore_TheSitesOwnFilesAreUsed()
    {
        // Act
        var (stored, current) = SiteMomentFiles.Choose(before: null, after: null, [Live("old", -5), Live("new", 1)], _moment);

        // Assert
        Assert.Empty(stored);
        Assert.Equal(["old"], current.Select(file => file.Path));
    }

    private static SiteBackupManifest Manifest(params (string Path, int Hours)[] files)
        => new() { Files = [.. files.Select(file => new SiteBackupFile { Path = file.Path, ModifiedUtc = _moment.AddHours(file.Hours) })] };

    private (string Path, FileInfo File) Live(string path, int hours)
    {
        var file = Path.Combine(_folder, path);
        File.WriteAllText(file, path);
        File.SetLastWriteTimeUtc(file, _moment.AddHours(hours));

        return (path, new FileInfo(file));
    }
}
