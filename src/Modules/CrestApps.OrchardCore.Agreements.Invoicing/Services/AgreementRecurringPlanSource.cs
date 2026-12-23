using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// Writes the lines of each run of an agreement's recurring plans, whoever runs it: the recurring lines of the plan's
/// frequency and timing that are due and not billed yet. The run is written down with its invoice, in one transaction.
/// </summary>
internal sealed class AgreementRecurringPlanSource : IRecurringPlanSource
{
    private readonly IAgreementManager _agreements;
    private readonly AgreementBillingStore _records;
    private readonly AgreementBillingReader _reader;
    private readonly AgreementProductTax _tax;
    private readonly ISiteService _siteService;
    private readonly IClock _clock;
    private readonly IStringLocalizer S;

    private (string InvoiceId, AgreementBillingRecord Record, List<AgreementBillingCharge> Charges) _prepared;

    public AgreementRecurringPlanSource(
        IAgreementManager agreements,
        AgreementBillingStore records,
        AgreementBillingReader reader,
        AgreementProductTax tax,
        ISiteService siteService,
        IClock clock,
        IStringLocalizer<AgreementRecurringPlanSource> stringLocalizer)
    {
        _agreements = agreements;
        _records = records;
        _reader = reader;
        _tax = tax;
        _siteService = siteService;
        _clock = clock;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public string Name => AgreementInvoicingConstants.PlanSource;

    /// <inheritdoc/>
    public async Task PrepareAsync(RecurringPlanRunContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        _prepared = default;

        if (string.IsNullOrEmpty(context.Plan.SourceId)
            || await _agreements.FindByIdAsync(context.Plan.SourceId, cancellationToken) is not { } agreement
            || await _records.FindByIdAsync(agreement.ItemId, cancellationToken) is not { } record)
        {
            context.Failure = S["The agreement this plan bills doesn't exist any more."];

            return;
        }

        // A plan the agreement let go of, such as one that was replaced, bills nothing.
        if (record.Plans.FirstOrDefault(pair => pair.Value == context.Plan.ItemId).Key is not { } planKey)
        {
            return;
        }

        var today = await SiteDates.GetTodayAsync(_siteService, _clock);
        var due = await _reader.ReadAsync(agreement, record, context.Occurrence > today ? context.Occurrence : today, cancellationToken);
        var items = due.Items.Where(item => item.PlanKey == planKey).ToList();

        if (!AgreementInvoiceBuilder.AddLines(context.Invoice, agreement, items))
        {
            if (items.Count == 0 && due.Problems.Count > 0)
            {
                context.Failure = string.Join(" ", due.Problems);
            }

            return;
        }

        await _tax.ApplyAsync(context.Invoice.Lines, cancellationToken);

        // As the agreement says now, not as the plan did when it was last brought up to date: collected by hand is never
        // charged.
        context.Invoice.AutoCharge = AgreementBillingReader.CollectionModeOf(agreement, record) == AgreementCollectionMode.AutoPay;
        context.Invoice.BillTo.Party = AgreementInvoiceBuilder.PayerOf(agreement);
        context.Invoice.Currency = record.Currency;
        context.Invoice.ServiceStart = items.Min(item => item.Charge.ServiceStart);
        context.Invoice.ServiceEnd = items.Max(item => item.Charge.ServiceEnd);
        _prepared = (context.Invoice.ItemId, record, [.. items.Select(item => item.Charge)]);
    }

    /// <inheritdoc/>
    public async Task InvoicingAsync(RecurringPlanRunContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (_prepared.Record is null || _prepared.InvoiceId != context.Invoice.ItemId)
        {
            throw new InvalidOperationException("The run was not prepared.");
        }

        AgreementInvoiceBuilder.Record(_prepared.Record, context.Invoice, _prepared.Charges, _clock.UtcNow);
        await _records.UpdateAsync(_prepared.Record, cancellationToken);
        _prepared = default;
    }
}
