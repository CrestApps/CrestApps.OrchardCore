using System.Globalization;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.YesSql.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Invoicing.Core.Services;

// One run of a plan: what it bills, the invoice it makes, and what it would make when nobody runs it yet.
public sealed partial class DefaultRecurringPlanService
{
    /// <inheritdoc/>
    public async Task<IReadOnlyList<RecurringPlanRunPreview>> PreviewRunsAsync(RecurringPlan plan, IReadOnlyList<DateOnly> occurrences, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(occurrences);

        var settings = await _siteService.GetSettingsAsync<InvoicingSettings>();
        var previews = new List<RecurringPlanRunPreview>();
        var taken = new HashSet<string>(StringComparer.Ordinal);
        var hasSource = HasSource(plan);

        foreach (var occurrence in occurrences)
        {
            if (!hasSource)
            {
                previews.Add(new RecurringPlanRunPreview(occurrence, null, false, S["The feature that decides what this plan bills is off, so its runs wait until it is on again."].Value));
            }
            else if (!string.IsNullOrEmpty(plan.Source) && previews.Exists(preview => preview.Invoice is not null))
            {
                // A source gives the first run all that is due, and what a later one gets depends on that run being made.
                previews.Add(new RecurringPlanRunPreview(occurrence, null, false, S["It bills what falls due after the run before it."].Value));
            }
            else
            {
                previews.Add(await PreviewRunAsync(plan, occurrence, settings, taken, cancellationToken));
            }
        }

        return previews;
    }

    // Works a run out the way it is made, up to where something would be written.
    private async Task<RecurringPlanRunPreview> PreviewRunAsync(RecurringPlan plan, DateOnly occurrence, InvoicingSettings settings, HashSet<string> taken, CancellationToken cancellationToken)
    {
        if (await FindMadeAsync(plan, occurrence, cancellationToken) is not null)
        {
            return new RecurringPlanRunPreview(occurrence, null, false, S["This occurrence had an invoice already."].Value);
        }

        var draft = await DraftAsync(plan, occurrence, settings, cancellationToken);

        if (draft.Failure is not null || draft.Nothing is not null)
        {
            return new RecurringPlanRunPreview(occurrence, null, false, draft.Failure ?? draft.Nothing);
        }

        var invoice = draft.Invoice;

        // The run before this one takes the charges up to its own day.
        var charges = (await ListUnbilledAsync(plan, invoice, occurrence, cancellationToken)).Where(charge => !taken.Contains(charge.Id)).ToArray();

        foreach (var charge in charges)
        {
            invoice.Lines.Add(DefaultBillingService.CreateLine(charge, ChargesBillableSource.SourceType, IdGenerator.GenerateId()));
        }

        // As the issue does, so the taxes and the address are those the customer gets. A draft gets them when it is issued.
        if (plan.Mode != RecurringPlanMode.Draft)
        {
            await DocumentPartyDetails.FillAsync(_serviceProvider, invoice.BillTo, cancellationToken);
        }

        await InvoiceCalculation.ApplyAsync(_calculator, invoice, settings, issueDate: null, cancellationToken);

        var validation = await _invoices.ValidateAsync(invoice, cancellationToken);

        // A run that fails lets its charges go, and the next one takes them.
        if (!validation.Succeeded)
        {
            return new RecurringPlanRunPreview(occurrence, null, false, string.Join(" ", validation.Errors.Select(error => error.ErrorMessage)));
        }

        taken.UnionWith(charges.Select(charge => charge.Id));

        return new RecurringPlanRunPreview(occurrence, invoice, plan.Mode != RecurringPlanMode.Draft && InvoiceApprovalRules.Requires(invoice, settings), null);
    }

