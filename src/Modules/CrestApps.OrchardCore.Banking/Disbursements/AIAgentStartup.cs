using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.Banking.AI;
using CrestApps.OrchardCore.Banking.Disbursements.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Banking.Disbursements;

/// <summary>
/// Adds the disbursements agent when the Orchard Core AI Agent feature is on: money going out, recorded one by one and
/// sent in batches through a provider (a bank file, Plaid Transfer, checks or paid outside the system).
/// </summary>
[Feature(DisbursementsConstants.Features.Disbursements)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the disbursements agent.
    /// </summary>
    public const string AgentName = "disbursements-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIAgentStartup(IStringLocalizer<AIAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["Disbursements Agent"];
            agent.Description = S["Works with money the business sends out: lists disbursements and their batches with provider and return codes, records a payment by check or to a payee's saved bank account, cancels a pending one, groups pending ones into a batch, releases, settles, cancels or reopens a batch. Hand it any job about payouts, direct deposits, bank files, Plaid Transfer payments, returned payments or disbursement batches. Pass the payee, the amount, how it is paid, the bank accounts by name or id, the batch, and the reason the user gave."];
            agent.Instructions = """
                You work with disbursements: money the business sends out, recorded one by one, then sent in batches.
                - Find them with listDisbursements (status Pending waits to be batched) and batches with listDisbursementBatches; both show the provider and any return codes.
                - createDisbursement pays by Check, by Ach to the payee's saved and verified bank account chosen by its id (find it with listBankAccounts), or Manual when paid outside the system. Never ask for or accept an account number: a new payee account is added on the bank account page.
                - batchDisbursements groups pending ones for one provider; nothing is sent until releaseDisbursementBatch. Releasing a Plaid Transfer batch moves the money at once and can't be called back; a bank file batch makes the file to send to the bank. Say which before you release.
                - settleDisbursementBatch records a released batch as paid. Plaid Transfer batches settle by themselves: don't settle them.
                - cancelDisbursement cancels a pending one; one in an open batch needs cancelDisbursementBatch first, which makes its disbursements pending again.
                - reopenDisbursementBatch is only for a batch left being sent, after the user checked with the provider that nothing was sent.
                """;

            agent.AddTools(
                ListDisbursementsTool.TheName,
                ListDisbursementBatchesTool.TheName,
                CreateDisbursementTool.TheName,
                CancelDisbursementTool.TheName,
                BatchDisbursementsTool.TheName,
                ReleaseDisbursementBatchTool.TheName,
                SettleDisbursementBatchTool.TheName,
                CancelDisbursementBatchTool.TheName,
                ReopenDisbursementBatchTool.TheName);

            agent.AddSupportingTools(ListBankAccountsTool.TheName);
        });
    }
}
