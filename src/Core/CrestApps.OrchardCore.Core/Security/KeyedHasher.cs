using System.Security.Cryptography;
using System.Text;
using CrestApps.OrchardCore.SensitiveData;
using Microsoft.AspNetCore.DataProtection;
using OrchardCore.Locking.Distributed;
using YesSql;

namespace CrestApps.OrchardCore.Core.Security;

/// <summary>
/// The <see cref="IKeyedHasher"/>: an HMAC-SHA256 of the purpose and the value with a random 256-bit key made once per
/// tenant and kept protected by the tenant's data protection keys, so a database backup alone can't undo the hashes.
/// </summary>
/// <remarks>
/// The key is read and saved through the scope's own session, in its unit of work: a second session would be a second
/// writer, which SQLite refuses while the scope's session holds its write transaction. A key made on first use is
/// committed with the work that first used it, so a hash is never kept without its key. Modules make it in their
/// migration (<see cref="IKeyedHasher.EnsureKeyAsync"/>), so it is rarely made in a request.
/// </remarks>
public sealed class KeyedHasher : IKeyedHasher
{
    /// <summary>The data protection purpose of the key.</summary>
    public const string KeyPurpose = "CrestApps.OrchardCore.KeyedHashKey";

    private const string LockKey = "CrestApps:KeyedHashKey";

    private readonly ISession _session;
    private readonly IDataProtectionProvider _dataProtection;
    private readonly IDistributedLock _locks;
    private byte[] _key;

    /// <summary>
    /// Initializes a new instance of the <see cref="KeyedHasher"/> class.
    /// </summary>
    /// <param name="session">The scope's session, which reads and saves the key in the scope's unit of work.</param>
    /// <param name="dataProtection">The data protection provider that protects the key.</param>
    /// <param name="locks">The distributed lock, so the key is made once.</param>
    public KeyedHasher(ISession session, IDataProtectionProvider dataProtection, IDistributedLock locks)
    {
        _session = session;
        _dataProtection = dataProtection;
        _locks = locks;
    }

    /// <inheritdoc />
    public async Task<string> HashAsync(string purpose, string value, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(purpose);

        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        var key = await GetKeyAsync(cancellationToken);

        return Convert.ToHexString(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(purpose + "\n" + value)));
    }

    /// <inheritdoc />
    public async Task EnsureKeyAsync(CancellationToken cancellationToken = default)
        => await GetKeyAsync(cancellationToken);

    private async Task<byte[]> GetKeyAsync(CancellationToken cancellationToken)
    {
        if (_key is not null)
        {
            return _key;
        }

        var protector = _dataProtection.CreateProtector(KeyPurpose);

        // Read first without the lock: once the key is made, every later read is just this.
        if (await ReadAsync(cancellationToken) is { ProtectedKey.Length: > 0 } ready)
        {
            return _key = Convert.FromBase64String(protector.Unprotect(ready.ProtectedKey));
        }

        var (locker, locked) = await _locks.TryAcquireLockAsync(LockKey, TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(1));

        if (!locked)
        {
            throw new TimeoutException("The tenant's hash key is being made: try again in a moment.");
        }

        await using (locker)
        {
            var stored = await ReadAsync(cancellationToken);

            if (stored is { ProtectedKey.Length: > 0 })
            {
                return _key = Convert.FromBase64String(protector.Unprotect(stored.ProtectedKey));
            }

            var key = RandomNumberGenerator.GetBytes(32);

            stored ??= new KeyedHashKeys();
            stored.ProtectedKey = protector.Protect(Convert.ToBase64String(key));

            await _session.SaveAsync(stored, checkConcurrency: false, cancellationToken: cancellationToken);
            await _session.FlushAsync(cancellationToken);

            return _key = key;
        }
    }

    private Task<KeyedHashKeys> ReadAsync(CancellationToken cancellationToken)
        => _session.Query<KeyedHashKeys>().FirstOrDefaultAsync(cancellationToken);
}

/// <summary>
/// The tenant's key of the keyed hashes (<see cref="KeyedHasher"/>).
/// </summary>
public sealed class KeyedHashKeys
{
    /// <summary>
    /// Gets or sets the key, protected by the tenant's data protection keys.
    /// </summary>
    public string ProtectedKey { get; set; }
}
