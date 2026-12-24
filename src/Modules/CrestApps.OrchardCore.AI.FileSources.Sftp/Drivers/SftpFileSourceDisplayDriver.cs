using CrestApps.Core;
using CrestApps.Core.AI.FileSources.FileTransfer;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Sftp;
using CrestApps.Core.AI.Sftp.Models;
using CrestApps.OrchardCore.AI.FileSources.Sftp.ViewModels;
using CrestApps.OrchardCore.AI.FileTransfer.Core;
using CrestApps.OrchardCore.AI.FileTransfer.Core.Drivers;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.AI.FileSources.Sftp.Drivers;

/// <summary>
/// Display driver for the SFTP connector settings.
/// </summary>
/// <remarks>
/// No secret travels back to the browser -- not the password, not the private key, not either passphrase.
/// The editor is told only that one is stored, and a blank submission keeps whatever is there; otherwise
/// opening the form and pressing Save would erase the key.
/// </remarks>
internal sealed class SftpFileSourceDisplayDriver : SftpConnectionDisplayDriverBase<FileSource>
{
    private static readonly LocalizationSource _serverSource = LocalizationSource.Create<SftpFileSourceDisplayDriver>("Server");
    private static readonly LocalizationSource _authenticationSource = LocalizationSource.Create<SftpFileSourceDisplayDriver>("Authentication");
    private static readonly LocalizationSource _folderSource = LocalizationSource.Create<SftpFileSourceDisplayDriver>("Folder");
    private static readonly LocalizationSource _connectionOptionsSource = LocalizationSource.Create<SftpFileSourceDisplayDriver>("Connection options");
    private static readonly LocalizationSource _proxySource = LocalizationSource.Create<SftpFileSourceDisplayDriver>("Proxy");

    /// <summary>
    /// Initializes a new instance of the <see cref="SftpFileSourceDisplayDriver"/> class.
    /// </summary>
    /// <param name="dataProtectionProvider">The data protection provider the secrets are encrypted with.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    /// <param name="egressPolicy">Keeps the server and proxy off the site's own network.</param>
    public SftpFileSourceDisplayDriver(
        IDataProtectionProvider dataProtectionProvider,
        IStringLocalizer<SftpFileSourceDisplayDriver> stringLocalizer,
        FileTransferEgressPolicy egressPolicy = null)
        : base(dataProtectionProvider, stringLocalizer, egressPolicy)
    {
    }

    public override IDisplayResult Edit(FileSource fileSource, BuildEditorContext context)
    {
        if (!IsSftp(fileSource))
        {
            return null;
        }

        return Combine(
            Initialize<SftpFileSourceViewModel>("SftpFileSourceServer_Edit", model => Populate(fileSource, model))
                .Location(l => l.Zone("Content", "5").Card(_serverSource, "40")),
            Initialize<SftpFileSourceViewModel>("SftpFileSourceAuthentication_Edit", model => Populate(fileSource, model))
                .Location(l => l.Zone("Content", "5.05").Card(_authenticationSource, "45")),
            Initialize<SftpFileSourceViewModel>("SftpFileSourceFolder_Edit", model => Populate(fileSource, model))
                .Location(l => l.Zone("Content", "5.1").Card(_folderSource, "50")),
            Initialize<SftpFileSourceViewModel>("SftpFileSourceConnection_Edit", model => Populate(fileSource, model))
                .Location(l => l.Zone("Content", "5.2").Card(_connectionOptionsSource, "60")),
            Initialize<SftpFileSourceViewModel>("SftpFileSourceProxy_Edit", model => Populate(fileSource, model))
                .Location(l => l.Zone("Content", "5.3").Card(_proxySource, "70")));
    }

    private static void Populate(FileSource fileSource, SftpFileSourceViewModel model)
    {
        var folder = fileSource.GetOrCreate<RemoteFileSourceMetadata>();
        model.RemoteRootPath = folder.RootPath;
        model.RemoteRecursive = folder.Recursive;
        model.RemoteMaxItems = folder.MaxItems;

        PopulateConnectionFields(fileSource.GetOrCreate<SftpConnectionMetadata>(), model);
    }

    public override async Task<IDisplayResult> UpdateAsync(FileSource fileSource, UpdateEditorContext context)
    {
        if (!IsSftp(fileSource))
        {
            return null;
        }

        var model = new SftpFileSourceViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        if (model.RemoteMaxItems is < 1)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.RemoteMaxItems), S["The number of files must be a positive number."]);
        }

        var connection = ApplyConnectionFields(context, model, fileSource.GetOrCreate<SftpConnectionMetadata>());

        fileSource.Put(new RemoteFileSourceMetadata
        {
            RootPath = string.IsNullOrWhiteSpace(model.RemoteRootPath) ? "/" : model.RemoteRootPath.Trim(),
            Recursive = model.RemoteRecursive,
            MaxItems = model.RemoteMaxItems,
        });

        fileSource.Put(connection);

        return Edit(fileSource, context);
    }

    private static bool IsSftp(FileSource fileSource)
        => string.Equals(fileSource.Source, SftpIngestionConnector.ConnectorName, StringComparison.OrdinalIgnoreCase);
}
