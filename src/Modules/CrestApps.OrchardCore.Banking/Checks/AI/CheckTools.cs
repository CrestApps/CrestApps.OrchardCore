using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Addresses.Services;
using CrestApps.OrchardCore.Banking.AI;
using CrestApps.OrchardCore.Banking.Checks.Core.Services;
using CrestApps.OrchardCore.Banking.Checks.Models;
using CrestApps.OrchardCore.Banking.Checks.Services;
using CrestApps.OrchardCore.Banking.Services;
using CrestApps.OrchardCore.SourceAccess;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Banking.Checks.AI;

/// <summary>
/// What the check tools share: finding a check the caller may act on, reading a payee's address, and describing a check
/// without its check line (MICR) or its bank account's numbers.
/// </summary>
internal static class CheckToolSupport
{
    /// <summary>
    /// The answer when a check is not found or the caller may not act on it.
    /// </summary>
    public const string NotFound = "no check has that id that you can act on. Use listChecks to find it.";

    /// <summary>
    /// The JSON schema of a payee's address.
    /// </summary>
    public const string AddressSchema = """
        { "type": "object", "description": "The payee's mailing address, printed on the check. Optional.", "properties": { "line1": { "type": "string" }, "line2": { "type": "string" }, "city": { "type": "string" }, "region": { "type": "string", "description": "The state or province code." }, "postalCode": { "type": "string" }, "country": { "type": "string", "description": "The two-letter country code, such as US." } }, "additionalProperties": false }
        """;

    /// <summary>
    /// Finds a check the caller may act on, as the register's actions do: a check of a source the caller may not manage
    /// is not found.
    /// </summary>
    /// <param name="services">The services of the call.</param>
    /// <param name="caller">The caller.</param>
    /// <param name="id">The check's id.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The check, or <see langword="null"/>.</returns>
    public static async Task<CheckRecord> FindManagedAsync(IServiceProvider services, ClaimsPrincipal caller, string id, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(id) || await services.GetRequiredService<ICheckManager>().FindByIdAsync(id, cancellationToken) is not { } check)
        {
            return null;
        }

        return await services.GetRequiredService<ISourceAccessService>().CanAccessAsync(caller, check.SourceKind, check.AccessScope, SourceAccessLevel.Manage, cancellationToken)
            ? check
            : null;
    }

    /// <summary>
    /// Reads a payee's address and checks it by its country's format.
    /// </summary>
    /// <param name="services">The services of the call.</param>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The argument's name.</param>
    /// <returns>Whether one was given, the address, and why it is refused.</returns>
    public static async Task<(bool Given, Address Address, string Error)> ReadAddressAsync(IServiceProvider services, AIFunctionArguments arguments, string name)
    {
        if (!arguments.TryGetValue(name, out var value) || value is null)
        {
            return (false, null, null);
        }

        var element = value is JsonElement json ? json : JsonSerializer.SerializeToElement(value);

        if (element.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return (false, null, null);
        }

        if (element.ValueKind != JsonValueKind.Object)
        {
            return (true, null, "the payee's address is an object with line1, line2, city, region, postalCode and country.");
        }

        string Read(string property)
            => element.TryGetProperty(property, out var part) && part.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(part.GetString()) ? part.GetString().Trim() : null;

        var address = new Address
        {
            AddressLine1 = Read("line1"),
            AddressLine2 = Read("line2"),
            City = Read("city"),
            Region = Read("region"),
            PostalCode = Read("postalCode"),
            Country = Read("country")?.ToUpperInvariant(),
        };

        if (address.AddressLine1 is null && address.AddressLine2 is null && address.City is null && address.Region is null && address.PostalCode is null && address.Country is null)
        {
            return (true, null, null);
        }

        if (services.GetService<IAddressValidator>() is { } validator && await validator.ValidateAsync(address) is { IsValid: false } result)
        {
            return (true, null, $"the payee's address is not complete or not valid ({string.Join(", ", result.Problems.Select(problem => $"{problem.Component} {problem.Kind}".ToLowerInvariant()))}).");
        }

        return (true, address, null);
    }

    /// <summary>
    /// Describes a check for an answer.
    /// </summary>
    /// <param name="services">The services of the call.</param>
    /// <param name="check">The check.</param>
    /// <returns>The description.</returns>
    public static async Task<Dictionary<string, object>> DescribeAsync(IServiceProvider services, CheckRecord check)
        => new()
        {
            ["id"] = check.ItemId,
            ["number"] = check.Number > 0 ? check.Number : null,
            ["numbering"] = check.Numbering.ToString(),
            ["bankAccountId"] = check.BankAccountId,
            ["bankAccount"] = check.BankAccountName,
            ["payee"] = check.PayeeName,
            ["amount"] = check.Amount,
            ["currency"] = check.Currency,
            ["checkDate"] = check.CheckDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["memo"] = check.Memo,
            ["status"] = check.Status.ToString(),
            ["statusReason"] = check.StatusReason,
            ["voidedOn"] = check.VoidedOn?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["clearedOn"] = check.ClearedOn?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["printedAt"] = await BankingAIToolBase.LocalAsync(services, check.PrintedUtc),
            ["source"] = check.SourceKind,
            ["replacedBy"] = check.ReissuedById,
            ["replaces"] = check.ReissueOfId,
            ["canEdit"] = CheckStatuses.CanEdit(check),
        };
}

