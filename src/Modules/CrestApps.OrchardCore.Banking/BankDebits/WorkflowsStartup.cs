using CrestApps.OrchardCore.Banking.BankDebits.Workflows;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.Banking.BankDebits;

/// <summary>
/// Adds the workflow activities of bank debits.
/// </summary>
[Feature(BankDebitsConstants.Features.BankDebits)]
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<BankDebitCreatedEvent, BankDebitEventActivityDisplayDriver<BankDebitCreatedEvent>>();
        services.AddActivity<BankDebitTransmittedEvent, BankDebitEventActivityDisplayDriver<BankDebitTransmittedEvent>>();
        services.AddActivity<BankDebitClearedEvent, BankDebitEventActivityDisplayDriver<BankDebitClearedEvent>>();
        services.AddActivity<BankDebitReturnedEvent, BankDebitEventActivityDisplayDriver<BankDebitReturnedEvent>>();
        services.AddActivity<CreateBankDebitBatchTask, CreateBankDebitBatchTaskDisplayDriver>();
        services.AddBankDebitObserver<BankDebitWorkflowObserver>();
    }
}
