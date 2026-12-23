using CrestApps.Core.Security;

namespace CrestApps.OrchardCore.Signatures.Models;

/// <summary>
/// The site's signature settings (<b>Settings</b> → <b>Signatures</b>): how the evidence keeps network addresses, the
/// consent text shown above every signature and its version, and how long a signing link works.
/// </summary>
public sealed class SignatureSettings
{
    /// <summary>
    /// Gets or sets how the evidence keeps the network address a person signed from. Hashed by default.
    /// </summary>
    public RemoteAddressStorageMode RemoteAddressMode { get; set; } = RemoteAddressStorageMode.Hashed;

    /// <summary>
    /// Gets or sets the consent text shown above every signature, or empty for the built-in text.
    /// </summary>
    public string ConsentText { get; set; }

    /// <summary>
    /// Gets or sets the version of <see cref="ConsentText"/>. It goes up each time the text changes, and the evidence
    /// keeps the version shown.
    /// </summary>
    public int ConsentTextVersion { get; set; } = 1;

    /// <summary>
    /// Gets or sets how many days a signing link works when its request does not say.
    /// </summary>
    public int LinkLifetimeDays { get; set; } = 30;
}
