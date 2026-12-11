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
/// How the bank account tools and the <c>bankAccount</c> record kind describe an account: its owner, bank, kind,
/// currency, the last digits of its number and its status. Never the account or routing number.
/// </summary>
internal static class BankAccountDescriptions
{
    /// <summary>
    /// The status names a person may give.
    /// </summary>
    public static readonly string[] StatusNames = Enum.GetNames<BankAccountStatus>();

    /// <summary>
    /// The allow-listed fields of an account for the record tools.
    /// </summary>
    /// <param name="account">The account.</param>
    /// <returns>The fields.</returns>
    public static object Project(BankAccount account)
        => new
        {
            id = account.ItemId,
            name = account.Name,
            owner = account.Owner.IsEmpty ? null : account.Owner.ToString(),
            isBusinessAccount = account.Owner.IsEmpty,
            holderName = account.HolderName,
            bankName = account.BankName,
            kind = account.Kind.ToString(),
            country = account.Country,
            currency = account.Currency,
            lastDigits = BankAccountNumbers.LastDigits(account),
            hasNumbers = BankAccountNumbers.HasNumbers(account),
            status = account.Status.ToString(),
            statusReason = account.StatusReason,
            verificationMethod = account.VerificationMethod,
        };

    /// <summary>
    /// Says why an account can't be deleted: what still uses it, or <see langword="null"/> when nothing does.
    /// </summary>
    /// <param name="services">The services of the call.</param>
    /// <param name="account">The account.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Why it can't be deleted, or <see langword="null"/>.</returns>
    public static async ValueTask<string> InUseAsync(IServiceProvider services, BankAccount account, CancellationToken cancellationToken)
    {
        var usages = await services.GetRequiredService<IBankAccountService>().GetUsagesAsync(account, cancellationToken);

        return usages.Count == 0
            ? null
            : $"{account.Name} is in use and can't be deleted: {string.Join(" ", usages)} Close it instead.";
    }

    /// <summary>
    /// Describes accounts for an answer, with their owners' names.
    /// </summary>
    /// <param name="services">The services of the call.</param>
    /// <param name="accounts">The accounts.</param>
    /// <param name="withUsages">Whether to say what uses each account.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The descriptions.</returns>
    public static async Task<List<Dictionary<string, object>>> DescribeAsync(IServiceProvider services, IReadOnlyList<BankAccount> accounts, bool withUsages, CancellationToken cancellationToken)
    {
        var owners = accounts.Where(account => !account.Owner.IsEmpty).Select(account => account.Owner).Distinct().ToList();
        var names = owners.Count > 0 && services.GetService<IPartyDirectory>() is { } directory
            ? await directory.GetNamesAsync(owners, cancellationToken)
            : new Dictionary<PartyRef, string>();
        var service = services.GetRequiredService<IBankAccountService>();
        var described = new List<Dictionary<string, object>>();

        foreach (var account in accounts)
        {
            var entry = new Dictionary<string, object>
            {
                ["id"] = account.ItemId,
                ["name"] = account.Name,
                ["owner"] = account.Owner.IsEmpty ? "The business" : names.GetValueOrDefault(account.Owner) ?? account.Owner.Id,
                ["ownerKind"] = account.Owner.IsEmpty ? null : account.Owner.Kind,
                ["holderName"] = account.HolderName,
                ["bankName"] = account.BankName,
                ["kind"] = account.Kind.ToString(),
                ["currency"] = account.Currency,
                ["lastDigits"] = BankAccountNumbers.LastDigits(account),
                ["status"] = account.Status.ToString(),
            };

            if (withUsages)
            {
                entry["usedBy"] = await service.GetUsagesAsync(account, cancellationToken);
            }

            described.Add(entry);
        }

        return described;
    }
}

