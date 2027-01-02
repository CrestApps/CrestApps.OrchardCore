using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle;
using CrestApps.OrchardCore.Learning.Moodle.Core;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.SitePackages;
using CrestApps.OrchardCore.Tests.Learning.Moodle.SitePackages;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Learning.Moodle.Moves;

/// <summary>
/// Getting the package of a whole Moodle site in: by upload, from the folder of the server, and out again on its day.
/// </summary>
public sealed class MoodlePackageServiceTests
{
    private const string User = """{"id":"5","username":"sam","firstname":"Sam Secret"}""";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task APackage_ComesInVolumeByVolume_AndIsStoredEncrypted()
    {
        // Arrange
        await using var harness = await MoodleMoveHarness.CreateAsync();
        using var package = new SitePackageTestPackage().AddTable("user", User).AddNoise(1_500_000);
        await package.WriteAsync();

        // Act: in no order, and with a page that asks in between.
        var added = await AddAsync(harness, package);
        var again = await AddAsync(harness, package);
        await AddVolumeAsync(harness, added.Source.ItemId, package, 1);
        var incomplete = await harness.StartAsync(added.Source.ItemId, isDryRun: true);
        var last = await AddVolumeAsync(harness, added.Source.ItemId, package, 0);
        var twice = await AddVolumeAsync(harness, added.Source.ItemId, package, 0);

        // Assert
        Assert.Equal(2, package.Manifest.Volumes.Count);
        Assert.Equal(added.Source.ItemId, again.Source.ItemId);
        Assert.Equal(MoodleRunErrors.EmptySource, incomplete.Error);
        Assert.True(last.Succeeded, last.Error);
        Assert.True(twice.Succeeded, twice.Error);
        Assert.Equal(["5"], await ReadAsync(harness, added.Source.ItemId, MoodleTables.Users));
        Assert.Equal("https://moodle.test", last.Source.Title);

        // The manifest and two volumes, and nothing of them as it came.
        var stored = Directory.GetFiles(Path.Combine(harness.Folder, "stored"));
        Assert.Equal(3, stored.Length);
        Assert.All(stored, file => Assert.Equal(-1, File.ReadAllBytes(file).AsSpan().IndexOf("moodle.test"u8)));
        Assert.All(stored, file => Assert.Equal(-1, File.ReadAllBytes(file).AsSpan().IndexOf(File.ReadAllBytes(package.PathOf(0)).AsSpan(0, 64))));
    }

