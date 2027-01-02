using System.Security.Cryptography;
using System.Text;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.BackgroundWork;
using CrestApps.OrchardCore.DncRegistry;
using CrestApps.OrchardCore.DncRegistry.RegistryFiles.Indexes;
using CrestApps.OrchardCore.DncRegistry.RegistryFiles.Migrations;
using CrestApps.OrchardCore.DncRegistry.RegistryFiles.Models;
using CrestApps.OrchardCore.DncRegistry.RegistryFiles.Services;
using CrestApps.OrchardCore.DncRegistry.Services;
using CrestApps.OrchardCore.PhoneNumbers;
using CrestApps.OrchardCore.PhoneNumbers.Core.Services;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Tests.Utilities;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.FileStorage.FileSystem;
using OrchardCore.Locking;
using OrchardCore.Modules;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Modules.DncRegistry;

/// <summary>
/// The site's copy of a national registry, from the files to the answer about one number.
/// </summary>
public sealed class RegistryFilesTests : IAsyncLifetime
{
    private const string Listed = "+13055550101";
    private const string Other = "+13055550102";

    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"registry-files-{Guid.NewGuid():N}");
    private readonly LocalLock _lock = new(NullLogger<LocalLock>.Instance);
    private readonly Mock<IClock> _clock = new();
    private readonly Mock<IKeyedHasher> _hasher = new();
    private LocalDncFileStore _files;
    private IStore _store;
    private DateTime _nowUtc = new(2026, 11, 10, 17, 0, 0, DateTimeKind.Utc);

    private string DatabasePath => Path.Combine(_folder, "test.db");

    /// <inheritdoc/>
    public async ValueTask InitializeAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        Directory.CreateDirectory(_folder);
        _clock.SetupGet(clock => clock.UtcNow).Returns(() => _nowUtc);
        _hasher.Setup(hasher => hasher.Hash(It.IsAny<string>(), It.IsAny<string>())).Returns((string purpose, string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(purpose + value))));
        _files = new LocalDncFileStore(new FileSystemStore(Path.Combine(_folder, "files"), NullLogger<FileSystemStore>.Instance));
        _store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={DatabasePath};Pooling=False"));
        await _store.InitializeAsync(cancellationToken);
        await _store.InitializeCollectionAsync(DncRegistryConstants.CollectionName);
        _store.RegisterIndexes([new RegistryFileIndexProvider(), new RegistryCopyIndexProvider()], DncRegistryConstants.CollectionName);

        await using var session = _store.CreateSession();
        var transaction = await session.BeginTransactionAsync(cancellationToken);
        await new RegistryFileMigrations { SchemaBuilder = new SchemaBuilder(_store.Configuration, transaction) }.CreateAsync();
        await transaction.CommitAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
    {
        TemporarySqliteDatabase.DisposeAndDelete(_store, DatabasePath);
        Directory.Delete(_folder, recursive: true);

        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task AFullFile_ThenItsChanges_GiveTheNewestAnswer_WithItsDay()
    {
        // Arrange
        var full = await UploadAsync("Number\n305,5550101\n305,5550103\n", new(2026, 10, 1));
        var changes = await UploadAsync("305,5550101,2026-10-20,D\n305,5550102,2026-10-21,A\n", new(2026, 11, 1), RegistryFileKind.Changes);

        // Act
        await ProcessAsync();

        // Assert
        Assert.Equal([RegistryFileStatus.Loaded, RegistryFileStatus.Loaded], await StatusesAsync(full, changes));
        var removed = await CheckAsync(Listed);
        var added = await CheckAsync(Other);
        Assert.Equal(DoNotCallListState.NotListed, removed.State);
        Assert.Equal(DoNotCallListState.Listed, added.State);
        Assert.Equal(new DateTime(2026, 11, 1), added.AsOfUtc);
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(_folder, "files")));
    }

    [Theory]
    [InlineData("305,5550101,2026-11-01,D\n", RegistryFileKind.Changes, "2026-10-01", null, RegistryFileProblem.OutOfOrder)]
    [InlineData("305,5550102\n", RegistryFileKind.Full, "2026-09-30", null, RegistryFileProblem.OutOfOrder)]
    [InlineData("305,5550101,2026-11-01,D\n305,55501", RegistryFileKind.Changes, "2026-11-01", null, RegistryFileProblem.UnreadableLine)]
    [InlineData("305,5550102\n", RegistryFileKind.Full, "2026-11-01", 2L, RegistryFileProblem.WrongCount)]
    [InlineData("Number\n", RegistryFileKind.Full, "2026-11-01", null, RegistryFileProblem.Empty)]
    public async Task AFileThatCantBeUsed_ChangesNothing(string text, RegistryFileKind kind, string day, long? expected, RegistryFileProblem problem)
    {
        // Arrange
        await UploadAsync("305,5550101\n", new(2026, 10, 1));
        await ProcessAsync();
        var id = await UploadAsync(text, DateOnly.Parse(day, System.Globalization.CultureInfo.InvariantCulture), kind, expected);

        // Act
        await ProcessAsync();

        // Assert
        var file = await GetAsync(id);
        Assert.Equal((RegistryFileStatus.Refused, problem), (file.Status, file.Problem));
        var answer = await CheckAsync(Listed);
        Assert.Equal((DoNotCallListState.Listed, new DateTime(2026, 10, 1)), (answer.State, answer.AsOfUtc));
    }

    [Fact]
    public async Task ChangesWithoutAFullFile_AreRefused()
    {
        // Arrange
        var id = await UploadAsync("305,5550101,2026-10-20,A\n", new(2026, 11, 1), RegistryFileKind.Changes);

        // Act
        await ProcessAsync();

        // Assert
        Assert.Equal(RegistryFileProblem.NoFullFile, (await GetAsync(id)).Problem);
        Assert.Equal(DoNotCallListState.NotSetUp, (await CheckAsync(Listed)).State);
    }

    [Fact]
    public async Task ANumberTheCopyCantKnow_GetsNoCleanAnswer()
    {
        // Arrange
        await UploadAsync("305,5550101\n", new(2026, 10, 10));
        await ProcessAsync();

        // Act
        var otherAreaCode = await CheckAsync("+12125550101");
        var beforeItIsOld = await ScreenAsync(Other);
        _nowUtc = _nowUtc.AddDays(1);

        // Assert
        Assert.Equal(DoNotCallListState.NotCovered, otherAreaCode.State);
        Assert.Empty(beforeItIsOld);
        await Assert.ThrowsAsync<DoNotCallScreeningException>(() => ScreenAsync(Other));
        await Assert.ThrowsAsync<DoNotCallScreeningException>(() => ScreenAsync("+12125550101"));
        Assert.Empty(await ScreenAsync("+14165550101"));
    }

    [Fact]
    public async Task ANewFullFile_ReplacesTheCopy_AndLeavesNoRowOfTheOldOne()
    {
        // Arrange
        var numbers = string.Concat(Enumerable.Range(0, 2_500).Select(index => $"305,555{index:0000}\n"));
        await UploadAsync(numbers, new(2026, 10, 1));
        await ProcessAsync();

        // Act
        await UploadAsync("305,5550102\n", new(2026, 11, 1));
        await ProcessAsync();

        // Assert
        Assert.Equal(DoNotCallListState.NotListed, (await CheckAsync(Listed)).State);
        Assert.Equal(DoNotCallListState.Listed, (await CheckAsync(Other)).State);
        await using var connection = _store.Configuration.ConnectionFactory.CreateConnection();
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT COUNT(*) FROM {RegistryNumberTable.Name}";
        Assert.Equal(1L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    private async Task<string> UploadAsync(string text, DateOnly day, RegistryFileKind kind = RegistryFileKind.Full, long? expected = null)
        => await UseAsync(async manager =>
        {
            _nowUtc = _nowUtc.AddTicks(1);
            await using var content = new MemoryStream(Encoding.UTF8.GetBytes(text));

            return (await manager.AddAsync(new RegistryFile { Country = "US", Kind = kind, DownloadedOn = day, ExpectedRecords = expected }, content)).ItemId;
        });

    private Task<int> ProcessAsync()
        => UseAsync(manager => manager.ProcessAsync(TestContext.Current.CancellationToken));

    private async Task<RegistryFile> GetAsync(string id)
        => (await UseAsync(manager => manager.PageAsync(0, 50))).Files.Single(file => file.ItemId == id);

    private async Task<RegistryFileStatus[]> StatusesAsync(params string[] ids)
        => [(await GetAsync(ids[0])).Status, (await GetAsync(ids[1])).Status];

    private Task<DoNotCallListAnswer> CheckAsync(string number)
        => UseAsync(manager => CreateRegistry(manager).CheckAsync(PhoneNumber.FromE164(number), TestContext.Current.CancellationToken));

    private Task<HashSet<PhoneNumber>> ScreenAsync(string number)
        => UseAsync(manager => CreateRegistry(manager).GetRegisteredNumbersAsync([PhoneNumber.FromE164(number)], TestContext.Current.CancellationToken));

    private UsaRegistryFilesRegistry CreateRegistry(IRegistryFileManager manager)
        => new(manager, new RegistryNumberTable(_store, _hasher.Object), new DefaultPhoneNumberService(), _clock.Object, new PassThroughStringLocalizer<RegistryFilesRegistry>());

    private async Task<T> UseAsync<T>(Func<IRegistryFileManager, Task<T>> use)
    {
        await using var session = _store.CreateSession();
        var manager = new DefaultRegistryFileManager(
            session,
            new RegistryNumberTable(_store, _hasher.Object),
            _files,
            _lock,
            Options.Create(new BackgroundWorkPacingOptions()),
            _clock.Object,
            NullLogger<DefaultRegistryFileManager>.Instance);
        var result = await use(manager);
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);

        return result;
    }
}
