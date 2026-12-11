using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Records;
using CrestApps.OrchardCore.Banking.AI;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Banking.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Banking;

/// <summary>
/// Adds the bank account AI tools when the Orchard Core AI Agent feature is on: the business's and payees' accounts
/// read, checked, moved to another status and deleted, the signed-in person's own accounts listed and closed, and the
/// <c>bankAccount</c> record kind, written by replaying the bank account editor. None returns a full account or routing
/// number.
/// </summary>
[Feature(BankingConstants.Features.Banking)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIToolsStartup : StartupBase
{
    /// <summary>
    /// The name of the bank account record kind.
    /// </summary>
    public const string BankAccountKind = "bankAccount";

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
        services.AddCoreAITool<ListBankAccountsTool>(ListBankAccountsTool.TheName)
            .WithTitle(S["List Bank Accounts"])
            .WithDescription(S["Lists the business's and payees' bank accounts with the owner, bank, kind, currency, last digits, status and what uses each. Never the account or routing number."])
            .WithCategory(S["Banking"])
            .Selectable();

        services.AddCoreAITool<GetBankAccountTool>(GetBankAccountTool.TheName)
            .WithTitle(S["Get Bank Account"])
            .WithDescription(S["Reads one bank account: owner, bank, last digits, status and its last change, verification, what uses it and the ways it can be checked."])
            .WithCategory(S["Banking"])
            .Selectable();

        services.AddCoreAITool<VerifyBankAccountTool>(VerifyBankAccountTool.TheName)
            .WithTitle(S["Verify Bank Account"])
            .WithDescription(S["Starts checking a bank account with a verifier, such as a prenote test entry sent to the bank."])
            .WithCategory(S["Banking"])
            .Selectable()
            .AsExternal();

        services.AddCoreAITool<SetBankAccountStatusTool>(SetBankAccountStatusTool.TheName)
            .WithTitle(S["Set Bank Account Status"])
            .WithDescription(S["Moves a bank account between Unverified, Verification sent, Verified and Failed, or closes it for good, with a reason."])
            .WithCategory(S["Banking"])
            .Selectable()
            .AsDestructive();

        services.AddCoreAITool<DeleteBankAccountTool>(DeleteBankAccountTool.TheName)
            .WithTitle(S["Delete Bank Account"])
            .WithDescription(S["Deletes a bank account nothing uses; one in use is closed instead."])
            .WithCategory(S["Banking"])
            .Selectable()
            .AsDestructive();

        services.AddCoreAITool<ListMyBankAccountsTool>(ListMyBankAccountsTool.TheName)
            .WithTitle(S["List My Bank Accounts"])
            .WithDescription(S["Lists the signed-in person's own bank accounts: name, bank, last digits and status."])
            .WithCategory(S["Banking"])
            .Selectable();

        services.AddCoreAITool<CloseMyBankAccountTool>(CloseMyBankAccountTool.TheName)
            .WithTitle(S["Close My Bank Account"])
            .WithDescription(S["Closes one of the signed-in person's own bank accounts, so no payment goes to it any more."])
            .WithCategory(S["Banking"])
            .Selectable()
            .AsDestructive();

        services.AddAIRecordKind<BankAccount>(BankAccountKind, kind => kind
            .WithTitle(S["Bank account"])
            .WithDescription(S["a bank account of the business or of a person or organization it pays: name, owner (a party as Kind:Id, empty for the business), holder, kind, country, currency, bank name, the last digits of the number, and the status with a reason (Closed is final). The routing and account numbers are never shown or taken: they are typed on the bank account page, so a payee's account, which needs its numbers, is added there; the business's own account can be added here and its numbers typed later. An account in use can't be deleted: close it instead"])
            .WithPermission(BankingPermissions.ManageBankAccounts)
            .UseCatalogManager<IBankAccountManager>()
            .WithProjection(BankAccountDescriptions.Project)
            .RequireSaveApproval()
            .WithSecretFields("RoutingNumber", "AccountNumber")
            .WithInUseCheck(BankAccountDescriptions.InUseAsync)
            .UseEditorReplay());
    }
}
