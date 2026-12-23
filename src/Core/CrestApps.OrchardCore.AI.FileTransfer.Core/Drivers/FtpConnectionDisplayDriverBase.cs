using CrestApps.Core;
using CrestApps.Core.AI.Ftp;
using CrestApps.Core.AI.Ftp.Models;
using CrestApps.OrchardCore.AI.FileTransfer.Core.ViewModels;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.AI.FileTransfer.Core.Drivers;

/// <summary>
/// The base of a driver that edits an FTP or FTPS connection stored as <see cref="FtpConnectionMetadata"/>, such as an
/// FTP file source or an FTP MCP resource. Both editors validate the connection the same way: a host is required and
/// a port, when given, is a valid port. The password is protected, never shown, and kept when left blank as long as the
/// server stays the same.
/// </summary>
/// <typeparam name="TModel">The record type the driver edits.</typeparam>
public abstract class FtpConnectionDisplayDriverBase<TModel> : DisplayDriver<TModel>
    where TModel : ExtensibleEntity
{
    private readonly IServiceProvider _serviceProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="FtpConnectionDisplayDriverBase{TModel}"/> class.
    /// </summary>
    /// <param name="serviceProvider">The tenant's services, which hold the Secrets module when it is enabled.</param>
    /// <param name="stringLocalizer">The localizer of the derived driver, which owns the validation messages.</param>
    protected FtpConnectionDisplayDriverBase(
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
    protected static void PopulateConnectionFields(TModel record, FtpConnectionMetadata connection, FtpConnectionFieldsViewModel model)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(model);

        model.Host = connection?.Host;
        model.Port = connection?.Port;
        model.Username = connection?.Username;

        var password = record.GetStoredSecret(nameof(FtpConnectionMetadata.Password), connection?.Password);
        model.Password = password.ToInput();
        model.HasPassword = password.IsSet;
        model.EncryptionMode = connection?.EncryptionMode;
        model.DataConnectionType = connection?.DataConnectionType;
        model.ValidateAnyCertificate = connection?.ValidateAnyCertificate ?? false;
        model.ConnectTimeout = connection?.ConnectTimeout;
        model.ReadTimeout = connection?.ReadTimeout;
        model.RetryAttempts = connection?.RetryAttempts;
    }

    /// <summary>
    /// Validates the posted connection fields and builds the connection to store.
    /// </summary>
    /// <param name="context">The editor update context the validation errors are added to.</param>
    /// <param name="model">The posted editor model.</param>
    /// <param name="record">The record, which holds the names of the secrets the connection uses.</param>
    /// <param name="existing">The stored connection, whose password is kept when none is posted and the server stays the same.</param>
    /// <returns>The connection to store.</returns>
    protected async Task<FtpConnectionMetadata> ApplyConnectionFieldsAsync(UpdateEditorContext context, FtpConnectionFieldsViewModel model, TModel record, FtpConnectionMetadata existing)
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

        var connection = new FtpConnectionMetadata
        {
            Host = model.Host?.Trim(),
            Port = model.Port,
            Username = FileTransferFields.Trimmed(model.Username),
            EncryptionMode = FileTransferFields.Trimmed(model.EncryptionMode),
            DataConnectionType = FileTransferFields.Trimmed(model.DataConnectionType),
            ValidateAnyCertificate = model.ValidateAnyCertificate,
            ConnectTimeout = model.ConnectTimeout,
            ReadTimeout = model.ReadTimeout,
            RetryAttempts = model.RetryAttempts,
        };

        // The stored password was entered for the stored server, so it is not kept for another one.
        var stored = record.GetStoredSecret(nameof(connection.Password), existing?.Password);
        var sameServer = FileTransferCredentials.IsSameServer(existing, connection);
        var passwordKey = $"{Prefix}.{nameof(model.Password)}";
        var password = await _serviceProvider.ApplySecretAsync(FtpResourceConstants.DataProtectionPurpose, sameServer ? stored : default, model.Password, context.Updater.ModelState, passwordKey, model.RemovePassword);

        if (!sameServer && stored.IsSet && !password.IsSet && !model.RemovePassword)
        {
            // A missing host has its own error, and a secret the person may not choose too.
            if (connection.Host is { Length: > 0 } && !FileTransferFields.HasErrors(context, passwordKey))
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.Password), S["The host or the port changed. Enter the password for this server, or remove the saved one."]);
            }

            // Nothing is saved, and the record still says that a password is stored, so the editor offers to remove it.
            return existing;
        }

        record.SetSecretName(nameof(connection.Password), password.SecretName);
        connection.Password = password.ProtectedValue;

        return connection;
    }
}
