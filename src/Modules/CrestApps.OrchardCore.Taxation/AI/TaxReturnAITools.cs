using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Taxation.Core;
using CrestApps.OrchardCore.Taxation.Core.Services;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Taxation.AI;

/// <summary>
/// Lists, for a year, each tax registration's filing periods with their due dates and the return of each, as the Tax
/// Returns page does (<see cref="ITaxReturnService.ListPeriodsAsync"/>), with <c>ManageTaxReturns</c>.
/// </summary>
internal sealed class ListTaxReturnPeriodsTool : TaxationAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "listTaxReturnPeriods";

    private const int MaxPeriods = 100;

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "year": {
          "type": "integer",
          "description": "The year whose periods to list. Left out, this year."
        },
        "registration": {
          "type": "string",
          "description": "Only the periods of this tax registration, by its id or name. Left out, every registration that files."
        },
        "openOnly": {
          "type": "boolean",
          "description": "true lists only the periods whose return is not filed yet (not prepared, draft or ready)."
        }
      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Lists, for a year, each tax registration's filing periods (monthly, quarterly, annual and the annual reconciliation) with the due date, whether it is overdue, and the return's id, status, amount due and balance when one is prepared.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => TaxationPermissions.ManageTaxReturns;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        if (!TryReadInt(arguments, "year", out var year) || year is not null and (< 1901 or > 2999))
        {
            return "Nothing was listed: give the year as a number, such as 2026.";
        }

        var today = await TodayAsync(services);
        var chosen = year ?? today.Year;
        string registrationId = null;

        if (Read(arguments, "registration") is { } registrationKey)
        {
            var (registration, error) = await TaxReturnToolSupport.FindRegistrationAsync(services, registrationKey, cancellationToken);

            if (registration is null)
            {
                return $"Nothing was listed: {error}";
            }

            registrationId = registration.ItemId;
        }

        var openOnly = ReadBool(arguments, "openOnly") == true;
        var periods = (await services.GetRequiredService<ITaxReturnService>().ListPeriodsAsync(new DateOnly(chosen, 1, 1), new DateOnly(chosen, 12, 31), cancellationToken))
            .Where(period => registrationId is null || period.Registration.ItemId == registrationId)
            .Where(period => !openOnly || period.Return is null || period.Return.Status is TaxReturnStatus.Draft or TaxReturnStatus.Ready)
            .ToList();
        var formNames = await TaxReturnToolSupport.FormNamesAsync(services, cancellationToken);

        return Json(new
        {
            year = chosen,
            count = periods.Count,
            truncated = periods.Count > MaxPeriods ? true : (bool?)null,
            periods = periods.Take(MaxPeriods).Select(period => new
            {
                registrationId = period.Registration.ItemId,
                registration = period.Registration.Name,
                form = period.Form,
                formName = formNames.GetValueOrDefault(period.Form ?? string.Empty) ?? period.Form,
                annualReconciliation = period.IsAnnualReconciliation,
                period = period.Period.Key,
                start = Date(period.Period.Start),
                end = Date(period.Period.End),
                dueDate = Date(period.DueDate),
                overdue = period.DueDate < today && period.Return?.Status is not (TaxReturnStatus.Filed or TaxReturnStatus.Amended),
                taxReturn = TaxReturnToolSupport.Summary(period.Return),
            }),
            note = periods.Count == 0
                ? "No registration files a return in that year: give a registration a filing frequency on its page, or with saveRecord and the kind salesTaxRegistration."
                : "Prepare a period's return with prepareTaxReturn (registrationId and period); read one with getTaxReturn.",
        });
    }
}

/// <summary>
/// Reads a tax return as its page shows it: taxable sales, tax collected, use tax and the other lines, the boxes, the
/// payments, the versions and the e-file submissions, with <c>ManageTaxReturns</c>.
/// </summary>
internal sealed class GetTaxReturnTool : TaxationAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "getTaxReturn";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "taxReturn": {
          "type": "string",
          "description": "The return's id, from listTaxReturnPeriods."
        }
      },
      "required": ["taxReturn"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Reads a sales tax return: its period, due date and status, the totals by kind (taxable sales and the tax collected, exempt sales, use tax), its lines and boxes, the amount due, the payments and balance, the earlier and later versions, the e-file submissions, and what can be done with it next.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => TaxationPermissions.ManageTaxReturns;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var (taxReturn, error) = await TaxReturnToolSupport.FindReturnAsync(services, Read(arguments, "taxReturn"), cancellationToken);

        return taxReturn is null
            ? $"Nothing was read: {error}"
            : Json(await TaxReturnToolSupport.DescribeAsync(services, taxReturn, cancellationToken));
    }
}

