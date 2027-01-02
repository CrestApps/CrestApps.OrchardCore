using CrestApps.OrchardCore.ContentTransfer;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Agreements;

/// <summary>
/// Lets agreements with their entitlements be imported from a file through ContentTransfer, such as the contracts of the
/// system a provider moves from.
/// </summary>
[RequireFeatures(ContentTransferConstants.Feature.ModuleId)]
public sealed class ContentTransferStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
        => services.AddContentTransferImportTarget<CrestApps.OrchardCore.Agreements.ContentTransfer.AgreementsImportTarget>();
}
