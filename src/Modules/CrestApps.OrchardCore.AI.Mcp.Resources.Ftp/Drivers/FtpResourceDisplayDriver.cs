using CrestApps.Core;
using CrestApps.Core.AI.Ftp;
using CrestApps.Core.AI.Ftp.Models;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.OrchardCore.AI.FileTransfer.Core.Drivers;
using CrestApps.OrchardCore.AI.FileTransfer.Core.ViewModels;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.AI.Mcp.Resources.Ftp.Drivers;

/// <summary>
/// Display driver for the FTP connection of an FTP MCP resource.
/// </summary>
public sealed class FtpResourceDisplayDriver : FtpConnectionDisplayDriverBase<McpResource>
{
    private static readonly LocalizationSource _serverSource = LocalizationSource.Create<FtpResourceDisplayDriver>("Server");
    private static readonly LocalizationSource _connectionOptionsSource = LocalizationSource.Create<FtpResourceDisplayDriver>("Connection options");

    /// <summary>
    /// Initializes a new instance of the <see cref="FtpResourceDisplayDriver"/> class.
    /// </summary>
    /// <param name="dataProtectionProvider">The data protection provider.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public FtpResourceDisplayDriver(
        IDataProtectionProvider dataProtectionProvider,
        IStringLocalizer<FtpResourceDisplayDriver> stringLocalizer)
        : base(dataProtectionProvider, stringLocalizer)
    {
    }

    public override IDisplayResult Edit(McpResource resource, BuildEditorContext context)
    {
        if (resource.Source != FtpResourceConstants.Type)
        {
            return null;
        }

        return Combine(
            Initialize<FtpConnectionFieldsViewModel>("FtpResourceServer_Edit", model => Populate(resource, model))
                .Location(l => l.Zone("Content", "5").Card(_serverSource, "40")),
            Initialize<RemoteResourceFolderViewModel>("FtpResourceFolder_Edit", model => model.RootPath = resource.GetOrCreate<FtpConnectionMetadata>().RootPath)
                .Location(l => l.Zone("Content", "5.01").Card(_serverSource, "40")),
            Initialize<FtpConnectionFieldsViewModel>("FtpResourceConnectionOptions_Edit", model => Populate(resource, model))
                .Location(l => l.Zone("Content", "5.2").Card(_connectionOptionsSource, "60")));
    }

    private static void Populate(McpResource resource, FtpConnectionFieldsViewModel model)
    {
        PopulateConnectionFields(resource.GetOrCreate<FtpConnectionMetadata>(), model);
    }

    public override async Task<IDisplayResult> UpdateAsync(McpResource resource, UpdateEditorContext context)
    {
        if (resource.Source != FtpResourceConstants.Type)
        {
            return null;
        }

        var model = new FtpConnectionFieldsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var folder = new RemoteResourceFolderViewModel();

        await context.Updater.TryUpdateModelAsync(folder, Prefix);

        var metadata = ApplyConnectionFields(context, model, resource.GetOrCreate<FtpConnectionMetadata>());
        metadata.RootPath = RemoteResourceFolder.Apply(context, folder, Prefix, S);
        resource.Put(metadata);

        return Edit(resource, context);
    }
}