/// <summary>
/// Prepares a period's return or annual reconciliation from the figures of the period, or prepares a draft again, as the
/// Prepare buttons of the Tax Returns page (<see cref="ITaxReturnService.PrepareAsync"/> and
/// <see cref="ITaxReturnService.PrepareAgainAsync"/>), with <c>ManageTaxReturns</c>. It writes only a draft, which is
/// prepared again or removed, so it asks for no approval.
/// </summary>
internal sealed class PrepareTaxReturnTool : TaxationAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "prepareTaxReturn";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "registration": {
          "type": "string",
          "description": "The tax registration whose return to prepare, by its id or name, from listTaxReturnPeriods."
        },
        "period": {
          "type": "string",
          "description": "The period, as listTaxReturnPeriods writes it: 2026-10 for a month, 2026-Q3 for a quarter, 2026 for a year."
        },
        "annualReconciliation": {
          "type": "boolean",
          "description": "true prepares the year's annual reconciliation instead of the period's return; the period is then the year, such as 2026."
        },
        "taxReturn": {
          "type": "string",
          "description": "Instead of registration and period: the id of a draft return to work out again from the period's figures."
        }
      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Prepares a sales tax return draft for a registration's period, or its annual reconciliation, from the period's figures; with the id of a draft, works its figures out again. A ready or filed return is not changed.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => TaxationPermissions.ManageTaxReturns;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var returns = services.GetRequiredService<ITaxReturnService>();
        TaxReturnResult result;
        string failure;

        if (Read(arguments, "taxReturn") is { } id)
        {
            var (draft, error) = await TaxReturnToolSupport.FindReturnAsync(services, id, cancellationToken);

            if (draft is null)
            {
                return $"Nothing was prepared: {error}";
            }

            (result, failure) = await RunAsync(services, $"the tax return '{draft.ItemId}'", () => returns.PrepareAgainAsync(draft, caller, cancellationToken));
        }
        else
        {
            var (registration, error) = await TaxReturnToolSupport.FindRegistrationAsync(services, Read(arguments, "registration"), cancellationToken);

            if (registration is null)
            {
                return $"Nothing was prepared: {error}";
            }

            var period = Read(arguments, "period");

            if (TaxReturnPeriod.Parse(period) is null)
            {
                return "Nothing was prepared: give the period as listTaxReturnPeriods writes it, such as 2026-10, 2026-Q3 or 2026.";
            }

            (result, failure) = await RunAsync(services, $"the tax return of '{registration.ItemId}' for {period}", () => returns.PrepareAsync(registration.ItemId, period, ReadBool(arguments, "annualReconciliation") == true, caller, cancellationToken));
        }

        if (failure is not null)
        {
            return failure;
        }

        if (!result.Succeeded)
        {
            return $"Nothing was prepared: {string.Join(" ", result.Errors)}{(result.Return is null ? string.Empty : $" The return's id is {result.Return.ItemId}.")}";
        }

        return Json(new
        {
            prepared = true,
            taxReturn = await TaxReturnToolSupport.DescribeAsync(services, result.Return, cancellationToken),
            message = "The draft was prepared from the period's figures. Check it, then mark it ready with setTaxReturnReady.",
        });
    }
}

