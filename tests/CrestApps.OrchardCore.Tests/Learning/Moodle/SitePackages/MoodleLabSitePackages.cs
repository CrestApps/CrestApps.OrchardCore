using CrestApps.OrchardCore.Learning.Moodle.Core;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.Core.SitePackages;
using CrestApps.OrchardCore.Learning.Moodle.SitePackages;

namespace CrestApps.OrchardCore.Tests.Learning.Moodle.SitePackages;

/// <summary>
/// The packages the exporter made of the real Moodle sites of the test lab (see <c>tests/moodle-lab</c>).
/// </summary>
internal static class MoodleLabSitePackages
{
    /// <summary>
    /// Gets the folder with the package of a version.
    /// </summary>
    public static string FolderOf(string version)
        => Path.Combine(AppContext.BaseDirectory, "moodle-lab", "site-packages", version);

    /// <summary>
    /// Extracts a package and opens it.
    /// </summary>
    public static async Task<(SitePackageManifest Manifest, IMoodleRecordSource Source)> OpenAsync(string version, string folder)
    {
        await using var stream = File.OpenRead(Directory.GetFiles(FolderOf(version), "*" + SitePackageFormat.ManifestExtension).Single());
        var manifest = (await SitePackageReader.ReadManifestAsync(stream, TestContext.Current.CancellationToken)).Manifest;

        Assert.Equal(default, MoodleSitePackageArchive.Extract(manifest, null, volume => File.OpenRead(Path.Combine(FolderOf(version), volume.Name)), folder, new MoodleSitePackageLimits(), cancellationToken: TestContext.Current.CancellationToken));

        var opened = MoodleSitePackageRecordSource.Open(manifest, folder, [], new MoodleBackupLimits());
        Assert.Null(opened.Error);

        return (manifest, opened.Source);
    }
}