    [Fact]
    public async Task TwoPeopleWhoUploadOneVolume_StoreItOnce()
    {
        // Arrange
        await using var harness = await MoodleMoveHarness.CreateAsync();
        using var package = new SitePackageTestPackage().AddTable("user", User);
        await package.WriteAsync();
        var source = (await AddAsync(harness, package)).Source;

        // Act
        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => AddVolumeAsync(harness, source.ItemId, package, 0)));

        // Assert
        Assert.All(results, result => Assert.True(result.Succeeded, result.Error));
        Assert.Equal(2, Directory.GetFiles(Path.Combine(harness.Folder, "stored")).Length);
        Assert.Equal(["5"], await ReadAsync(harness, source.ItemId, MoodleTables.Users));
    }

    [Fact]
    public async Task AVolume_IsRefusedByName_WhenItIsNotWholeOrNotOfThePackage()
    {
        // Arrange
        await using var harness = await MoodleMoveHarness.CreateAsync();
        using var package = new SitePackageTestPackage().AddTable("user", User).AddNoise(1_500_000);
        await package.WriteAsync();
        var id = (await AddAsync(harness, package)).Source.ItemId;
        var name = package.Manifest.Volumes[0].Name;
        var content = await File.ReadAllBytesAsync(package.PathOf(0), Token);
        Task<MoodleSourceResult> SendAsync(string volume, byte[] bytes)
            => harness.RunAsync(services => services.GetRequiredService<IMoodlePackageService>().AddVolumeAsync(id, package.Manifest.PackageId, volume, new MemoryStream(bytes), Token));

        // Act
        var cut = await SendAsync(name, content[..^1]);
        var swapped = await SendAsync(package.Manifest.Volumes[1].Name, content);
        var foreign = await SendAsync("notes.txt", content);
        content[1000] ^= 1;
        var altered = await SendAsync(name, content);

        // Assert
        Assert.Equal((SitePackageErrors.VolumeTruncated, name), (cut.Error, cut.ErrorDetail));
        Assert.Equal((SitePackageErrors.VolumeMisplaced, name), (swapped.Error, swapped.ErrorDetail));
        Assert.Equal(SitePackageErrors.VolumeUnknown, foreign.Error);
        Assert.Equal(SitePackageErrors.VolumeAltered, altered.Error);
        Assert.Single(Directory.GetFiles(Path.Combine(harness.Folder, "stored")));
    }

    [Fact]
    public async Task APackage_IsNotMixedWithAnotherSiteOrWithCourseBackups()
    {
        // Arrange
        await using var harness = await MoodleMoveHarness.CreateAsync();
        using var first = new SitePackageTestPackage().AddTable("user", User);
        using var other = new SitePackageTestPackage().AddTable("user", User);
        other.Manifest.PackageId = "moodle-test-0002";
        other.Manifest.Site.IdentifierHash = "def";
        await first.WriteAsync();
        await other.WriteAsync();
        var courses = await harness.AddSourceAsync("FIRE");

        // Act
        var amongCourses = await AddAsync(harness, first, courses);
        var source = (await AddAsync(harness, first)).Source;
        var elsewhere = await AddAsync(harness, other, source.ItemId);
        var ofItsOwn = await AddAsync(harness, other);
        var course = await harness.AddFileAsync(source.ItemId, MoodleLabBackups.PathOf("4.5", "FIRE"));
        var noManifest = await harness.RunAsync(services => services.GetRequiredService<IMoodlePackageService>().AddAsync(null, new MemoryStream("{}"u8.ToArray()), "admin", Token));
        var moves = await harness.RunAsync(services => services.GetRequiredService<IMoodleSourceStore>().PageNewestAsync(0, 10, Token));

        // Assert: what was refused left no move behind.
        Assert.Equal(MoodleSourceErrors.HasBackups, amongCourses.Error);
        Assert.Equal(MoodleBackupErrors.SeveralSites, elsewhere.Error);
        Assert.NotEqual(source.ItemId, ofItsOwn.Source.ItemId);
        Assert.Equal(MoodleSourceErrors.HasPackages, course.Error);
        Assert.Equal(SitePackageErrors.NotAManifest, noManifest.Error);
        Assert.Equal(3, moves.Count);
    }

    [Fact]
    public async Task AnEncryptedPackage_NeedsItsPassphrase_WhichIsKeptProtected()
    {
        // Arrange
        await using var harness = await MoodleMoveHarness.CreateAsync();
        using var package = new SitePackageTestPackage { Key = SitePackageKey.Create(SitePackageTestPackage.Passphrase) }.AddTable("user", User);
        await package.WriteAsync();
        var id = (await AddAsync(harness, package)).Source.ItemId;
        await AddVolumeAsync(harness, id, package, 0);
        Task<MoodleSourceResult> GiveAsync(string passphrase)
            => harness.RunAsync(services => services.GetRequiredService<IMoodlePackageService>().SetPassphraseAsync(id, package.Manifest.PackageId, passphrase, Token));

        // Act
        var wrong = await GiveAsync("something else");
        var withoutIt = await harness.StartAsync(id, isDryRun: true);
        var right = await GiveAsync(SitePackageTestPackage.Passphrase);

        // Assert
        Assert.Equal(SitePackageErrors.PassphraseWrong, wrong.Error);
        Assert.Equal(MoodleRunErrors.EmptySource, withoutIt.Error);
        Assert.True(right.Succeeded, right.Error);
        Assert.DoesNotContain(SitePackageTestPackage.Passphrase, right.Package.ProtectedPassphrase, StringComparison.Ordinal);
        Assert.Equal(["5"], await ReadAsync(harness, id, MoodleTables.Users));
    }

    [Fact]
    public async Task ALaterPackage_ReadsTheFilesOfTheEarlierOne_WhichStaysAsLongAsItIsNeeded()
    {
        // Arrange
        await using var harness = await MoodleMoveHarness.CreateAsync();
        using var first = new SitePackageTestPackage().AddTable("user", User).AddNoise(2_000);
        using var later = new SitePackageTestPackage().AddTable("user", User, """{"id":"6","username":"kim"}""");
        later.Manifest.PackageId = "moodle-test-0002";
        later.Manifest.SnapshotUtc = later.Manifest.SnapshotUtc.AddDays(7);
        later.Manifest.BasedOn.Add(first.Manifest.PackageId);
        await first.WriteAsync();
        await later.WriteAsync();

        // Act
        var tooEarly = await AddAsync(harness, later);
        var id = (await AddAsync(harness, first)).Source.ItemId;
        await AddVolumeAsync(harness, id, first, 0);
        var added = await AddAsync(harness, later);
        var people = await ReadAsync(harness, id, MoodleTables.Users);
        await AddVolumeAsync(harness, id, later, 0);
        var peopleLater = await ReadAsync(harness, id, MoodleTables.Users);
        var file = first.Parts[^1].Name.Split('/')[^1];
        var size = await harness.RunAsync(async services =>
        {
            await using var records = (await OpenAsync(services, id)).Source;
            await using var content = await records.OpenFileAsync(file, Token);

            return content?.Length;
        });
        var needed = await RemoveAsync(harness, id, first);
        await RemoveAsync(harness, id, later);
        var removed = await RemoveAsync(harness, id, first);

        // Assert
        Assert.Equal((SitePackageErrors.EarlierPackageMissing, first.Manifest.PackageId), (tooEarly.Error, tooEarly.ErrorDetail));
        Assert.Equal(id, added.Source.ItemId);
        Assert.Equal(["5"], people);
        Assert.Equal(["5", "6"], peopleLater);
        Assert.Equal(2_000, size);
        Assert.Equal(MoodleSourceErrors.PackageNeeded, needed.Error);
        Assert.True(removed.Succeeded, removed.Error);
        Assert.Empty(Directory.GetFiles(Path.Combine(harness.Folder, "stored")));
    }

    [Fact]
    public async Task Uploads_AreDeletedOnTheirDay_WhichARunPutsOff()
    {
        // Arrange
        await using var harness = await MoodleMoveHarness.CreateAsync();
        using var package = new SitePackageTestPackage().AddTable("user", User);
        await package.WriteAsync();
        var id = (await AddAsync(harness, package)).Source.ItemId;
        await AddVolumeAsync(harness, id, package, 0);
        var courses = await harness.AddSourceAsync("FIRE");
        Task<int> CleanAsync() => harness.RunAsync(services => services.GetRequiredService<MoodleSourceCleaner>().DeleteDueAsync(Token));

        // Act
        harness.Clock.UtcNow = harness.Clock.UtcNow.AddDays(29);
        var early = await CleanAsync();
        Assert.True((await harness.StartAsync(id, isDryRun: true)).Succeeded);
        await harness.WorkAsync();
        harness.Clock.UtcNow = harness.Clock.UtcNow.AddDays(2);
        var onlyCourses = await CleanAsync();
        var used = await FindAsync(harness, id);
        var deletion = await harness.RunAsync(services => services.GetRequiredService<MoodleSourceCleaner>().GetDeletionTimeAsync(used, Token));
        harness.Clock.UtcNow = deletion.Value;
        var rest = await CleanAsync();

        // Assert: the move itself stays, with what was done.
        Assert.Equal((0, 1, 1), (early, onlyCourses, rest));
        Assert.NotEmpty(used.Packages);
        Assert.Empty((await FindAsync(harness, courses)).Files);
        var source = await FindAsync(harness, id);
        Assert.Empty(source.Packages);
        Assert.Equal(deletion, source.FilesDeletedUtc);
        Assert.NotNull(source.SiteKey);
        Assert.Empty(Directory.GetFiles(Path.Combine(harness.Folder, "stored")));
        Assert.Single((await harness.RunAsync(services => services.GetRequiredService<IImportRunStore>().PageByImporterAsync(MoodleConstants.Importer, 0, 10, Token))).Items);

        // The same site goes on in the same move.
        Assert.Equal(id, (await AddAsync(harness, package)).Source.ItemId);
    }

    [Fact]
    public async Task APackageOnTheServer_IsReadInPlace_FromTheFolderOfTheSiteAlone()
    {
        // Arrange
        using var folder = new TempFolder();
        using var mine = new SitePackageTestPackage().AddTable("user", User);
        using var theirs = new SitePackageTestPackage().AddTable("user", User);
        theirs.Manifest.PackageId = "moodle-test-0002";
        await mine.WriteAsync();
        await theirs.WriteAsync();
        Directory.Move(mine.Folder, Path.Combine(folder.Path, "Default"));
        Directory.Move(theirs.Folder, Path.Combine(folder.Path, "Other"));
        await using var harness = await MoodleMoveHarness.CreateAsync(options: options => options.PackageFolder = folder.Path);

        // Act
        var found = await harness.RunAsync(services => services.GetRequiredService<MoodleServerPackages>().ListAsync(Token));
        var ofAnother = await UseAsync(theirs.Manifest.PackageId);
        var added = await UseAsync(mine.Manifest.PackageId);
        var people = await ReadAsync(harness, added.Source.ItemId, MoodleTables.Users);
        var removed = await RemoveAsync(harness, added.Source.ItemId, mine);

        // Assert
        Assert.Equal([mine.Manifest.PackageId], found.Select(manifest => manifest.PackageId));
        Assert.Equal(MoodleSourceErrors.NotFound, ofAnother.Error);
        Assert.Equal(["5"], people);
        Assert.True(removed.Succeeded, removed.Error);
        Assert.Equal(2, Directory.GetFiles(Path.Combine(folder.Path, "Default")).Length);

        Task<MoodleSourceResult> UseAsync(string packageId)
            => harness.RunAsync(services => services.GetRequiredService<IMoodlePackageService>().AddFromServerAsync(null, packageId, "admin", Token));
    }

    private static Task<MoodleSourceResult> AddAsync(MoodleMoveHarness harness, SitePackageTestPackage package, string sourceId = null)
        => harness.RunAsync(services => services.GetRequiredService<IMoodlePackageService>().AddAsync(sourceId, new MemoryStream(package.Manifest.ToJson()), "admin", Token));

    private static Task<MoodleSourceResult> AddVolumeAsync(MoodleMoveHarness harness, string sourceId, SitePackageTestPackage package, int number)
        => harness.RunAsync(async services =>
        {
            await using var volume = File.OpenRead(package.PathOf(number));

            return await services.GetRequiredService<IMoodlePackageService>().AddVolumeAsync(sourceId, package.Manifest.PackageId, package.Manifest.Volumes[number].Name, volume, Token);
        });

    private static Task<MoodleSourceResult> RemoveAsync(MoodleMoveHarness harness, string sourceId, SitePackageTestPackage package)
        => harness.RunAsync(services => services.GetRequiredService<IMoodlePackageService>().RemoveAsync(sourceId, package.Manifest.PackageId, Token));

    private static Task<MoodleSource> FindAsync(MoodleMoveHarness harness, string sourceId)
        => harness.RunAsync(async services => await services.GetRequiredService<IMoodleSourceStore>().FindByIdAsync(sourceId, Token));

    private static async Task<MoodleRecordSourceResult> OpenAsync(IServiceProvider services, string sourceId)
    {
        var opened = await services.GetRequiredService<MoodleSourceWorkspaces>().OpenAsync(await services.GetRequiredService<IMoodleSourceStore>().FindByIdAsync(sourceId, Token), Token);

        Assert.Null(opened.Error);

        return opened;
    }

    private static Task<List<string>> ReadAsync(MoodleMoveHarness harness, string sourceId, string table)
        => harness.RunAsync(async services =>
        {
            await using var records = (await OpenAsync(services, sourceId)).Source;

            return await records.ReadAsync(table, Token).Select(row => row.Id).ToListAsync(Token);
        });
}
