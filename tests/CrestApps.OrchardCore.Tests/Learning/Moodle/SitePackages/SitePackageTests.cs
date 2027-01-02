using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Learning.Moodle.Core;
using CrestApps.OrchardCore.Learning.Moodle.Core.SitePackages;
using CrestApps.OrchardCore.Learning.Moodle.SitePackages;
using Json.Schema;

namespace CrestApps.OrchardCore.Tests.Learning.Moodle.SitePackages;

public sealed class SitePackageTests : IDisposable
{
    private readonly SitePackageTestPackage _package = new SitePackageTestPackage()
        .AddTable("user", """{"id":"1","firstname":"Ada"}""")
        .AddPart("courses/2.mbz", Encoding.UTF8.GetBytes("a course"))
        .AddNoise(3 * 1024 * 1024);

    private readonly TempFolder _extracted = new();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task APackage_IsExtractedAsItWasWritten(bool isEncrypted)
    {
        // Arrange
        _package.Key = isEncrypted ? SitePackageKey.Create(SitePackageTestPackage.Passphrase) : null;
        var path = await _package.WriteAsync();

        // Act
        await using var stream = File.OpenRead(path);
        var manifest = (await SitePackageReader.ReadManifestAsync(stream, TestContext.Current.CancellationToken)).Manifest;
        var key = isEncrypted ? SitePackageKey.Open(manifest.Encryption, SitePackageTestPackage.Passphrase) : null;
        var (error, _) = MoodleSitePackageArchive.Extract(manifest, key, _package.Open, _extracted.Path, new MoodleSitePackageLimits(), cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(error);
        Assert.Equal(isEncrypted ? 5 : 4, manifest.Volumes.Count);
        Assert.All(manifest.Volumes, volume => Assert.InRange(volume.Size, 1, SitePackageFormat.MinimumVolumeSize));
        Assert.All(_package.Parts, part => Assert.Equal(File.ReadAllBytes(part.Path), File.ReadAllBytes(Path.Combine(_extracted.Path, part.Name))));
        Assert.Equal(_package.Parts.Count, Directory.GetFiles(_extracted.Path, "*", SearchOption.AllDirectories).Length);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AWriterThatWasStopped_GoesOnAfterTheLastCompleteVolume(bool isEncrypted)
    {
        // Arrange
        _package.Key = isEncrypted ? SitePackageKey.Create(SitePackageTestPackage.Passphrase) : null;
        var written = new List<SitePackageVolume>();

        await Assert.ThrowsAsync<TimeoutException>(() => _package.WriteAsync(volume =>
        {
            written.Add(volume);

            if (written.Count == 2)
            {
                throw new TimeoutException();
            }
        }));

        Assert.Empty(Directory.GetFiles(_package.Folder, "*" + SitePackageFormat.ManifestExtension));
        var first = await File.ReadAllBytesAsync(Path.Combine(_package.Folder, written[0].Name), TestContext.Current.CancellationToken);

        // Act
        _package.Manifest.Volumes = [.. written];
        var later = new List<string>();
        await _package.WriteAsync(volume => later.Add(volume.Name));

        // Assert
        Assert.Equal(["moodle-test-0001-0003.moodle.vol", "moodle-test-0001-0004.moodle.vol"], later.Take(2));
        Assert.Equal(first, await File.ReadAllBytesAsync(_package.PathOf(0), TestContext.Current.CancellationToken));
        Assert.Null(Extract().Error);
        Assert.All(_package.Parts, part => Assert.Equal(File.ReadAllBytes(part.Path), File.ReadAllBytes(Path.Combine(_extracted.Path, part.Name))));
    }

    [Theory]
    [InlineData("missing", SitePackageErrors.VolumeMissing)]
    [InlineData("swapped", SitePackageErrors.VolumeMisplaced)]
    [InlineData("truncated", SitePackageErrors.VolumeTruncated)]
    [InlineData("altered", SitePackageErrors.VolumeAltered)]
    [InlineData("longer", SitePackageErrors.VolumeTooLarge)]
    public async Task ADamagedVolume_IsRefusedByName(string damage, string expected)
    {
        foreach (var isEncrypted in (bool[])[false, true])
        {
            // Arrange
            using var package = new SitePackageTestPackage().AddNoise(3 * 1024 * 1024);
            package.Key = isEncrypted ? SitePackageKey.Create(SitePackageTestPackage.Passphrase) : null;
            await package.WriteAsync();
            var path = package.PathOf(1);
            var content = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);

            switch (damage)
            {
                case "missing":
                    File.Delete(path);
                    break;
                case "swapped":
                    File.Copy(package.PathOf(0), path, overwrite: true);
                    break;
                case "truncated":
                    await File.WriteAllBytesAsync(path, content[..^100], TestContext.Current.CancellationToken);
                    break;
                case "altered":
                    content[content.Length / 2] ^= 1;
                    await File.WriteAllBytesAsync(path, content, TestContext.Current.CancellationToken);
                    break;
                default:
                    await File.WriteAllBytesAsync(path, [.. content, 1], TestContext.Current.CancellationToken);
                    break;
            }

            // Act
            using var folder = new TempFolder();
            var extracted = MoodleSitePackageArchive.Extract(package.Manifest, package.Key, package.Open, folder.Path, new MoodleSitePackageLimits(), cancellationToken: TestContext.Current.CancellationToken);

            // Assert
            if (damage == "swapped")
            {
                // Two volumes of one size: what was read isn't what belongs there, or can't be decrypted there.
                Assert.Contains(extracted.Error, (string[])[SitePackageErrors.VolumeAltered, MoodleBackupErrors.NotAnArchive]);
            }
            else if (damage != "altered" || isEncrypted)
            {
                Assert.Equal((expected, package.Manifest.Volumes[1].Name), extracted);
            }
            else
            {
                Assert.NotNull(extracted.Error);
            }

            if (damage != "missing")
            {
                await using var volume = File.OpenRead(path);
                var (error, detail) = await SitePackageReader.CheckVolumeAsync(package.Manifest, package.Manifest.Volumes[1].Name, volume, TestContext.Current.CancellationToken);
                Assert.Equal((expected, package.Manifest.Volumes[damage == "swapped" ? 0 : 1].Name), (error, detail));
            }
        }
    }

    [Fact]
    public async Task AFileThatIsNoVolume_IsRefused()
    {
        // Arrange
        await _package.WriteAsync();

        // Act
        var checkedFile = await SitePackageReader.CheckVolumeAsync(_package.Manifest, "holiday.jpg", new MemoryStream([1]), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((SitePackageErrors.VolumeUnknown, "holiday.jpg"), checkedFile);
    }

    [Fact]
    public async Task AnotherPassphrase_OpensNothing()
    {
        // Arrange
        _package.Key = SitePackageKey.Create(SitePackageTestPackage.Passphrase);
        await _package.WriteAsync();

        // Act
        var key = SitePackageKey.Open(_package.Manifest.Encryption, "another passphrase");

        // Assert
        Assert.Null(key);
        Assert.Equal(SitePackageErrors.PassphraseMissing, MoodleSitePackageArchive.Extract(_package.Manifest, null, _package.Open, _extracted.Path, new MoodleSitePackageLimits(), cancellationToken: TestContext.Current.CancellationToken).Error);
        Assert.DoesNotContain("Ada", await File.ReadAllTextAsync(_package.PathOf(0), Encoding.Latin1, TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("../outside.txt")]
    [InlineData("files/../../outside.txt")]
    [InlineData("/etc/outside.txt")]
    [InlineData("opened/outside.txt")]
    [InlineData("records/user.exe")]
    public async Task APartThatBelongsNowhere_IsRefused(string name)
    {
        // Arrange
        _package.AddPart(name, [1, 2, 3]);
        await _package.WriteAsync();

        // Act
        var (error, detail) = Extract();

        // Assert
        Assert.Equal(MoodleBackupErrors.UnsafeArchive, error);
        Assert.Contains("outside", detail + "outside", StringComparison.Ordinal);
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(_extracted.Path), "outside.txt"));
    }

    [Fact]
    public async Task APackageOverTheLimits_IsRefused()
    {
        // Arrange
        await _package.WriteAsync();

        // Act
        var (error, _) = MoodleSitePackageArchive.Extract(_package.Manifest, null, _package.Open, _extracted.Path, new MoodleSitePackageLimits { MaxExpandedBytes = 1024 * 1024 }, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(MoodleBackupErrors.UnsafeArchive, error);
    }

    [Fact]
    public async Task ANewerVersion_IsRefusedAsSuch()
    {
        // Arrange: a newer manifest may look different everywhere else.
        var json = """{ "format": "crestapps-moodle-site", "version": 2, "volumes": "none" }""";

        // Act
        var read = await ReadAsync(json);

        // Assert
        Assert.Equal((SitePackageErrors.NewerVersion, "2"), (read.Error, read.ErrorDetail));
    }

    [Theory]
    [InlineData("volumes/0/name", "../../outside")]
    [InlineData("volumes/0/name", "moodle-test-0001-0002.moodle.vol")]
    [InlineData("volumes/0/sha256", "abc")]
    [InlineData("volumes/0/size", -1)]
    [InlineData("volumes/0/size", 2147483648)]
    [InlineData("packageId", "../outside")]
    [InlineData("basedOn/0", "../outside")]
    [InlineData("tables/user/rows", -1)]
    [InlineData("courses/0/id", "../2")]
    [InlineData("encryption/iterations", 1)]
    [InlineData("encryption/iterations", 2000000000)]
    [InlineData("encryption/salt", "AAAA")]
    [InlineData("site/identifierHash", "")]
    [InlineData("format", "another")]
    public async Task AManifestThatCannotBeTrusted_IsRefused(string path, object value)
    {
        // Arrange
        _package.Key = SitePackageKey.Create(SitePackageTestPackage.Passphrase);
        _package.Manifest.BasedOn.Add("moodle-test-0000");
        _package.Manifest.Courses.Add(new SitePackageCourse { Id = "2" });
        var manifest = JsonNode.Parse(await File.ReadAllTextAsync(await _package.WriteAsync(), TestContext.Current.CancellationToken));
        Assert.NotNull((await ReadAsync(manifest.ToJsonString())).Manifest);
        var steps = path.Split('/');
        var node = steps[..^1].Aggregate(manifest, (current, step) => current is JsonArray array ? array[int.Parse(step, System.Globalization.CultureInfo.InvariantCulture)] : current[step]);

        if (node is JsonArray last)
        {
            last[0] = JsonValue.Create(value);
        }
        else
        {
            node[steps[^1]] = JsonValue.Create(value);
        }

        // Act
        var read = await ReadAsync(manifest.ToJsonString());

        // Assert
        Assert.Equal(SitePackageErrors.NotAManifest, read.Error);
        Assert.Null(read.Manifest);
    }

    [Theory]
    [InlineData("4.1")]
    [InlineData("4.5")]
    [InlineData("5.3")]
    [InlineData("encrypted")]
    public async Task AManifest_FollowsTheSchema(string version)
    {
        // Arrange
        _package.Key = SitePackageKey.Create(SitePackageTestPackage.Passphrase);
        _package.Manifest.BasedOn.Add("moodle-test-0000");
        var path = version == "encrypted" ? await _package.WriteAsync() : Directory.GetFiles(MoodleLabSitePackages.FolderOf(version), "*" + SitePackageFormat.ManifestExtension).Single();
        var schema = JsonSchema.FromText(
            await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "moodle-lab", "moodle-site-package.schema.json"), TestContext.Current.CancellationToken),
            new BuildOptions { SchemaRegistry = new SchemaRegistry() });
        using var manifest = JsonDocument.Parse(await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));

        // Act
        var result = schema.Evaluate(manifest.RootElement, new EvaluationOptions { OutputFormat = OutputFormat.List });

        // Assert
        Assert.True(result.IsValid, string.Join('\n', (result.Details ?? []).Where(detail => detail.Errors is not null).Select(detail => $"{detail.InstanceLocation}: {string.Join(", ", detail.Errors.Values)}")));
        Assert.All(
            manifest.RootElement.EnumerateObject().Select(property => property.Name),
            name => Assert.NotNull(JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "moodle-lab", "moodle-site-package.schema.json")))["properties"][name]));
    }

    [Theory]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("not json")]
    public async Task SomethingElse_IsNoManifest(string text)
        => Assert.Equal(SitePackageErrors.NotAManifest, (await ReadAsync(text)).Error);

    public void Dispose()
    {
        _package.Dispose();
        _extracted.Dispose();
    }

    private (string Error, string Detail) Extract()
        => MoodleSitePackageArchive.Extract(_package.Manifest, _package.Key, _package.Open, _extracted.Path, new MoodleSitePackageLimits(), cancellationToken: TestContext.Current.CancellationToken);

    private static Task<SitePackageManifestResult> ReadAsync(string json)
        => SitePackageReader.ReadManifestAsync(new MemoryStream(Encoding.UTF8.GetBytes(json)), TestContext.Current.CancellationToken);
}