/// <summary>
/// Lists the check register, as Banking › Checks does: number, payee, amount, date, status and bank account, for the
/// checks of the sources the caller may see. Needs <see cref="ChecksPermissions.ViewCheckRegister"/>.
/// </summary>
internal sealed class ListChecksTool : BankingAIToolBase
{
    public const string TheName = "listChecks";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "bankAccountId": { "type": "string", "description": "Only the checks of this bank account, from listBankAccounts." },
            "status": { "type": "string", "enum": ["Queued", "Issued", "Printed", "Cleared", "Voided", "StopPayment", "Reissued", "Stale"], "description": "Only checks with this status. Queued means waiting to print." },
            "query": { "type": "string", "description": "Text to find in the payee or memo, or a check number." },
            "page": { "type": "integer", "description": "The page, from 1." },
            "pageSize": { "type": "integer", "description": "Checks per page, 1 to 50. Default 20." }
          },
          "additionalProperties": false
        }
        """);

    public override string Name => TheName;

    public override string Description => "Lists the check register, newest first: each check's number, payee, amount, date, memo, status (Queued means waiting to print), bank account, and the check it replaces or that replaced it.";

    public override JsonElement JsonSchema => _schema;

    protected override Permission Permission => ChecksPermissions.ViewCheckRegister;

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        CheckStatus? status = null;

        if (ReadString(arguments, "status") is { } statusText)
        {
            if (!Enum.TryParse<CheckStatus>(statusText, ignoreCase: true, out var parsed))
            {
                return $"Nothing was listed: status is one of {string.Join(", ", Enum.GetNames<CheckStatus>())}.";
            }

            status = parsed;
        }

        var (page, pageSize) = ReadPaging(arguments);
        var (count, checks) = await services.GetRequiredService<ICheckRecordStore>().ListPageAsync(
            new CheckRegisterQuery
            {
                BankAccountId = ReadString(arguments, "bankAccountId"),
                Status = status,
                Search = ReadString(arguments, "query"),
                Access = await services.GetRequiredService<ISourceAccessService>().GetFilterAsync(caller, SourceAccessLevel.View, cancellationToken),
            },
            (page - 1) * pageSize,
            pageSize,
            cancellationToken);
        var rows = new List<Dictionary<string, object>>();

        foreach (var check in checks)
        {
            rows.Add(await CheckToolSupport.DescribeAsync(services, check));
        }

        return Json(new
        {
            total = count,
            page,
            pageSize,
            checks = rows,
        });
    }
}

/// <summary>
/// Writes a check to a payee from one of the business's bank accounts, as Banking › Checks › Issue Check does: numbered
/// now, when it prints, or with the number written by hand. Needs <see cref="ChecksPermissions.ManageChecks"/>; it asks
/// for approval, because a check pays money.
/// </summary>
internal sealed class IssueCheckTool : BankingAIToolBase
{
    public const string TheName = "issueCheck";

    private static readonly JsonElement _schema = Schema($$"""
        {
          "type": "object",
          "properties": {
            "bankAccountId": { "type": "string", "description": "The business's bank account the check is drawn on, from listBankAccounts." },
            "payeeName": { "type": "string", "description": "Who the check is paid to, as printed." },
            "amount": { "type": "number", "description": "The amount, more than zero, in the bank account's currency." },
            "checkDate": { "type": "string", "description": "The date on the check, as yyyy-MM-dd. Leave out for today." },
            "memo": { "type": "string", "description": "The memo line." },
            "payeeAddress": {{CheckToolSupport.AddressSchema}},
            "numbering": { "type": "string", "enum": ["Next", "AtPrint", "Handwritten"], "description": "Next takes the account's next number now (default); AtPrint numbers it with the sheet it prints on; Handwritten records a check written by hand, with its number." },
            "number": { "type": "integer", "description": "The number written on a handwritten check." }
          },
          "required": ["bankAccountId", "payeeName", "amount"],
          "additionalProperties": false
        }
        """);

    public override string Name => TheName;

    public override string Description => "Records a check to a payee from one of the business's bank accounts: amount, date, memo and optional mailing address, ready to print from the register (or recorded as written by hand). Checks are drawn only on the business's own checking or savings accounts, in the account's currency.";

    public override JsonElement JsonSchema => _schema;

    protected override Permission Permission => ChecksPermissions.ManageChecks;

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        if (!TryReadDecimal(arguments, "amount", out var amount) || amount is null)
        {
            return "Nothing was issued: give the amount as a number, such as 125.00.";
        }

        if (!TryReadDay(arguments, "checkDate", out var checkDate))
        {
            return "Nothing was issued: give the check date as yyyy-MM-dd.";
        }

        var numbering = CheckNumbering.Next;

        if (ReadString(arguments, "numbering") is { } numberingText && !Enum.TryParse(numberingText, ignoreCase: true, out numbering))
        {
            return "Nothing was issued: numbering is Next, AtPrint or Handwritten.";
        }

        var number = ReadLong(arguments, "number");

        if (numbering == CheckNumbering.Handwritten && number is not > 0)
        {
            return "Nothing was issued: give the number written on the check.";
        }

        var (_, address, addressError) = await CheckToolSupport.ReadAddressAsync(services, arguments, "payeeAddress");

        if (addressError is not null)
        {
            return $"Nothing was issued: {addressError}";
        }

        var result = await services.GetRequiredService<ICheckService>().IssueAsync(new CheckIssueRequest
        {
            BankAccountId = ReadString(arguments, "bankAccountId"),
            PayeeName = ReadString(arguments, "payeeName"),
            PayeeAddress = address,
            Amount = amount.Value,
            CheckDate = checkDate ?? await TodayAsync(services),
            Memo = ReadString(arguments, "memo"),
            Numbering = numbering,
            Number = numbering == CheckNumbering.Handwritten ? number : null,
        }, cancellationToken);

        if (!result.Succeeded)
        {
            return $"Nothing was issued: {string.Join(" ", result.Errors)}";
        }

        var check = await CheckToolSupport.DescribeAsync(services, result.Check);

        check["message"] = result.Check.Numbering switch
        {
            CheckNumbering.AtPrint => "The check waits to print. Print it with Print queued checks: it gets the number of the sheet it prints on.",
            CheckNumbering.Handwritten => $"Check {result.Check.Number}, written by hand, is recorded.",
            _ => $"Check {result.Check.Number} has been issued. Print it from the register.",
        };

        return Json(check);
    }
}

/// <summary>
/// Changes a check that waits to print (its payee, address, amount, date or memo), as the check's edit page does; the
/// module the check pays may refuse or follow the change. Needs <see cref="ChecksPermissions.ManageChecks"/>; it asks for
/// approval.
/// </summary>
internal sealed class UpdateCheckTool : BankingAIToolBase
{
    public const string TheName = "updateCheck";

    private static readonly JsonElement _schema = Schema($$"""
        {
          "type": "object",
          "properties": {
            "id": { "type": "string", "description": "The check's id, from listChecks." },
            "payeeName": { "type": "string", "description": "The new payee name." },
            "amount": { "type": "number", "description": "The new amount, more than zero." },
            "checkDate": { "type": "string", "description": "The new date, as yyyy-MM-dd." },
            "memo": { "type": "string", "description": "The new memo." },
            "payeeAddress": {{CheckToolSupport.AddressSchema}},
            "reason": { "type": "string", "description": "Why it changes, in the user's words." }
          },
          "required": ["id"],
          "additionalProperties": false
        }
        """);

    public override string Name => TheName;

    public override string Description => "Changes a check that waits to print (Queued or Issued, not printed): payee name, address, amount, date or memo; what is left out stays as it is. A printed check can't change: void it and issue a new one.";

    public override JsonElement JsonSchema => _schema;

    protected override Permission Permission => ChecksPermissions.ManageChecks;

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        if (await CheckToolSupport.FindManagedAsync(services, caller, ReadString(arguments, "id"), cancellationToken) is not { } check)
        {
            return $"Nothing was changed: {CheckToolSupport.NotFound}";
        }

        if (!CheckStatuses.CanEdit(check))
        {
            return "Nothing was changed: only a check that waits to print can be edited. Void it and issue a new check instead.";
        }

        if (!TryReadDecimal(arguments, "amount", out var amount))
        {
            return "Nothing was changed: give the amount as a number, such as 125.00.";
        }

        if (!TryReadDay(arguments, "checkDate", out var checkDate))
        {
            return "Nothing was changed: give the check date as yyyy-MM-dd.";
        }

        var (addressGiven, address, addressError) = await CheckToolSupport.ReadAddressAsync(services, arguments, "payeeAddress");

        if (addressError is not null)
        {
            return $"Nothing was changed: {addressError}";
        }

        var details = CheckDetails.From(check);

        details.PayeeName = ReadString(arguments, "payeeName") ?? details.PayeeName;
        details.Amount = amount ?? details.Amount;
        details.CheckDate = checkDate ?? details.CheckDate;
        details.Memo = arguments.ContainsKey("memo") ? ReadString(arguments, "memo") : details.Memo;

        if (addressGiven)
        {
            details.PayeeAddress = address;
        }

        var result = await services.GetRequiredService<ICheckService>().UpdateAsync(check, details, ReadString(arguments, "reason"), cancellationToken);

        if (!result.Succeeded)
        {
            return $"Nothing was changed: {string.Join(" ", result.Errors)}";
        }

        var described = await CheckToolSupport.DescribeAsync(services, result.Check);

        described["message"] = "The check has been saved.";

        return Json(described);
    }
}

/// <summary>
/// Voids a check on a date, as the Void page of the register does; it keeps its number. Needs
/// <see cref="ChecksPermissions.ManageChecks"/>; it asks for approval.
/// </summary>
internal sealed class VoidCheckTool : BankingAIToolBase
{
    public const string TheName = "voidCheck";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "id": { "type": "string", "description": "The check's id, from listChecks." },
            "reason": { "type": "string", "description": "Why, in the user's words." },
            "voidedOn": { "type": "string", "description": "The void date, as yyyy-MM-dd; not before the check's date. Leave out for today." }
          },
          "required": ["id", "reason"],
          "additionalProperties": false
        }
        """);

    public override string Name => TheName;

    public override string Description => "Voids a check with a reason, on a date (today when left out, never before the check's date). It keeps its number in the register. The module the check pays (such as Payroll) may refuse or follow the void. This cannot be undone.";

    public override JsonElement JsonSchema => _schema;

    protected override Permission Permission => ChecksPermissions.ManageChecks;

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        if (await CheckToolSupport.FindManagedAsync(services, caller, ReadString(arguments, "id"), cancellationToken) is not { } check)
        {
            return $"Nothing was voided: {CheckToolSupport.NotFound}";
        }

        if (ReadString(arguments, "reason") is not { } reason)
        {
            return "Nothing was voided: give the reason, in the user's words.";
        }

        if (!TryReadDay(arguments, "voidedOn", out var voidedOn))
        {
            return "Nothing was voided: give the void date as yyyy-MM-dd.";
        }

        var today = await TodayAsync(services);
        var result = await services.GetRequiredService<ICheckService>().VoidAsync(check, reason, voidedOn ?? (check.CheckDate > today ? check.CheckDate : today), cancellationToken);

        if (!result.Succeeded)
        {
            return $"Nothing was voided: {string.Join(" ", result.Errors)}";
        }

        var described = await CheckToolSupport.DescribeAsync(services, result.Check);

        described["message"] = "The check is voided. It keeps its number.";

        return Json(described);
    }
}

