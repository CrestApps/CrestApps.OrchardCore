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
/// The key of the keyed hashes backs lasting data, such as consent hashes and a one-time coupon's idempotency key, so a
/// tenant keeps it in its database and never replaces it: while the data protection keys that protected it are missing,
/// hashing fails, and once they are back the same key, and the same hashes, come back.
/// </summary>
public sealed class FailClosedKeyedHashKeyStoreTests : IAsyncLifetime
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
    public async Task AKeyThatCantBeDecrypted_IsKept_AndHashingFailsUntilTheDataProtectionKeysAreBack()
    {
        // Arrange: the tenant makes its key, keeps it in the database and hashes an address.
        var cancellationToken = TestContext.Current.CancellationToken;
        var dataProtection = new EphemeralDataProtectionProvider();
        string hash;

        await using (var services = BuildServices(dataProtection))
        {
            var hasher = services.GetRequiredService<CoreKeyedHasher>();
            await hasher.EnsureKeyAsync(cancellationToken);
            hash = hasher.Hash(Purpose, Address);
        }

        var storedKey = await ReadStoredKeyAsync();

        // Act: the data protection keys that protected the key are lost.
        await using (var services = BuildServices(new EphemeralDataProtectionProvider()))
        {
            var hasher = services.GetRequiredService<CoreKeyedHasher>();

            // Assert: hashing fails instead of starting over with a new key.
            await Assert.ThrowsAsync<InvalidOperationException>(() => hasher.EnsureKeyAsync(cancellationToken));
            Assert.Throws<InvalidOperationException>(() => hasher.Hash(Purpose, Address));
        }

        // Assert: the key was kept, so once the data protection keys are back, the same hash comes back.
        Assert.Equal(storedKey, await ReadStoredKeyAsync());

        await using (var services = BuildServices(dataProtection))
        {
            Assert.Equal(hash, services.GetRequiredService<CoreKeyedHasher>().Hash(Purpose, Address));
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
