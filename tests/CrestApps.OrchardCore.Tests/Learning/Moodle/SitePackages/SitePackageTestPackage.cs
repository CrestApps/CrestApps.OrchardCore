using System.Security.Cryptography;
using System.Text;
using CrestApps.OrchardCore.Learning.Moodle.SitePackages;

namespace CrestApps.OrchardCore.Tests.Learning.Moodle.SitePackages;

/// <summary>
/// A small package written by hand, in a folder of its own.
/// </summary>
internal sealed class SitePackageTestPackage : IDisposable
{
    public const string Passphrase = "correct horse battery";

    private readonly TempFolder _parts = new();
    private readonly TempFolder _package = new();

    public SitePackageManifest Manifest { get; } = new()
    {
        PackageId = "moodle-test-0001",
        SnapshotUtc = new DateTime(2027, 1, 2, 3, 4, 5, DateTimeKind.Utc),
        Site = new SitePackageSite { IdentifierHash = "abc", WwwRoot = "https://moodle.test", Release = "4.5" },
    };

    public List<SitePackagePart> Parts { get; } = [];

    public SitePackageKey Key { get; set; }

    public string Folder => _package.Path;

    public SitePackageTestPackage AddPart(string name, byte[] content)
    {
        var path = Path.Combine(_parts.Path, Parts.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
        File.WriteAllBytes(path, content);
        Parts.Add(new SitePackagePart(name, path, content.Length));

        return this;
    }

    public SitePackageTestPackage AddTable(string table, params string[] rows)
    {
        Manifest.Tables[table] = new SitePackageTable { Rows = rows.Length, Counted = rows.Length };

        return AddPart(SitePackageFormat.GetRecordsPart(table), Encoding.UTF8.GetBytes(string.Concat(rows.Select(row => row + "\n"))));
    }

    // What doesn't compress, so the package has several volumes.
    public SitePackageTestPackage AddNoise(int size)
    {
        var content = new byte[size];
        new Random(5).NextBytes(content);
#pragma warning disable CA5350
        return AddPart(SitePackageFormat.GetFilePart(Convert.ToHexStringLower(SHA1.HashData(content))), content);
#pragma warning restore CA5350
    }

    public async Task<string> WriteAsync(Action<SitePackageVolume> completed = null)
    {
        await SitePackageWriter.WriteVolumesAsync(Manifest, Parts, Folder, SitePackageFormat.MinimumVolumeSize, Key, completed, TestContext.Current.CancellationToken);

        return await SitePackageWriter.WriteManifestAsync(Manifest, Folder, TestContext.Current.CancellationToken);
    }

    public string PathOf(int number)
        => Path.Combine(Folder, Manifest.Volumes[number].Name);

    public Stream Open(SitePackageVolume volume)
        => Path.Combine(Folder, volume.Name) is var path && File.Exists(path) ? File.OpenRead(path) : null;

    public void Dispose()
    {
        _parts.Dispose();
        _package.Dispose();
    }
}
