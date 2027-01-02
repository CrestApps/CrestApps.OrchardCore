using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Users.LegacyPasswords;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Modules;
using OrchardCore.Users.Models;
using YesSql;

namespace CrestApps.OrchardCore.Users.Core.LegacyPasswords;

/// <summary>
/// The default <see cref="ILegacyPasswordService"/>. It keeps the hash on the user and nowhere else, so whatever replaces
/// or removes the password also removes the hash.
/// </summary>
public sealed class LegacyPasswordService : ILegacyPasswordService
{
    private const string Purpose = "CrestApps.OrchardCore.Users.LegacyPasswords.v1";

    // A hash of a longer text costs much more, and no system these hashes come from takes one. A pepper comes on top.
    private const int MaximumPasswordBytes = 1024;

    private const int PageSize = 100;

    private readonly IEnumerable<ILegacyPasswordVerifier> _verifiers;
    private readonly IDataProtectionProvider _dataProtectionProvider;
    private readonly IClock _clock;
    private readonly IStore _store;
    private readonly LegacyPasswordOptions _options;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="LegacyPasswordService"/> class.
    /// </summary>
    /// <param name="verifiers">The known formats.</param>
    /// <param name="dataProtectionProvider">The data protection provider of the site.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="store">The store of the users.</param>
    /// <param name="options">The options.</param>
    /// <param name="logger">The logger.</param>
    public LegacyPasswordService(
        IEnumerable<ILegacyPasswordVerifier> verifiers,
        IDataProtectionProvider dataProtectionProvider,
        IClock clock,
        IStore store,
        IOptions<LegacyPasswordOptions> options,
        ILogger<LegacyPasswordService> logger)
    {
        ArgumentNullException.ThrowIfNull(options);

        _verifiers = verifiers;
        _dataProtectionProvider = dataProtectionProvider;
        _clock = clock;
        _store = store;
        _options = options.Value;
        _logger = logger;
    }

    /// <inheritdoc/>
    public bool CanCarry(string hash)
        => _verifiers.Any(verifier => verifier.CanVerify(hash));

    /// <inheritdoc/>
    public string Carry(string userId, string hash, IReadOnlyCollection<string> peppers = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(userId);

        if (!CanCarry(hash))
        {
            // The hash itself is never written anywhere.
            throw new ArgumentException("The format of the hash is not known.", nameof(hash));
        }

        var secret = JsonSerializer.Serialize(new LegacyPasswordSecret
        {
            UserId = userId,
            Hash = hash,
            Peppers = Clean(peppers),
        });

        return LegacyPasswordHash.Write(_clock.UtcNow + _options.Lifetime, _dataProtectionProvider.ProtectSetting(Purpose, secret));
    }

    /// <inheritdoc/>
    public bool IsCarried(string passwordHash)
        => LegacyPasswordHash.IsMarked(passwordHash);

    /// <inheritdoc/>
    public bool Keeps(string userId, string passwordHash, string hash, IReadOnlyCollection<string> peppers = null)
        => LegacyPasswordHash.TryRead(passwordHash, out _, out var protectedText) &&
            Read(protectedText) is { } secret &&
            secret.UserId == userId &&
            secret.Hash == hash &&
            secret.Peppers.AsSpan().SequenceEqual(Clean(peppers));

    /// <inheritdoc/>
    public async Task<int> CountAsync(CancellationToken cancellationToken = default)
    {
        await using var session = _store.CreateSession();

        return await session.Query<User, LegacyPasswordIndex>().CountAsync(cancellationToken);
    }

    /// <summary>
    /// Checks a password against what a user kept of another system.
    /// </summary>
    /// <param name="userId">The user.</param>
    /// <param name="passwordHash">The password hash of the user, which <see cref="IsCarried"/> knows.</param>
    /// <param name="password">The password.</param>
    /// <returns><see langword="true"/> when it is the one of the other system, and not too much time has passed.</returns>
    public bool Verify(string userId, string passwordHash, string password)
    {
        if (string.IsNullOrEmpty(userId) ||
            string.IsNullOrEmpty(password) ||
            Encoding.UTF8.GetByteCount(password) > MaximumPasswordBytes ||
            !LegacyPasswordHash.TryRead(passwordHash, out var expiresUtc, out var protectedText) ||
            expiresUtc <= _clock.UtcNow ||
            Read(protectedText) is not { } secret ||
            secret.UserId != userId ||
            _verifiers.FirstOrDefault(verifier => verifier.CanVerify(secret.Hash)) is not { } verifier)
        {
            return false;
        }

        // A system that began to use a pepper still has hashes without one.
        return (secret.Peppers ?? []).Prepend(string.Empty).Any(pepper => verifier.Verify(secret.Hash, password + pepper));
    }

    /// <summary>
    /// Deletes the hashes nobody used in time. Nothing else of the users changes, and nobody is signed out.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many users have no password now.</returns>
    public async Task<int> ClearExpiredAsync(CancellationToken cancellationToken = default)
    {
        var cleared = 0;
        var now = _clock.UtcNow;

        while (!cancellationToken.IsCancellationRequested)
        {
            // Each page has a session of its own, so a person who signs in meanwhile only stops that page.
            await using var session = _store.CreateSession();

            var users = (await session
                .Query<User, LegacyPasswordIndex>(index => index.ExpiresUtc <= now)
                .OrderBy(index => index.Id)
                .Take(PageSize)
                .ListAsync(cancellationToken))
                .ToList();

            if (users.Count == 0)
            {
                break;
            }

            foreach (var user in users)
            {
                user.PasswordHash = null;

                await session.SaveAsync(user, checkConcurrency: true, cancellationToken: cancellationToken);
            }

            try
            {
                await session.SaveChangesAsync(cancellationToken);
            }
            catch (ConcurrencyException)
            {
                // Somebody saved one of these users meanwhile. They wait for the next day.
                break;
            }

            cleared += users.Count;
        }

        return cleared;
    }

    private static string[] Clean(IReadOnlyCollection<string> peppers)
        => peppers?.Where(pepper => !string.IsNullOrEmpty(pepper)).Distinct(StringComparer.Ordinal).ToArray() is { Length: > 0 } cleaned ? cleaned : null;

    private LegacyPasswordSecret Read(string protectedText)
    {
        try
        {
            return JsonSerializer.Deserialize<LegacyPasswordSecret>(_dataProtectionProvider.UnprotectSetting(Purpose, protectedText));
        }
        catch (Exception exception) when (exception is CryptographicException or JsonException)
        {
            // Such as a user that a recipe brought from a site with other keys. The person sets a new password.
            _logger.LogWarning("A password of another system could not be read with the keys of this site.");

            return null;
        }
    }
}
