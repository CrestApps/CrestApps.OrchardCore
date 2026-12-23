using CrestApps.Core;
using CrestApps.Core.AI.Ftp;
using CrestApps.Core.AI.Ftp.Models;
using CrestApps.OrchardCore.AI.FileTransfer.Core.ViewModels;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.AI.FileTransfer.Core.Drivers;

/// <summary>
/// The base of a driver that edits an FTP or FTPS connection stored as <see cref="FtpConnectionMetadata"/>, such as an
/// FTP file source or an FTP MCP resource. Both editors validate the connection the same way: a host is required and
/// a port, when given, is a valid port. The password is protected, never shown, and kept when left blank.
/// </summary>
/// <typeparam name="TModel">The record type the driver edits.</typeparam>
public abstract class FtpConnectionDisplayDriverBase<TModel> : DisplayDriver<TModel>
    where TModel : ExtensibleEntity
{
    private const int DefaultPort = 21;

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
    /// Validates the posted connection fields and applies them to the stored connection, so settings the editor does not
    /// show, such as the size limits a recipe sets, are kept.
    /// </summary>
    /// <param name="context">The editor update context the validation errors are added to.</param>
    /// <param name="model">The posted editor model.</param>
    /// <param name="record">The record, which holds the names of the secrets the connection uses.</param>
    /// <param name="existing">The stored connection, whose password is kept when none is posted, the server stays the same and the connection is not less protected.</param>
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

        var connection = existing ?? new FtpConnectionMetadata();
        var moved = !CredentialDestination.IsSameServer(connection.Host, connection.Port, model.Host, model.Port, DefaultPort);
        var lessProtected = !moved && FileTransferDestination.IsLessProtected(connection.EncryptionMode, connection.ValidateAnyCertificate, model.EncryptionMode, model.ValidateAnyCertificate);

        // An anonymous connection sends no password, so the one of the previous server is dropped without asking for it.
        var isAnonymous = string.IsNullOrWhiteSpace(model.Username);
        var savedPassword = record.GetStoredSecret(nameof(connection.Password), connection.Password);
        var storedPassword = lessProtected || (moved && isAnonymous) ? default : savedPassword;
        var password = await CredentialEditor.ApplySecretAsync(context, _serviceProvider, FtpResourceConstants.DataProtectionPurpose, storedPassword, model.Password, moved, Prefix, nameof(model.Password), S, requiredMessage: null, model.RemovePassword);

        // Whoever weakens the connection could read the saved password on its way to the server.
        if (lessProtected &&
            !isAnonymous &&
            !model.RemovePassword &&
            savedPassword.IsSet &&
            !password.IsSet &&
            context.Updater.ModelState.GetFieldValidationState($"{Prefix}.{nameof(model.Password)}") != ModelValidationState.Invalid)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Password), S["The connection is less protected than before, so enter the password again. The saved one is only sent over a connection as protected as the one it was entered for."]);
        }

        record.SetSecretName(nameof(connection.Password), password.SecretName);

        connection.Host = model.Host?.Trim();
        connection.Port = model.Port;
        connection.Username = FileTransferFields.Trimmed(model.Username);
        connection.Password = password.ProtectedValue;
        connection.EncryptionMode = FileTransferFields.Trimmed(model.EncryptionMode);
        connection.DataConnectionType = FileTransferFields.Trimmed(model.DataConnectionType);
        connection.ValidateAnyCertificate = model.ValidateAnyCertificate;
        connection.ConnectTimeout = model.ConnectTimeout;
        connection.ReadTimeout = model.ReadTimeout;
        connection.RetryAttempts = model.RetryAttempts;

        return connection;
    }
}
