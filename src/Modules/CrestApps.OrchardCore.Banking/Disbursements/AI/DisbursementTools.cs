using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Banking.AI;
using CrestApps.OrchardCore.Banking.Disbursements.Core.Services;
using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.Banking.Disbursements.Services;
using CrestApps.OrchardCore.Banking.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.SourceAccess;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Banking.Disbursements.AI;

/// <summary>
/// What the disbursement tools share: finding a disbursement or a batch the caller may act on, and describing them with
/// their provider (bank file, Plaid Transfer, checks...) and return codes, never with a bank account's numbers.
/// </summary>
internal static class DisbursementToolSupport
{
    /// <summary>
    /// The answer when a disbursement is not found or the caller may not act on it.
    /// </summary>
    public const string DisbursementNotFound = "no disbursement has that id that you can act on. Use listDisbursements to find it.";

    /// <summary>
    /// The answer when a batch is not found or the caller may not act on it.
    /// </summary>
    public const string BatchNotFound = "no disbursement batch has that id that you can act on. Use listDisbursementBatches to find it.";

    /// <summary>
    /// Finds a disbursement the caller may act on, as the Disbursements page does.
    /// </summary>
    /// <param name="services">The services of the call.</param>
    /// <param name="caller">The caller.</param>
    /// <param name="id">The disbursement's id.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The disbursement, or <see langword="null"/>.</returns>
    public static async Task<Disbursement> FindManagedAsync(IServiceProvider services, ClaimsPrincipal caller, string id, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(id) || await services.GetRequiredService<IDisbursementManager>().FindByIdAsync(id, cancellationToken) is not { } disbursement)
        {
            return null;
        }

