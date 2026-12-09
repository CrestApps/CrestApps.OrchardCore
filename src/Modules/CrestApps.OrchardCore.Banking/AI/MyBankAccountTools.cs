using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Banking.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Banking.AI;

/// <summary>
/// Finds the signed-in person's own bank accounts, as My Bank Accounts does: the accounts owned by one of the parties
/// the person is (their user, their staff member...).
/// </summary>
internal static class OwnBankAccounts
{
    /// <summary>
    /// Gets the parties the caller is.
    /// </summary>
    /// <param name="services">The services of the call.</param>
    /// <param name="caller">The caller.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The parties.</returns>
    public static Task<IReadOnlyList<PartyRef>> PartiesAsync(IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
        => UserParties.GetAsync(services.GetServices<IUserPartySource>(), caller.FindFirstValue(ClaimTypes.NameIdentifier), cancellationToken);

    /// <summary>
    /// Finds one of the caller's own accounts; another person's account is never found.
    /// </summary>
    /// <param name="services">The services of the call.</param>
    /// <param name="caller">The caller.</param>
    /// <param name="id">The account's id.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The account, or <see langword="null"/>.</returns>
    public static async Task<BankAccount> FindAsync(IServiceProvider services, ClaimsPrincipal caller, string id, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(id) || await services.GetRequiredService<IBankAccountManager>().FindByIdAsync(id, cancellationToken) is not { } account)
        {
            return null;
        }

        return (await PartiesAsync(services, caller, cancellationToken)).Contains(account.Owner) ? account : null;
    }
}

/// <summary>
/// Lists the signed-in person's own bank accounts, as My Bank Accounts does: name, bank, last digits and status. Needs
/// <see cref="BankingPermissions.ManageOwnBankAccounts"/>.
/// </summary>
internal sealed class ListMyBankAccountsTool : BankingAIToolBase
{
    public const string TheName = "listMyBankAccounts";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {},
          "additionalProperties": false
        }
        """);

    public override string Name => TheName;

    public override string Description => "Lists the signed-in person's own bank accounts (where their pay or refunds can go): name, holder, bank, kind, currency, the last digits of the number and the status. Never the account or routing number; adding or changing an account's numbers is done on My Bank Accounts.";

    public override JsonElement JsonSchema => _schema;

    protected override Permission Permission => BankingPermissions.ManageOwnBankAccounts;

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var parties = await OwnBankAccounts.PartiesAsync(services, caller, cancellationToken);
        IReadOnlyList<BankAccount> accounts = parties.Count == 0 ? [] : await services.GetRequiredService<IBankAccountManager>().ListByOwnersAsync(parties, cancellationToken);

        return Json(new
        {
            accounts = accounts
                .OrderBy(account => account.Status == BankAccountStatus.Closed ? 1 : 0)
                .ThenBy(account => account.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(account => new
                {
                    id = account.ItemId,
                    name = account.Name,
                    holderName = account.HolderName,
                    bankName = account.BankName,
                    kind = account.Kind.ToString(),
                    currency = account.Currency,
                    lastDigits = BankAccountNumbers.LastDigits(account),
                    status = account.Status.ToString(),
                    canReceivePayments = account.CanReceivePayments(),
                }),
            note = accounts.Count == 0 ? "You have no bank account here. Add one on My Bank Accounts." : null,
        });
    }
}

/// <summary>
/// Closes one of the signed-in person's own bank accounts, as the Close button of My Bank Accounts does: no payment
/// goes to it any more, and closing is final. Needs <see cref="BankingPermissions.ManageOwnBankAccounts"/>; it asks for
/// approval.
/// </summary>
internal sealed class CloseMyBankAccountTool : BankingAIToolBase
{
    public const string TheName = "closeMyBankAccount";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "id": { "type": "string", "description": "The account's id, from listMyBankAccounts." }
          },
          "required": ["id"],
          "additionalProperties": false
        }
        """);

    public override string Name => TheName;

    public override string Description => "Closes one of the signed-in person's own bank accounts, so no payment goes to it any more. Closing is final: to be paid to another account, the person adds it on My Bank Accounts.";

    public override JsonElement JsonSchema => _schema;

    protected override Permission Permission => BankingPermissions.ManageOwnBankAccounts;

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        if (await OwnBankAccounts.FindAsync(services, caller, ReadString(arguments, "id"), cancellationToken) is not { } account)
        {
            return "Nothing was closed: you have no bank account with that id. Use listMyBankAccounts to find it.";
        }

        if (account.Status == BankAccountStatus.Closed)
        {
            return $"Nothing was closed: {account.Name} is already closed.";
        }

        if (!await services.GetRequiredService<IBankAccountService>().ChangeStatusAsync(account, BankAccountStatus.Closed, "Closed by its owner", cancellationToken: cancellationToken))
        {
            return $"Nothing was closed: {account.Name} can't be closed now.";
        }

        return Json(new
        {
            id = account.ItemId,
            name = account.Name,
            status = account.Status.ToString(),
            message = "The bank account has been closed. No payment goes to it any more.",
        });
    }
}
