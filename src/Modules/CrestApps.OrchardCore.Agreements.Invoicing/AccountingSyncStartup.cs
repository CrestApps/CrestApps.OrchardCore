using CrestApps.OrchardCore.AccountingSync;
using CrestApps.OrchardCore.Agreements.Invoicing.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Agreements.Invoicing;

/// <summary>
/// Gives the accounting sync the prepaid revenue of block-hours and retainer agreements.
/// </summary>
[RequireFeatures(AccountingSyncConstants.Features.AccountingSync)]
public sealed class AccountingSyncStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddPrepaidRevenueSource<AgreementPrepaidRevenueSource>();
}
