using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Sftp;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.FileSources.Sftp.Drivers;
using CrestApps.OrchardCore.AI.FileTransfer.Core.Handlers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.FileSources.Sftp;

/// <summary>
/// Registers services and configuration for this feature.
/// </summary>
public sealed class Startup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        // Registers only the ingestion connector. Exposing SFTP as an MCP resource is a separate feature,
        // and taking this one does not start an MCP server.
        services.AddCoreSftpIngestionConnector();

        services.AddDisplayDriver<FileSource, SftpFileSourceDisplayDriver>();

        // The FTP and SFTP features share it, and it runs once when both are on.
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<FileSource>, FileTransferSecretsHandler>());
    }
}