/// <summary>
/// Replaces a check with a new one, as the register's Reissue action does: the old one is marked reissued and the new
/// one waits to print. Needs <see cref="ChecksPermissions.ManageChecks"/>; it asks for approval.
/// </summary>
internal sealed class ReissueCheckTool : BankingAIToolBase
{
    public const string TheName = "reissueCheck";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "id": { "type": "string", "description": "The check's id, from listChecks." },
            "reason": { "type": "string", "description": "Why, in the user's words, such as lost in the mail." }
          },
          "required": ["id", "reason"],
          "additionalProperties": false
        }
        """);

    public override string Name => TheName;

    public override string Description => "Replaces a check with a new one for the same payee and amount, with a reason (such as lost in the mail). The old check is marked reissued; ask the bank to stop it first when it was mailed. This cannot be undone.";

    public override JsonElement JsonSchema => _schema;

    protected override Permission Permission => ChecksPermissions.ManageChecks;

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        if (await CheckToolSupport.FindManagedAsync(services, caller, ReadString(arguments, "id"), cancellationToken) is not { } check)
        {
            return $"Nothing was reissued: {CheckToolSupport.NotFound}";
        }

        if (ReadString(arguments, "reason") is not { } reason)
        {
            return "Nothing was reissued: give the reason, in the user's words.";
        }

        var result = await services.GetRequiredService<ICheckService>().ReissueAsync(check, reason, cancellationToken);

        if (!result.Succeeded)
        {
            return $"Nothing was reissued: {string.Join(" ", result.Errors)}";
        }

        var described = await CheckToolSupport.DescribeAsync(services, result.Check);

        described["replaces"] = check.ItemId;
        described["message"] = result.Check.Status == CheckStatus.Queued
            ? $"A new check replaces check {check.Number} and waits to print."
            : $"Check {result.Check.Number} replaces check {check.Number}. Print the new check.";

        return Json(described);
    }
}

/// <summary>
/// Records that the bank paid a check on a date, or that a cleared check was not paid after all, as the register's
/// Cleared and Not Cleared actions do. Needs <see cref="ChecksPermissions.ManageChecks"/>.
/// </summary>
internal sealed class SetCheckClearedTool : BankingAIToolBase
{
    public const string TheName = "setCheckCleared";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "id": { "type": "string", "description": "The check's id, from listChecks." },
            "cleared": { "type": "boolean", "description": "true (default) when the bank paid it; false when a check recorded as cleared was not paid after all." },
            "clearedOn": { "type": "string", "description": "The day the bank paid it, as yyyy-MM-dd. Leave out for today." },
            "reason": { "type": "string", "description": "Why it is not cleared after all." }
          },
          "required": ["id"],
          "additionalProperties": false
        }
        """);

    public override string Name => TheName;

    public override string Description => "Records that the bank paid a check on a date (cleared), or, with cleared false, that a check recorded as cleared was not paid after all: it goes back to the status it cleared from.";

    public override JsonElement JsonSchema => _schema;

    protected override Permission Permission => ChecksPermissions.ManageChecks;

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        if (await CheckToolSupport.FindManagedAsync(services, caller, ReadString(arguments, "id"), cancellationToken) is not { } check)
        {
            return $"Nothing was changed: {CheckToolSupport.NotFound}";
        }

        if (!TryReadDay(arguments, "clearedOn", out var clearedOn))
        {
            return "Nothing was changed: give the day the bank paid it as yyyy-MM-dd.";
        }

        var service = services.GetRequiredService<ICheckService>();
        var cleared = ReadBool(arguments, "cleared") ?? true;
        var result = cleared
            ? await service.ClearAsync(check, clearedOn ?? await TodayAsync(services), cancellationToken)
            : await service.UnclearAsync(check, ReadString(arguments, "reason") ?? "Not paid by the bank after all", cancellationToken);

        if (!result.Succeeded)
        {
            return $"Nothing was changed: {(result.Errors.Count > 0 ? string.Join(" ", result.Errors) : $"check {check.Number} is {check.Status}.")}";
        }

        var described = await CheckToolSupport.DescribeAsync(services, result.Check);

        described["message"] = cleared ? "The check is recorded as paid by the bank." : "The check is no longer recorded as paid by the bank.";

        return Json(described);
    }
}