    // Makes the invoice of one occurrence and records the run on the plan.
    private async Task RunOccurrenceAsync(RecurringPlan plan, DateOnly occurrence, InvoicingSettings settings, RecurringPlanResult result, CancellationToken cancellationToken)
    {
        var record = new RecurringPlanRun { Occurrence = occurrence, RunUtc = _clock.UtcNow };

        if (await FindMadeAsync(plan, occurrence, cancellationToken) is { } made)
        {
            record.Outcome = RecurringRunOutcome.Skipped;
            record.InvoiceId = made.ItemId;
            record.InvoiceNumber = made.Number;
            record.Message = S["This occurrence had an invoice already."].Value;
            plan.Runs.Add(record);

            return;
        }

        var draft = await DraftAsync(plan, occurrence, settings, cancellationToken);

        if (draft.Failure is not null)
        {
            Fail(plan, record, draft.Failure, result);

            return;
        }

        if (draft.Nothing is not null)
        {
            record.Outcome = RecurringRunOutcome.Skipped;
            record.Message = draft.Nothing;
            plan.RunCount += draft.CountsAsRun ? 1 : 0;
            plan.Runs.Add(record);

            return;
        }

        var invoice = draft.Invoice;

        // The customer's charges kept to bill later, up to the run's day, when the plan bills them too.
        if (await ListUnbilledAsync(plan, invoice, occurrence, cancellationToken) is { Count: > 0 } charges)
        {
            await _serviceProvider.GetRequiredService<IBillingService>().AddToDraftAsync(invoice, ChargesBillableSource.SourceType, charges, cancellationToken);
        }

        await InvoiceCalculation.ApplyAsync(_calculator, invoice, settings, issueDate: null, cancellationToken);

        var validation = await _invoices.ValidateAsync(invoice, cancellationToken);

        if (!validation.Succeeded)
        {
            // The draft is not kept, so the charges it took are let go.
            if (invoice.BilledItems.Count > 0 && _serviceProvider.GetService<IBillingService>() is { } releasing)
            {
                await releasing.ReconcileAsync(invoice, releaseAll: true, cancellationToken);
            }

            Fail(plan, record, string.Join(" ", validation.Errors.Select(error => error.ErrorMessage)), result);

            return;
        }

        // What the source keeps of the run is saved with the invoice, so a run is never billed and forgotten, or the
        // other way around.
        if (draft.Source is not null)
        {
            await draft.Source.InvoicingAsync(draft.Run, cancellationToken);
        }

        await _invoices.CreateAsync(invoice, cancellationToken);

        // The issue reads the draft under its lock in a unit of work of its own, so the draft is written first.
        await _session.SaveChangesAsync(cancellationToken);

        record.InvoiceId = invoice.ItemId;
        record.Outcome = RecurringRunOutcome.Drafted;

        if (plan.Mode != RecurringPlanMode.Draft)
        {
            var (issued, isMade) = await IssueAsync(plan, invoice, record, result, cancellationToken);

            if (!isMade)
            {
                return;
            }

            invoice = issued;
        }

        plan.RunCount++;
        plan.Runs.Add(record);
        result.Invoices.Add(invoice);
        _pending.Add(observer => observer.GeneratedAsync(plan, invoice, record));
    }

