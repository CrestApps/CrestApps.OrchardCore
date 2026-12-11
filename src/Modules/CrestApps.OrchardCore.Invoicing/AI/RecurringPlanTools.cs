using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Invoicing.ViewModels;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Invoicing.AI;

/// <summary>
/// Creates or changes a recurring invoice plan as the plan's edit page does: the form is read from the plan
/// (<see cref="RecurringPlanDraftEditor.Build"/>), the values given replace those of the form, and the page's own write,
/// checks and totals run (<see cref="RecurringPlanDraftEditor.Apply"/>, <see cref="InvoiceCalculation"/>, the manager's
/// validation), with <c>ManageRecurringInvoices</c>. A completed or canceled plan is not changed, as on the page.
/// </summary>
/// <remarks>
/// It asks for approval, as <c>pauseOrResumeRecurringPlan</c> does: a change to a running plan (its lines, its schedule,
/// or what each run does) takes effect at its next run, which may issue, e-mail or charge the customer's saved payment
/// method with nobody asked again. A plan's terms may hold bank details, so they are neither shown nor taken.
/// </remarks>
internal sealed class SaveRecurringInvoicePlanTool : InvoiceAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "saveRecurringInvoicePlan";

    private const int MaxLines = 100;

    private static readonly string[] _frequencies = ["Weekly", "Monthly", "Yearly", "Custom"];

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "plan": { "type": "string", "description": "The id of the plan to change, from listRecords with the kind recurringInvoicePlan. Left out, a new draft plan is added." },
        "name": { "type": "string", "description": "The plan's name." },
        "customer": { "type": "string", "description": "Who it bills, as a party such as User:42 or Account:7." },
        "customerName": { "type": "string", "description": "The customer's name printed on the invoices." },
        "customerEmail": { "type": "string", "description": "The address the invoices are e-mailed to." },
        "currency": { "type": "string", "description": "A three-letter currency code such as USD." },
        "frequency": { "type": "string", "enum": ["Weekly", "Monthly", "Yearly", "Custom"], "description": "How often it runs." },
        "interval": { "type": "integer", "description": "Every how many weeks, months or years, from 1 to 99." },
        "customRule": { "type": "string", "description": "For a Custom frequency: the iCalendar recurrence rule, such as FREQ=MONTHLY;BYMONTHDAY=1,15." },
        "startDate": { "type": "string", "description": "The first day it runs, as yyyy-MM-dd." },
        "endDate": { "type": ["string", "null"], "description": "The last day it may run, as yyyy-MM-dd; null for no end." },
        "maxRuns": { "type": ["integer", "null"], "description": "How many invoices it makes at most; null for no limit." },
        "mode": { "type": "string", "enum": ["draft", "issue", "issueAndSend", "issueAndCharge"], "description": "What each run does: a draft invoice, an issued one, issued and e-mailed, or issued and charged to the customer's saved payment method." },
        "priceIncreasePercent": { "type": ["number", "null"], "description": "A percent the prices go up by every priceIncreaseEveryRuns runs." },
        "priceIncreaseEveryRuns": { "type": ["integer", "null"], "description": "Every how many runs the prices go up." },
        "billUnbilledCharges": { "type": "boolean", "description": "Whether each run also bills the customer's unbilled charges." },
        "paymentTermId": { "type": ["string", "null"], "description": "The payment term of the invoices (listRecords with the kind paymentTerm)." },
        "reference": { "type": ["string", "null"], "description": "A reference printed on the invoices." },
        "purchaseOrderNumber": { "type": ["string", "null"], "description": "The customer's purchase order number." },
        "notes": { "type": ["string", "null"], "description": "Notes printed on the invoices." },
        "lines": {
          "type": "array",
          "description": "Every line each invoice bills, replacing the plan's lines. Left out, the lines are kept.",
          "items": {
            "type": "object",
            "properties": {
              "description": { "type": "string", "description": "What is billed." },
              "quantity": { "type": "number", "description": "How many; 1 when left out." },
              "unitPrice": { "type": "number", "description": "The price of one." }
            },
            "required": ["description", "unitPrice"],
            "additionalProperties": false
          }
        }
      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Adds a draft recurring invoice plan, or changes one: the customer, its lines, the schedule (frequency, interval, start and end, most runs), what each run does (draft, issue, issue and e-mail, or issue and charge the saved card), price increases and whether it bills unbilled charges. Only the fields given change; a running plan uses them from its next run.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        if (!await IsAuthorizedAsync(services, caller, InvoicingPermissions.ManageRecurringInvoices))
        {
            return NotAllowedMessage;
        }

        var plans = services.GetRequiredService<IRecurringPlanManager>();
        var id = Read(arguments, "plan");
        var isNew = id is null;
        RecurringPlan plan;

        if (isNew)
        {
            plan = await plans.NewAsync(cancellationToken: cancellationToken);
        }
        else
        {
            plan = await plans.FindByIdAsync(id, cancellationToken);

            if (plan is null)
            {
                return "Nothing was saved: no recurring plan has that id. Find it with listRecords and the kind recurringInvoicePlan.";
            }

            if (plan.Status is RecurringPlanStatus.Completed or RecurringPlanStatus.Canceled)
            {
                return $"Nothing was saved: the plan is {ToCamel(plan.Status.ToString())}, and it can't change any more.";
            }
        }

        var settings = await services.GetRequiredService<ISiteService>().GetSettingsAsync<InvoicingSettings>();
        var model = RecurringPlanDraftEditor.Build(plan);

        if (isNew)
        {
            // The defaults the New plan page opens with.
            model.Currency = settings.DefaultCurrency;
            model.PricesIncludeTax = settings.PricesIncludeTax;
            model.StartDate = await TodayAsync(services);
        }

        if (await ApplyAsync(arguments, services, model, cancellationToken) is { } error)
        {
            return $"Nothing was saved: {error}";
        }

        if (await WriteEarlierWorkAsync(services, cancellationToken) is { } earlier)
        {
            return earlier;
        }

        RecurringPlanDraftEditor.Apply(model, plan);

        if (string.IsNullOrWhiteSpace(plan.Currency) || plan.Currency.Length != 3)
        {
            return "Nothing was saved: the currency must be a three-letter code, such as USD.";
        }

        await InvoiceCalculation.ApplyAsync(services.GetRequiredService<IDocumentCalculator>(), plan, settings, issueDate: null, cancellationToken);

        var validation = await plans.ValidateAsync(plan, cancellationToken);

        if (!validation.Succeeded)
        {
            return "Nothing was saved: " + string.Join(" ", validation.Errors.Select(problem => problem.ErrorMessage));
        }

        if (isNew)
        {
            await plans.CreateAsync(plan, cancellationToken);
        }
        else
        {
            await plans.UpdateAsync(plan, cancellationToken: cancellationToken);
        }

        if (!await SaveAsync(services, cancellationToken))
        {
            return "Nothing was saved: the plan changed at the same moment. Read it again in your next message.";
        }

        return Json(new
        {
            id = plan.ItemId,
            name = plan.Name,
            status = ToCamel(plan.Status.ToString()),
            mode = ToCamel(plan.Mode.ToString()),
            customer = plan.BillTo?.Contact?.Name,
            currency = plan.Currency,
            totalPerRun = plan.Totals?.Total ?? 0m,
            startDate = Date(plan.StartDate),
            nextRunDate = Date(plan.NextRunDate),
            hasTerms = !string.IsNullOrEmpty(plan.Terms),
            adminUrl = EstimateToolSupport.AdminPath(services, "RecurringPlansAdmin", plan.ItemId),
            message = isNew
                ? "The plan was saved as a draft. Start it with activateRecurringPlan."
                : plan.Status == RecurringPlanStatus.Active ? "The plan was saved; its next run uses the change." : "The plan was saved.",
        });
    }

    private static async Task<string> ApplyAsync(AIFunctionArguments arguments, IServiceProvider services, RecurringPlanEditViewModel model, CancellationToken cancellationToken)
    {
        if (Read(arguments, "customer") is { } customer)
        {
            if (!PartyRef.TryParse(customer, out var party) || party.IsEmpty)
            {
                return $"'{customer}' is not a party. Give it as Kind:Id, such as User:42 or Account:7.";
            }

            var directory = services.GetService<IPartyDirectory>();

            if (directory is not null && await directory.GetNameAsync(party, cancellationToken) is null)
            {
                return $"no customer is {customer}.";
            }

            model.BillTo = party.ToString();

            if (directory is not null && await directory.GetContactInfoAsync(party, cancellationToken) is { } contact)
            {
                model.ContactName = contact.Name ?? model.ContactName;
                model.ContactEmail = contact.Email ?? model.ContactEmail;
            }
        }

        foreach (var (field, set) in new (string, Action<string>)[]
        {
            ("name", value => model.Name = value),
            ("customerName", value => model.ContactName = value),
            ("customerEmail", value => model.ContactEmail = value),
            ("currency", value => model.Currency = value),
            ("customRule", value => model.CustomRule = value),
            ("paymentTermId", value => model.PaymentTermId = value),
            ("reference", value => model.Reference = value),
            ("purchaseOrderNumber", value => model.PurchaseOrderNumber = value),
            ("notes", value => model.Notes = value),
        })
        {
            if (arguments.ContainsKey(field))
            {
                var value = Read(arguments, field);

                if (value?.Length > MaxReasonLength * 4)
                {
                    return $"{field} is too long.";
                }

                set(value);
            }
        }

        if (Read(arguments, "frequency") is { } frequency)
        {
            if (_frequencies.FirstOrDefault(known => string.Equals(known, frequency, StringComparison.OrdinalIgnoreCase)) is not { } known)
            {
                return "frequency is Weekly, Monthly, Yearly or Custom.";
            }

            model.Frequency = known;
        }

        if (!InvoicingToolArguments.TryReadInt(arguments, "interval", out var interval) || interval is < 1 or > 99)
        {
            return "interval is a whole number from 1 to 99.";
        }

        model.Interval = interval ?? model.Interval;

        if (!TryReadDate(arguments, "startDate", out var start) || !TryReadDate(arguments, "endDate", out var end))
        {
            return "give the dates as yyyy-MM-dd.";
        }

        model.StartDate = start ?? model.StartDate;

        if (arguments.ContainsKey("endDate"))
        {
            model.EndDate = end;
        }

        if (!InvoicingToolArguments.TryReadInt(arguments, "maxRuns", out var maxRuns) || !InvoicingToolArguments.TryReadInt(arguments, "priceIncreaseEveryRuns", out var every))
        {
            return "maxRuns and priceIncreaseEveryRuns are whole numbers.";
        }

        if (arguments.ContainsKey("maxRuns"))
        {
            model.MaxRuns = maxRuns;
        }

        if (arguments.ContainsKey("priceIncreaseEveryRuns"))
        {
            model.PriceIncreaseEveryRuns = every;
        }

        if (!TryReadDecimal(arguments, "priceIncreasePercent", out var increase))
        {
            return "priceIncreasePercent is a number.";
        }

        if (arguments.ContainsKey("priceIncreasePercent"))
        {
            model.PriceIncreasePercent = increase;
        }

        if (Read(arguments, "mode") is { } mode)
        {
            if (!Enum.TryParse<RecurringPlanMode>(mode, ignoreCase: true, out var parsed) || !Enum.IsDefined(parsed) || int.TryParse(mode, out _))
            {
                return "mode is draft, issue, issueAndSend or issueAndCharge.";
            }

            model.Mode = parsed;
        }

        model.BillUnbilledCharges = ReadBool(arguments, "billUnbilledCharges") ?? model.BillUnbilledCharges;

        if (arguments.ContainsKey("lines"))
        {
            var (lines, error) = EstimateToolSupport.ReadLines(arguments, "x", MaxLines);

            if (error is not null)
            {
                return error["x: ".Length..];
            }

            model.Lines = [.. lines.Select(line => new InvoiceLineEditViewModel
            {
                Kind = DocumentLineKind.Item,
                Name = line.Description,
                Quantity = line.Quantity,
                UnitPrice = line.UnitPrice,
            })];
        }

        return null;
    }
}