        return await services.GetRequiredService<ISourceAccessService>().CanAccessAsync(caller, disbursement.SourceKind, disbursement.AccessScope, SourceAccessLevel.Manage, cancellationToken)
            ? disbursement
            : null;
    }

    /// <summary>
    /// Finds a batch the caller may act on, as Disbursement Batches does: every source in it must be one the caller may
    /// manage.
    /// </summary>
    /// <param name="services">The services of the call.</param>
    /// <param name="caller">The caller.</param>
    /// <param name="id">The batch's id.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The batch, or <see langword="null"/>.</returns>
    public static async Task<DisbursementBatch> FindManagedBatchAsync(IServiceProvider services, ClaimsPrincipal caller, string id, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(id) || await services.GetRequiredService<IDisbursementBatchManager>().FindByIdAsync(id, cancellationToken) is not { } batch)
        {
            return null;
        }

        return (await services.GetRequiredService<ISourceAccessService>().GetFilterAsync(caller, SourceAccessLevel.Manage, cancellationToken)).Allows(batch) ? batch : null;
    }

    /// <summary>
    /// Names a provider as people know it, such as Bank file (Nacha) or Plaid Transfer (ACH).
    /// </summary>
    /// <param name="services">The services of the call.</param>
    /// <param name="providerName">The provider's name.</param>
    /// <returns>The name.</returns>
    public static string ProviderName(IServiceProvider services, string providerName)
        => DisbursementBatchRules.FindProvider(services.GetRequiredService<IDisbursementService>(), providerName)?.DisplayName.Value ?? providerName;

    /// <summary>
    /// Describes a disbursement for an answer.
    /// </summary>
    /// <param name="services">The services of the call.</param>
    /// <param name="disbursement">The disbursement.</param>
    /// <returns>The description.</returns>
    public static async Task<Dictionary<string, object>> DescribeAsync(IServiceProvider services, Disbursement disbursement)
        => new()
        {
            ["id"] = disbursement.ItemId,
            ["payee"] = disbursement.PayeeName,
            ["amount"] = disbursement.Amount,
            ["currency"] = disbursement.Currency,
            ["method"] = disbursement.Method,
            ["provider"] = string.IsNullOrEmpty(disbursement.Provider) ? null : ProviderName(services, disbursement.Provider),
            ["status"] = disbursement.Status.ToString(),
            ["source"] = disbursement.SourceKind,
            ["sourceId"] = disbursement.SourceId,
            ["memo"] = disbursement.Memo,
            ["isTestEntry"] = disbursement.IsPrenote ? true : null,
            ["effectiveDate"] = disbursement.EffectiveDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["batchId"] = disbursement.BatchId,
            ["destinationBankAccountId"] = disbursement.DestinationBankAccountId,
            ["returnCode"] = disbursement.FailureCode,
            ["returnReason"] = disbursement.FailureReason,
            ["createdAt"] = await BankingAIToolBase.LocalAsync(services, disbursement.CreatedUtc),
            ["submittedAt"] = await BankingAIToolBase.LocalAsync(services, disbursement.SubmittedUtc),
            ["closedAt"] = await BankingAIToolBase.LocalAsync(services, disbursement.ClosedUtc),
        };

    /// <summary>
    /// Describes a batch for an answer, with the return codes of its disbursements that came back or failed.
    /// </summary>
    /// <param name="services">The services of the call.</param>
    /// <param name="batch">The batch.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The description.</returns>
    public static async Task<Dictionary<string, object>> DescribeBatchAsync(IServiceProvider services, DisbursementBatch batch, CancellationToken cancellationToken)
    {
        var service = services.GetRequiredService<IDisbursementService>();
        var problems = (await services.GetRequiredService<IDisbursementManager>().ListAsync(batch.DisbursementIds ?? [], cancellationToken))
            .Where(disbursement => disbursement.Status is DisbursementStatus.Returned or DisbursementStatus.Failed or DisbursementStatus.Reversed)
            .ToList();

        return new()
        {
            ["id"] = batch.ItemId,
            ["provider"] = ProviderName(services, batch.Provider),
            ["settlesItself"] = DisbursementBatchRules.SettlesItself(service, batch),
            ["bankAccount"] = batch.SourceBankAccountName,
            ["effectiveDate"] = batch.EffectiveDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["count"] = batch.Count,
            ["total"] = batch.TotalAmount,
            ["currency"] = batch.Currency,
            ["status"] = batch.Status.ToString(),
            ["hasBankFile"] = batch.HasFile,
            ["createdAt"] = await BankingAIToolBase.LocalAsync(services, batch.CreatedUtc),
            ["createdBy"] = batch.CreatedBy,
            ["releasedAt"] = await BankingAIToolBase.LocalAsync(services, batch.ReleasedUtc),
            ["releasedBy"] = batch.ReleasedBy,
            ["returned"] = problems.Count == 0 ? null : problems.Select(disbursement => new
            {
                id = disbursement.ItemId,
                payee = disbursement.PayeeName,
                amount = disbursement.Amount,
                status = disbursement.Status.ToString(),
                returnCode = disbursement.FailureCode,
                returnReason = disbursement.FailureReason,
            }).ToArray(),
        };
    }
}

