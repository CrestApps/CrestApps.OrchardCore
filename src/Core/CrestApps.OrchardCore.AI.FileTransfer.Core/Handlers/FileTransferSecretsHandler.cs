using CrestApps.Core;
using CrestApps.Core.AI.Ftp;
using CrestApps.Core.AI.Ftp.Models;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Sftp;
using CrestApps.Core.AI.Sftp.Models;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.AspNetCore.DataProtection;

namespace CrestApps.OrchardCore.AI.FileTransfer.Core.Handlers;

/// <summary>
/// Protects the credentials of a file source's FTP or SFTP connection before it is stored, for the purpose the clients
/// read them with. The editor protects what it posts; this covers what a recipe or the API gives in clear text.
/// </summary>
/// <remarks>
/// It changes the file source itself, so it is registered after the handlers that copy the given data into it. A
/// credential that is protected already is left as it is.
/// </remarks>
public sealed class FileTransferSecretsHandler : CatalogEntryHandlerBase<FileSource>
{
    private readonly IDataProtectionProvider _dataProtectionProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="FileTransferSecretsHandler"/> class.
    /// </summary>
    /// <param name="dataProtectionProvider">The data protection provider.</param>
    public FileTransferSecretsHandler(IDataProtectionProvider dataProtectionProvider)
    {
        _dataProtectionProvider = dataProtectionProvider;
    }

    /// <inheritdoc/>
    public override Task InitializedAsync(InitializedContext<FileSource> context, CancellationToken cancellationToken = default)
        => ProtectAsync(context.Model);

    /// <inheritdoc/>
    public override Task CreatingAsync(CreatingContext<FileSource> context, CancellationToken cancellationToken = default)
        => ProtectAsync(context.Model);

    /// <inheritdoc/>
    public override Task UpdatingAsync(UpdatingContext<FileSource> context, CancellationToken cancellationToken = default)
        => ProtectAsync(context.Model);

    private Task ProtectAsync(FileSource fileSource)
    {
        if (fileSource.TryGet<FtpConnectionMetadata>(out var ftp) && NeedsProtection(ftp.Password))
        {
            ftp.Password = _dataProtectionProvider.ProtectSettingOnce(FtpResourceConstants.DataProtectionPurpose, ftp.Password);

            fileSource.Put(ftp);
        }

        if (fileSource.TryGet<SftpConnectionMetadata>(out var sftp) &&
            (NeedsProtection(sftp.Password) || NeedsProtection(sftp.PrivateKey) || NeedsProtection(sftp.Passphrase) || NeedsProtection(sftp.ProxyPassword)))
        {
            sftp.Password = ProtectSftp(sftp.Password);
            sftp.PrivateKey = ProtectSftp(sftp.PrivateKey);
            sftp.Passphrase = ProtectSftp(sftp.Passphrase);
            sftp.ProxyPassword = ProtectSftp(sftp.ProxyPassword);

            fileSource.Put(sftp);
        }

        return Task.CompletedTask;
    }

    private static bool NeedsProtection(string value)
        => !string.IsNullOrEmpty(value) && !ProtectedSettingExtensions.IsProtectedSetting(value);

    private string ProtectSftp(string value)
        => _dataProtectionProvider.ProtectSettingOnce(SftpResourceConstants.DataProtectionPurpose, value);
}
