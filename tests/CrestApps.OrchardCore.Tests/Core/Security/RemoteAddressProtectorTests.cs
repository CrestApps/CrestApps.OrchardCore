using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.SensitiveData;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Utilities;
using Microsoft.AspNetCore.DataProtection;
using YesSql;
using YesSql.Provider.Sqlite;

namespace CrestApps.OrchardCore.Tests.Core.Security;

/// <summary>
/// The shared keeping of request addresses: each of the four ways, an IPv4 address mapped to IPv6 kept as IPv4, a hash
/// that matches only its own address and purpose, and a conversion that never invents an address a hash can't give back.
/// On a real SQLite store, the tenant's random hash key is made once and found again by a later unit of work.
/// </summary>
public sealed class RemoteAddressProtectorTests : IAsyncLifetime
{
    private const string Purpose = "Tests.Evidence";

    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"remote-addresses-{Guid.NewGuid():N}.db");
    private readonly EphemeralDataProtectionProvider _dataProtection = new();
    private IStore _store;

    public async ValueTask InitializeAsync()
    {
        _store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={_databasePath};Pooling=False"));

        await _store.InitializeAsync(TestContext.Current.CancellationToken);
    }

    public ValueTask DisposeAsync()
    {
        TemporarySqliteDatabase.DisposeAndDelete(_store, _databasePath);

        return ValueTask.CompletedTask;
    }

    [Theory]
    [InlineData(RemoteAddressStorageMode.PlainText)]
    [InlineData(RemoteAddressStorageMode.Encrypted)]
    [InlineData(RemoteAddressStorageMode.Hashed)]
    public async Task EveryWay_MatchesTheAddressItKept_AndNoOther(RemoteAddressStorageMode mode)
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var session = _store.CreateSession();
        var protector = Protector(session);

        // Act
        var stored = await protector.StoreAsync(Purpose, " ::ffff:203.0.113.5 ", mode, cancellationToken);
        await session.SaveChangesAsync(cancellationToken);

        // Assert
        Assert.Equal(mode, stored.Mode);
        Assert.True(await protector.MatchesAsync(Purpose, stored, "203.0.113.5", cancellationToken));
        Assert.False(await protector.MatchesAsync(Purpose, stored, "203.0.113.6", cancellationToken));
        Assert.Equal(mode == RemoteAddressStorageMode.PlainText, stored.Value == "203.0.113.5");
        Assert.Equal(mode == RemoteAddressStorageMode.Hashed ? null : "203.0.113.5", protector.Reveal(Purpose, stored));
    }

    [Fact]
    public async Task Disabled_KeepsNothing()
    {
        await using var session = _store.CreateSession();

        Assert.Null(await Protector(session).StoreAsync(Purpose, "203.0.113.5", RemoteAddressStorageMode.Disabled, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task AHash_IsOfItsPurpose_AndTheKeyIsFoundAgainByALaterUnitOfWork()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        StoredRemoteAddress stored;

        await using (var first = _store.CreateSession())
        {
            stored = await Protector(first).StoreAsync(Purpose, "203.0.113.5", RemoteAddressStorageMode.Hashed, cancellationToken);
            await first.SaveChangesAsync(cancellationToken);
        }

        // Act
        await using var later = _store.CreateSession();
        var protector = Protector(later);

        // Assert
        Assert.True(await protector.MatchesAsync(Purpose, stored, "203.0.113.5", cancellationToken));
        Assert.False(await protector.MatchesAsync("Tests.Other", stored, "203.0.113.5", cancellationToken));
    }

    [Fact]
    public async Task Convert_KeepsARevealableAddressAnyWay_AndAHashStaysAHash()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var session = _store.CreateSession();
        var protector = Protector(session);
        var plain = await protector.StoreAsync(Purpose, "198.51.100.7", RemoteAddressStorageMode.PlainText, cancellationToken);
        var hashed = await protector.StoreAsync(Purpose, "198.51.100.7", RemoteAddressStorageMode.Hashed, cancellationToken);

        // Act
        var encrypted = await protector.ConvertAsync(Purpose, plain, RemoteAddressStorageMode.Encrypted, cancellationToken);
        var hashedAgain = await protector.ConvertAsync(Purpose, encrypted, RemoteAddressStorageMode.Hashed, cancellationToken);
        var stillHashed = await protector.ConvertAsync(Purpose, hashed, RemoteAddressStorageMode.PlainText, cancellationToken);
        var none = await protector.ConvertAsync(Purpose, hashed, RemoteAddressStorageMode.Disabled, cancellationToken);

        // Assert
        Assert.Equal("198.51.100.7", protector.Reveal(Purpose, encrypted));
        Assert.Equal(hashed.Value, hashedAgain.Value);
        Assert.Same(hashed, stillHashed);
        Assert.Null(none);
    }

    private RemoteAddressProtector Protector(ISession session)
        => new(new KeyedHasher(session, _dataProtection, new KeyedDistributedLock()), new DataProtectionSensitiveValueProtector(_dataProtection));
}
