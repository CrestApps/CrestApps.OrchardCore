using CrestApps.Core;
using CrestApps.Core.AI.Sftp;
using CrestApps.Core.AI.Sftp.Models;
using CrestApps.OrchardCore.AI.FileTransfer.Core.ViewModels;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Secrets;

namespace CrestApps.OrchardCore.AI.FileTransfer.Core.Drivers;

/// <summary>
/// The base of a driver that edits an SFTP connection stored as <see cref="SftpConnectionMetadata"/>, such as an SFTP
/// file source or an SFTP MCP resource. Both editors validate the connection the same way: a host and a username are
/// required, ports are valid ports, a password or a private key is stored, and the server's host key fingerprint is
/// given, since a connection without one is never opened. Secrets are protected, never shown, and kept when left blank.
/// </summary>
/// <typeparam name="TModel">The record type the driver edits.</typeparam>
public abstract class SftpConnectionDisplayDriverBase<TModel> : DisplayDriver<TModel>
    where TModel : ExtensibleEntity
{
    private const int DefaultPort = 22;

    private readonly IServiceProvider _serviceProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="SftpConnectionDisplayDriverBase{TModel}"/> class.
    /// </summary>
    /// <param name="serviceProvider">The tenant's services, which hold the Secrets module when it is enabled.</param>
    /// <param name="stringLocalizer">The localizer of the derived driver, which owns the validation messages.</param>
    protected SftpConnectionDisplayDriverBase(
        IServiceProvider serviceProvider,
        IStringLocalizer stringLocalizer)
    {
        _serviceProvider = serviceProvider;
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

        var stored = existing ?? new SftpConnectionMetadata();
        var moved = !CredentialDestination.IsSameServer(stored.Host, stored.Port, model.Host, model.Port, DefaultPort);

        // A new host key or proxy lets another server receive the credentials too, although the address stays.
        var rerouted = !moved &&
            (!FileTransferDestination.IsSameHostKey(stored.HostKeyFingerprint, model.HostKeyFingerprint) ||
            !FileTransferDestination.IsSameProxy(stored.ProxyType, stored.ProxyHost, stored.ProxyPort, model.ProxyType, model.ProxyHost, model.ProxyPort));
        var asksAgain = moved || rerouted;
        var proxyMoved = !CredentialDestination.IsSameServer(stored.ProxyHost, stored.ProxyPort, model.ProxyHost, model.ProxyPort, defaultPort: 0);
        var storedPassword = record.GetStoredSecret(nameof(stored.Password), stored.Password);
        var hadCredential = storedPassword.IsSet || ProtectedSettingExtensions.HasSecret(stored.PrivateKey);

        // A stored credential belongs to the server it was entered for. Which one is missing is told once, below. A proxy
        // password without a proxy to use it is not kept.
        var password = await ApplySecretAsync(context, asksAgain ? default : storedPassword, model.Password, nameof(model.Password), moved: false, model.RemovePassword);
        var passphrase = await ApplySecretAsync(context, asksAgain ? default : record.GetStoredSecret(nameof(stored.Passphrase), stored.Passphrase), model.Passphrase, nameof(model.Passphrase), moved: false, model.RemovePassphrase);
        var proxyPassword = string.IsNullOrWhiteSpace(model.ProxyHost)
            ? default
            : await ApplySecretAsync(context, record.GetStoredSecret(nameof(stored.ProxyPassword), stored.ProxyPassword), model.ProxyPassword, nameof(model.ProxyPassword), proxyMoved, model.RemoveProxyPassword);

        // A key in PEM format keeps its line breaks, which the single-line editor of a secret would drop.
        var privateKey = CredentialEditor.ApplyProtected(context, _serviceProvider, SftpResourceConstants.DataProtectionPurpose, asksAgain ? null : stored.PrivateKey, model.PrivateKey, moved: false, Prefix, nameof(model.PrivateKey), S);

        record.SetSecretName(nameof(stored.Password), password.SecretName);
        record.SetSecretName(nameof(stored.Passphrase), passphrase.SecretName);
        record.SetSecretName(nameof(stored.ProxyPassword), proxyPassword.SecretName);

        var connection = stored;

        connection.Host = model.Host?.Trim();
        connection.Port = model.Port;
        connection.HostKeyFingerprint = FileTransferFields.Trimmed(model.HostKeyFingerprint);
        connection.Username = FileTransferFields.Trimmed(model.Username);
        connection.Password = password.ProtectedValue;
        connection.PrivateKey = privateKey;
        connection.Passphrase = passphrase.ProtectedValue;
        connection.ProxyType = FileTransferFields.Trimmed(model.ProxyType);
        connection.ProxyHost = FileTransferFields.Trimmed(model.ProxyHost);
        connection.ProxyPort = model.ProxyPort;
        connection.ProxyUsername = FileTransferFields.Trimmed(model.ProxyUsername);
        connection.ProxyPassword = proxyPassword.ProtectedValue;
        connection.ConnectionTimeout = model.ConnectionTimeout;
        connection.KeepAliveInterval = model.KeepAliveInterval;

        // A refused secret has its error on the field already.
        if (!password.IsSet &&
            !ProtectedSettingExtensions.HasSecret(connection.PrivateKey) &&
            context.Updater.ModelState.GetFieldValidationState($"{Prefix}.{nameof(model.Password)}") != ModelValidationState.Invalid)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Password), (asksAgain && hadCredential, rerouted) switch
            {
                (true, true) => S["The host key fingerprint or the proxy changed, so enter the password or the private key again. The saved one is only sent to the server, and through the proxy, it was entered for."],
                (true, false) => S["The connection moved to another server, so enter the password or the private key again. The saved one is not sent to a new server."],
                _ => S["Provide a password or a private key."],
            });
        }

        return connection;
    }

    private Task<StoredSecret> ApplySecretAsync(UpdateEditorContext context, StoredSecret existing, SecretInputViewModel posted, string fieldName, bool moved, bool remove)
        => CredentialEditor.ApplySecretAsync(context, _serviceProvider, SftpResourceConstants.DataProtectionPurpose, existing, posted, moved, Prefix, fieldName, S, requiredMessage: null, remove);
}