    // Issues a run's invoice, and sends it when the plan says so. Each in a unit of work of its own: a refused issue
    // cancels its session, which must not take the plan's run record with it, and what its observers write after the
    // issue is saved with theirs. Returns whether the run goes on as one that made its invoice.
    private async Task<(Invoice Invoice, bool IsMade)> IssueAsync(RecurringPlan plan, Invoice invoice, RecurringPlanRun record, RecurringPlanResult result, CancellationToken cancellationToken)
    {
        var issued = await UnitOfWork.RunAsync(_serviceProvider, services => services.GetRequiredService<IInvoiceCommandService>().IssueAsync(invoice.ItemId, cancellationToken));

        // An invoice at or above the approval amount waits for its approver instead.
        if (issued.NeedsApproval)
        {
            var submitted = await UnitOfWork.RunAsync(
                _serviceProvider,
                services => services.GetRequiredService<IInvoiceCommandService>().SubmitForApprovalAsync(invoice.ItemId, S["Recurring plan {0}", plan.Name].Value, cancellationToken));

            record.Message = submitted.Succeeded
                ? S["The invoice needs approval, so it was submitted for approval."].Value
                : S["The invoice needs approval but could not be submitted: {0}", string.Join(" ", submitted.Errors)].Value;
            plan.RunCount++;
            plan.Runs.Add(record);
            result.Invoices.Add(submitted.Invoice ?? invoice);

            if (!submitted.Succeeded)
            {
                result.RunsToCheck.Add(record);
            }

            return (invoice, false);
        }

        if (!issued.Succeeded)
        {
            Fail(plan, record, S["The invoice was made but not issued: {0}", string.Join(" ", issued.Errors)].Value, result);

            return (invoice, false);
        }

        invoice = issued.Invoice;
        record.InvoiceNumber = invoice.Number;
        record.Outcome = RecurringRunOutcome.Issued;

        if (plan.Mode == RecurringPlanMode.IssueAndSend && _serviceProvider.GetService<IInvoiceSender>() is not null)
        {
            try
            {
                var sent = await UnitOfWork.RunAsync(
                    _serviceProvider,
                    services => services.GetRequiredService<IInvoiceSender>().SendAsync(new InvoiceSendRequest { InvoiceId = invoice.ItemId }, cancellationToken));

                record.Outcome = sent.Succeeded ? RecurringRunOutcome.Sent : record.Outcome;
                record.Message = sent.Succeeded ? null : S["Issued but not sent: {0}", string.Join(" ", sent.Errors)].Value;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // The invoice is issued, so the run is kept: without it, the next one would pass this occurrence over and
                // nobody would hear that it wasn't sent.
                _logger.LogError(ex, "Sending the invoice of recurring plan '{PlanId}' failed.", plan.ItemId);
                record.Message = S["Issued but not sent. The reason is in the log."].Value;
            }

            if (record.Message is not null)
            {
                result.RunsToCheck.Add(record);
            }
        }

        return (invoice, true);
    }

    private async Task<Invoice> FindMadeAsync(RecurringPlan plan, DateOnly occurrence, CancellationToken cancellationToken)
    {
        var made = await _invoices.PageAsync(1, 1, new InvoiceQuery { SourceType = InvoicingConstants.RecurringPlanReferenceType, SourceId = SourceIdOf(plan, occurrence) }, cancellationToken);

        return made.Entries.FirstOrDefault();
    }

    private async Task<IReadOnlyList<BillableCandidate>> ListUnbilledAsync(RecurringPlan plan, Invoice invoice, DateOnly occurrence, CancellationToken cancellationToken)
        => plan.BillUnbilledCharges && _serviceProvider.GetService<IBillingService>() is { } billing
            ? await billing.ListUnbilledAsync(ChargesBillableSource.SourceType, new BillableQuery { Party = invoice.BillTo.Party, Currency = invoice.Currency, Through = occurrence }, cancellationToken)
            : [];

    private static string SourceIdOf(RecurringPlan plan, DateOnly occurrence)
        => $"{plan.ItemId}:{occurrence.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}";