/// <summary>
/// Lists bank accounts as Banking › Bank Accounts does: the business's own and the payees', with the last digits of the
/// number, the status and what uses each. Needs <see cref="BankingPermissions.ManageBankAccounts"/>.
/// </summary>
internal sealed class ListBankAccountsTool : BankingAIToolBase
{
    public const string TheName = "listBankAccounts";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "query": { "type": "string", "description": "Text to find in the account's name, holder or bank name." },
            "owner": { "type": "string", "description": "business for the business's own accounts, payees for the people and organizations it pays, or a party as Kind:Id (such as Staff:4kz...). Leave out for all." },
            "status": { "type": "string", "enum": ["Unverified", "VerificationSent", "Verified", "Failed", "Closed"], "description": "Only accounts with this status." },
            "page": { "type": "integer", "description": "The page, from 1." },
            "pageSize": { "type": "integer", "description": "Accounts per page, 1 to 50. Default 20." }
          },
          "additionalProperties": false
        }
        """);

    public override string Name => TheName;

    public override string Description => "Lists bank accounts: the business's own and those of the people and organizations it pays. Each shows the owner, name, holder, bank, kind, currency, the last digits of the number, the status and what uses it. Never the account or routing number.";

    public override JsonElement JsonSchema => _schema;

    protected override Permission Permission => BankingPermissions.ManageBankAccounts;

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        BankAccountStatus? status = null;

        if (ReadString(arguments, "status") is { } statusText)
        {
            if (!Enum.TryParse<BankAccountStatus>(statusText, ignoreCase: true, out var parsed))
            {
                return $"Nothing was listed: status is one of {string.Join(", ", BankAccountDescriptions.StatusNames)}.";
            }

            status = parsed;
        }

        var owner = ReadString(arguments, "owner");
        PartyRef? party = null;

        if (owner is not null && !string.Equals(owner, "business", StringComparison.OrdinalIgnoreCase) && !string.Equals(owner, "payees", StringComparison.OrdinalIgnoreCase))
        {
            if (!PartyRef.TryParse(owner, out var parsedOwner))
            {
                return "Nothing was listed: owner is business, payees, or a party as Kind:Id.";
            }

            party = parsedOwner;
        }

        var query = ReadString(arguments, "query");
        var (page, pageSize) = ReadPaging(arguments);
        var manager = services.GetRequiredService<IBankAccountManager>();
        var accounts = party is { } one ? await manager.ListByOwnersAsync([one], cancellationToken) : (await manager.GetAllAsync(cancellationToken)).ToList();
        var matches = accounts
            .Where(account => status is null || account.Status == status)
            .Where(account => owner is null || party is not null
                || (string.Equals(owner, "business", StringComparison.OrdinalIgnoreCase) ? account.Owner.IsEmpty : !account.Owner.IsEmpty))
            .Where(account => query is null
                || (account.Name?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false)
                || (account.HolderName?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false)
                || (account.BankName?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false))
            .OrderBy(account => account.Owner.IsEmpty ? 0 : 1)
            .ThenBy(account => account.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        var pageItems = matches.Skip((page - 1) * pageSize).Take(pageSize).ToList();

        return Json(new
        {
            total = matches.Count,
            page,
            pageSize,
            accounts = await BankAccountDescriptions.DescribeAsync(services, pageItems, withUsages: true, cancellationToken),
        });
    }
}

/// <summary>
/// Reads one bank account as its edit page shows it: owner, bank, kind, currency, last digits, status and when and why
/// it last changed, how it was verified, what uses it, and the ways it can be checked. Needs
/// <see cref="BankingPermissions.ManageBankAccounts"/>.
/// </summary>
internal sealed class GetBankAccountTool : BankingAIToolBase
{
    public const string TheName = "getBankAccount";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "id": { "type": "string", "description": "The bank account's id, from listBankAccounts." }
          },
          "required": ["id"],
          "additionalProperties": false
        }
        """);

    public override string Name => TheName;

    public override string Description => "Reads one bank account: owner, name, holder, bank, kind, currency, the last digits of the number, the status with when and why it last changed, when and how it was verified, what uses it, the statuses it can move to, and the ways it can be checked (for verifyBankAccount). Never the account or routing number.";

    public override JsonElement JsonSchema => _schema;

    protected override Permission Permission => BankingPermissions.ManageBankAccounts;

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        if (ReadString(arguments, "id") is not { } id || await services.GetRequiredService<IBankAccountManager>().FindByIdAsync(id, cancellationToken) is not { } account)
        {
            return "Nothing was found: no bank account has that id. Use listBankAccounts to find it.";
        }

        var service = services.GetRequiredService<IBankAccountService>();
        var entry = (await BankAccountDescriptions.DescribeAsync(services, [account], withUsages: true, cancellationToken))[0];

        entry["country"] = account.Country;
        entry["hasNumbers"] = BankAccountNumbers.HasNumbers(account);
        entry["canReceivePayments"] = account.CanReceivePayments();
        entry["statusChangedAt"] = await LocalAsync(services, account.StatusChangedUtc);
        entry["statusReason"] = account.StatusReason;
        entry["verifiedAt"] = await LocalAsync(services, account.VerifiedUtc);
        entry["verificationMethod"] = account.VerificationMethod;
        entry["numberChangedAt"] = await LocalAsync(services, account.NumberChangedUtc);
        entry["addedAt"] = await LocalAsync(services, account.CreatedUtc);
        entry["canMoveTo"] = BankAccountStatuses.Transitions.Next(account.Status).Select(status => status.ToString()).ToArray();
        entry["verifiers"] = service.Verifiers.Select(verifier => new { name = verifier.Name, displayName = verifier.DisplayName.Value }).ToArray();

        return Json(entry);
    }
}

