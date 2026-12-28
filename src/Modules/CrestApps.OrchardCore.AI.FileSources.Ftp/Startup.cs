using CrestApps.OrchardCore.AI.FileTransfer.Core;
using CrestApps.Core.AI.Ftp;
using CrestApps.Core.AI.Ftp.Models;
using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.FileSources.Ftp.Drivers;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.FileSources.Ftp;

/// <summary>
/// Registers services and configuration for this feature.
/// </summary>
public sealed class Startup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        // Registers only the ingestion connector. Exposing FTP as an MCP resource is a separate feature,
        // and taking this one does not start an MCP server.
        services.AddCoreFtpIngestionConnector();

        services.AddDisplayDriver<FileSource, FtpFileSourceDisplayDriver>();

        // Encrypts the credentials that a recipe or an API call brings in clear text.
        services.Configure<ImportedSecretOptions<FileSource>>(options
            => options.DataProtectionPurposes[nameof(FtpConnectionMetadata)] = FtpResourceConstants.DataProtectionPurpose);
        services.AddFileTransferHostOptions();

        // Refuses a server on the site's own network when a file source is saved, and has the package ask the same policy
        // before every connection.
        services.AddFtpIngestionEgressGuard();
    }
}