/// <summary>
/// Lists money waiting to go out or already sent, as Banking › Disbursements does: payee, amount, method, provider,
/// source and status, with return codes. Needs <see cref="DisbursementsPermissions.ViewDisbursements"/>.
/// </summary>
internal sealed class ListDisbursementsTool : BankingAIToolBase
{
    public const string TheName = "listDisbursements";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "status": { "type": "string", "enum": ["Pending", "Batched", "Submitted", "Settled", "Returned", "Failed", "Canceled", "Reversed"], "description": "Only disbursements with this status. Pending ones wait to be batched." },
            "method": { "type": "string", "enum": ["Ach", "Check", "Manual", "Provider"], "description": "Only disbursements sent this way." },
            "batchId": { "type": "string", "description": "Only the disbursements of this batch." },
            "query": { "type": "string", "description": "Text to find in the payee or memo." },
            "page": { "type": "integer", "description": "The page, from 1." },
            "pageSize": { "type": "integer", "description": "Disbursements per page, 1 to 50. Default 20." }
          },
          "additionalProperties": false
        }
        """);

    public override string Name => TheName;

    public override string Description => "Lists money waiting to go out or already sent: payee, amount, method, provider (bank file, Plaid Transfer, checks...), source (pay run, refund...), status, batch, and the return code and reason of one the bank sent back. Never a bank account's numbers.";

    public override JsonElement JsonSchema => _schema;

    protected override Permission Permission => DisbursementsPermissions.ViewDisbursements;

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        DisbursementStatus? status = null;

        if (ReadString(arguments, "status") is { } statusText)
        {
            if (!Enum.TryParse<DisbursementStatus>(statusText, ignoreCase: true, out var parsed))
            {
                return $"Nothing was listed: status is one of {string.Join(", ", Enum.GetNames<DisbursementStatus>())}.";
            }

            status = parsed;
        }

        var (page, pageSize) = ReadPaging(arguments);
        var (count, disbursements) = await services.GetRequiredService<IDisbursementStore>().ListPageAsync(
            new DisbursementQuery
            {
                Status = status,
                Method = ReadString(arguments, "method"),
                BatchId = ReadString(arguments, "batchId"),
                Search = ReadString(arguments, "query"),
                Access = await services.GetRequiredService<ISourceAccessService>().GetFilterAsync(caller, SourceAccessLevel.View, cancellationToken),
            },
            (page - 1) * pageSize,
            pageSize,
            cancellationToken);
        var rows = new List<Dictionary<string, object>>();

        foreach (var disbursement in disbursements)
        {
            rows.Add(await DisbursementToolSupport.DescribeAsync(services, disbursement));
        }

        return Json(new
        {
            total = count,
            page,
            pageSize,
            disbursements = rows,
        });
    }
}

/// <summary>
/// Lists disbursement batches, as Banking › Disbursement Batches does: provider, count, total, effective date and
/// status, with the return codes of the payments that came back. Needs
/// <see cref="DisbursementsPermissions.ManageDisbursements"/>, as the page does.
/// </summary>
internal sealed class ListDisbursementBatchesTool : BankingAIToolBase
{
    public const string TheName = "listDisbursementBatches";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "status": { "type": "string", "enum": ["Open", "Releasing", "Released", "Settled", "Canceled"], "description": "Only batches with this status." },
            "page": { "type": "integer", "description": "The page, from 1." },
            "pageSize": { "type": "integer", "description": "Batches per page, 1 to 50. Default 20." }
          },
          "additionalProperties": false
        }
        """);

    public override string Name => TheName;

    public override string Description => "Lists disbursement batches: provider (bank file, Plaid Transfer, checks...), whether the provider settles it by itself, bank account, count, total, effective date, status, whether it has a bank file, and the payments that came back with their return codes.";

    public override JsonElement JsonSchema => _schema;

    protected override Permission Permission => DisbursementsPermissions.ManageDisbursements;

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        DisbursementBatchStatus? status = null;

        if (ReadString(arguments, "status") is { } statusText)
        {
            if (!Enum.TryParse<DisbursementBatchStatus>(statusText, ignoreCase: true, out var parsed))
            {
                return $"Nothing was listed: status is one of {string.Join(", ", Enum.GetNames<DisbursementBatchStatus>())}.";
            }

            status = parsed;
        }

        var (page, pageSize) = ReadPaging(arguments);
        var access = await services.GetRequiredService<ISourceAccessService>().GetFilterAsync(caller, SourceAccessLevel.Manage, cancellationToken);
        var (count, batches) = await services.GetRequiredService<IDisbursementBatchStore>().ListPageAsync(status, access, (page - 1) * pageSize, pageSize, cancellationToken);
        var rows = new List<Dictionary<string, object>>();

        foreach (var batch in batches.Where(access.Allows))
        {
            rows.Add(await DisbursementToolSupport.DescribeBatchAsync(services, batch, cancellationToken));
        }

        return Json(new
        {
            total = count,
            page,
            pageSize,
            batches = rows,
        });
    }
}