/// <summary>
/// Starts checking a bank account with a verifier, such as a prenote test entry, as the Verify button on its edit page
/// does. Needs <see cref="BankingPermissions.ManageBankAccounts"/>; it asks for approval, because the check reaches the
/// bank.
/// </summary>
internal sealed class VerifyBankAccountTool : BankingAIToolBase
{
    public const string TheName = "verifyBankAccount";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "id": { "type": "string", "description": "The bank account's id." },
            "verifier": { "type": "string", "description": "The name of the way to check it, from getBankAccount's verifiers. Leave out when there is only one." }
          },
          "required": ["id"],
          "additionalProperties": false
        }
        """);

    public override string Name => TheName;

    public override string Description => "Starts checking a bank account that isn't verified or closed with a verifier, such as a prenote (a test entry of no money sent to the bank). The account moves to Verification sent, or to Verified when the verifier answers at once. Needs the account's numbers, which are typed on the page.";

    public override JsonElement JsonSchema => _schema;

    protected override Permission Permission => BankingPermissions.ManageBankAccounts;

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        if (ReadString(arguments, "id") is not { } id || await services.GetRequiredService<IBankAccountManager>().FindByIdAsync(id, cancellationToken) is not { } account)
        {
            return "Nothing was started: no bank account has that id. Use listBankAccounts to find it.";
        }

        var service = services.GetRequiredService<IBankAccountService>();
        var verifier = ReadString(arguments, "verifier");

        if (verifier is null)
        {
            if (service.Verifiers.Count != 1)
            {
                return service.Verifiers.Count == 0
                    ? "Nothing was started: no way to check an account is turned on, such as Direct Deposit's prenotes."
                    : $"Nothing was started: say which way to check it: {string.Join(", ", service.Verifiers.Select(entry => entry.Name))}.";
            }

            verifier = service.Verifiers[0].Name;
        }

        var result = await service.StartVerificationAsync(account, verifier, cancellationToken);

        if (!result.Succeeded)
        {
            return $"Nothing was started: {result.Message}";
        }

        return Json(new
        {
            id = account.ItemId,
            name = account.Name,
            status = account.Status.ToString(),
            message = string.IsNullOrEmpty(result.Message) ? "Checking the account has started." : result.Message,
        });
    }
}

/// <summary>
/// Moves a bank account to another status with a reason, as the status field of its edit page does: between
/// Unverified, Verification sent, Verified and Failed, or to Closed, which is final. Needs
/// <see cref="BankingPermissions.ManageBankAccounts"/>; it asks for approval.
/// </summary>
internal sealed class SetBankAccountStatusTool : BankingAIToolBase
{
    public const string TheName = "setBankAccountStatus";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "id": { "type": "string", "description": "The bank account's id." },
            "status": { "type": "string", "enum": ["Unverified", "VerificationSent", "Verified", "Failed", "Closed"], "description": "The new status." },
            "reason": { "type": "string", "description": "Why, in the user's words." }
          },
          "required": ["id", "status", "reason"],
          "additionalProperties": false
        }
        """);

    public override string Name => TheName;

    public override string Description => "Moves a bank account to another status, with a reason: between Unverified, VerificationSent, Verified and Failed by hand, or to Closed. Closed is final: a closed account takes no more payments and can't be reopened; add a new account instead.";

    public override JsonElement JsonSchema => _schema;

    protected override Permission Permission => BankingPermissions.ManageBankAccounts;

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        if (ReadString(arguments, "id") is not { } id || await services.GetRequiredService<IBankAccountManager>().FindByIdAsync(id, cancellationToken) is not { } account)
        {
            return "Nothing was changed: no bank account has that id. Use listBankAccounts to find it.";
        }

        if (!Enum.TryParse<BankAccountStatus>(ReadString(arguments, "status"), ignoreCase: true, out var status))
        {
            return $"Nothing was changed: status is one of {string.Join(", ", BankAccountDescriptions.StatusNames)}.";
        }

        if (ReadString(arguments, "reason") is not { } reason)
        {
            return "Nothing was changed: give the reason, in the user's words.";
        }

        if (account.Status == status)
        {
            return $"Nothing was changed: {account.Name} is already {status}.";
        }

        if (account.Status == BankAccountStatus.Closed)
        {
            return $"Nothing was changed: {account.Name} is closed, and closing is final. Add a new account instead.";
        }

        var previous = account.Status;

        if (!await services.GetRequiredService<IBankAccountService>().ChangeStatusAsync(account, status, reason, cancellationToken: cancellationToken))
        {
            return $"Nothing was changed: {account.Name} can't move from {previous} to {status}. It can move to {string.Join(", ", BankAccountStatuses.Transitions.Next(previous))}.";
        }

        return Json(new
        {
            id = account.ItemId,
            name = account.Name,
            previousStatus = previous.ToString(),
            status = account.Status.ToString(),
            message = status == BankAccountStatus.Closed
                ? "The account is closed. No payment goes to it any more."
                : $"The account is now {status}.",
        });
    }
}

