namespace CrestApps.OrchardCore.Learning.Moodle.SitePackages;

/// <summary>
/// How the volumes of a package are encrypted.
/// </summary>
public sealed class SitePackageEncryption
{
    /// <summary>
    /// The only cipher of this version of the format: AES-256 in GCM, a chunk at a time.
    /// </summary>
    public const string Aes256Gcm = "AES-256-GCM";

    /// <summary>
    /// Gets or sets the cipher.
    /// </summary>
    public string Cipher { get; set; }

    /// <summary>
    /// Gets or sets the rounds of PBKDF2 with SHA-256 that make the key of the passphrase.
    /// </summary>
    public int Iterations { get; set; }

    /// <summary>
    /// Gets or sets the salt of the passphrase, in Base64.
    /// </summary>
    public string Salt { get; set; }

    /// <summary>
    /// Gets or sets a value of the key that tells whether a passphrase is the right one, in Base64.
    /// </summary>
    public string Check { get; set; }
}
