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
/// file source or an SFTP MCP resource. Both editors validate the connection the same way: a host, its host key fingerprint
/// and a username are required, ports are valid ports, and a password or a private key is stored. Secrets are protected,
/// never shown, and kept when left blank.
/// </summary>
/// <typeparam name="TModel">The record type the driver edits.</typeparam>
public abstract class SftpConnectionDisplayDriverBase<TModel> : DisplayDriver<TModel>
    where TModel : ExtensibleEntity
{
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
    /// Validates the posted connection fields and builds the connection to store.
    /// </summary>
    /// <param name="context">The editor update context the validation errors are added to.</param>
    /// <param name="model">The posted editor model.</param>
    /// <param name="record">The record, which holds the names of the secrets the connection uses.</param>
    /// <param name="existing">The stored connection, whose secrets are kept when none is posted.</param>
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

        // CrestApps.Core connects to no server it can't verify, so a connection without a fingerprint never works.
        if (!SftpHostKeys.IsConfigured(model.HostKeyFingerprint))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.HostKeyFingerprint), S["A host key fingerprint is required."]);
        }

        if (string.IsNullOrWhiteSpace(model.Username))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Username), S["A username is required."]);
        }

        if (model.ProxyPort is < 1 or > 65535)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.ProxyPort), S["The proxy port must be between 1 and 65535."]);
        }

        var password = await ApplySecretAsync(context, record.GetStoredSecret(nameof(existing.Password), existing?.Password), model.Password, nameof(model.Password), model.RemovePassword);
        var passphrase = await ApplySecretAsync(context, record.GetStoredSecret(nameof(existing.Passphrase), existing?.Passphrase), model.Passphrase, nameof(model.Passphrase), model.RemovePassphrase);
        var proxyPassword = await ApplySecretAsync(context, record.GetStoredSecret(nameof(existing.ProxyPassword), existing?.ProxyPassword), model.ProxyPassword, nameof(model.ProxyPassword), model.RemoveProxyPassword);

        record.SetSecretName(nameof(existing.Password), password.SecretName);
        record.SetSecretName(nameof(existing.Passphrase), passphrase.SecretName);
        record.SetSecretName(nameof(existing.ProxyPassword), proxyPassword.SecretName);

        var connection = new SftpConnectionMetadata
        {
            Host = model.Host?.Trim(),
            Port = model.Port,
            HostKeyFingerprint = FileTransferFields.Trimmed(model.HostKeyFingerprint),
            Username = FileTransferFields.Trimmed(model.Username),
            Password = password.ProtectedValue,
            // A key in PEM format keeps its line breaks, which the single-line editor of a secret would drop.
            PrivateKey = _serviceProvider.GetRequiredService<IDataProtectionProvider>().ApplySecret(SftpResourceConstants.DataProtectionPurpose, existing?.PrivateKey, model.PrivateKey),
            Passphrase = passphrase.ProtectedValue,
            ProxyType = FileTransferFields.Trimmed(model.ProxyType),
            ProxyHost = FileTransferFields.Trimmed(model.ProxyHost),
            ProxyPort = model.ProxyPort,
            ProxyUsername = FileTransferFields.Trimmed(model.ProxyUsername),
            ProxyPassword = proxyPassword.ProtectedValue,
            ConnectionTimeout = model.ConnectionTimeout,
            KeepAliveInterval = model.KeepAliveInterval,
        };

        if (!password.IsSet && !ProtectedSettingExtensions.HasSecret(connection.PrivateKey))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Password), S["Provide a password or a private key."]);
        }

        return connection;
    }

    private Task<StoredSecret> ApplySecretAsync(UpdateEditorContext context, StoredSecret existing, SecretInputViewModel posted, string fieldName, bool remove)
        => _serviceProvider.ApplySecretAsync(SftpResourceConstants.DataProtectionPurpose, existing, posted, context.Updater.ModelState, $"{Prefix}.{fieldName}", remove);
}