/// <summary>
/// Marks a draft return ready to file, or sends a ready return back to draft, as the Ready and Reopen buttons of a return's
/// page (<see cref="ITaxReturnService.MarkReadyAsync"/> and <see cref="ITaxReturnService.ReopenAsync"/>), with
/// <c>ManageTaxReturns</c>. Either way can be turned back, so it asks for no approval.
/// </summary>
internal sealed class SetTaxReturnReadyTool : TaxationAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "setTaxReturnReady";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "taxReturn": {
          "type": "string",
          "description": "The return's id, from listTaxReturnPeriods."
        },
        "ready": {
          "type": "boolean",
          "description": "true marks a draft ready to file; false sends a ready return back to draft."
        }
      },
      "required": ["taxReturn", "ready"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Marks a draft sales tax return ready to file, or sends a ready return back to draft so it can be prepared again.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => TaxationPermissions.ManageTaxReturns;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        if (ReadBool(arguments, "ready") is not { } ready)
        {
            return "Nothing was changed: give ready as true (ready to file) or false (back to draft).";
        }

        var (taxReturn, error) = await TaxReturnToolSupport.FindReturnAsync(services, Read(arguments, "taxReturn"), cancellationToken);

        if (taxReturn is null)
        {
            return $"Nothing was changed: {error}";
        }

        var returns = services.GetRequiredService<ITaxReturnService>();
        var (result, failure) = await RunAsync(services, $"the tax return '{taxReturn.ItemId}'", () => ready
            ? returns.MarkReadyAsync(taxReturn, caller, cancellationToken)
            : returns.ReopenAsync(taxReturn, caller, cancellationToken));

        if (failure is not null)
        {
            return failure;
        }

        return result.Succeeded
            ? Json(new
            {
                changed = true,
                taxReturn = TaxReturnToolSupport.Summary(result.Return ?? taxReturn),
                message = ready
                    ? "The return is ready to file: file it with submitTaxReturnEFiling, or file it on the agency's site and record it with markTaxReturnFiled."
                    : "The return is a draft again: prepare it again or change what feeds it, then mark it ready.",
            })
            : $"Nothing was changed: {string.Join(" ", result.Errors)}";
    }
}

/// <summary>
/// Records that a return was filed with the agency, with the day and the confirmation number, as the Mark filed form of a
/// return's page (<see cref="ITaxReturnService.MarkFiledAsync"/>), with <c>FileTaxReturns</c>. A filed return is changed
/// only by an amendment, so it asks for approval.
/// </summary>
internal sealed class MarkTaxReturnFiledTool : TaxationAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "markTaxReturnFiled";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "taxReturn": {
          "type": "string",
          "description": "The return's id, from listTaxReturnPeriods."
        },
        "filedOn": {
          "type": "string",
          "description": "The day it was filed, as yyyy-MM-dd; on or after the period's end."
        },
        "confirmationNumber": {
          "type": "string",
          "description": "The agency's confirmation number, when it gave one."
        }
      },
      "required": ["taxReturn", "filedOn"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Records that a ready sales tax return was filed on the agency's site, with the day and the agency's confirmation number. A filed return is changed only by an amendment.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => TaxationPermissions.FileTaxReturns;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        if (!TryReadDate(arguments, "filedOn", out var filedOn) || filedOn is null)
        {
            return "Nothing was recorded: give filedOn as yyyy-MM-dd.";
        }

        var confirmation = Read(arguments, "confirmationNumber");

        if (confirmation?.Length > MaxTextLength)
        {
            return $"Nothing was recorded: the confirmation number is longer than {MaxTextLength} characters.";
        }

        var (taxReturn, error) = await TaxReturnToolSupport.FindReturnAsync(services, Read(arguments, "taxReturn"), cancellationToken);

        if (taxReturn is null)
        {
            return $"Nothing was recorded: {error}";
        }

        if (taxReturn.Status != TaxReturnStatus.Ready)
        {
            return taxReturn.Status == TaxReturnStatus.Draft
                ? "Nothing was recorded: the return is a draft. Mark it ready with setTaxReturnReady first."
                : "Nothing was recorded: the return is filed already.";
        }

        var (result, failure) = await RunAsync(services, $"the tax return '{taxReturn.ItemId}'", () => services.GetRequiredService<ITaxReturnService>()
            .MarkFiledAsync(taxReturn, filedOn.Value, confirmation, channel: null, caller, cancellationToken));

        if (failure is not null)
        {
            return failure;
        }

        return result.Succeeded
            ? Json(new
            {
                filed = true,
                taxReturn = TaxReturnToolSupport.Summary(result.Return ?? taxReturn),
                message = "The return is marked as filed. Record what was paid to the agency with recordTaxReturnPayment.",
            })
            : $"Nothing was recorded: {string.Join(" ", result.Errors)}";
    }
}