/// <summary>
/// Groups chosen pending disbursements into a batch for a provider, as the Disbursements page's bulk action does. Needs
/// <see cref="DisbursementsPermissions.ManageDisbursements"/>; it asks for approval.
/// </summary>
internal sealed class BatchDisbursementsTool : BankingAIToolBase
{
    public const string TheName = "batchDisbursements";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "disbursementIds": { "type": "array", "items": { "type": "string" }, "description": "The pending disbursements to batch, from listDisbursements." },
            "provider": { "type": "string", "description": "The provider that sends the batch, by name: Nacha (a bank file), PlaidTransfer, Check or Manual, as turned on." },
            "effectiveDate": { "type": "string", "description": "The day the money arrives, as yyyy-MM-dd. Leave out for the payments' own day, never before tomorrow." }
          },
          "required": ["disbursementIds", "provider"],
          "additionalProperties": false
        }
        """);

    public override string Name => TheName;

    public override string Description => "Groups chosen pending disbursements into a batch for one provider (a bank file, Plaid Transfer, checks or paid outside the system), with the day the money arrives. Nothing is sent until the batch is released with releaseDisbursementBatch. A disbursement the provider can't send is left out and named.";

    public override JsonElement JsonSchema => _schema;

    protected override Permission Permission => DisbursementsPermissions.ManageDisbursements;

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var ids = ReadStrings(arguments, "disbursementIds");

        if (ids.Count == 0)
        {
            return "Nothing was batched: give the ids of the pending disbursements. Use listDisbursements with status Pending.";
        }

        var service = services.GetRequiredService<IDisbursementService>();

        if (DisbursementBatchRules.FindProvider(service, ReadString(arguments, "provider")) is not { } provider)
        {
            return $"Nothing was batched: provider is one of {string.Join(", ", service.Providers.Select(entry => $"{entry.Name} ({entry.DisplayName.Value})"))}.";
        }

        if (!TryReadDay(arguments, "effectiveDate", out var effectiveDate))
        {
            return "Nothing was batched: give the effective date as yyyy-MM-dd.";
        }

        var disbursements = await services.GetRequiredService<IDisbursementManager>().ListAsync(ids, cancellationToken);
        var access = await services.GetRequiredService<ISourceAccessService>().GetFilterAsync(caller, SourceAccessLevel.Manage, cancellationToken);

        if (disbursements.Count != ids.Count || !disbursements.All(access.Allows))
        {
            return "Nothing was batched: one of the disbursements doesn't exist or you may not act on it. Use listDisbursements to find them.";
        }

        var mixedDays = false;

        if (effectiveDate is null)
        {
            (var chosen, mixedDays) = DisbursementBatchRules.ChooseEffectiveDate(disbursements, await TodayAsync(services));

            effectiveDate = chosen;
        }

        var (batch, problems) = await service.CreateBatchAsync(provider.Name, ids, effectiveDate.Value, cancellationToken);

        if (batch is null)
        {
            return $"Nothing was batched: {string.Join(" ", problems)}";
        }

        var described = await DisbursementToolSupport.DescribeBatchAsync(services, batch, cancellationToken);

        described["leftOut"] = problems.Count == 0 ? null : problems;
        described["message"] = mixedDays
            ? $"A batch of {batch.Count} disbursements was made. The payments were due on different days, so it arrives on the last of them. Release it to send it."
            : $"A batch of {batch.Count} disbursements was made. Release it to send it.";

        return Json(described);
    }
}

/// <summary>
/// Releases a batch through its provider, as the Release button of Disbursement Batches does: it makes the bank file or
/// the checks, or moves the money at once through Plaid Transfer. Needs
/// <see cref="DisbursementsPermissions.ManageDisbursements"/>; it asks for approval, because it sends money.
/// </summary>
internal sealed class ReleaseDisbursementBatchTool : BankingAIToolBase
{
    public const string TheName = "releaseDisbursementBatch";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "id": { "type": "string", "description": "The open batch's id, from listDisbursementBatches." }
          },
          "required": ["id"],
          "additionalProperties": false
        }
        """);

    public override string Name => TheName;

    public override string Description => "Releases an open disbursement batch through its provider. A bank file (Nacha) batch makes the file to send to the bank; a check batch writes the checks; a Plaid Transfer batch moves the money at once, with no file and no way to call it back. This cannot be undone.";

    public override JsonElement JsonSchema => _schema;

    protected override Permission Permission => DisbursementsPermissions.ManageDisbursements;

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        if (await DisbursementToolSupport.FindManagedBatchAsync(services, caller, ReadString(arguments, "id"), cancellationToken) is not { } batch)
        {
            return $"Nothing was released: {DisbursementToolSupport.BatchNotFound}";
        }

        var errors = await services.GetRequiredService<IDisbursementService>().ReleaseBatchAsync(batch, cancellationToken);

        if (errors.Count > 0)
        {
            return $"Nothing was released: {string.Join(" ", errors)}";
        }

        var described = await DisbursementToolSupport.DescribeBatchAsync(services, batch, cancellationToken);

        described["message"] = batch.HasFile
            ? "The batch was released. Download its bank file on Disbursement Batches and send it to the bank, or let a data pipeline deliver it."
            : "The batch was released.";

        return Json(described);
    }
}

