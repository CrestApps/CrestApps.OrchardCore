using System.Text.Json;
using CrestApps.Core;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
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

        preview.Currency = record.Currency ?? preview.Currency;
        preview.BillFrom = record.BillFrom;
        preview.CollectionMode = AgreementBillingReader.CollectionModeOf(agreement, record);

        foreach (var invoice in record.Invoices.Where(invoice => invoice is { IsVoid: true, IsReleased: false }))
        {
            preview.Voided.Add(invoice);
        }

        if (agreement.Status != AgreementStatus.Active && !AgreementBillingReader.HasEnded(agreement))
        {
            preview.Problems.Add(S["The agreement is suspended, so nothing of it is billed until it is resumed."]);

            return preview;
        }

        var due = await _reader.ReadAsync(agreement, record, until, cancellationToken);

        foreach (var problem in due.Problems)
        {
            preview.Problems.Add(problem);
        }

        foreach (var skipped in due.Skipped)
        {
            preview.Skipped.Add(skipped);
        }

        foreach (var credit in due.Credits)
        {
            preview.Credits.Add(new AgreementBillingPreviewCredit(credit.Description, credit.Amount));
        }

        // What its last billing ran into, such as an invoice that couldn't be made, when reading it again doesn't say so.
        if (due.Problems.Count == 0 && due.Items.Count > 0 && !string.IsNullOrEmpty(record.Problem))
        {
            preview.Problems.Add(record.Problem);
        }

        await AddInvoicesAsync(services, preview, agreement, due.Items, today, cancellationToken);

        return preview;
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

        return AgreementBillingReader.Open(agreement, parent, null, await AgreementBillingWork.SettingsAsync(services), today, _clock.UtcNow);
    }

    // Each plan makes an invoice of its own on its run day, which takes what was due before too. What falls due on another
    // day, such as the part of a period an agreement starts in, an overage or a milestone, is billed on one invoice.
    private async Task AddInvoicesAsync(IServiceProvider services, AgreementBillingPreview preview, Agreement agreement, List<AgreementBillingItem> items, DateOnly today, CancellationToken cancellationToken)
    {
        if (items.Count == 0)
        {
            return;
        }

        var settings = await _siteService.GetSettingsAsync<InvoicingSettings>();
        var billTo = new DocumentParty { Party = preview.BillTo };
        await DocumentPartyDetails.FillAsync(services, billTo, cancellationToken);

        var runs = items.Where(IsOnRunDay).Select(item => (MadeOn(item), item.PlanKey)).ToHashSet();

        foreach (var group in items
            .GroupBy(item => (DueDate: MadeOn(item), PlanKey: runs.Contains((MadeOn(item), item.PlanKey)) ? item.PlanKey : null))
            .OrderBy(group => group.Key.DueDate))
        {
            var billed = group.ToList();
            var invoice = new Invoice { ItemId = IdGenerator.GenerateId(), BillTo = billTo, Currency = preview.Currency, PricesIncludeTax = settings.PricesIncludeTax };

            if (!AgreementInvoiceBuilder.AddLines(invoice, agreement, billed))
            {
                preview.Problems.Add(S["What is due on {0:d} comes to nothing or less, so it waits for a later invoice.", group.Key.DueDate.ToDateTime(TimeOnly.MinValue)]);

                continue;
            }

            await _tax.ApplyAsync(invoice.Lines, cancellationToken);
            await InvoiceCalculation.ApplyAsync(_calculator, invoice, settings, today, cancellationToken);

            preview.Invoices.Add(new AgreementBillingPreviewInvoice(
                group.Key.DueDate,
                InvoiceApprovalRules.Requires(invoice, settings),
                [.. billed.Zip(invoice.Lines, (item, line) => new AgreementBillingPreviewLine(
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
        }

        DateOnly MadeOn(AgreementBillingItem item)
            => item.Charge.DueDate > today ? item.Charge.DueDate : today;
    }

    private static bool IsOnRunDay(AgreementBillingItem item)
        => item is { PlanKey: not null, Terms: not null } &&
            AgreementBillingCalculator.RunDayOnOrAfter(item.Terms.Frequency, item.Terms.Timing, item.Charge.DueDate) == item.Charge.DueDate;
}
