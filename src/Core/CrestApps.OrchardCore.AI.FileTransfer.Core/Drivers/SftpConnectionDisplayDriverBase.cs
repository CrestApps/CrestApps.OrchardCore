using CrestApps.Core;
using CrestApps.Core.AI.Sftp;
using CrestApps.Core.AI.Sftp.Models;
using CrestApps.OrchardCore.AI.FileTransfer.Core.ViewModels;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Secrets;

namespace CrestApps.OrchardCore.AI.FileTransfer.Core.Drivers;

/// <summary>
/// The base of a driver that edits an SFTP connection stored as <see cref="SftpConnectionMetadata"/>, such as an SFTP
/// file source or an SFTP MCP resource. Both editors validate the connection the same way: a host and a username are
/// required, ports are valid ports, a password or a private key is stored, and the server's host key fingerprint is
/// given, since a connection without one is never opened. Secrets are protected, never shown, and kept when left blank as
/// long as the server, its host key and its proxy stay the same.
/// </summary>
/// <typeparam name="TModel">The record type the driver edits.</typeparam>
public abstract class SftpConnectionDisplayDriverBase<TModel> : DisplayDriver<TModel>
    where TModel : ExtensibleEntity
{
    private readonly IServiceProvider _serviceProvider;
    private readonly FileTransferEgressPolicy _egressPolicy;

    /// <summary>
    /// Initializes a new instance of the <see cref="SftpConnectionDisplayDriverBase{TModel}"/> class.
    /// </summary>
    /// <param name="serviceProvider">The tenant's services, which hold the Secrets module when it is enabled.</param>
    /// <param name="stringLocalizer">The localizer of the derived driver, which owns the validation messages.</param>
    /// <param name="egressPolicy">Keeps the server and proxy off the site's own network; <see langword="null"/> checks
    /// only addresses typed as such.</param>
    protected SftpConnectionDisplayDriverBase(
        IServiceProvider serviceProvider,
        IStringLocalizer stringLocalizer,
        FileTransferEgressPolicy egressPolicy = null)
    {
        _serviceProvider = serviceProvider;
        _egressPolicy = egressPolicy ?? FileTransferEgressPolicy.AddressesOnly(null);
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the localizer of the derived driver.
    /// </summary>
    protected IStringLocalizer S { get; }

    /// <summary>
    /// Fills the connection fields of the editor from the stored connection.
    /// </summary>
    /// <param name="record">The record, which holds the names of the secrets the connection uses.</param>
    /// <param name="connection">The stored connection.</param>
    /// <param name="model">The editor model to fill.</param>
    protected static void PopulateConnectionFields(TModel record, SftpConnectionMetadata connection, SftpConnectionFieldsViewModel model)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(model);

        model.Host = connection?.Host;
        model.Port = connection?.Port;
        model.HostKeyFingerprint = connection?.HostKeyFingerprint;
        model.Username = connection?.Username;

        var password = record.GetStoredSecret(nameof(SftpConnectionMetadata.Password), connection?.Password);
        model.Password = password.ToInput();
        model.HasPassword = password.IsSet;

        model.HasPrivateKey = ProtectedSettingExtensions.HasSecret(connection?.PrivateKey);

        var passphrase = record.GetStoredSecret(nameof(SftpConnectionMetadata.Passphrase), connection?.Passphrase);
        model.Passphrase = passphrase.ToInput();
        model.HasPassphrase = passphrase.IsSet;

        model.ProxyType = connection?.ProxyType;
        model.ProxyHost = connection?.ProxyHost;
        model.ProxyPort = connection?.ProxyPort;
        model.ProxyUsername = connection?.ProxyUsername;

        var proxyPassword = record.GetStoredSecret(nameof(SftpConnectionMetadata.ProxyPassword), connection?.ProxyPassword);
        model.ProxyPassword = proxyPassword.ToInput();
        model.HasProxyPassword = proxyPassword.IsSet;

        model.ConnectionTimeout = connection?.ConnectionTimeout;
        model.KeepAliveInterval = connection?.KeepAliveInterval;
    }

    /// <summary>
    /// Validates the posted connection fields and applies them to the stored connection, so settings the editor does not
    /// show, such as the size limits a recipe sets, are kept.
    /// </summary>
    /// <param name="context">The editor update context the validation errors are added to.</param>
    /// <param name="model">The posted editor model.</param>
    /// <param name="record">The record, which holds the names of the secrets the connection uses.</param>
    /// <param name="existing">The stored connection, whose secrets are kept when none is posted and the server, its host key and the proxy stay the same.</param>
    /// <returns>The connection to store.</returns>
    protected async Task<SftpConnectionMetadata> ApplyConnectionFieldsAsync(UpdateEditorContext context, SftpConnectionFieldsViewModel model, TModel record, SftpConnectionMetadata existing)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(record);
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
        else if (!SftpHostKeyFingerprints.IsValid(model.HostKeyFingerprint))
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

        // A server or proxy on the site's own network would let the connection probe or read the host's internal
        // services; the host's operator allows it with CrestApps_AI:FileTransfer:AllowPrivateNetwork (review 11).
        if (!string.IsNullOrWhiteSpace(model.Host) && !_egressPolicy.IsAllowed(model.Host))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Host), S["This server is on the site's own network, or its name could not be found. Use a public server, or ask the host to allow a private network for file transfers."]);
        }

        if (!string.IsNullOrWhiteSpace(model.ProxyHost) && !_egressPolicy.IsAllowed(model.ProxyHost))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.ProxyHost), S["This proxy is on the site's own network, or its name could not be found. Use a public proxy, or ask the host to allow a private network for file transfers."]);
        }

        // A copy, so a refused change leaves the stored connection as it is.
        var connection = FileTransferFields.Copy(existing);

        connection.Host = model.Host?.Trim();
        connection.Port = model.Port;
        connection.HostKeyFingerprint = SftpHostKeyFingerprints.Normalize(model.HostKeyFingerprint);
        connection.Username = FileTransferFields.Trimmed(model.Username);
        connection.ProxyType = FileTransferFields.Trimmed(model.ProxyType);
        connection.ProxyHost = FileTransferFields.Trimmed(model.ProxyHost);
        connection.ProxyPort = model.ProxyPort;
        connection.ProxyUsername = FileTransferFields.Trimmed(model.ProxyUsername);
        connection.ConnectionTimeout = model.ConnectionTimeout;
        connection.KeepAliveInterval = model.KeepAliveInterval;

        // The stored credentials were entered for the stored server, its host key and its proxy, so they are not kept for others.
        var sameServer = FileTransferCredentials.IsSameServer(existing, connection, nameof(connection.Password));
        var sameProxy = FileTransferCredentials.IsSameServer(existing, connection, nameof(connection.ProxyPassword));
        var storedPassword = record.GetStoredSecret(nameof(connection.Password), existing?.Password);
        var storedPassphrase = record.GetStoredSecret(nameof(connection.Passphrase), existing?.Passphrase);
        var storedProxyPassword = record.GetStoredSecret(nameof(connection.ProxyPassword), existing?.ProxyPassword);
        var storedPrivateKey = existing?.PrivateKey;

        // Without a proxy its password has no use, so it is not kept.
        var usesProxy = connection.ProxyHost is { Length: > 0 };

        var password = await ApplySecretAsync(context, sameServer ? storedPassword : default, model.Password, nameof(model.Password), model.RemovePassword);
        var passphrase = await ApplySecretAsync(context, sameServer ? storedPassphrase : default, model.Passphrase, nameof(model.Passphrase), model.RemovePassphrase);
        var proxyPassword = await ApplySecretAsync(context, sameProxy && usesProxy ? storedProxyPassword : default, model.ProxyPassword, nameof(model.ProxyPassword), model.RemoveProxyPassword);

        // A key in PEM format keeps its line breaks, which the single-line editor of a secret would drop.
        var privateKey = _serviceProvider.GetRequiredService<IDataProtectionProvider>().ApplySecret(SftpResourceConstants.DataProtectionPurpose, sameServer ? storedPrivateKey : null, model.PrivateKey);
        var hasPrivateKey = ProtectedSettingExtensions.HasSecret(privateKey);
        var refused = false;

        if (!password.IsSet && !hasPrivateKey)
        {
            refused = !sameServer && (storedPassword.IsSet || ProtectedSettingExtensions.HasSecret(storedPrivateKey));

            // A missing host has its own error, and is no other server.
            if (!refused || connection.Host is { Length: > 0 })
            {
                AddError(context, nameof(model.Password), refused
                    ? GetMovedMessage(existing, connection)
                    : S["Provide a password or a private key."]);
            }
        }

        // A new key without its passphrase would be saved and never work. A login with a password needs none.
        if (!sameServer && hasPrivateKey && storedPassphrase.IsSet && !passphrase.IsSet && !model.RemovePassphrase)
        {
            AddError(context, nameof(model.Passphrase), S["The server, its host key or its proxy changed. Enter the passphrase of the private key, or remove the saved one."]);
            refused = true;
        }

        if (!sameProxy && usesProxy && storedProxyPassword.IsSet && !proxyPassword.IsSet && !model.RemoveProxyPassword)
        {
            AddError(context, nameof(model.ProxyPassword), S["The proxy changed. Enter the password for this proxy, or remove the saved one."]);
            refused = true;
        }

        if (refused)
        {
            // Nothing is saved, and the record still says which credentials are stored, so the editor offers to remove them.
            return existing;
        }

        record.SetSecretName(nameof(connection.Password), password.SecretName);
        record.SetSecretName(nameof(connection.Passphrase), passphrase.SecretName);
        record.SetSecretName(nameof(connection.ProxyPassword), proxyPassword.SecretName);

        connection.Password = password.ProtectedValue;
        connection.PrivateKey = privateKey;
        connection.Passphrase = passphrase.ProtectedValue;
        connection.ProxyPassword = proxyPassword.ProtectedValue;

        return connection;
    }

    // The host key and the proxy decide which server answers, so a change to either asks for the login too.
    private LocalizedString GetMovedMessage(SftpConnectionMetadata stored, SftpConnectionMetadata next)
        => FileTransferDestination.IsSameHostKey(stored?.HostKeyFingerprint, next.HostKeyFingerprint)
            ? S["The server or its proxy changed. Enter the password or the private key for this server."]
            : S["The host key fingerprint changed. Enter the password or the private key again. The saved one is only sent to the server it was entered for."];

    // A secret the person may not choose has its own error, which says what to do.
    private void AddError(UpdateEditorContext context, string fieldName, LocalizedString message)
    {
        if (!FileTransferFields.HasErrors(context, $"{Prefix}.{fieldName}"))
        {
            context.Updater.ModelState.AddModelError(Prefix, fieldName, message);
        }
    }

    private Task<StoredSecret> ApplySecretAsync(UpdateEditorContext context, StoredSecret existing, SecretInputViewModel posted, string fieldName, bool remove)
        => _serviceProvider.ApplySecretAsync(SftpResourceConstants.DataProtectionPurpose, existing, posted, context.Updater.ModelState, $"{Prefix}.{fieldName}", remove);
}
