using Microsoft.AspNetCore.Mvc.ModelBinding;
using OrchardCore.Secrets;

namespace CrestApps.OrchardCore.AI.FileTransfer.Core.ViewModels;

/// <summary>
/// The fields of an SFTP connection editor. Stored secrets are never shown; the <c>Has…</c> flags say whether one is saved.
/// </summary>
public class SftpConnectionFieldsViewModel
{
    /// <summary>
    /// Gets or sets the host.
    /// </summary>
    public string Host { get; set; }

    /// <summary>
    /// Gets or sets the port.
    /// </summary>
    public int? Port { get; set; }

    /// <summary>
    /// Gets or sets the fingerprint the server's host key must have, such as <c>SHA256:...</c>, or several separated by commas.
    /// </summary>
    public string HostKeyFingerprint { get; set; }

    /// <summary>
    /// Gets or sets the username.
    /// </summary>
    public string Username { get; set; }

    /// <summary>
    /// Gets or sets the password.
    /// </summary>
    public SecretInputViewModel Password { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether has password.
    /// </summary>
    [BindNever]
    public bool HasPassword { get; set; }

    /// <summary>
    /// Gets or sets whether to remove the stored password, or the reference to the secret that holds it.
    /// </summary>
    public bool RemovePassword { get; set; }

    /// <summary>
    /// Gets or sets the private key.
    /// </summary>
    public string PrivateKey { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether has private key.
    /// </summary>
    [BindNever]
    public bool HasPrivateKey { get; set; }

    /// <summary>
    /// Gets or sets the passphrase.
    /// </summary>
    public SecretInputViewModel Passphrase { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether has passphrase.
    /// </summary>
    [BindNever]
    public bool HasPassphrase { get; set; }

    /// <summary>
    /// Gets or sets whether to remove the stored passphrase, or the reference to the secret that holds it.
    /// </summary>
    public bool RemovePassphrase { get; set; }

    /// <summary>
    /// Gets or sets the proxy type.
    /// </summary>
    public string ProxyType { get; set; }

    /// <summary>
    /// Gets or sets the proxy host.
    /// </summary>
    public string ProxyHost { get; set; }

    /// <summary>
    /// Gets or sets the proxy port.
    /// </summary>
    public int? ProxyPort { get; set; }

    /// <summary>
    /// Gets or sets the proxy username.
    /// </summary>
    public string ProxyUsername { get; set; }

    /// <summary>
    /// Gets or sets the proxy password.
    /// </summary>
    public SecretInputViewModel ProxyPassword { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether has proxy password.
    /// </summary>
    [BindNever]
    public bool HasProxyPassword { get; set; }

    /// <summary>
    /// Gets or sets whether to remove the stored proxy password, or the reference to the secret that holds it.
    /// </summary>
    public bool RemoveProxyPassword { get; set; }

    /// <summary>
    /// Gets or sets the connection timeout.
    /// </summary>
    public int? ConnectionTimeout { get; set; }

    /// <summary>
    /// Gets or sets the keep alive interval.
    /// </summary>
    public int? KeepAliveInterval { get; set; }
}
