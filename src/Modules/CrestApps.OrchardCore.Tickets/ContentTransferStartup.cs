using CrestApps.OrchardCore.ContentTransfer;
using CrestApps.OrchardCore.Tickets.ContentTransfer;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tickets;

/// <summary>
/// Lets open tickets be imported from a file through ContentTransfer, such as the tickets still open in the system a
/// provider moves from.
/// </summary>
[RequireFeatures(ContentTransferConstants.Feature.ModuleId)]
public sealed class ContentTransferStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddContentTransferImportTarget<TicketsImportTarget>();
    }
}
