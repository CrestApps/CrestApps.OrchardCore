using CrestApps.Core.AI;
using CrestApps.OrchardCore.Banking.Disbursements.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Banking.Disbursements;

/// <summary>
/// Adds the disbursement AI tools when the Orchard Core AI Agent feature is on: money going out listed, recorded and
/// cancelled, and batches made, released, settled, cancelled and reopened, each through the same service and
/// permission as the Disbursements pages. None returns a bank account's numbers or takes a typed account number.
/// </summary>
[Feature(DisbursementsConstants.Features.Disbursements)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIToolsStartup(IStringLocalizer<AIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ListDisbursementsTool>(ListDisbursementsTool.TheName)
            .WithTitle(S["List Disbursements"])
            .WithDescription(S["Lists money waiting to go out or already sent: payee, amount, method, provider, source, status and return codes."])
            .WithCategory(S["Banking"])
            .Selectable();

        services.AddCoreAITool<ListDisbursementBatchesTool>(ListDisbursementBatchesTool.TheName)
            .WithTitle(S["List Disbursement Batches"])
            .WithDescription(S["Lists disbursement batches with provider, count, total, effective date, status and the payments that came back."])
            .WithCategory(S["Banking"])
            .Selectable();

        services.AddCoreAITool<BatchDisbursementsTool>(BatchDisbursementsTool.TheName)
            .WithTitle(S["Batch Disbursements"])
            .WithDescription(S["Groups chosen pending disbursements into a batch for a provider, with the day the money arrives."])
            .WithCategory(S["Banking"])
            .Selectable()
            .AsWrite()
            .RequireApproval();

        services.AddCoreAITool<ReleaseDisbursementBatchTool>(ReleaseDisbursementBatchTool.TheName)
            .WithTitle(S["Release Disbursement Batch"])
            .WithDescription(S["Sends a batch through its provider: makes the bank file or the checks, or moves the money at once through Plaid Transfer."])
            .WithCategory(S["Banking"])
            .Selectable()
            .AsExternal();

        services.AddCoreAITool<CancelDisbursementTool>(CancelDisbursementTool.TheName)
            .WithTitle(S["Cancel Disbursement"])
            .WithDescription(S["Cancels a pending disbursement, with a reason."])
            .WithCategory(S["Banking"])
            .Selectable()
            .AsDestructive();

        services.AddCoreAITool<CancelDisbursementBatchTool>(CancelDisbursementBatchTool.TheName)
            .WithTitle(S["Cancel Disbursement Batch"])
            .WithDescription(S["Cancels an open batch; its disbursements are pending again."])
            .WithCategory(S["Banking"])
            .Selectable()
            .AsDestructive();

        services.AddCoreAITool<CreateDisbursementTool>(CreateDisbursementTool.TheName)
            .WithTitle(S["Create Disbursement"])
            .WithDescription(S["Records a payment to a payee by check, or by deposit to a saved bank account chosen by its id."])
            .WithCategory(S["Banking"])
            .Selectable()
            .AsExternal();

        services.AddCoreAITool<SettleDisbursementBatchTool>(SettleDisbursementBatchTool.TheName)
            .WithTitle(S["Settle Disbursement Batch"])
            .WithDescription(S["Records a released batch as paid. A Plaid Transfer batch settles by itself and is refused."])
            .WithCategory(S["Banking"])
            .Selectable()
            .AsDestructive();

        services.AddCoreAITool<ReopenDisbursementBatchTool>(ReopenDisbursementBatchTool.TheName)
            .WithTitle(S["Reopen Disbursement Batch"])
            .WithDescription(S["Reopens a batch left half-sent, after checking with the provider that nothing was sent."])
            .WithCategory(S["Banking"])
            .Selectable()
            .AsDestructive();
    }
}
