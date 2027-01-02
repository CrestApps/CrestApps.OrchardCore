using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Invoicing.ViewModels;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Invoicing.AI;

/// <summary>
/// Adds a draft recurring invoice plan or changes one, through the form of the plan's page
/// (<see cref="RecurringPlanDraftEditor"/>): only what the call gives changes, and what it can't show, such as the usage
/// the plan bills, is kept. A plan that follows another record, and one that ended, is refused.
/// </summary>
internal sealed class SaveRecurringInvoicePlanTool : RecurringPlanCommandToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "saveRecurringInvoicePlan";

    private const int MaxLines = 100;

    private static readonly string[] _frequencies = ["Weekly", "Monthly", "Yearly"];

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "planId": { "type": "string", "description": "The plan to change, by its id from listRecords with kind recurringInvoicePlan. Left out, a new draft plan is added." },
            "name": { "type": "string", "description": "The plan's name. A new plan needs one." },
            "customer": { "type": "string", "description": "Who it bills, as a party such as Account:7 or User:42, from findParty." },
            "customerName": { "type": "string", "description": "The name printed on the invoices, when it isn't the customer's own." },
            "customerEmail": { "type": "string", "description": "The address the invoices are e-mailed to, when it isn't the customer's own." },
            "currency": { "type": "string", "description": "A three-letter currency code, such as USD; the store's own for a new plan when left out." },
            "frequency": { "type": "string", "enum": ["weekly", "monthly", "yearly"], "description": "How often it runs, counted from the start date." },
            "interval": { "type": "integer", "description": "Every how many weeks, months or years, from 1 to 99. 3 with monthly is every quarter." },
            "rule": { "type": "string", "description": "Instead of frequency and interval, for another schedule: an iCalendar recurrence rule, such as FREQ=MONTHLY;BYMONTHDAY=1,15." },
            "startDate": { "type": "string", "description": "The first day it may run, as yyyy-MM-dd; today for a new plan when left out." },
            "endDate": { "type": ["string", "null"], "description": "The last day it may run, as yyyy-MM-dd; null for no end." },
            "maxRuns": { "type": ["integer", "null"], "description": "How many invoices it makes at most; null for no limit." },
            "mode": { "type": "string", "enum": ["draft", "issue", "issueAndSend", "issueAndCharge"], "description": "What each run does: a draft invoice, an issued one, issued and e-mailed, or issued and charged to the customer's saved payment method. A new plan makes drafts when left out." },
            "priceIncreasePercent": { "type": ["number", "null"], "description": "The percent the prices go up by every priceIncreaseEveryRuns runs; null for none." },
            "priceIncreaseEveryRuns": { "type": ["integer", "null"], "description": "Every how many runs the prices go up." },
            "billUnbilledCharges": { "type": "boolean", "description": "Whether each run also bills the customer's unbilled charges." },
            "paymentTermId": { "type": ["string", "null"], "description": "The payment term of the invoices, by its name, such as Net 30, or its id." },
            "reference": { "type": ["string", "null"], "description": "A reference printed on the invoices." },
            "purchaseOrderNumber": { "type": ["string", "null"], "description": "The customer's purchase order number." },
            "notes": { "type": ["string", "null"], "description": "Notes printed on the invoices." },
            "lines": {
              "type": "array",
              "description": "Every line each invoice is to bill, replacing the plan's lines; a line with a saved line's id starts from that line. Left out, the lines stay.",
              "items": {
                "type": "object",
                "properties": {
                  "id": { "type": "string", "description": "The id of a saved line to keep, from getRecord." },
                  "description": { "type": "string", "description": "What is billed." },
                  "quantity": { "type": "number", "description": "How many; 1 for a new line when left out." },
                  "unitPrice": { "type": "number", "description": "The price of one." }
                },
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
    public override string Description => "Adds a recurring invoice plan as a draft, or changes one: who it bills, its lines, its schedule, what each run does, price increases and whether it bills unbilled charges. Only what you give changes. A new plan bills nothing until activateRecurringPlan starts it. A running plan is paused first, changed, and resumed.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var plans = services.GetRequiredService<IRecurringPlanManager>();
        var planId = Read(arguments, "planId");
        var plan = planId is null
            ? await plans.NewAsync(cancellationToken: cancellationToken)
            : await plans.FindByIdAsync(planId, cancellationToken);

        if (RefuseChange(services, plan) is { } refused)
        {
            return $"Nothing was saved: {refused}";
        }

        var settings = await services.GetRequiredService<ISiteService>().GetSettingsAsync<InvoicingSettings>();
        var model = RecurringPlanDraftEditor.Build(plan);

        if (planId is null)
        {
            // What the New plan page opens with.
            model.Currency = settings.DefaultCurrency;
            model.PricesIncludeTax = settings.PricesIncludeTax;
            model.StartDate = await TodayAsync(services);
        }

        var (billTo, error) = await InvoicingToolDocument.ReadCustomerAsync(arguments, services, plan.BillTo, cancellationToken);

        if (billTo is not null)
        {
            model.BillTo = billTo.Party.ToString();
            model.ContactName = billTo.Contact.Name;
            model.ContactEmail = billTo.Contact.Email;

            // The order number was the customer's before.
            model.PurchaseOrderNumber = null;
        }

        error ??= ApplyTexts(arguments, model) ?? ApplySchedule(arguments, model) ?? ApplyBilling(arguments, model, plan);

        if (error is null)
        {
            (model.PaymentTermId, error) = await InvoicingToolDocument.ReadPaymentTermAsync(arguments, services, model.PaymentTermId, cancellationToken);
        }

        if (error is not null)
        {
            return $"Nothing was saved: {error}";
        }

        if (await WriteEarlierWorkAsync(services, cancellationToken) is { } earlier)
        {
            return earlier;
        }

        plan.BillTo = billTo ?? plan.BillTo;
        RecurringPlanDraftEditor.Apply(model, plan);

        await InvoiceCalculation.ApplyAsync(services.GetRequiredService<IDocumentCalculator>(), plan, settings, issueDate: null, cancellationToken);

        var validation = await plans.ValidateAsync(plan, cancellationToken);

        if (!validation.Succeeded)
        {
            if (planId is not null)
            {
                InvoicingToolDocument.Forget(services, plan);
            }

            return $"Nothing was saved: {string.Join(" ", validation.Errors.Select(problem => problem.ErrorMessage))}";
        }

        if (planId is null)
        {
            await plans.CreateAsync(plan, cancellationToken);
        }
        else
        {
            await plans.UpdateAsync(plan, cancellationToken: cancellationToken);
        }

        return await SaveAsync(services, cancellationToken)
            ? Describe(services, plan, billTo is not null && planId is not null)
            : "Nothing was saved: the plan changed at the same moment. Read it again in your next message.";
    }

    private static string RefuseChange(IServiceProvider services, RecurringPlan plan)
    {
        if (plan is null)
        {
            return PlanNotFound;
        }

        if (IsManagedElsewhere(services, plan))
        {
            return ManagedElsewhere;
        }

        // What a running plan charges, and whom, is agreed to when it is started or resumed.
        if (plan.Status == RecurringPlanStatus.Active)
        {
            return "the plan is running. Pause it with pauseOrResumeRecurringPlan, change it, then preview and resume it. Pausing skips a run that is due and wasn't made yet, so run that first with runRecurringPlanNow.";
        }

        return plan.Status is RecurringPlanStatus.Completed or RecurringPlanStatus.Canceled
            ? $"the plan is {ToCamel(plan.Status.ToString())}, so it can't be changed any more. Add a new plan instead."
            : null;
    }

    private static string ApplyTexts(AIFunctionArguments arguments, RecurringPlanEditViewModel model)
    {
        var error = InvoicingToolDocument.ApplyTexts(
            arguments,
            ("name", value => model.Name = value),
            ("customerName", value => model.ContactName = value),
            ("customerEmail", value => model.ContactEmail = value),
            ("currency", value => model.Currency = value),
            ("reference", value => model.Reference = value),
            ("purchaseOrderNumber", value => model.PurchaseOrderNumber = value),
            ("notes", value => model.Notes = value));

        return error ?? (model.Currency?.Trim().Length != 3 ? "the currency must be a three-letter code, such as USD." : null);
    }

    private static string ApplySchedule(AIFunctionArguments arguments, RecurringPlanEditViewModel model)
    {
        var rule = Read(arguments, "rule");
        var frequency = Read(arguments, "frequency");

        if (rule is not null && frequency is not null)
        {
            return "give either frequency with interval, or rule.";
        }

        if (frequency is not null)
        {
            if (_frequencies.FirstOrDefault(known => string.Equals(known, frequency, StringComparison.OrdinalIgnoreCase)) is not { } known)
            {
                return "frequency is weekly, monthly or yearly. Use rule for another schedule.";
            }

            model.Frequency = known;
            model.Interval = 1;
            model.CustomRule = null;
        }

        model.CustomRule = rule ?? model.CustomRule;

        if (!AIModuleTools.TryReadInt(arguments, "interval", out var interval) || interval is < 1 or > 99)
        {
            return "interval is a whole number from 1 to 99.";
        }

        if (interval is not null && !string.IsNullOrEmpty(model.CustomRule))
        {
            return "interval goes with frequency. This schedule has a rule of its own, so give the whole rule.";
        }

        model.Interval = interval ?? model.Interval;

        if (!TryReadDate(arguments, "startDate", out var start) || !TryReadDate(arguments, "endDate", out var end))
        {
            return "write dates as yyyy-MM-dd.";
        }

        if (!AIModuleTools.TryReadInt(arguments, "maxRuns", out var maxRuns) || maxRuns is < 1)
        {
            return "maxRuns is a whole number of at least 1, or null for no limit.";
        }

        model.StartDate = start ?? model.StartDate;
        model.EndDate = arguments.ContainsKey("endDate") ? end : model.EndDate;
        model.MaxRuns = arguments.ContainsKey("maxRuns") ? maxRuns : model.MaxRuns;

        return null;
    }

    private static string ApplyBilling(AIFunctionArguments arguments, RecurringPlanEditViewModel model, RecurringPlan plan)
    {
        if (Read(arguments, "mode") is { } given)
        {
            var mode = Enum.GetValues<RecurringPlanMode>().Where(known => string.Equals(known.ToString(), given, StringComparison.OrdinalIgnoreCase)).Select(known => (RecurringPlanMode?)known).FirstOrDefault();

            if (mode is null)
            {
                return "mode is draft, issue, issueAndSend or issueAndCharge.";
            }

            model.Mode = mode.Value;
        }

        if (!TryReadDecimal(arguments, "priceIncreasePercent", out var percent) || percent is < 0m)
        {
            return "priceIncreasePercent is a number from 0 to 100, or null for none.";
        }

        if (!AIModuleTools.TryReadInt(arguments, "priceIncreaseEveryRuns", out var every) || every is < 1)
        {
            return "priceIncreaseEveryRuns is a whole number of at least 1.";
        }

        if (!AIModuleTools.TryReadBool(arguments, "billUnbilledCharges", out var unbilled))
        {
            return "billUnbilledCharges is true or false.";
        }

        var (lines, error) = InvoicingToolDocument.ReadLines(arguments, plan.Lines, MaxLines);

        model.PriceIncreasePercent = arguments.ContainsKey("priceIncreasePercent") ? percent : model.PriceIncreasePercent;
        model.PriceIncreaseEveryRuns = arguments.ContainsKey("priceIncreaseEveryRuns") ? every : model.PriceIncreaseEveryRuns;
        model.BillUnbilledCharges = unbilled ?? model.BillUnbilledCharges;
        model.Lines = lines ?? model.Lines;

        return error;
    }

    private static string Describe(IServiceProvider services, RecurringPlan plan, bool otherCustomer)
        => Json(new
        {
            id = plan.ItemId,
            name = plan.Name,
            status = ToCamel(plan.Status.ToString()),
            mode = ToCamel(plan.Mode.ToString()),
            customer = plan.BillTo?.Contact?.Name,
            customerEmail = plan.BillTo?.Contact?.Email,
            currency = plan.Currency,
            totalPerRun = plan.Totals?.Total ?? 0m,
            rule = plan.Rule,
            startDate = Date(plan.StartDate),
            endDate = Date(plan.EndDate),
            maxRuns = plan.MaxRuns,
            nextRunDate = Date(plan.NextRunDate),
            adminUrl = EstimateToolSupport.AdminPath(services, "RecurringPlansAdmin", plan.ItemId),
            check = otherCustomer ? "It bills another customer now. Its reference, notes, payment term and prices were kept unless you gave others, so tell the user to check them." : null,
            message = plan.Status switch
            {
                RecurringPlanStatus.Draft => "The plan was saved as a draft: it bills nothing until activateRecurringPlan starts it.",
                RecurringPlanStatus.Paused => "The plan was saved and is still paused: it bills nothing until pauseOrResumeRecurringPlan resumes it.",
                _ => "The plan was saved, and has no run left within its end, so it is completed.",
            },
        });
}
