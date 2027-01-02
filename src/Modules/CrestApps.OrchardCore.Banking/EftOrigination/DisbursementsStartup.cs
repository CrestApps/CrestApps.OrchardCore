using CrestApps.OrchardCore.Banking.Disbursements;
using CrestApps.OrchardCore.Banking.EftOrigination.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Banking.EftOrigination;

/// <summary>
/// Sends batches of disbursements as EFT files when Disbursements is on.
/// </summary>
[Feature(EftOriginationConstants.Features.EftOrigination)]
[RequireFeatures(DisbursementsConstants.Features.Disbursements)]
public sealed class DisbursementsStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
        => services.AddDisbursementsEft();
}