/// <summary>
/// Cancels a pending disbursement with a reason, as the Disbursements page does. Needs
/// <see cref="DisbursementsPermissions.ManageDisbursements"/>; it asks for approval.
/// </summary>
internal sealed class CancelDisbursementTool : BankingAIToolBase
{
    public const string TheName = "cancelDisbursement";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "id": { "type": "string", "description": "The pending disbursement's id, from listDisbursements." },
            "reason": { "type": "string", "description": "Why, in the user's words." }
          },
          "required": ["id", "reason"],
          "additionalProperties": false
        }
        """);

    public override string Name => TheName;

    public override string Description => "Cancels a pending disbursement with a reason, so it is never sent. One in an open batch is cancelled after its batch is cancelled. The module it pays (such as Payroll) is told. This cannot be undone.";

    public override JsonElement JsonSchema => _schema;

    protected override Permission Permission => DisbursementsPermissions.ManageDisbursements;

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        if (await DisbursementToolSupport.FindManagedAsync(services, caller, ReadString(arguments, "id"), cancellationToken) is not { } disbursement)
        {
            return $"Nothing was cancelled: {DisbursementToolSupport.DisbursementNotFound}";
        }

        if (ReadString(arguments, "reason") is not { } reason)
        {
            return "Nothing was cancelled: give the reason, in the user's words.";
        }

        if (!await services.GetRequiredService<IDisbursementService>().CancelAsync(disbursement, reason, cancellationToken))
        {
            return $"Nothing was cancelled: the disbursement to {disbursement.PayeeName} is {disbursement.Status}. Only a pending one can be cancelled; cancel its open batch first.";
        }

        var described = await DisbursementToolSupport.DescribeAsync(services, disbursement);

        described["message"] = $"The disbursement to {disbursement.PayeeName} was cancelled.";

        return Json(described);
    }
}

/// <summary>
/// Cancels an open batch: its disbursements are pending again. Needs
/// <see cref="DisbursementsPermissions.ManageDisbursements"/>; it asks for approval.
/// </summary>
internal sealed class CancelDisbursementBatchTool : BankingAIToolBase
{
    public const string TheName = "cancelDisbursementBatch";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "id": { "type": "string", "description": "The open batch's id, from listDisbursementBatches." }
          },
          "required": ["id"],
          "additionalProperties": false
        }
        """);

    public override string Name => TheName;

    public override string Description => "Cancels an open (not released) disbursement batch: its disbursements are pending again and can be batched anew. This cannot be undone.";

    public override JsonElement JsonSchema => _schema;

    protected override Permission Permission => DisbursementsPermissions.ManageDisbursements;

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        if (await DisbursementToolSupport.FindManagedBatchAsync(services, caller, ReadString(arguments, "id"), cancellationToken) is not { } batch)
        {
            return $"Nothing was cancelled: {DisbursementToolSupport.BatchNotFound}";
        }

        if (!await services.GetRequiredService<IDisbursementService>().CancelBatchAsync(batch, cancellationToken))
        {
            return $"Nothing was cancelled: the batch is {batch.Status}. Only an open batch can be cancelled.";
        }

        var described = await DisbursementToolSupport.DescribeBatchAsync(services, batch, cancellationToken);

        described["message"] = "The batch was cancelled. Its disbursements are pending again.";

        return Json(described);
    }
}

