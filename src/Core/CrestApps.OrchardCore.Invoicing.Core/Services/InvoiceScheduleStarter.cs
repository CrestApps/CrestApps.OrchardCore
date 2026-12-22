using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore;
using OrchardCore.Modules;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Invoicing.Core.Services;

/// <summary>
/// Splits an issued invoice's debt into its payment schedule: the installment plan service makes a payment of its own on
/// the ledger for each part, due on its date and invoiced to the customer then or charged to their saved card when the
/// invoice is charged automatically, and replaces the invoice's debt. The invoice then follows those payments. An invoice
/// charged automatically whose schedule can't be set is charged whole or sent instead, never left waiting.
/// </summary>
public sealed class InvoiceScheduleStarter : IInvoiceObserver
{
    private const int MaxAttempts = 3;

    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    public InvoiceScheduleStarter(IServiceProvider serviceProvider, ILogger<InvoiceScheduleStarter> logger, IStringLocalizer<InvoiceScheduleStarter> stringLocalizer)
    {
        _serviceProvider = serviceProvider;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task IssuedAsync(Invoice invoice, CancellationToken cancellationToken = default)
    {
        if (invoice?.Schedule is not { Count: > 0 } || !string.IsNullOrEmpty(invoice.InstallmentPlanId) || string.IsNullOrEmpty(invoice.TransactionId))
        {
            return;
        }

        var outcome = new ScheduleOutcome();
        var inNewScope = false;

        try
        {
            await CreateAsync(invoice, outcome, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "The payment schedule of invoice '{InvoiceId}' could not be set.", invoice.ItemId);

            // Nothing of a half-made schedule may be saved with what follows, or the invoice would be owed twice: the changes
            // are dropped, and the invoice is dealt with in a unit of work of its own.
            await _serviceProvider.GetRequiredService<ISession>().CancelAsync();

            outcome.Failure = S["An unexpected error occurred."].Value;
            inNewScope = true;
        }

        // The plan is saved by now and charges its payments on their dates, so an invoice someone else changes at this moment
        // must still get its plan: it is tried again in a unit of work of its own.
        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            if (!inNewScope)
            {
                if (await TryFinishAsync(_serviceProvider, invoice, outcome, cancellationToken))
                {
                    return;
                }

                inNewScope = true;

                continue;
            }

            await using var scope = _serviceProvider.CreateAsyncScope();

            // The command that issued the invoice holds its lock while this runs, so work in this scope must not wait for it.
            using var held = scope.ServiceProvider.GetRequiredService<InvoiceCommandLocks>().Hold(invoice.ItemId);

            if (await TryFinishAsync(scope.ServiceProvider, invoice, outcome, cancellationToken))
            {
                return;
            }
        }

        _logger.LogError("What became of the payment schedule of invoice '{InvoiceId}' could not be recorded on it. Its installment plan '{PlanId}', when there is one, collects its payments all the same.", invoice.ItemId, outcome.Plan?.ItemId);
    }

    // Makes the schedule. One charged automatically that nothing can be charged for keeps its dates, invoiced instead, and
    // says why.
    private async Task CreateAsync(Invoice invoice, ScheduleOutcome outcome, CancellationToken cancellationToken)
    {
        if (_serviceProvider.GetService<IInstallmentPlanService>() is not { } plans)
        {
            outcome.Failure = S["Installment plans are not enabled."].Value;

            return;
        }

        if (await FindPlanAsync(_serviceProvider, invoice, outcome, cancellationToken))
        {
            return;
        }

        var (amounts, errors) = InvoiceSchedule.Resolve(invoice, invoice.IssueDate ?? DateOnly.MinValue, S);

        if (errors.Count > 0)
        {
            outcome.Failure = string.Join(" ", errors);

            return;
        }

        var localClock = _serviceProvider.GetRequiredService<ILocalClock>();
        var payments = new List<InstallmentScheduleEntry>();

        for (var i = 0; i < amounts.Count; i++)
        {
            payments.Add(new InstallmentScheduleEntry
            {
                DueUtc = DateTime.SpecifyKind(await localClock.ToUtcLenientAsync(invoice.Schedule[i].DueDate.ToDateTime(TimeOnly.MinValue)), DateTimeKind.Utc),
                Amount = amounts[i],
            });
        }

        var request = new CreateInstallmentScheduleRequest
        {
            TransactionId = invoice.TransactionId,
            Title = S["Invoice {0}", invoice.Number].Value,
            Payments = payments,
            CollectionMethod = invoice.AutoCharge ? InstallmentCollectionMethod.AutoCharge : InstallmentCollectionMethod.Invoice,
        };
        var created = await plans.CreateScheduleAsync(request, cancellationToken);

        if (!created.Succeeded && invoice.AutoCharge && created.Errors.All(error => error.Key == nameof(request.CollectionMethod)))
        {
            outcome.Unchargeable = Describe(created);
            request.CollectionMethod = InstallmentCollectionMethod.Invoice;
            created = await plans.CreateScheduleAsync(request, cancellationToken);
        }

        if (created.Succeeded)
        {
            outcome.Plan = created.Plan;
        }
        else
        {
            outcome.Unchargeable = null;
            outcome.Failure = Describe(created);
        }
    }

