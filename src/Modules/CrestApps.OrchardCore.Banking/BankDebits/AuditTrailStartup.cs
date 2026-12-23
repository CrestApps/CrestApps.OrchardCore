using CrestApps.OrchardCore.Banking.BankDebits.AuditTrail;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.AuditTrail.Services.Models;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Banking.BankDebits;

/// <summary>
/// Writes the changes of bank debits to the Audit Trail.
/// </summary>
[Feature(BankDebitsConstants.Features.BankDebits)]
[RequireFeatures(OrchardCoreFeatureIds.AuditTrail)]
public sealed class AuditTrailStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddTransient<IConfigureOptions<AuditTrailOptions>, BankDebitsAuditTrailEvents>();
        services.AddBankDebitObserver<BankDebitsAuditRecorder>();
    }
}