/// <summary>
/// Deletes a bank account nothing uses, as the Delete button of Banking › Bank Accounts does; an account in use is
/// closed instead. Needs <see cref="BankingPermissions.ManageBankAccounts"/>; it asks for approval.
/// </summary>
internal sealed class DeleteBankAccountTool : BankingAIToolBase
{
    public const string TheName = "deleteBankAccount";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "id": { "type": "string", "description": "The bank account's id." }
          },
          "required": ["id"],
          "additionalProperties": false
        }
        """);

    public override string Name => TheName;

    public override string Description => "Deletes a bank account that nothing uses. An account a check, a disbursement, a pay profile or a payment method uses can't be deleted: close it with setBankAccountStatus instead. This cannot be undone.";

    public override JsonElement JsonSchema => _schema;

    protected override Permission Permission => BankingPermissions.ManageBankAccounts;

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var manager = services.GetRequiredService<IBankAccountManager>();

        if (ReadString(arguments, "id") is not { } id || await manager.FindByIdAsync(id, cancellationToken) is not { } account)
        {
            return "Nothing was deleted: no bank account has that id. Use listBankAccounts to find it.";
        }

        if (await BankAccountDescriptions.InUseAsync(services, account, cancellationToken) is { } inUse)
        {
            return $"Nothing was deleted: {inUse}";
        }

        if (!await manager.DeleteAsync(account, cancellationToken))
        {
            return $"Nothing was deleted: {account.Name} could not be deleted.";
        }

        return Json(new
        {
            id = account.ItemId,
            name = account.Name,
            deleted = true,
        });
    }
}
