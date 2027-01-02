using CrestApps.Core.Services;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Assets.ContentTransfer;
using CrestApps.OrchardCore.ContentTransfer;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets;

/// <summary>
/// Lets assets be imported from a file through ContentTransfer, such as the configuration items of the system a provider
/// moves from.
/// </summary>
[RequireFeatures(ContentTransferConstants.Feature.ModuleId)]
public sealed class ContentTransferStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddContentTransferImportTarget<AssetsImportTarget>();
    }
}