    // The invoice of an occurrence with the plan's lines, or its source's, and the usage of the period before it. It writes
    // nothing.
    private async Task<RunDraft> DraftAsync(RecurringPlan plan, DateOnly occurrence, InvoicingSettings settings, CancellationToken cancellationToken)
    {
        var occurrenceIndex = CountOccurrencesThrough(plan, occurrence);
        var periodEnd = PeriodEnd(plan, occurrence);
        var invoice = await _invoices.NewAsync(cancellationToken: cancellationToken);

        invoice.BillTo = new DocumentParty
        {
            Party = plan.BillTo?.Party ?? default,
            Contact = plan.BillTo?.Contact,
            ContactOnlyReceives = plan.BillTo?.ContactOnlyReceives ?? false,
            ShippingAddress = plan.BillTo?.ShippingAddress,
            TaxId = plan.BillTo?.TaxId,
            TaxTreatment = plan.BillTo?.TaxTreatment ?? default,
            ExemptionReason = plan.BillTo?.ExemptionReason,
            CopyTo = [.. plan.BillTo?.CopyTo ?? []],
        };
        invoice.Currency = plan.Currency;
        invoice.PricesIncludeTax = plan.PricesIncludeTax;
        invoice.PaymentTermId = plan.PaymentTermId ?? settings.DefaultPaymentTermId;
        invoice.AllowPartialPayment = settings.AllowPartialPayment;
        invoice.AutoCharge = plan.Mode == RecurringPlanMode.IssueAndCharge;
        invoice.PurchaseOrderNumber = plan.PurchaseOrderNumber;
        invoice.Reference = plan.Reference ?? plan.Name;
        invoice.SourceType = InvoicingConstants.RecurringPlanReferenceType;
        invoice.SourceId = SourceIdOf(plan, occurrence);
        invoice.ServiceStart = occurrence;
        invoice.ServiceEnd = periodEnd;
        invoice.IssueDate = plan.Mode == RecurringPlanMode.Draft ? null : occurrence;
        invoice.Notes = RenderPeriod(plan.Notes, occurrence, periodEnd);
        invoice.Terms = plan.Terms;
        invoice.Footer = plan.Footer;
        invoice.TemplateId = plan.TemplateId;
        invoice.Charges = [.. plan.Charges];

        var factor = PriceFactor(plan, occurrenceIndex);
        var source = FindSource(plan);
        var run = new RecurringPlanRunContext(plan, occurrence, periodEnd, invoice);

        if (source is not null)
        {
            await source.PrepareAsync(run, cancellationToken);

            if (!string.IsNullOrEmpty(run.Failure))
            {
                return new RunDraft(invoice) { Failure = run.Failure };
            }

            // Nothing to bill this time, such as a period that was billed already or was suspended: no empty invoice.
            if (!invoice.Lines.Any(line => line.HasAmount))
            {
                return new RunDraft(invoice) { Nothing = S["There was nothing to bill."].Value };
            }
        }

        foreach (var line in source is null ? plan.Lines : [])
        {
            invoice.Lines.Add(new DocumentLine
            {
                Id = IdGenerator.GenerateId(),
                Kind = line.Kind,
                ProductId = line.ProductId,
                Sku = line.Sku,
                Name = RenderPeriod(line.Name, occurrence, periodEnd),
                Description = RenderPeriod(line.Description, occurrence, periodEnd),
                Quantity = line.Quantity,
                Unit = line.Unit,
                UnitPrice = factor == 1m ? line.UnitPrice : Math.Round(line.UnitPrice * factor, 2, MidpointRounding.AwayFromZero),
                DiscountPercent = line.DiscountPercent,
                DiscountAmount = line.DiscountAmount,
                TaxCategoryCode = line.TaxCategoryCode,
                Taxes = [.. line.Taxes ?? []],
                TaxTreatment = line.TaxTreatment,
                TaxTreatmentReason = line.TaxTreatmentReason,
                ServiceStart = occurrence,
                ServiceEnd = periodEnd,
                SourceType = InvoicingConstants.RecurringPlanReferenceType,
                SourceId = plan.ItemId,
            });
        }

        // The usage of the period that just ended, priced by each charge's tiers.
        if (plan.UsageCharges?.Count > 0)
        {
            var usageError = await AddUsageAsync(plan, invoice, occurrence, cancellationToken);

            if (usageError is not null)
            {
                return new RunDraft(invoice) { Failure = usageError };
            }

            // A plan that bills only usage makes no invoice for a period without any.
            if (!invoice.Lines.Any(line => line.Kind is not (DocumentLineKind.Text or DocumentLineKind.Section)))
            {
                return new RunDraft(invoice) { Nothing = S["There was no usage to bill."].Value, CountsAsRun = true };
            }
        }

        return new RunDraft(invoice) { Source = source, Run = run };
    }