    // Finds the plan that already replaced the invoice's debt, such as one saved just before something failed, so the debt
    // never gets a second one and the invoice is not charged whole as well. A draft replaces nothing yet: it waits for a
    // first payment in a customer's checkout.
    private async Task<bool> FindPlanAsync(IServiceProvider services, Invoice invoice, ScheduleOutcome outcome, CancellationToken cancellationToken)
    {
        if (services.GetService<IInstallmentPlanStore>() is not { } plans ||
            (await plans.GetBySourceTransactionAsync(invoice.TransactionId, cancellationToken)).FirstOrDefault(plan => plan.Status is not (InstallmentPlanStatus.Draft or InstallmentPlanStatus.Canceled)) is not { } plan)
        {
            return false;
        }

        outcome.Plan = plan;
        outcome.Unchargeable = invoice.AutoCharge && plan.CollectionMethod == InstallmentCollectionMethod.Invoice
            ? S["The payer keeps no payment method that can be charged."].Value
            : null;

        return true;
    }

    private static string Describe(InstallmentPlanResult result)
        => string.Join(" ", result.Errors.Select(error => error.Value));

    // Records the outcome on the invoice, then sees that it is paid. Returns false when the outcome could not be recorded, for
    // example because someone else changed the invoice meanwhile; nothing of it is saved then.
    private async Task<bool> TryFinishAsync(IServiceProvider services, Invoice invoice, ScheduleOutcome outcome, CancellationToken cancellationToken)
    {
        Invoice saved;

        try
        {
            if (outcome.Plan is null)
            {
                await FindPlanAsync(services, invoice, outcome, cancellationToken);
            }

            saved = await RecordAsync(services, invoice.ItemId, outcome, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "The payment schedule of invoice '{InvoiceId}' could not be recorded on it.", invoice.ItemId);

            await services.GetRequiredService<ISession>().CancelAsync();

            return false;
        }

        if (saved is not null)
        {
            await CollectAsync(services, saved, outcome, cancellationToken);
        }

        return true;
    }

    // Records on the invoice what became of its schedule, once, and mirrors what it owes now. Returns the saved invoice, or
    // null when it is gone.
    private async Task<Invoice> RecordAsync(IServiceProvider services, string invoiceId, ScheduleOutcome outcome, CancellationToken cancellationToken)
    {
        // The invoice is read again: the plan service saved, which detaches what this scope read before.
        var invoices = services.GetRequiredService<IInvoiceStore>();
        var saved = await invoices.FindByIdAsync(invoiceId, cancellationToken);

        if (saved is null)
        {
            return null;
        }

        if (!outcome.IsRecorded)
        {
            var now = services.GetRequiredService<IClock>().UtcNow;

            if (outcome.Plan is { } plan)
            {
                saved.InstallmentPlanId = plan.ItemId;

                for (var i = 0; i < saved.Schedule.Count && i < plan.Payments.Count; i++)
                {
                    saved.Schedule[i].Number = plan.Payments[i].Number;
                    saved.Schedule[i].TransactionId = plan.Payments[i].TransactionId;
                    saved.Schedule[i].IssuedAmount = plan.Payments[i].Amount;
                }

                AddNote(saved, now, S["The amount due was split into {0} payments, each due on its date.", plan.Payments.Count].Value);

                if (outcome.Unchargeable is not null)
                {
                    AddNote(saved, now, S["The payments are not charged automatically, so the invoice is sent to be paid: {0}", outcome.Unchargeable].Value);
                }
            }
            else
            {
                AddNote(saved, now, S["The payment schedule could not be set, so the whole amount is due on the due date: {0}", outcome.Failure].Value);

                if (_logger.IsEnabled(LogLevel.Warning))
                {
                    _logger.LogWarning("The payment schedule of invoice '{InvoiceId}' could not be set: {Failure}", invoiceId, outcome.Failure);
                }
            }

            saved.ModifiedUtc = now;
            await invoices.UpdateAsync(saved, cancellationToken);
            await services.GetRequiredService<ISession>().SaveChangesAsync(cancellationToken);

            outcome.IsRecorded = true;
        }

        // What the invoice owes now comes from its payments.
        await services.GetRequiredService<InvoiceLedgerSync>().SyncAsync(saved, cancellationToken);
        await services.GetRequiredService<ISession>().SaveChangesAsync(cancellationToken);

        return saved;
    }

    // Sees that an invoice charged automatically is paid, which InvoiceAutoCharge left to its schedule: one that got no
    // schedule is charged whole, or sent; one whose payments can't be charged is sent.
    private static async Task CollectAsync(IServiceProvider services, Invoice invoice, ScheduleOutcome outcome, CancellationToken cancellationToken)
    {
        if (!invoice.AutoCharge)
        {
            return;
        }

        if (outcome.Plan is null)
        {
            await services.GetRequiredService<InvoiceAutoCharge>().ChargeOrSendAsync(invoice, cancellationToken);
        }
        else if (outcome.Unchargeable is not null)
        {
            await services.GetRequiredService<InvoiceAutoCharge>().SendAsync(invoice.ItemId, cancellationToken);
        }
    }

    private static void AddNote(Invoice invoice, DateTime utcNow, string message)
        => invoice.History.Add(new DocumentEvent
        {
            Id = IdGenerator.GenerateId(),
            Kind = DocumentEventKinds.Note,
            CreatedUtc = utcNow,
            Message = message,
        });

    // What became of an invoice's schedule.
    private sealed class ScheduleOutcome
    {
        // The plan that replaced the debt, when one did.
        public InstallmentPlan Plan { get; set; }

        // Why the plan's payments are not charged automatically, though the invoice asks for it.
        public string Unchargeable { get; set; }

        // Why there is no plan.
        public string Failure { get; set; }

        // Whether the invoice says so already.
        public bool IsRecorded { get; set; }
    }
}