/// <summary>
/// Records a stop payment on a printed check, as the register's Stop Payment action does. Needs
/// <see cref="ChecksPermissions.ManageChecks"/>; it asks for approval.
/// </summary>
internal sealed class StopCheckPaymentTool : BankingAIToolBase
{
    public const string TheName = "stopCheckPayment";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "id": { "type": "string", "description": "The check's id, from listChecks." },
            "reason": { "type": "string", "description": "Why, in the user's words." }
          },
          "required": ["id", "reason"],
          "additionalProperties": false
        }
        """);

    public override string Name => TheName;

    public override string Description => "Records a stop payment on a printed check, with a reason. It only records it: the user still asks the bank to stop the check. A stopped check can then be voided or reissued.";

    public override JsonElement JsonSchema => _schema;

    protected override Permission Permission => ChecksPermissions.ManageChecks;

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        if (await CheckToolSupport.FindManagedAsync(services, caller, ReadString(arguments, "id"), cancellationToken) is not { } check)
        {
            return $"Nothing was recorded: {CheckToolSupport.NotFound}";
        }

        if (ReadString(arguments, "reason") is not { } reason)
        {
            return "Nothing was recorded: give the reason, in the user's words.";
        }

        if (!await services.GetRequiredService<ICheckService>().StopPaymentAsync(check, reason, cancellationToken))
        {
            return $"Nothing was recorded: check {check.Number} is {check.Status}, so its payment can't be stopped.";
        }

        var described = await CheckToolSupport.DescribeAsync(services, check);

        described["message"] = "Stop payment recorded. Ask the bank to stop the check if you have not.";

        return Json(described);
    }
}

/// <summary>
/// Sets the number the next check of one of the business's bank accounts gets, as Banking › Checks › Next Check Number
/// does, such as when new check stock starts at another number. Needs <see cref="ChecksPermissions.ManageChecks"/>.
/// </summary>
internal sealed class SetNextCheckNumberTool : BankingAIToolBase
{
    public const string TheName = "setNextCheckNumber";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "bankAccountId": { "type": "string", "description": "The business's bank account, from listBankAccounts." },
            "nextNumber": { "type": "integer", "description": "The number printed on the first check of the new stock." }
          },
          "required": ["bankAccountId", "nextNumber"],
          "additionalProperties": false
        }
        """);

    public override string Name => TheName;

    public override string Description => "Sets the number the next check of one of the business's bank accounts gets, such as when new check stock starts at another number. It can't go back to a number a check of the account already has.";

    public override JsonElement JsonSchema => _schema;

    protected override Permission Permission => ChecksPermissions.ManageChecks;

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var next = ReadLong(arguments, "nextNumber");
        var checks = services.GetRequiredService<ICheckService>();
        var (outcome, account) = await CheckNextNumbers.SetAsync(services.GetRequiredService<IBankAccountManager>(), checks, ReadString(arguments, "bankAccountId"), next ?? 0, cancellationToken);

        return outcome switch
        {
            CheckNextNumberOutcome.NotABusinessAccount => "Nothing was changed: choose one of the business's bank accounts. Use listBankAccounts with owner business.",
            CheckNextNumberOutcome.InvalidNumber => "Nothing was changed: give the number printed on the first check of the new stock, 1 or more.",
            CheckNextNumberOutcome.NumberUsed => $"Nothing was changed: a check of {account.Name} already has number {next} or a later one. The next check gets {await checks.GetNextNumberAsync(account.ItemId, cancellationToken)}.",
            _ => Json(new
            {
                bankAccountId = account.ItemId,
                bankAccount = account.Name,
                nextNumber = next,
                message = $"The next check of {account.Name} gets number {next}.",
            }),
        };
    }
}
