using CrestApps.Core.Data.YesSql;
using CrestApps.Core.Data.YesSql.Services;
using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.Tests.Utilities;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using YesSql;
using YesSql.Provider.Sqlite;
using CoreKeyedHasher = CrestApps.Core.Security.IKeyedHasher;

namespace CrestApps.OrchardCore.Tests.Core.Security;

/// <summary>
/// A tenant keeps the key of the keyed hashes in its database. When the Data Protection keys that protected it are lost,
/// the tenant makes a new key, as CrestApps.Core does, so hashing keeps working: the AI chat hashes a visitor's address
/// when it starts every session and in its rate limits, so a hasher that failed instead would stop every new chat.
/// </summary>
public sealed class TenantKeyedHashKeyStoreTests : IAsyncLifetime
{
    private const string Purpose = "Tests.RemoteAddress";
    private const string Address = "203.0.113.5";

    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"keyed-hash-{Guid.NewGuid():N}.db");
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

    [Fact]
    public async Task AKeyThatCantBeDecrypted_IsReplaced_AndHashingKeepsWorking()
    {
        // Arrange: the tenant makes its key, keeps it in the database and hashes an address.
        var cancellationToken = TestContext.Current.CancellationToken;
        string hash;

        await using (var services = BuildServices(new EphemeralDataProtectionProvider()))
        {
            var hasher = services.GetRequiredService<CoreKeyedHasher>();
            await hasher.EnsureKeyAsync(cancellationToken);
            hash = hasher.Hash(Purpose, Address);
        }

        var storedKey = await ReadStoredKeyAsync();

        // Act: the Data Protection keys that protected the key are lost.
        var newDataProtection = new EphemeralDataProtectionProvider();
        string newHash;

        await using (var services = BuildServices(newDataProtection))
        {
            var hasher = services.GetRequiredService<CoreKeyedHasher>();
            await hasher.EnsureKeyAsync(cancellationToken);
            newHash = hasher.Hash(Purpose, Address);
        }

        // Assert: hashing still works, with a new key kept in the database; only the old hash no longer matches.
        Assert.False(string.IsNullOrEmpty(newHash));
        Assert.NotEqual(hash, newHash);

        var replacedKey = await ReadStoredKeyAsync();
        Assert.False(string.IsNullOrEmpty(replacedKey));
        Assert.NotEqual(storedKey, replacedKey);

        await using (var services = BuildServices(newDataProtection))
        {
            Assert.Equal(newHash, services.GetRequiredService<CoreKeyedHasher>().Hash(Purpose, Address));
        }
    }

    [Fact]
    public async Task ATenantWithNoKey_MakesOne_AndKeepsIt()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var dataProtection = new EphemeralDataProtectionProvider();

        // Act
        string first;
        string second;

        await using (var services = BuildServices(dataProtection))
        {
            first = services.GetRequiredService<CoreKeyedHasher>().Hash(Purpose, Address);
        }

        await using (var services = BuildServices(dataProtection))
        {
            await services.GetRequiredService<CoreKeyedHasher>().EnsureKeyAsync(cancellationToken);
            second = services.GetRequiredService<CoreKeyedHasher>().Hash(Purpose, Address);
        }

        // Assert
        Assert.False(string.IsNullOrEmpty(await ReadStoredKeyAsync()));
        Assert.Equal(first, second);
    }

    private ServiceProvider BuildServices(IDataProtectionProvider dataProtection)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(_store);
        services.AddOptions<YesSqlStoreOptions>();
        services.AddTenantRemoteAddressProtector();
        services.AddSingleton(dataProtection);

        return services.BuildServiceProvider();
    }

    private Task<string> ReadStoredKeyAsync()
        => new YesSqlKeyedHashKeyStore(_store, Options.Create(new YesSqlStoreOptions())).GetProtectedKeyAsync(TestContext.Current.CancellationToken);
}