/// <summary>
/// Records a payment to a payee by check, or by deposit to a saved bank account chosen by its id, as Banking ›
/// Disbursements › Add does; it never takes a typed account number. Needs
/// <see cref="DisbursementsPermissions.ManageDisbursements"/>; it asks for approval, because it pays money.
/// </summary>
internal sealed class CreateDisbursementTool : BankingAIToolBase
{
    public const string TheName = "createDisbursement";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "method": { "type": "string", "enum": ["Check", "Ach", "Manual"], "description": "Check, Ach (a deposit to the payee's saved bank account) or Manual (paid outside the system)." },
            "amount": { "type": "number", "description": "The amount, more than zero, in the currency of the account it leaves from." },
            "sourceBankAccountId": { "type": "string", "description": "The business's bank account the money leaves from, from listBankAccounts with owner business. Required for Check and Ach." },
            "destinationBankAccountId": { "type": "string", "description": "For Ach: the payee's saved, verified bank account, from listBankAccounts. Never a typed account number." },
            "payeeName": { "type": "string", "description": "Who is paid. For Ach it defaults to the account's holder." },
            "isBusinessPayee": { "type": "boolean", "description": "true when the payee is a business rather than a person." },
            "memo": { "type": "string", "description": "What the payment is for." }
          },
          "required": ["method", "amount"],
          "additionalProperties": false
        }
        """);

    public override string Name => TheName;

    public override string Description => "Records a payment to a payee: by check, by deposit (Ach) to the payee's saved and verified bank account chosen by its id, or paid outside the system. It never takes a typed account number: a new payee account is added on the bank account page. The payment waits as Pending until it is batched and released.";

    public override JsonElement JsonSchema => _schema;

    protected override Permission Permission => DisbursementsPermissions.ManageDisbursements;

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var method = ReadString(arguments, "method");

        method = method is null ? null : new[] { DisbursementsConstants.Methods.Check, DisbursementsConstants.Methods.Ach, DisbursementsConstants.Methods.Manual }
            .FirstOrDefault(candidate => string.Equals(candidate, method, StringComparison.OrdinalIgnoreCase));

        if (method is null)
        {
            return "Nothing was recorded: method is Check, Ach or Manual.";
        }

        if (!TryReadDecimal(arguments, "amount", out var amount) || amount is not > 0)
        {
            return "Nothing was recorded: give the amount as a number more than zero, such as 1250.00.";
        }

        var payeeName = ReadString(arguments, "payeeName");
        var destinationId = ReadString(arguments, "destinationBankAccountId");
        var payee = default(PartyRef);

        if (method == DisbursementsConstants.Methods.Ach)
        {
            if (destinationId is null || await services.GetRequiredService<IBankAccountManager>().FindByIdAsync(destinationId, cancellationToken) is not { } destination)
            {
                return "Nothing was recorded: a deposit goes to the payee's saved bank account. Give its id from listBankAccounts; a new account is added on the bank account page.";
            }

            (payee, payeeName) = DisbursementBatchRules.PayeeOf(destination, payeeName);
        }
        else
        {
            destinationId = null;
        }

        var manager = services.GetRequiredService<IDisbursementManager>();
        var draft = await manager.NewAsync(cancellationToken: cancellationToken);
        var result = await services.GetRequiredService<IDisbursementService>().CreateAsync(new DisbursementRequest
        {
            Payee = payee,
            PayeeName = payeeName,
            IsBusinessPayee = ReadBool(arguments, "isBusinessPayee") ?? false,
            Amount = amount.Value,
            Method = method,
            SourceBankAccountId = ReadString(arguments, "sourceBankAccountId"),
            DestinationBankAccountId = destinationId,
            Memo = ReadString(arguments, "memo"),

            // Recorded by hand: each one is its own, so the key is the new record's id, as on the page.
            IdempotencyKey = "Manual:" + draft.ItemId,
        }, cancellationToken);

        if (!result.Succeeded)
        {
            return $"Nothing was recorded: {string.Join(" ", result.Errors)}";
        }

        var described = await DisbursementToolSupport.DescribeAsync(services, result.Disbursement);

        described["message"] = $"The disbursement to {result.Disbursement.PayeeName} has been recorded. Batch it with batchDisbursements to send it.";

        return Json(described);
    }
}

/// <summary>
/// Records a released batch as paid, as the Settle button of Disbursement Batches does. A batch its provider settles by
/// itself, such as Plaid Transfer, is refused. Needs <see cref="DisbursementsPermissions.ManageDisbursements"/>; it asks
/// for approval.
/// </summary>
internal sealed class SettleDisbursementBatchTool : BankingAIToolBase
{
    public const string TheName = "settleDisbursementBatch";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "id": { "type": "string", "description": "The released batch's id, from listDisbursementBatches." }
          },
          "required": ["id"],
          "additionalProperties": false
        }
        """);

    public override string Name => TheName;

    public override string Description => "Records a released disbursement batch as paid: its sent disbursements become Settled. A Plaid Transfer batch is refused: Plaid settles each payment by itself as the bank reports it. This cannot be undone.";

    public override JsonElement JsonSchema => _schema;

    protected override Permission Permission => DisbursementsPermissions.ManageDisbursements;

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        if (await DisbursementToolSupport.FindManagedBatchAsync(services, caller, ReadString(arguments, "id"), cancellationToken) is not { } batch)
        {
            return $"Nothing was settled: {DisbursementToolSupport.BatchNotFound}";
        }

        var service = services.GetRequiredService<IDisbursementService>();

        if (DisbursementBatchRules.SettlesItself(service, batch))
        {
            return $"Nothing was settled: {DisbursementToolSupport.ProviderName(services, batch.Provider)} settles its batches by itself as the bank reports each payment.";
        }

        if (batch.Status != DisbursementBatchStatus.Released)
        {
            return $"Nothing was settled: the batch is {batch.Status}. Only a released batch can be settled.";
        }

        var count = await service.SettleBatchAsync(batch, cancellationToken);
        var described = await DisbursementToolSupport.DescribeBatchAsync(services, batch, cancellationToken);

        described["settled"] = count;
        described["message"] = $"{count} disbursements of the batch are recorded as paid.";

        return Json(described);
    }
}