/// <summary>
/// Starts an amended return of a filed return, as the Amend button of a return's page (<see cref="ITaxReturnService.AmendAsync"/>),
/// with <c>FileTaxReturns</c>. The page confirms it first, so the tool asks for approval: the amendment replaces the
/// filed return once it is filed.
/// </summary>
internal sealed class AmendTaxReturnTool : TaxationAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "amendTaxReturn";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "taxReturn": {
          "type": "string",
          "description": "The id of the filed return to amend, from listTaxReturnPeriods or getTaxReturn."
        }
      },
      "required": ["taxReturn"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Starts an amended return of a filed sales tax return: a new draft worked out from the period's figures, with what was paid on the filed one carried over. Check it, file it, then mark it filed.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => TaxationPermissions.FileTaxReturns;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var (taxReturn, error) = await TaxReturnToolSupport.FindReturnAsync(services, Read(arguments, "taxReturn"), cancellationToken);

        if (taxReturn is null)
        {
            return $"Nothing was started: {error}";
        }

        var (result, failure) = await RunAsync(services, $"the tax return '{taxReturn.ItemId}'", () => services.GetRequiredService<ITaxReturnService>().AmendAsync(taxReturn, caller, cancellationToken));

        if (failure is not null)
        {
            return failure;
        }

        if (!result.Succeeded)
        {
            return $"Nothing was started: {string.Join(" ", result.Errors)}{(result.Return is null ? string.Empty : $" The open amendment's id is {result.Return.ItemId}.")}";
        }

        return Json(new
        {
            started = true,
            amendment = await TaxReturnToolSupport.DescribeAsync(services, result.Return, cancellationToken),
            message = "An amended return has been prepared as a draft: check it, mark it ready, file it, then mark it filed.",
        });
    }
}

/// <summary>
/// Records a payment made to the agency for a return, as the payment form of a return's page
/// (<see cref="ITaxReturnService.RecordPaymentAsync"/>), with <c>FileTaxReturns</c>. It records what was paid elsewhere
/// and moves no money, and a payment recorded by mistake is removed with <c>removeTaxReturnPayment</c>, so it asks for no
/// approval; the same amount, day and reference twice is refused, so a repeated call does not record it again.
/// </summary>
internal sealed class RecordTaxReturnPaymentTool : TaxationAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "recordTaxReturnPayment";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "taxReturn": {
          "type": "string",
          "description": "The return's id, from listTaxReturnPeriods."
        },
        "amount": {
          "type": "number",
          "description": "The amount paid to the agency, in the return's currency; more than zero."
        },
        "paidOn": {
          "type": "string",
          "description": "The day it was paid, as yyyy-MM-dd."
        },
        "reference": {
          "type": "string",
          "description": "The payment's reference, such as the agency's payment confirmation."
        },
        "method": {
          "type": "string",
          "description": "How it was paid, such as ACH debit or check."
        }
      },
      "required": ["taxReturn", "amount", "paidOn"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Records a payment made to the tax agency for a sales tax return (amount, day, reference and method); it moves no money. The same amount, day and reference are not recorded twice.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => TaxationPermissions.FileTaxReturns;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        if (!TryReadDecimal(arguments, "amount", out var amount) || amount is not > 0)
        {
            return "Nothing was recorded: give the amount paid as a number more than zero.";
        }

        if (!TryReadDate(arguments, "paidOn", out var paidOn) || paidOn is null)
        {
            return "Nothing was recorded: give paidOn as yyyy-MM-dd.";
        }

        var reference = Read(arguments, "reference");
        var method = Read(arguments, "method");

        if (reference?.Length > MaxTextLength || method?.Length > MaxTextLength)
        {
            return $"Nothing was recorded: the reference and the method are at most {MaxTextLength} characters.";
        }

        var (taxReturn, error) = await TaxReturnToolSupport.FindReturnAsync(services, Read(arguments, "taxReturn"), cancellationToken);

        if (taxReturn is null)
        {
            return $"Nothing was recorded: {error}";
        }

        if (taxReturn.Payments.FirstOrDefault(payment => payment.Amount == amount && payment.PaidOn == paidOn && string.Equals(payment.Reference, reference, StringComparison.OrdinalIgnoreCase)) is { } recorded)
        {
            return $"Nothing was recorded again: a payment of {amount} on {Date(paidOn)} with that reference is recorded already (payment id {recorded.Id}). To record a second one, give its own reference.";
        }

        var payment = new TaxReturnPayment
        {
            Amount = amount.Value,
            PaidOn = paidOn.Value,
            Reference = reference,
            Method = method,
        };

        var (result, failure) = await RunAsync(services, $"the tax return '{taxReturn.ItemId}'", () => services.GetRequiredService<ITaxReturnService>().RecordPaymentAsync(taxReturn, payment, caller, cancellationToken));

        if (failure is not null)
        {
            return failure;
        }

        return result.Succeeded
            ? Json(new
            {
                recorded = true,
                paymentId = payment.Id,
                taxReturn = TaxReturnToolSupport.Summary(result.Return ?? taxReturn),
                message = "The payment has been recorded.",
            })
            : $"Nothing was recorded: {string.Join(" ", result.Errors)}";
    }
}