    // Adds a line per usage band of each usage charge, for the period from the previous occurrence up to the day before
    // this one (none on the first run, which has no period behind it). Returns what went wrong, or nothing.
    private async Task<string> AddUsageAsync(RecurringPlan plan, Invoice invoice, DateOnly occurrence, CancellationToken cancellationToken)
    {
        var usage = _serviceProvider.GetService<IUsageService>();
        var meters = _serviceProvider.GetService<IUsageMeterManager>();

        if (usage is null || meters is null)
        {
            return S["The plan bills usage, but 'Invoicing billing' is not on."].Value;
        }

        if (Previous(plan, occurrence) is not { } periodStart)
        {
            return null;
        }

        var periodEnd = occurrence.AddDays(-1);
        var localClock = _serviceProvider.GetRequiredService<ILocalClock>();
        var fromUtc = DateTime.SpecifyKind(await localClock.ToUtcLenientAsync(periodStart.ToDateTime(TimeOnly.MinValue)), DateTimeKind.Utc);
        var toUtc = DateTime.SpecifyKind(await localClock.ToUtcLenientAsync(occurrence.ToDateTime(TimeOnly.MinValue)), DateTimeKind.Utc);
        var culture = CultureInfo.CurrentCulture;

        foreach (var charge in plan.UsageCharges)
        {
            var meter = await meters.FindByIdAsync(charge.MeterId, cancellationToken);

            if (meter is null)
            {
                return S["A usage charge's meter could not be found. Choose another on the plan."].Value;
            }

            var quantity = await usage.GetTotalAsync(meter.ItemId, invoice.BillTo.Party, fromUtc, toUtc, cancellationToken);
            var bands = UsagePricing.Price(charge.TierMode, charge.Tiers, quantity);
            var name = RenderPeriod(string.IsNullOrWhiteSpace(charge.Name) ? meter.Name : charge.Name, periodStart, periodEnd);

            foreach (var band in bands)
            {
                invoice.Lines.Add(new DocumentLine
                {
                    Id = IdGenerator.GenerateId(),
                    Kind = DocumentLineKind.Usage,
                    Name = UsagePricing.Describe(name, band, bands.Count, culture),
                    Quantity = band.Quantity,
                    Unit = meter.Unit,
                    UnitPrice = band.UnitPrice,
                    TaxCategoryCode = charge.TaxCategoryCode,
                    ServiceStart = periodStart,
                    ServiceEnd = periodEnd,
                    SourceType = InvoicingConstants.UsageMeterReferenceType,
                    SourceId = meter.ItemId,
                });
            }
        }

        return null;
    }

    private void Fail(RecurringPlan plan, RecurringPlanRun record, string message, RecurringPlanResult result)
    {
        record.Outcome = RecurringRunOutcome.Failed;
        record.Message = message;
        plan.Runs.Add(record);
        result.RunsToCheck.Add(record);
        _pending.Add(observer => observer.RunFailedAsync(plan, record));

        if (_logger.IsEnabled(LogLevel.Warning))
        {
            _logger.LogWarning("Recurring plan '{PlanId}' failed its run of {Occurrence}: {Message}", plan.ItemId, record.Occurrence, message);
        }
    }

    // What a run bills before anything is written: an invoice, why it failed, or why there is nothing to bill.
    private sealed class RunDraft
    {
        public RunDraft(Invoice invoice)
        {
            Invoice = invoice;
        }

        public Invoice Invoice { get; }

        public string Failure { get; init; }

        public string Nothing { get; init; }

        // Whether a run with nothing to bill counts toward the plan's number of runs.
        public bool CountsAsRun { get; init; }

        public IRecurringPlanSource Source { get; init; }

        public RecurringPlanRunContext Run { get; init; }
    }
}
