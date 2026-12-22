using CrestApps.Core.AI.Sftp;
using CrestApps.Core.AI.Sftp.Models;
using CrestApps.OrchardCore.AI.FileTransfer.Core.ViewModels;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.AI.FileTransfer.Core.Drivers;

/// <summary>
/// The base of a driver that edits an SFTP connection stored as <see cref="SftpConnectionMetadata"/>, such as an SFTP
/// file source or an SFTP MCP resource. Both editors validate the connection the same way: a host and a username are
/// required, ports are valid ports, a password or a private key is stored, and the server's host key fingerprint is
/// given, since a connection without one is never opened. Secrets are protected, never shown, and kept when left blank.
/// </summary>
/// <typeparam name="TModel">The record type the driver edits.</typeparam>
public abstract class SftpConnectionDisplayDriverBase<TModel> : DisplayDriver<TModel>
    where TModel : class
{
    private const int DefaultPort = 22;

    private readonly IDataProtectionProvider _dataProtectionProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="SftpConnectionDisplayDriverBase{TModel}"/> class.
    /// </summary>
    /// <param name="dataProtectionProvider">The provider the secrets are protected with.</param>
    /// <param name="stringLocalizer">The localizer of the derived driver, which owns the validation messages.</param>
    protected SftpConnectionDisplayDriverBase(
        IDataProtectionProvider dataProtectionProvider,
        IStringLocalizer stringLocalizer)
    {
        _dataProtectionProvider = dataProtectionProvider;
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the localizer of the derived driver.
    /// </summary>
    protected IStringLocalizer S { get; }

    /// <summary>
    /// Fills the connection fields of the editor from the stored connection.
    /// </summary>
    /// <param name="connection">The stored connection.</param>
    /// <param name="model">The editor model to fill.</param>
    protected static void PopulateConnectionFields(SftpConnectionMetadata connection, SftpConnectionFieldsViewModel model)
    {
        ArgumentNullException.ThrowIfNull(model);

        model.Host = connection?.Host;
        model.Port = connection?.Port;
        model.HostKeyFingerprint = connection?.HostKeyFingerprint;
        model.Username = connection?.Username;
        model.HasPassword = ProtectedSettingExtensions.HasSecret(connection?.Password);
        model.HasPrivateKey = ProtectedSettingExtensions.HasSecret(connection?.PrivateKey);
        model.HasPassphrase = ProtectedSettingExtensions.HasSecret(connection?.Passphrase);
        model.ProxyType = connection?.ProxyType;
        model.ProxyHost = connection?.ProxyHost;
        model.ProxyPort = connection?.ProxyPort;
        model.ProxyUsername = connection?.ProxyUsername;
        model.HasProxyPassword = ProtectedSettingExtensions.HasSecret(connection?.ProxyPassword);
        model.ConnectionTimeout = connection?.ConnectionTimeout;
        model.KeepAliveInterval = connection?.KeepAliveInterval;
    }

    /// <summary>
    /// Validates the posted connection fields and applies them to the stored connection, so settings the editor does not
    /// show, such as the size limits a recipe sets, are kept.
    /// </summary>
    /// <param name="context">The editor update context the validation errors are added to.</param>
    /// <param name="model">The posted editor model.</param>
    /// <param name="existing">The stored connection, whose secrets are kept when none is posted and the server stays the same.</param>
    /// <returns>The connection to store.</returns>
    protected SftpConnectionMetadata ApplyConnectionFields(UpdateEditorContext context, SftpConnectionFieldsViewModel model, SftpConnectionMetadata existing)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(model);

        if (string.IsNullOrWhiteSpace(model.Host))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Host), S["A host is required."]);
        }

        if (model.Port is < 1 or > 65535)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Port), S["The port must be between 1 and 65535."]);
        }

        // The key is always the posted one, so an editor who changes the host or port sees the key of the previous server.
        if (string.IsNullOrWhiteSpace(model.HostKeyFingerprint))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.HostKeyFingerprint), S["Enter the server's host key fingerprint. Without it the site can't check that it reached the right server, so it doesn't connect. To get it, run: ssh-keyscan -p PORT HOST | ssh-keygen -lf -"]);
        }
        else if (!SftpHostKeyFingerprints.AreValid(model.HostKeyFingerprint))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.HostKeyFingerprint), S["The host key fingerprint is not valid. Enter only the SHA256:... part of the line that this command prints: ssh-keyscan -p PORT HOST | ssh-keygen -lf -"]);
        }

        if (string.IsNullOrWhiteSpace(model.Username))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Username), S["A username is required."]);
        }

        if (model.ProxyPort is < 1 or > 65535)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.ProxyPort), S["The proxy port must be between 1 and 65535."]);
        }

        var moved = !CredentialDestination.IsSameServer(existing?.Host, existing?.Port, model.Host, model.Port, DefaultPort);
        var hadCredential = ProtectedSettingExtensions.HasSecret(existing?.Password) || ProtectedSettingExtensions.HasSecret(existing?.PrivateKey);
        var proxyMoved = !CredentialDestination.IsSameServer(existing?.ProxyHost, existing?.ProxyPort, model.ProxyHost, model.ProxyPort, defaultPort: 0);

        // A stored secret belongs to the server it was entered for, and one without a proxy to use it is not kept.
        var storedPassword = moved ? null : existing?.Password;
        var storedPrivateKey = moved ? null : existing?.PrivateKey;
        var storedPassphrase = moved ? null : existing?.Passphrase;
        var storedProxyPassword = string.IsNullOrWhiteSpace(model.ProxyHost) ? null : existing?.ProxyPassword;

        var connection = existing ?? new SftpConnectionMetadata();

        connection.Host = model.Host?.Trim();
        connection.Port = model.Port;
        connection.HostKeyFingerprint = FileTransferFields.Trimmed(model.HostKeyFingerprint);
        connection.Username = FileTransferFields.Trimmed(model.Username);
        connection.Password = ApplySecret(storedPassword, model.Password);
        connection.PrivateKey = ApplySecret(storedPrivateKey, model.PrivateKey);
        connection.Passphrase = ApplySecret(storedPassphrase, model.Passphrase);
        connection.ProxyType = FileTransferFields.Trimmed(model.ProxyType);
        connection.ProxyHost = FileTransferFields.Trimmed(model.ProxyHost);
        connection.ProxyPort = model.ProxyPort;
        connection.ProxyUsername = FileTransferFields.Trimmed(model.ProxyUsername);
        connection.ProxyPassword = CredentialEditor.ApplySecret(context, _dataProtectionProvider, SftpResourceConstants.DataProtectionPurpose, storedProxyPassword, model.ProxyPassword, proxyMoved, Prefix, nameof(model.ProxyPassword), S);
        connection.ConnectionTimeout = model.ConnectionTimeout;
        connection.KeepAliveInterval = model.KeepAliveInterval;

        if (!ProtectedSettingExtensions.HasSecret(connection.Password) && !ProtectedSettingExtensions.HasSecret(connection.PrivateKey))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Password), moved && hadCredential
                ? S["The connection moved to another server, so enter the password or the private key again. The saved one is not sent to a new server."]
                : S["Provide a password or a private key."]);
        }

        return connection;
    }

    private string ApplySecret(string existing, string posted)
        => _dataProtectionProvider.ApplySecret(SftpResourceConstants.DataProtectionPurpose, existing, posted);
}
