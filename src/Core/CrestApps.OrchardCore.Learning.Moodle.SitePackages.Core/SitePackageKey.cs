using System.Security.Cryptography;

namespace CrestApps.OrchardCore.Learning.Moodle.SitePackages;

/// <summary>
/// The key of an encrypted package, made of a passphrase.
/// </summary>
public sealed class SitePackageKey
{
    private const int KeySize = 32;
    private const int CheckSize = 16;
    private const int DefaultIterations = 600_000;
    private const int MaximumIterations = 10_000_000;

    private readonly byte[] _key;

    private SitePackageKey(byte[] key, SitePackageEncryption encryption)
    {
        _key = key;
        Encryption = encryption;
    }

    /// <summary>
    /// Gets what the manifest says of the encryption.
    /// </summary>
    public SitePackageEncryption Encryption { get; }

    /// <summary>
    /// Makes the key of a new package.
    /// </summary>
    /// <param name="passphrase">The passphrase.</param>
    /// <returns>The key.</returns>
    public static SitePackageKey Create(string passphrase)
    {
        ArgumentException.ThrowIfNullOrEmpty(passphrase);

        var salt = RandomNumberGenerator.GetBytes(SitePackageFormat.SaltSize);
        var key = Derive(passphrase, salt, DefaultIterations);

        return new SitePackageKey(key, new SitePackageEncryption
        {
            Cipher = SitePackageEncryption.Aes256Gcm,
            Iterations = DefaultIterations,
            Salt = Convert.ToBase64String(salt),
            Check = Convert.ToBase64String(GetCheck(key)),
        });
    }

    /// <summary>
    /// Makes the key of a package that exists.
    /// </summary>
    /// <param name="encryption">What its manifest says.</param>
    /// <param name="passphrase">The passphrase.</param>
    /// <returns>The key, or <see langword="null"/> when the passphrase is another one.</returns>
    public static SitePackageKey Open(SitePackageEncryption encryption, string passphrase)
    {
        ArgumentNullException.ThrowIfNull(encryption);
        ArgumentException.ThrowIfNullOrEmpty(passphrase);

        var key = Derive(passphrase, Convert.FromBase64String(encryption.Salt), encryption.Iterations);

        return CryptographicOperations.FixedTimeEquals(GetCheck(key), Convert.FromBase64String(encryption.Check))
            ? new SitePackageKey(key, encryption)
            : null;
    }

    /// <summary>
    /// Gets whether what a manifest says of the encryption can be used.
    /// </summary>
    /// <param name="encryption">What the manifest says.</param>
    /// <returns><see langword="true"/> when it can.</returns>
    public static bool IsValid(SitePackageEncryption encryption)
    {
        ArgumentNullException.ThrowIfNull(encryption);

        // The rounds are bounded, as they come from a file somebody uploads.
        return encryption.Cipher == SitePackageEncryption.Aes256Gcm
            && encryption.Iterations is >= DefaultIterations and <= MaximumIterations
            && HasLength(encryption.Salt, SitePackageFormat.SaltSize)
            && HasLength(encryption.Check, CheckSize);
    }

    /// <summary>
    /// Makes the cipher of a volume. Each has a key of its own, so no two chunks are ever encrypted alike.
    /// </summary>
    /// <param name="salt">The salt at the start of the volume.</param>
    /// <param name="packageId">The package.</param>
    /// <param name="number">The number of the volume, counted from 1.</param>
    /// <returns>The cipher.</returns>
    internal AesGcm CreateCipher(ReadOnlySpan<byte> salt, string packageId, int number)
    {
        Span<byte> key = stackalloc byte[KeySize];
        HKDF.DeriveKey(HashAlgorithmName.SHA256, _key, key, salt, System.Text.Encoding.UTF8.GetBytes($"volume {packageId} {number}"));
        var cipher = new AesGcm(key, SitePackageFormat.TagSize);
        CryptographicOperations.ZeroMemory(key);

        return cipher;
    }

    private static byte[] Derive(string passphrase, byte[] salt, int iterations)
        => Rfc2898DeriveBytes.Pbkdf2(passphrase, salt, iterations, HashAlgorithmName.SHA256, KeySize);

    private static byte[] GetCheck(byte[] key)
        => HKDF.DeriveKey(HashAlgorithmName.SHA256, key, CheckSize, info: "check"u8.ToArray());

    private static bool HasLength(string base64, int length)
    {
        var buffer = new byte[length];

        return base64 is not null && Convert.TryFromBase64String(base64, buffer, out var written) && written == length;
    }
}
