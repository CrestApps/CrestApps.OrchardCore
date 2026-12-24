using CrestApps.Core;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.AI.Sftp;
using CrestApps.Core.AI.Sftp.Models;
using CrestApps.OrchardCore.AI.FileTransfer.Core;
using CrestApps.OrchardCore.AI.FileTransfer.Core.Drivers;
using CrestApps.OrchardCore.AI.FileTransfer.Core.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.AI.Mcp.Resources.Sftp.Drivers;

/// <summary>
/// Display driver for the SFTP connection of an SFTP MCP resource.
/// </summary>
public sealed class SftpResourceDisplayDriver : SftpConnectionDisplayDriverBase<McpResource>
{
    private static readonly LocalizationSource _serverSource = LocalizationSource.Create<SftpResourceDisplayDriver>("Server");
    private static readonly LocalizationSource _authenticationSource = LocalizationSource.Create<SftpResourceDisplayDriver>("Authentication");
    private static readonly LocalizationSource _connectionOptionsSource = LocalizationSource.Create<SftpResourceDisplayDriver>("Connection options");
    private static readonly LocalizationSource _proxySource = LocalizationSource.Create<SftpResourceDisplayDriver>("Proxy");

    /// <summary>
    /// Initializes a new instance of the <see cref="SftpResourceDisplayDriver"/> class.
    /// </summary>
    /// <param name="serviceProvider">The tenant's services, which hold the Secrets module when it is enabled.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    /// <param name="egressPolicy">Keeps the server and proxy off the site's own network.</param>
    public SftpResourceDisplayDriver(
        IServiceProvider serviceProvider,
        IStringLocalizer<SftpResourceDisplayDriver> stringLocalizer,
        FileTransferEgressPolicy egressPolicy = null)
        : base(serviceProvider, stringLocalizer, egressPolicy)
    {
    }

    public override IDisplayResult Edit(McpResource resource, BuildEditorContext context)
    {
        if (resource.Source != SftpResourceConstants.Type)
        {
            return null;
        }

        return Combine(
            Initialize<SftpConnectionFieldsViewModel>("SftpResourceServer_Edit", model => Populate(resource, model))
                .Location(l => l.Zone("Content", "5").Card(_serverSource, "40")),
            Initialize<RemoteResourceFolderViewModel>("SftpResourceFolder_Edit", model => model.RootPath = resource.GetOrCreate<SftpConnectionMetadata>().RootPath)
                .Location(l => l.Zone("Content", "5.01").Card(_serverSource, "40")),
            Initialize<SftpConnectionFieldsViewModel>("SftpResourceAuthentication_Edit", model => Populate(resource, model))
                .Location(l => l.Zone("Content", "5.05").Card(_authenticationSource, "45")),
            Initialize<SftpConnectionFieldsViewModel>("SftpResourceConnectionOptions_Edit", model => Populate(resource, model))
                .Location(l => l.Zone("Content", "5.2").Card(_connectionOptionsSource, "60")),
            Initialize<SftpConnectionFieldsViewModel>("SftpResourceProxy_Edit", model => Populate(resource, model))
                .Location(l => l.Zone("Content", "5.3").Card(_proxySource, "70")));
    }

    private static void Populate(McpResource resource, SftpConnectionFieldsViewModel model)
    {
        PopulateConnectionFields(resource, resource.GetOrCreate<SftpConnectionMetadata>(), model);
    }

    public override async Task<IDisplayResult> UpdateAsync(McpResource resource, UpdateEditorContext context)
    {
        if (resource.Source != SftpResourceConstants.Type)
        {
            return null;
        }

        var model = new SftpConnectionFieldsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var folder = new RemoteResourceFolderViewModel();

        await context.Updater.TryUpdateModelAsync(folder, Prefix);

        var metadata = await ApplyConnectionFieldsAsync(context, model, resource, resource.GetOrCreate<SftpConnectionMetadata>());
        metadata.RootPath = RemoteResourceFolder.Apply(context, folder, Prefix, S);
        resource.Put(metadata);

        return Edit(resource, context);
    }
}
