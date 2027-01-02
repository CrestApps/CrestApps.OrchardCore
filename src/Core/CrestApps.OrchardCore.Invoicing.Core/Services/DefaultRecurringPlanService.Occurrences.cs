using System.Globalization;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore;
using IClock = OrchardCore.Modules.IClock;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Invoicing.Core.Services;

/// <content>
/// The run of one occurrence: its invoice, issued and sent as the plan says.
/// </content>
public sealed partial class DefaultRecurringPlanService
{
    // Makes the invoice of one occurrence and records the run on the plan.
    private async Task RunOccurrenceAsync(RecurringPlan plan, DateOnly occurrence, InvoicingSettings settings, RecurringPlanResult result, CancellationToken cancellationToken)
    {
        var sourceId = $"{plan.ItemId}:{occurrence.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}";
        var record = new RecurringPlanRun { Occurrence = occurrence, RunUtc = _clock.UtcNow };

        var existing = await _invoices.PageAsync(1, 1, new InvoiceQuery { SourceType = InvoicingConstants.RecurringPlanReferenceType, SourceId = sourceId }, cancellationToken);

        if (existing.Entries.FirstOrDefault() is { } made)
        {
            record.Outcome = RecurringRunOutcome.Skipped;
            record.InvoiceId = made.ItemId;
            record.InvoiceNumber = made.Number;
            record.Message = S["This occurrence had an invoice already."].Value;
            plan.Runs.Add(record);

            return;
        }

        var occurrenceIndex = CountOccurrencesThrough(plan, occurrence);
        var periodEnd = PeriodEnd(plan, occurrence);
        var invoice = await NewInvoiceAsync(plan, occurrence, periodEnd, sourceId, settings, cancellationToken);

        var source = FindSource(plan);
        var run = new RecurringPlanRunContext(plan, occurrence, periodEnd, invoice);

        if (source is not null)
        {
            await source.PrepareAsync(run, cancellationToken);

            if (!string.IsNullOrEmpty(run.Failure))
            {
                await FailAsync(plan, record, run.Failure, result);

                return;
            }

            // Nothing to bill this time, such as a period that was billed already or was suspended: no empty invoice.
            if (!invoice.Lines.Any(line => line.HasAmount))
            {
                record.Outcome = RecurringRunOutcome.Skipped;
                record.Message = S["There was nothing to bill."].Value;
                plan.Runs.Add(record);

                return;
            }
        }

        if (source is null)
        {
            AddPlanLines(plan, invoice, occurrence, periodEnd, PriceFactor(plan, occurrenceIndex));
        }

        // The usage of the period that just ended, priced by each charge's tiers.
        if (plan.UsageCharges?.Count > 0)
        {
            var usageError = await AddUsageAsync(plan, invoice, occurrence, cancellationToken);

            if (usageError is not null)
            {
                await FailAsync(plan, record, usageError, result);

                return;
            }

            // A plan that bills only usage makes no invoice for a period without any.
            if (!invoice.Lines.Any(line => line.Kind is not (DocumentLineKind.Text or DocumentLineKind.Section)))
            {
                record.Outcome = RecurringRunOutcome.Skipped;
                record.Message = S["There was no usage to bill."].Value;
                plan.RunCount++;
                plan.Runs.Add(record);

                return;
            }
        }

        // The customer's charges kept to bill later, up to the run's day, when the plan bills them too.
        if (plan.BillUnbilledCharges && _serviceProvider.GetService<IBillingService>() is { } billing)
        {
            var charges = await billing.ListUnbilledAsync(ChargesBillableSource.SourceType, new BillableQuery { Party = invoice.BillTo.Party, Currency = invoice.Currency, Through = occurrence }, cancellationToken);

            await billing.AddToDraftAsync(invoice, ChargesBillableSource.SourceType, charges, cancellationToken);
        }

        // A run with nothing to bill, such as a plan whose lines were all taken off, makes no invoice.
        if (!invoice.Lines.Any(line => line.Kind is not (DocumentLineKind.Text or DocumentLineKind.Section)))
        {
            record.Outcome = RecurringRunOutcome.Skipped;
            record.Message = S["There was nothing to bill."].Value;
            plan.Runs.Add(record);

            return;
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

            await FailAsync(plan, record, string.Join(" ", validation.Errors.Select(error => error.ErrorMessage)), result);

            return;
        }

        // What the source keeps of the run is saved with the invoice, so a run is never billed and forgotten, or the
        // other way around.
        if (source is not null)
        {
            await source.InvoicingAsync(run, cancellationToken);
        }

        await _invoices.CreateAsync(invoice, cancellationToken);

        // The issue reads the draft under its lock in a unit of work of its own, so the draft is written first.
        await _session.SaveChangesAsync(cancellationToken);

        record.InvoiceId = invoice.ItemId;
        record.Outcome = RecurringRunOutcome.Drafted;

        if (plan.Mode != RecurringPlanMode.Draft)
        {
            if (await IssueRunAsync(plan, invoice, record, result, cancellationToken) is not { } issued)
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

    private async Task<Invoice> NewInvoiceAsync(RecurringPlan plan, DateOnly occurrence, DateOnly periodEnd, string sourceId, InvoicingSettings settings, CancellationToken cancellationToken)
    {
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
        invoice.SourceId = sourceId;
        invoice.ServiceStart = occurrence;
        invoice.ServiceEnd = periodEnd;
        invoice.IssueDate = plan.Mode == RecurringPlanMode.Draft ? null : occurrence;
        invoice.Notes = RenderPeriod(plan.Notes, occurrence, periodEnd);
        invoice.Terms = plan.Terms;
        invoice.Footer = plan.Footer;
        invoice.TemplateId = plan.TemplateId;
        invoice.Charges = [.. plan.Charges];

        return invoice;
    }

    // The plan's own lines, at the price of this occurrence.
    private static void AddPlanLines(RecurringPlan plan, Invoice invoice, DateOnly occurrence, DateOnly periodEnd, decimal factor)
    {
        foreach (var line in plan.Lines)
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
    }

    // Issues the invoice of a run, and sends it when the plan says so. Null when it wasn't issued: why is on the plan then.
    private async Task<Invoice> IssueRunAsync(RecurringPlan plan, Invoice invoice, RecurringPlanRun record, RecurringPlanResult result, CancellationToken cancellationToken)
    {
        // Issued and sent in a unit of work of their own: a refused issue cancels its session, which must not take the
        // plan's run record with it.
        await using var scope = _serviceProvider.CreateAsyncScope();

        var commands = scope.ServiceProvider.GetRequiredService<IInvoiceCommandService>();
        var issued = await commands.IssueAsync(invoice.ItemId, cancellationToken);

        // An invoice at or above the approval amount waits for its approver instead.
        if (issued.NeedsApproval)
        {
            await using var submitScope = _serviceProvider.CreateAsyncScope();
            var submitted = await submitScope.ServiceProvider.GetRequiredService<IInvoiceCommandService>().SubmitForApprovalAsync(invoice.ItemId, S["Recurring plan {0}", plan.Name].Value, cancellationToken);

            record.Message = submitted.Succeeded
                ? S["The invoice needs approval, so it was submitted for approval."].Value
                : S["The invoice needs approval but could not be submitted: {0}", string.Join(" ", submitted.Errors)].Value;
            plan.RunCount++;
            plan.Runs.Add(record);
            result.Invoices.Add(invoice);

            return null;
        }

        if (!issued.Succeeded)
        {
            await FailAsync(plan, record, S["The invoice was made but not issued: {0}", string.Join(" ", issued.Errors)].Value, result);

            return null;
        }

        invoice = issued.Invoice;
        record.InvoiceNumber = invoice.Number;
        record.Outcome = RecurringRunOutcome.Issued;

        if (plan.Mode == RecurringPlanMode.IssueAndSend && scope.ServiceProvider.GetService<IInvoiceSender>() is { } sender)
        {
            try
            {
                var sent = await sender.SendAsync(new InvoiceSendRequest { InvoiceId = invoice.ItemId }, cancellationToken);

                if (sent.Succeeded)
                {
                    record.Outcome = RecurringRunOutcome.Sent;
                }
                else
                {
                    record.Message = S["Issued but not sent: {0}", string.Join(" ", sent.Errors)].Value;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // The invoice is issued, so the run is kept: without it, the next one would pass this occurrence over and
                // nobody would hear that it wasn't sent.
                _logger.LogError(ex, "Sending the invoice of recurring plan '{PlanId}' failed.", plan.ItemId);
                record.Message = S["Issued but not sent. The reason is in the log."].Value;
            }
        }

        return invoice;
    }
}
