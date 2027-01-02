using CrestApps.OrchardCore.Agreements.Invoicing.Services;
using CrestApps.OrchardCore.Agreements.Invoicing.Workflows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Modules;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.Agreements.Invoicing;

/// <summary>
/// Starts workflows when the billing of an agreement needs someone, and lets them ask how its payments stand.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<AgreementPaymentSetupMissingEvent, AgreementBillingEventDisplayDriver<AgreementPaymentSetupMissingEvent>>();
        services.AddActivity<AgreementPaymentSetupCompletedEvent, AgreementBillingEventDisplayDriver<AgreementPaymentSetupCompletedEvent>>();
        services.AddActivity<AgreementOverdueEvent, AgreementBillingEventDisplayDriver<AgreementOverdueEvent>>();
        services.AddActivity<AgreementPaymentsCurrentEvent, AgreementBillingEventDisplayDriver<AgreementPaymentsCurrentEvent>>();
        services.AddActivity<CheckAgreementPaymentsTask, CheckAgreementPaymentsTaskDisplayDriver>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAgreementBillingObserver, AgreementBillingWorkflowObserver>());
    }
}