/// <summary>
/// Runs a recurring plan command the way the plan tools share: the permission of the plan pages, the plan found by its
/// id, the earlier work of the chat message written first (the plan service discards the session's unsaved work when it
/// refuses), and the command's outcome.
/// </summary>
internal abstract class RecurringPlanCommandToolBase : InvoiceAIToolBase
{
    /// <summary>
    /// The schema of a command that only takes the plan.
    /// </summary>
    protected static readonly JsonElement PlanOnlySchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "plan": { "type": "string", "description": "The plan's id, from listRecords with the kind recurringInvoicePlan." }
      },
      "required": ["plan"],
      "additionalProperties": false
    }
    """);

    /// <summary>
    /// Runs a command on a plan.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="caller">The caller.</param>
    /// <param name="refused">How a refusal starts.</param>
    /// <param name="command">The command.</param>
    /// <param name="success">The sentence that says what was done.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The tool's answer.</returns>
    protected static async Task<object> RunPlanCommandAsync(
        AIFunctionArguments arguments,
        IServiceProvider services,
        ClaimsPrincipal caller,
        string refused,
        Func<IRecurringPlanService, string, Task<RecurringPlanResult>> command,
        Func<RecurringPlanResult, string> success,
        CancellationToken cancellationToken)
    {
        if (!await IsAuthorizedAsync(services, caller, InvoicingPermissions.ManageRecurringInvoices))
        {
            return NotAllowedMessage;
        }

        var planId = Read(arguments, "plan");

        if (planId is null || await services.GetRequiredService<IRecurringPlanManager>().FindByIdAsync(planId, cancellationToken) is null)
        {
            return $"{refused}: no recurring plan has that id. Find it with listRecords and the kind recurringInvoicePlan.";
        }

        if (await WriteEarlierWorkAsync(services, cancellationToken) is { } earlier)
        {
            return earlier;
        }

        RecurringPlanResult result;

        try
        {
            result = await command(services.GetRequiredService<IRecurringPlanService>(), planId);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            MarkSessionClosed(services);

            return $"{refused}: the plan's command stopped with an error. Check the plan's page before trying again.";
        }

        if (!result.Succeeded || result.Plan is null)
        {
            MarkSessionClosed(services);

            return $"{refused}: {string.Join(" ", result.Errors)}";
        }

        var plan = result.Plan;

        return Json(new
        {
            id = plan.ItemId,
            name = plan.Name,
            status = ToCamel(plan.Status.ToString()),
            mode = ToCamel(plan.Mode.ToString()),
            nextRunDate = Date(plan.NextRunDate),
            invoices = result.Invoices.Select(invoice => new { id = invoice.ItemId, number = invoice.Number, status = ToCamel(invoice.Status.ToString()), total = invoice.Totals?.Total ?? 0m }),
            message = success(result),
        });
    }

    /// <summary>
    /// Says what a run of a plan does.
    /// </summary>
    /// <param name="mode">The plan's mode.</param>
    /// <returns>The words.</returns>
    protected static string DescribeRun(RecurringPlanMode mode)
        => mode switch
        {
            RecurringPlanMode.Issue => "issues an invoice",
            RecurringPlanMode.IssueAndSend => "issues and e-mails an invoice",
            RecurringPlanMode.IssueAndCharge => "issues an invoice and charges the customer's saved payment method",
            _ => "makes a draft invoice",
        };
}

/// <summary>
/// Starts a draft plan, as the Start button of a plan's page (<see cref="IRecurringPlanService.ActivateAsync"/>), with
/// <c>ManageRecurringInvoices</c>. It asks for approval: from then on the recurring task issues, e-mails or charges each
/// run as the plan says, with nobody asked again.
/// </summary>
internal sealed class ActivateRecurringPlanTool : RecurringPlanCommandToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "activateRecurringPlan";

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Starts a draft recurring invoice plan: from its next run date, each run makes, issues, e-mails or charges an invoice as the plan says, with nobody asked again.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => PlanOnlySchema;

    /// <inheritdoc/>
    protected override Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
        => RunPlanCommandAsync(arguments, services, caller, "Nothing was started", (plans, id) => plans.ActivateAsync(id, cancellationToken),
            result => result.Plan.NextRunDate is { } next
                ? $"Plan '{result.Plan.Name}' was started: on {Date(next)} it {DescribeRun(result.Plan.Mode)}."
                : $"Plan '{result.Plan.Name}' was started.",
            cancellationToken);
}

/// <summary>
/// Ends a plan for good, as the Cancel button of a plan's page (<see cref="IRecurringPlanService.CancelAsync"/>), with
/// <c>ManageRecurringInvoices</c>. It can't be undone, so it asks for approval.
/// </summary>
internal sealed class CancelRecurringPlanTool : RecurringPlanCommandToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "cancelRecurringPlan";

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Ends a recurring invoice plan for good: it makes no more invoices and can't be started again. Invoices it made are kept.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => PlanOnlySchema;

    /// <inheritdoc/>
    protected override Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
        => RunPlanCommandAsync(arguments, services, caller, "Nothing was canceled", (plans, id) => plans.CancelAsync(id, cancellationToken),
            result => $"Plan '{result.Plan.Name}' was canceled; it makes no more invoices.",
            cancellationToken);
}

/// <summary>
/// Makes the invoices of a plan's runs due today, now, as the Run now button of a plan's page
/// (<see cref="IRecurringPlanService.RunAsync"/>), with <c>ManageRecurringInvoices</c>. It asks for approval: each run
/// issues, e-mails or charges as the plan says.
/// </summary>
internal sealed class RunRecurringPlanNowTool : RecurringPlanCommandToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "runRecurringPlanNow";

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Makes the invoices of a recurring plan's runs that are due today, now, instead of waiting for the recurring task; each issues, e-mails or charges as the plan says.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => PlanOnlySchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var today = await TodayAsync(services);

        return await RunPlanCommandAsync(arguments, services, caller, "Nothing was run", (plans, id) => plans.RunAsync(id, today, cancellationToken),
            result => result.Invoices.Count == 0 ? "No run was due today, so no invoice was made." : $"{result.Invoices.Count} invoice(s) were made.",
            cancellationToken);
    }
}

/// <summary>
/// Deletes a draft plan, as the Delete button of a draft plan's page (<see cref="RecurringPlanDraftEditor.CanDelete"/>: a
/// plan that ran is canceled instead), with <c>ManageRecurringInvoices</c>. It can't be undone, so it asks for approval.
/// </summary>
internal sealed class DeleteRecurringPlanTool : RecurringPlanCommandToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "deleteRecurringPlan";

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Deletes a draft recurring invoice plan. A plan that was started is canceled instead (cancelRecurringPlan).";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => PlanOnlySchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        if (!await IsAuthorizedAsync(services, caller, InvoicingPermissions.ManageRecurringInvoices))
        {
            return NotAllowedMessage;
        }

        var plans = services.GetRequiredService<IRecurringPlanManager>();
        var planId = Read(arguments, "plan");

        if (planId is null || await plans.FindByIdAsync(planId, cancellationToken) is not { } plan)
        {
            return "Nothing was deleted: no recurring plan has that id. Find it with listRecords and the kind recurringInvoicePlan.";
        }

        if (!RecurringPlanDraftEditor.CanDelete(plan))
        {
            return "Nothing was deleted: only a draft plan can be deleted. Cancel it with cancelRecurringPlan instead.";
        }

        if (await WriteEarlierWorkAsync(services, cancellationToken) is { } earlier)
        {
            return earlier;
        }

        await plans.DeleteAsync(plan, cancellationToken);

        return Json(new { deleted = true, id = plan.ItemId, name = plan.Name, message = "The draft plan was deleted." });
    }
}
