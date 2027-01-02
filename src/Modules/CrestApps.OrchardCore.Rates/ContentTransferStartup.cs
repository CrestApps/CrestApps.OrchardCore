using CrestApps.Core.Services;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.ContentTransfer;
using CrestApps.OrchardCore.Rates.ContentTransfer;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Rates;

/// <summary>
/// Lets rate cards be imported from a file through ContentTransfer.
/// </summary>
[RequireFeatures(ContentTransferConstants.Feature.ModuleId)]
public sealed class ContentTransferStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddContentTransferImportTarget<RateCardsImportTarget>();
    }
}
