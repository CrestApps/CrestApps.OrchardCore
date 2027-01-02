using System.Text.Json;
using CrestApps.Core;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// Works out what the billing of a saved agreement comes to next, on the invoices its plans and its billing make: what the
/// reader finds due, less what is written down as billed. It saves nothing.
/// </summary>
internal sealed class AgreementBillingPreviewer
{
    private readonly IAgreementManager _agreements;
    private readonly AgreementBillingStore _records;
    private readonly AgreementBillingReader _reader;
    private readonly AgreementProductTax _tax;
    private readonly IDocumentCalculator _calculator;
    private readonly ISiteService _siteService;
    private readonly IClock _clock;
    private readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgreementBillingPreviewer"/> class.
    /// </summary>
    /// <param name="agreements">The agreements.</param>
    /// <param name="records">What was billed of them.</param>
    /// <param name="reader">Finds what is due.</param>
    /// <param name="tax">Writes the taxes of the products on the lines.</param>
    /// <param name="calculator">Works out the invoices.</param>
    /// <param name="siteService">The site's settings.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AgreementBillingPreviewer(
        IAgreementManager agreements,
        AgreementBillingStore records,
        AgreementBillingReader reader,
        AgreementProductTax tax,
        IDocumentCalculator calculator,
        ISiteService siteService,
        IClock clock,
        IStringLocalizer<AgreementBillingPreviewer> stringLocalizer)
    {
        _agreements = agreements;
        _records = records;
        _reader = reader;
        _tax = tax;
        _calculator = calculator;
        _siteService = siteService;
        _clock = clock;
        S = stringLocalizer;
    }

    /// <summary>
    /// Works out what an agreement will be invoiced for until a day.
    /// </summary>
    /// <param name="services">The services of the unit of work, which fill in who is billed.</param>
    /// <param name="agreementId">The agreement.</param>
    /// <param name="until">The last day to look at.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What is to come, or <see langword="null"/> when the agreement doesn't exist.</returns>
    public async Task<AgreementBillingPreview> ReadAsync(IServiceProvider services, string agreementId, DateOnly until, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(agreementId) || await _agreements.FindByIdAsync(agreementId, cancellationToken) is not { } agreement)
        {
            return null;
        }

        var preview = new AgreementBillingPreview
        {
            AgreementId = agreement.ItemId,
            Number = agreement.Number,
            Name = agreement.Name,
            Status = agreement.Status,
            BillTo = AgreementInvoiceBuilder.PayerOf(agreement),
            Currency = AgreementBillingWork.CurrencyOf(agreement),
        };
        var today = await AgreementBillingWork.TodayAsync(services);

        if (await FindRecordAsync(services, agreement, today, preview, cancellationToken) is not { } record)
        {
            return preview;
        }

        AgreementBillingReader.FollowTerms(agreement, record);
        preview.Currency = record.Currency ?? preview.Currency;
        preview.BillFrom = record.BillFrom;
        preview.CollectionMode = AgreementBillingReader.CollectionModeOf(agreement, record);

        foreach (var invoice in record.Invoices.Where(invoice => invoice is { IsVoid: true, IsReleased: false }))
        {
            preview.Voided.Add(invoice);
        }

        var settings = await _siteService.GetSettingsAsync<InvoicingSettings>();
        var billTo = new DocumentParty { Party = preview.BillTo };
        await DocumentPartyDetails.FillAsync(services, billTo, cancellationToken);

        preview.SendsInvoices = preview.CollectionMode != AgreementCollectionMode.AutoPay && (await AgreementBillingWork.SettingsAsync(services)).SendInvoices;
        preview.Email = billTo.Contact?.Email;

        foreach (var address in billTo.CopyTo)
        {
            preview.CopyTo.Add(address);
        }

        await AddDraftsAsync(services, preview, agreement, record, settings, cancellationToken);

        if (agreement.Status != AgreementStatus.Active && !AgreementBillingReader.HasEnded(agreement))
        {
            preview.Problems.Add(S["The agreement is suspended, so nothing of it is billed until it is resumed."]);

            return preview;
        }

        // What can be billed now is, whatever day is asked about: first today's billing, written on the copy of the record as
        // it would be on the record, then what falls due after it.
        var work = new Work(preview, agreement, record, billTo, settings, today);
        var due = await _reader.ReadAsync(agreement, record, today, cancellationToken);

        AddProblems(preview, due);
        await AddDueAsync(services, work, due, cancellationToken);

        // What its last billing ran into, such as an invoice that couldn't be made, when reading it again doesn't say so.
        if (due.Problems.Count == 0 && due.Items.Count > 0 && !string.IsNullOrEmpty(record.Problem))
        {
            preview.Problems.Add(record.Problem);
        }

        if (until > today)
        {
            due = await _reader.ReadAsync(agreement, record, until, cancellationToken);

            AddProblems(preview, due);
            await AddLaterAsync(work, due.Items, cancellationToken);
        }

        foreach (var skipped in due.Skipped)
        {
            preview.Skipped.Add(skipped);
        }

        foreach (var credit in due.Credits)
        {
            preview.Credits.Add(new AgreementBillingPreviewCredit(credit.Description, credit.Amount));
        }

        return preview;
    }

    private static void AddProblems(AgreementBillingPreview preview, AgreementBillingDue due)
    {
        foreach (var problem in due.Problems.Where(problem => !preview.Problems.Contains(problem)))
        {
            preview.Problems.Add(problem);
        }
    }

    // The invoices that were made and not issued, such as those a stop left behind: the next billing issues them.
    private static async Task AddDraftsAsync(IServiceProvider services, AgreementBillingPreview preview, Agreement agreement, AgreementBillingRecord record, InvoicingSettings settings, CancellationToken cancellationToken)
    {
        var invoices = services.GetRequiredService<IInvoiceManager>();

        foreach (var entry in record.Invoices.Where(invoice => !invoice.IsHandled))
        {
            if (await invoices.FindByIdAsync(entry.InvoiceId, cancellationToken) is { Status: InvoiceStatus.Draft } invoice)
            {
                preview.Drafts.Add(new AgreementBillingPreviewDraft(
                    invoice.ItemId,
                    invoice.Totals?.Total ?? 0m,
                    preview.CollectionMode == AgreementCollectionMode.AutoPay && !entry.AwaitsCredit && !AgreementInvoiceBuilder.BillsSomeoneElse(invoice, agreement),
                    InvoiceApprovalRules.Requires(invoice, settings)));
            }
        }
    }

    // What was billed of the agreement, as a copy, because putting a charge on an invoice writes on it. One that wasn't
    // billed yet starts as its billing would.
    private async Task<AgreementBillingRecord> FindRecordAsync(IServiceProvider services, Agreement agreement, DateOnly today, AgreementBillingPreview preview, CancellationToken cancellationToken)
    {
        if (await _records.FindByIdAsync(agreement.ItemId, cancellationToken) is { } stored)
        {
            return JsonSerializer.Deserialize<AgreementBillingRecord>(JsonSerializer.Serialize(stored));
        }

        if (agreement.Status != AgreementStatus.Active)
        {
            preview.Problems.Add(AgreementBillingReader.HasEnded(agreement)
                ? S["The agreement ended before its billing started, so nothing of it is billed."]
                : S["Only an active agreement is billed. Activate it first."]);

            return null;
        }

        if (string.IsNullOrEmpty(agreement.AccountId))
        {
            preview.Problems.Add(S["The agreement has no account to bill."]);

            return null;
        }

        var parent = string.IsNullOrEmpty(agreement.ParentAgreementId) ? null : await _records.FindByIdAsync(agreement.ParentAgreementId, cancellationToken);

        if (parent is null && AgreementBillingService.WasJustChanged(agreement, _clock.UtcNow))
        {
            preview.Problems.Add(S["The agreement was activated or changed less than an hour ago and its billing hasn't started yet. Try again once the hour has passed."]);

            return null;
        }

        return AgreementBillingReader.Open(agreement, parent, null, await AgreementBillingWork.SettingsAsync(services), today, _clock.UtcNow);
    }

    // Today's billing: each plan with a run due makes an invoice of all its charges that are due, and the rest, such as the
    // part of a period an agreement starts in, an overage or a milestone, is billed together on one.
    private async Task AddDueAsync(IServiceProvider services, Work work, AgreementBillingDue due, CancellationToken cancellationToken)
    {
        foreach (var charge in due.Nothing)
        {
            charge.IsWaived = true;
            work.Record.Charges.Add(charge);
        }

        var rest = due.Items.ToList();

        foreach (var planKey in due.Items.Where(item => item is { PlanKey: not null, Terms: not null }).Select(item => item.PlanKey).Distinct(StringComparer.Ordinal).ToList())
        {
            var items = rest.Where(item => item.PlanKey == planKey).ToList();

            // A plan whose charges come to nothing makes no invoice, and leaves them to the others.
            if (await RunsTodayAsync(services, work, planKey, cancellationToken) && await AddInvoiceAsync(work, work.Today, items, cancellationToken))
            {
                rest.RemoveAll(items.Contains);
            }
        }

        if (rest.Count > 0 && !await AddInvoiceAsync(work, work.Today, rest, cancellationToken))
        {
            AddNothing(work.Preview, work.Today);
        }
    }

    // What falls due after today, each day's as it will be: a plan's on its run day, the rest of a day together.
    private async Task AddLaterAsync(Work work, List<AgreementBillingItem> items, CancellationToken cancellationToken)
    {
        // What came to less than nothing today waits for the next invoice.
        if (items.Where(item => item.Charge.DueDate > work.Today).Select(item => (DateOnly?)item.Charge.DueDate).Min() is not { } next)
        {
            return;
        }

        foreach (var group in items
            .GroupBy(item => (DueDate: item.Charge.DueDate > work.Today ? item.Charge.DueDate : next, PlanKey: IsOnRunDay(item) ? item.PlanKey : null))
            .OrderBy(group => group.Key.DueDate))
        {
            if (!await AddInvoiceAsync(work, group.Key.DueDate, [.. group], cancellationToken))
            {
                AddNothing(work.Preview, group.Key.DueDate);
            }
        }
    }

    private void AddNothing(AgreementBillingPreview preview, DateOnly day)
        => preview.Problems.Add(S["What is due on {0:d} comes to nothing or less, so it waits for a later invoice.", day.ToDateTime(TimeOnly.MinValue)]);

    private async Task<bool> AddInvoiceAsync(Work work, DateOnly day, List<AgreementBillingItem> items, CancellationToken cancellationToken)
    {
        var invoice = new Invoice { ItemId = IdGenerator.GenerateId(), BillTo = work.BillTo, Currency = work.Preview.Currency, PricesIncludeTax = work.Settings.PricesIncludeTax };

        if (!AgreementInvoiceBuilder.AddLines(invoice, work.Agreement, items))
        {
            return false;
        }

        await _tax.ApplyAsync(invoice.Lines, cancellationToken);
        await InvoiceCalculation.ApplyAsync(_calculator, invoice, work.Settings, work.Today, cancellationToken);
        AgreementInvoiceBuilder.Record(work.Record, invoice, items.Select(item => item.Charge), _clock.UtcNow);

        work.Preview.Invoices.Add(new AgreementBillingPreviewInvoice(
            day,
            InvoiceApprovalRules.Requires(invoice, work.Settings),
            [.. items.Zip(invoice.Lines, (item, line) => new AgreementBillingPreviewLine(
                item.Charge.Kind,
                item.Charge.Description,
                item.Charge.Quantity,
                item.Unit,
                item.Charge.ServiceStart,
                item.Charge.ServiceEnd,
                item.Charge.DueDate,
                line.Net,
                line.TaxAmount,
                line.Total))]));

        return true;
    }

    // Whether the plan of some of the agreement's lines makes an invoice today, as AgreementBillingPlans would leave it: one
    // that is gone or done is made anew, and one that waits is started or resumed.
    private static async Task<bool> RunsTodayAsync(IServiceProvider services, Work work, string planKey, CancellationToken cancellationToken)
    {
        var (agreement, record, today) = (work.Agreement, work.Record, work.Today);
        var lines = (agreement.Additions ?? []).Where(addition => !(addition.End < today) && AgreementBillingCalculator.PlanKeyOf(addition) == planKey).ToList();

        if (agreement.Status != AgreementStatus.Active || lines.Count == 0)
        {
            return false;
        }

        var plan = record.Plans.TryGetValue(planKey, out var planId)
            ? await services.GetRequiredService<IRecurringPlanManager>().FindByIdAsync(planId, cancellationToken)
            : null;

        switch (plan?.Status)
        {
            case RecurringPlanStatus.Active:
                return plan.NextRunDate <= today;
            case RecurringPlanStatus.Draft:
                return DefaultRecurringPlanService.NextOnOrAfter(plan, plan.StartDate) <= today;
            case RecurringPlanStatus.Paused:
                return (plan.NextRunDate >= today ? plan.NextRunDate : DefaultRecurringPlanService.NextOnOrAfter(plan, today)) == today;
        }

        var ran = plan?.Runs is { Count: > 0 } runs ? runs.Max(run => run.Occurrence).AddDays(1) : DateOnly.MinValue;
        var from = AgreementBillingPlans.Latest(today, agreement.StartDate, record.BillFrom, ran, lines.Min(addition => addition.Start ?? agreement.StartDate));

        return AgreementBillingCalculator.RunDayOnOrAfter(lines[0].Frequency, lines[0].Timing, from) == today && !(AgreementPeriods.LastDayOf(agreement) < today);
    }

    private static bool IsOnRunDay(AgreementBillingItem item)
        => item is { PlanKey: not null, Terms: not null } &&
            AgreementBillingCalculator.RunDayOnOrAfter(item.Terms.Frequency, item.Terms.Timing, item.Charge.DueDate) == item.Charge.DueDate;

    // The record is a copy, on which what is shown is written down as billed.
    private sealed record Work(AgreementBillingPreview Preview, Agreement Agreement, AgreementBillingRecord Record, DocumentParty BillTo, InvoicingSettings Settings, DateOnly Today);
}
