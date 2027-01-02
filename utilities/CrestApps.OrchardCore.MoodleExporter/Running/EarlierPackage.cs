using CrestApps.OrchardCore.Learning.Moodle.SitePackages;
using CrestApps.OrchardCore.MoodleExporter.Configuration;

namespace CrestApps.OrchardCore.MoodleExporter.Running;

/// <summary>
/// The files an earlier package has, so a later one leaves them out.
/// </summary>
internal sealed class EarlierPackage
{
    /// <summary>
    /// The end of the name of the list of files that stays beside a package.
    /// </summary>
    public const string ListExtension = ".files.txt";

    /// <summary>
    /// Gets the packages, the newest first.
    /// </summary>
    public IReadOnlyList<string> PackageIds { get; private init; } = [];

    /// <summary>
    /// Gets the hashes of the files they have together.
    /// </summary>
    public IReadOnlySet<string> Files { get; private init; } = new HashSet<string>();

    /// <summary>
    /// Reads the earlier package.
    /// </summary>
    /// <param name="options">The options.</param>
    /// <param name="site">The Moodle that is exported.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The package. It is empty when there is none.</returns>
    public static async Task<EarlierPackage> ReadAsync(ExporterOptions options, MoodleSite site, CancellationToken cancellationToken)
    {
        if (options.After is not { } path)
        {
            return new EarlierPackage();
        }

        if (!File.Exists(path))
        {
            throw new ExporterException($"There is no {path}. Give the {SitePackageFormat.ManifestExtension} file of the earlier package with --after.");
        }

        await using var stream = File.OpenRead(path);
        var read = await SitePackageReader.ReadManifestAsync(stream, cancellationToken);

        if (read.Manifest is not { } manifest)
        {
            throw new ExporterException($"{path} isn't the {SitePackageFormat.ManifestExtension} file of a package.");
        }

        if (manifest.Site.IdentifierHash != site.IdentifierHash)
        {
            throw new ExporterException($"{path} is the package of another Moodle ({manifest.Site.WwwRoot}).");
        }

        var list = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path)), manifest.PackageId + ListExtension);

        return File.Exists(list)
            ? new EarlierPackage { PackageIds = [manifest.PackageId, .. manifest.BasedOn], Files = (await File.ReadAllLinesAsync(list, cancellationToken)).ToHashSet(StringComparer.Ordinal) }
            : throw new ExporterException($"There is no {list}. It was written beside the earlier package and says which files that one has.");
    }
}
