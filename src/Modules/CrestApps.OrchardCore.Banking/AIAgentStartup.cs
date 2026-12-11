using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.Banking.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Banking;

/// <summary>
/// Adds the banking agent when the Orchard Core AI Agent feature is on: bank accounts, the check register and check
/// layouts. The check tools and Plaid's test are named by name, so they are skipped when Checks or Plaid is off.
/// </summary>
[Feature(BankingConstants.Features.Banking)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the banking agent.
    /// </summary>
    public const string AgentName = "banking-agent";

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
            agent.DisplayText = S["Banking Agent"];
            agent.Description = S["Works with the business's and payees' bank accounts and the check register: finds and reads accounts (last digits only), checks an account with a verifier, moves it between statuses or closes it, deletes one nothing uses, adds or changes an account through the record tools, issues checks, changes a check that waits to print, voids, reissues, stops and clears checks, sets the next check number, manages check layouts, and tests the Plaid settings. Hand it any job about bank accounts, checks, check stock or Plaid. Pass the account or check (name, number or id), the payee, the amount, the date and the reason the user gave. Money going out in batches goes to disbursements-agent."];
            agent.Instructions = """
                You work with bank accounts and checks. Never ask for, repeat or accept an account or routing number: people type them on the bank account page. Tools show only the last digits.
                - Find accounts with listBankAccounts (owner business for the business's own) and read one with getBankAccount before you change it; it lists the statuses it can move to and the ways it can be checked.
                - verifyBankAccount starts a check, such as a prenote; the account moves to VerificationSent or Verified. setBankAccountStatus moves an account by hand with the user's reason. Closed is final: a closed account can't be reopened, so add a new one instead.
                - deleteBankAccount deletes only an account nothing uses; when it is in use, close it instead.
                - For an account's name, holder, bank, kind, currency or owner, use saveRecordWithApproval with the kind bankAccount (getRecord shows its fields). A payee's account needs its numbers, so it is added on the bank account page; say so.
                - Checks: find them with listChecks. issueCheck draws on one of the business's checking or savings accounts, in its currency. updateCheck changes only a check that waits to print; a printed one is voided and issued again. voidCheck, reissueCheck and stopCheckPayment need the user's reason; stopCheckPayment only records the stop, so remind the user to call the bank. setCheckCleared records what the bank paid, or with cleared false that it did not.
                - setNextCheckNumber is for new check stock; it can't go back to a number already used.
                - Check layouts are the record kind checkLayout (listRecords, getRecord, saveRecord, deleteRecord). Signature images and the check line font are uploaded on the check layout page only.
                - testPlaidConnection says whether the Plaid settings work; it changes nothing.
                """;

            agent.AddTools(
                ListBankAccountsTool.TheName,
                GetBankAccountTool.TheName,
                VerifyBankAccountTool.TheName,
                SetBankAccountStatusTool.TheName,
                DeleteBankAccountTool.TheName,
                "listChecks",
                "issueCheck",
                "updateCheck",
                "voidCheck",
                "reissueCheck",
                "setCheckCleared",
                "stopCheckPayment",
                "setNextCheckNumber",
                "testPlaidConnection");

            agent.AddSupportingTools(
                "listRecords",
                "getRecord",
                "saveRecord",
                "saveRecordWithApproval",
                "deleteRecord");
        });
    }
}