/// <summary>
/// Removes a payment recorded on a return by mistake, as the remove button of a return's payments
/// (<see cref="ITaxReturnService.RemovePaymentAsync"/>), with <c>FileTaxReturns</c>. It cannot be undone, so it asks for
/// approval.
/// </summary>
internal sealed class RemoveTaxReturnPaymentTool : TaxationAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "removeTaxReturnPayment";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "taxReturn": {
          "type": "string",
          "description": "The return's id, from listTaxReturnPeriods."
        },
        "paymentId": {
          "type": "string",
          "description": "The payment's id, from getTaxReturn's payments."
        }
      },
      "required": ["taxReturn", "paymentId"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Removes a payment recorded on a sales tax return by mistake.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => TaxationPermissions.FileTaxReturns;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var (taxReturn, error) = await TaxReturnToolSupport.FindReturnAsync(services, Read(arguments, "taxReturn"), cancellationToken);

        if (taxReturn is null)
        {
            return $"Nothing was removed: {error}";
        }

        var paymentId = Read(arguments, "paymentId");

        if (paymentId is null || taxReturn.Payments.All(payment => payment.Id != paymentId))
        {
            return "Nothing was removed: the return has no payment with that id. Read the payments with getTaxReturn.";
        }

        var (result, failure) = await RunAsync(services, $"the tax return '{taxReturn.ItemId}'", () => services.GetRequiredService<ITaxReturnService>().RemovePaymentAsync(taxReturn, paymentId, caller, cancellationToken));

        if (failure is not null)
        {
            return failure;
        }

        return result.Succeeded
            ? Json(new
            {
                removed = true,
                taxReturn = TaxReturnToolSupport.Summary(result.Return ?? taxReturn),
                message = "The payment has been removed.",
            })
            : $"Nothing was removed: {string.Join(" ", result.Errors)}";
    }
}

/// <summary>
/// Removes a draft return with no payment, as the Delete button of a return's page, with <c>ManageTaxReturns</c> and
/// the page's rule (<see cref="TaxReturnRules.CanDelete"/>): a return ready, filed or amended is a record of what the
/// business filed. It cannot be undone, so it asks for approval.
/// </summary>
internal sealed class DeleteTaxReturnTool : TaxationAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "deleteTaxReturn";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "taxReturn": {
          "type": "string",
          "description": "The id of the draft return to remove, from listTaxReturnPeriods."
        }
      },
      "required": ["taxReturn"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Deletes a draft sales tax return that has no payment. A return that is ready, filed or amended is kept: it is a record of what the business filed.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => TaxationPermissions.ManageTaxReturns;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var (taxReturn, error) = await TaxReturnToolSupport.FindReturnAsync(services, Read(arguments, "taxReturn"), cancellationToken);

        if (taxReturn is null)
        {
            return $"Nothing was deleted: {error}";
        }

        if (!TaxReturnRules.CanDelete(taxReturn))
        {
            return "Nothing was deleted: only a draft with no payment is removed. A return that is ready, filed or amended is a record of what the business filed.";
        }

        var (_, failure) = await RunAsync(services, $"the tax return '{taxReturn.ItemId}'", async () =>
        {
            await services.GetRequiredService<ITaxReturnManager>().DeleteAsync(taxReturn, cancellationToken);

            return true;
        });

        return failure ?? Json(new
        {
            deleted = true,
            id = taxReturn.ItemId,
            period = taxReturn.PeriodKey,
            message = "The draft has been removed. prepareTaxReturn prepares the period again.",
        });
    }
}
