using CrestApps.Core;
using CrestApps.Core.AI.Ftp;
using CrestApps.Core.AI.Ftp.Models;
using CrestApps.OrchardCore.AI.FileTransfer.Core.ViewModels;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Secrets;

namespace CrestApps.OrchardCore.AI.FileTransfer.Core.Drivers;

/// <summary>
/// The base of a driver that edits an FTP or FTPS connection stored as <see cref="FtpConnectionMetadata"/>, such as an
/// FTP file source or an FTP MCP resource. Both editors validate the connection the same way: a host is required and
/// a port, when given, is a valid port. The password is protected, never shown, and kept when left blank as long as
/// the server stays the same and the connection is not less protected.
/// </summary>
/// <typeparam name="TModel">The record type the driver edits.</typeparam>
public abstract class FtpConnectionDisplayDriverBase<TModel> : DisplayDriver<TModel>
    where TModel : ExtensibleEntity
{
    private const int DefaultPort = 21;

    private readonly IServiceProvider _serviceProvider;
    private readonly FileTransferHostOptions _hostOptions;
    private readonly FileTransferEgressPolicy _egressPolicy;

    /// <summary>
    /// Initializes a new instance of the <see cref="FtpConnectionDisplayDriverBase{TModel}"/> class.
    /// </summary>
    /// <param name="serviceProvider">The tenant's services, which hold the Secrets module when it is enabled.</param>
    /// <param name="stringLocalizer">The localizer of the derived driver, which owns the validation messages.</param>
    /// <param name="hostOptions">What the host's operator allows, such as accepting any FTP server certificate.</param>
    /// <param name="egressPolicy">Keeps the server off the site's own network; <see langword="null"/> checks only
    /// addresses typed as such.</param>
    protected FtpConnectionDisplayDriverBase(
        IServiceProvider serviceProvider,
        IStringLocalizer stringLocalizer,
        IOptions<FileTransferHostOptions> hostOptions,
        FileTransferEgressPolicy egressPolicy = null)
    {
        _serviceProvider = serviceProvider;
        _hostOptions = hostOptions?.Value ?? new FileTransferHostOptions();
        _egressPolicy = egressPolicy ?? FileTransferEgressPolicy.AddressesOnly(hostOptions);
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

        // A server on the site's own network would let the connection probe or read the host's internal services; the
        // host's operator allows it with CrestApps_AI:FileTransfer:AllowPrivateNetwork (review 11).
        if (!string.IsNullOrWhiteSpace(model.Host) && !_egressPolicy.IsAllowed(model.Host))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Host), S["This server is on the site's own network, or its name could not be found. Use a public server, or ask the host to allow a private network for file transfers."]);
        }

        // Every passive mode but EPSV and PASVEX connects the data channel to whatever address the server's answer names,
        // even one on the site's own network, so a server could point it inside (FtpDataConnections). An empty value is
        // saved as PASVEX.
        if (!string.IsNullOrWhiteSpace(model.DataConnectionType) && !FtpDataConnections.IsSafe(model.DataConnectionType) && !_egressPolicy.AllowPrivateNetwork)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.DataConnectionType), S["This data connection type lets the server send the connection to the site's own network. Choose EPSV or PASVEX."]);
        }

        // Accepting any certificate lets anyone on the network path read the credentials and the files, so only the
        // host's operator can allow it (CrestApps_AI:FileTransfer:AllowAnyFtpCertificate).
        if (model.ValidateAnyCertificate && !_hostOptions.AllowAnyFtpCertificate)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.ValidateAnyCertificate), S["Accepting any server certificate is turned off on this site. Use a server with a trusted certificate."]);
        }

        // A user name and password sent without TLS can be read on the network path, and the FTP client refuses such a
        // connection unless the host's operator allows it (CrestApps_AI:FileTransfer:AllowUnencryptedFtp).
        if (!string.IsNullOrWhiteSpace(model.Username) && !_hostOptions.AllowUnencryptedFtp && !IsEncrypted(model.EncryptionMode))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.EncryptionMode), S["Sending a user name without TLS is turned off on this site. Choose Explicit or Implicit encryption."]);
        }

        // A copy, so a refused change leaves the stored connection as it is.
        var connection = FileTransferFields.Copy(existing);

        connection.Host = model.Host?.Trim();
        connection.Port = model.Port;
        connection.Username = FileTransferFields.Trimmed(model.Username);
        connection.EncryptionMode = FileTransferFields.Trimmed(model.EncryptionMode);
        connection.DataConnectionType = FtpDataConnections.Effective(FileTransferFields.Trimmed(model.DataConnectionType), _egressPolicy.AllowPrivateNetwork);
        connection.ValidateAnyCertificate = model.ValidateAnyCertificate;
        connection.ConnectTimeout = model.ConnectTimeout;
        connection.ReadTimeout = model.ReadTimeout;
        connection.RetryAttempts = model.RetryAttempts;

        // The stored password was entered for the stored server, and whoever weakens the connection could read it on its way.
        var stored = record.GetStoredSecret(nameof(connection.Password), existing?.Password);
        var sameServer = FileTransferCredentials.IsSameServer(existing, connection);
        var password = await _serviceProvider.ApplySecretAsync(FtpResourceConstants.DataProtectionPurpose, sameServer ? stored : default, model.Password, context.Updater.ModelState, $"{Prefix}.{nameof(model.Password)}", model.RemovePassword);

        // An anonymous connection sends no password, so the one of the previous server is dropped without asking for it.
        var isAnonymous = connection.Username is null && model.Password?.Source is not SecretInputSource.Secret;

        if (!sameServer && stored.IsSet && !password.IsSet && !model.RemovePassword && !isAnonymous)
        {
            // A missing host has its own error, and a secret the person may not choose too.
            if (connection.Host is { Length: > 0 } && !FileTransferFields.HasErrors(context, $"{Prefix}.{nameof(model.Password)}"))
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.Password), CredentialDestination.IsSameServer(existing?.Host, existing?.Port, connection.Host, connection.Port, DefaultPort)
                    ? S["The connection is less protected than before, so enter the password again. The saved one is only sent over a connection as protected as the one it was entered for."]
                    : S["The host or the port changed. Enter the password for this server, or remove the saved one."]);
            }

            // Nothing is saved, and the record still says that a password is stored, so the editor offers to remove it.
            return existing;
        }

        record.SetSecretName(nameof(connection.Password), password.SecretName);
        connection.Password = password.ProtectedValue;

        return connection;
    }

    // The FTP client's own rule: only Explicit and Implicit send the credentials over TLS.
    private static bool IsEncrypted(string encryptionMode)
        => string.Equals(encryptionMode?.Trim(), "Explicit", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(encryptionMode?.Trim(), "Implicit", StringComparison.OrdinalIgnoreCase);
}