/// <summary>
/// Reopens a batch left half-sent (Releasing), after the user checked with the provider that nothing was sent, as the
/// Reopen button of Disbursement Batches does. Needs <see cref="DisbursementsPermissions.ManageDisbursements"/>; it asks
/// for approval.
/// </summary>
internal sealed class ReopenDisbursementBatchTool : BankingAIToolBase
{
    public const string TheName = "reopenDisbursementBatch";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "id": { "type": "string", "description": "The batch's id, from listDisbursementBatches." },
            "reason": { "type": "string", "description": "What the user learned from the provider, such as that nothing was sent." }
          },
          "required": ["id", "reason"],
          "additionalProperties": false
        }
        """);

    public override string Name => TheName;

    public override string Description => "Reopens a batch left being sent (Releasing), such as after the server stopped mid-release, so it can be released again. Only after the user checked with the provider or the bank that nothing was sent: releasing again could pay twice.";

    public override JsonElement JsonSchema => _schema;

    protected override Permission Permission => DisbursementsPermissions.ManageDisbursements;

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        if (await DisbursementToolSupport.FindManagedBatchAsync(services, caller, ReadString(arguments, "id"), cancellationToken) is not { } batch)
        {
            return $"Nothing was reopened: {DisbursementToolSupport.BatchNotFound}";
        }

        if (ReadString(arguments, "reason") is not { } reason)
        {
            return "Nothing was reopened: give what the provider said, in the user's words.";
        }

        if (!await services.GetRequiredService<IDisbursementService>().ReopenReleasingBatchAsync(batch, reason, cancellationToken))
        {
            return $"Nothing was reopened: the batch is {batch.Status}. Only a batch left being sent can be reopened.";
        }

        var described = await DisbursementToolSupport.DescribeBatchAsync(services, batch, cancellationToken);

        described["message"] = "The batch is open again. Release it to send it.";

        return Json(described);
    }
}
