using System.Globalization;
using System.Text.Json;
using CrestApps.Core;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Currencies;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// Asks the billing itself what an agreement comes to: its reader gives the charges, and its invoice builder and the
/// invoices' calculator give the lines and taxes, on the invoices the charges will be on.
/// </summary>
internal sealed class AgreementBillingForecaster : IAgreementBillingForecaster
{
    private static readonly JsonSerializerOptions _json = new();

    private readonly AgreementBillingReader _reader;
    private readonly AgreementProductTax _tax;
    private readonly IDocumentCalculator _calculator;
    private readonly IEnumerable<IAdditionQuantitySource> _sources;
    private readonly ISiteService _siteService;
    private readonly IServiceProvider _services;
    private readonly IStringLocalizer S;

    public AgreementBillingForecaster(
        AgreementBillingReader reader,
        AgreementProductTax tax,
        IDocumentCalculator calculator,
        IEnumerable<IAdditionQuantitySource> sources,
        ISiteService siteService,
        IServiceProvider services,
        IStringLocalizer<AgreementBillingForecaster> stringLocalizer)
    {
        _reader = reader;
        _tax = tax;
        _calculator = calculator;
        _sources = sources;
        _siteService = siteService;
        _services = services;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task<AgreementBillingForecast> ForecastAsync(Agreement agreement, DateOnly until, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(agreement);

        var forecast = new AgreementBillingForecast();
        var asked = JsonSerializer.Deserialize<Agreement>(JsonSerializer.Serialize(agreement, _json), _json);

        if (AgreementBillingWork.CurrencyOf(asked) is not { } currency)
        {
            forecast.Problems.Add(S["The agreement has no currency, so it can't be billed."]);

            return forecast;
        }

        asked.Status = AgreementStatus.Active;

        var today = await AgreementBillingWork.TodayAsync(_services);

        foreach (var addition in asked.Additions ?? [])
        {
            if (await AgreementAdditionCalculator.ReadQuantityAsync(asked, addition, today, _sources, cancellationToken) is not { } quantity)
            {
                forecast.Problems.Add(S["The quantity of '{0}' couldn't be read, so what it comes to can't be shown.", addition.Description]);

                continue;
            }

            addition.Quantity = quantity;
            addition.QuantitySource = null;
        }

        if (forecast.Problems.Count > 0)
        {
            return forecast;
        }

        var billing = asked.TryGet<AgreementBillingTerms>(out var terms) ? terms : new AgreementBillingTerms();
        var record = new AgreementBillingRecord { ItemId = asked.ItemId, AccountId = asked.AccountId, Currency = currency, BillFrom = billing.BillFrom ?? asked.StartDate };
        var due = await _reader.ReadAsync(asked, record, until, cancellationToken);

        foreach (var problem in due.Problems)
        {
            forecast.Problems.Add(problem);
        }

        var invoices = new Invoices(asked, currency, await _siteService.GetSettingsAsync<InvoicingSettings>(), today);
        await DocumentPartyDetails.FillAsync(_services, invoices.BillTo, cancellationToken);

        // Each plan makes an invoice of its own on its run day. What is due on another day, such as the part of a period an
        // agreement starts in, is billed on one invoice.
        foreach (var group in due.Items
            .Where(item => item.Charge.Kind == AgreementBillingChargeKind.RecurringLine)
            .GroupBy(item => (item.Charge.DueDate, PlanKey: AgreementBillingCalculator.RunDayOnOrAfter(item.Terms.Frequency, item.Terms.Timing, item.Charge.DueDate) == item.Charge.DueDate ? item.PlanKey : null))
            .OrderBy(group => group.Key.DueDate))
        {
            var items = group.ToList();

            if (await CalculateAsync(invoices, items, cancellationToken) is not { } lines)
            {
                forecast.Problems.Add(S["What is due on {0:d} comes to less than nothing, so it can't be invoiced.", group.Key.DueDate.ToDateTime(TimeOnly.MinValue)]);

                continue;
            }

            for (var i = 0; i < items.Count; i++)
            {
                var (charge, frequency) = (items[i].Charge, items[i].Terms.Frequency);
                var period = AgreementAdditionCalculator.PeriodOf(frequency, charge.ServiceStart.Value);

                forecast.Charges.Add(new AgreementBillingForecastCharge(
                    items[i].Terms.Id,
                    frequency,
                    charge.ServiceStart.Value,
                    charge.ServiceEnd.Value,
                    charge.DueDate,
                    (charge.ServiceStart.Value, charge.ServiceEnd.Value) != period,
                    lines[i].Net,
                    lines[i].TaxAmount,
                    lines[i].Total));
            }
        }

        foreach (var plan in (asked.Additions ?? []).GroupBy(AgreementBillingCalculator.PlanKeyOf, StringComparer.Ordinal))
        {
            var items = plan.Select(addition => new AgreementBillingItem(
                new AgreementBillingCharge
                {
                    Key = addition.Id,
                    Kind = AgreementBillingChargeKind.RecurringLine,
                    Description = addition.Description,
                    Quantity = addition.Quantity,
                    Amount = CurrencyScale.Round(addition.Quantity * addition.UnitPrice, currency),
                },
                plan.Key,
                addition.ProductId,
                addition.UnitPrice,
                null,
                null) { Terms = addition }).ToList();
            var lines = await CalculateAsync(invoices, items, cancellationToken, isPeriodAlone: true);

            for (var i = 0; i < items.Count; i++)
            {
                lines[i].Quantity = items[i].Terms.Quantity;
                forecast.WholePeriods[items[i].Terms.Id] = lines[i];
            }
        }

        return forecast;
    }

    /// <inheritdoc/>
    public async Task<AgreementBillingPreview> PreviewAsync(string agreementId, DateOnly until, CancellationToken cancellationToken = default)
    {
        AgreementBillingPreview preview = null;

        await _services.GetRequiredService<AgreementBillingWork>().RunAsync(async services =>
            preview = await services.GetRequiredService<AgreementBillingPreviewer>().ReadAsync(services, agreementId, until, cancellationToken));

        return preview;
    }

    // The lines of an invoice of these items with their amounts and taxes, or null when it would ask for less than nothing.
    // Periods that bill the same come to the same.
    private async Task<IReadOnlyList<DocumentLine>> CalculateAsync(Invoices invoices, List<AgreementBillingItem> items, CancellationToken cancellationToken, bool isPeriodAlone = false)
    {
        var shape = string.Join('\n', items.Select(item => string.Create(CultureInfo.InvariantCulture, $"{item.Terms.Id}|{item.Charge.Quantity}|{item.UnitPrice}|{item.Charge.Amount}")));

        if (invoices.Known.TryGetValue(shape, out var known))
        {
            return known;
        }

        var invoice = new Invoice { ItemId = IdGenerator.GenerateId(), BillTo = invoices.BillTo, Currency = invoices.Currency, PricesIncludeTax = invoices.Settings.PricesIncludeTax };

        if (isPeriodAlone)
        {
            AgreementInvoiceBuilder.WriteLines(invoice, invoices.Agreement, items);
        }
        else if (!AgreementInvoiceBuilder.AddLines(invoice, invoices.Agreement, items))
        {
            return null;
        }

        await _tax.ApplyAsync(invoice.Lines, cancellationToken);
        await InvoiceCalculation.ApplyAsync(_calculator, invoice, invoices.Settings, invoices.Today, cancellationToken);

        return invoices.Known[shape] = [.. invoice.Lines];
    }

    private sealed class Invoices
    {
        public Invoices(Agreement agreement, string currency, InvoicingSettings settings, DateOnly today)
        {
            Agreement = agreement;
            Currency = currency;
            Settings = settings;
            Today = today;
            BillTo = new DocumentParty { Party = AgreementInvoiceBuilder.PayerOf(agreement) };
        }

        public Agreement Agreement { get; }

        public string Currency { get; }

        public InvoicingSettings Settings { get; }

        public DateOnly Today { get; }

        public DocumentParty BillTo { get; }

        public Dictionary<string, IReadOnlyList<DocumentLine>> Known { get; } = new(StringComparer.Ordinal);
    }
}
