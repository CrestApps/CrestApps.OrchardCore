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

        InstallmentPlanResult created = null;
        string failure;
        string unchargeable = null;

        try
        {
            (created, unchargeable, failure) = await CreateAsync(invoice, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "The payment schedule of invoice '{InvoiceId}' could not be set.", invoice.ItemId);

            // Nothing of a half-made schedule may be saved with what follows, or the invoice would be owed twice: the changes
            // are dropped, and the invoice is dealt with in a unit of work of its own.
            await _serviceProvider.GetRequiredService<ISession>().CancelAsync();

            await using var scope = _serviceProvider.CreateAsyncScope();

            await FinishAsync(scope.ServiceProvider, invoice.ItemId, plan: null, unchargeable: null, S["An unexpected error occurred."].Value, cancellationToken);

            return;
        }

        await FinishAsync(_serviceProvider, invoice.ItemId, created?.Plan, unchargeable, failure, cancellationToken);
    }

    // Makes the schedule. One charged automatically that nothing can be charged for keeps its dates, invoiced instead, and
    // says why.
    private async Task<(InstallmentPlanResult Created, string Unchargeable, string Failure)> CreateAsync(Invoice invoice, CancellationToken cancellationToken)
    {
        if (_serviceProvider.GetService<IInstallmentPlanService>() is not { } plans)
        {
            return (null, null, S["Installment plans are not enabled."].Value);
        }

        var (amounts, errors) = InvoiceSchedule.Resolve(invoice, invoice.IssueDate ?? DateOnly.MinValue, S);

        if (errors.Count > 0)
        {
            return (null, null, string.Join(" ", errors));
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
        string unchargeable = null;

        if (!created.Succeeded && invoice.AutoCharge && created.Errors.All(error => error.Key == nameof(request.CollectionMethod)))
        {
            unchargeable = Describe(created);
            request.CollectionMethod = InstallmentCollectionMethod.Invoice;
            created = await plans.CreateScheduleAsync(request, cancellationToken);
        }

        return created.Succeeded ? (created, unchargeable, null) : (null, null, Describe(created));
    }

    private static string Describe(InstallmentPlanResult result)
        => string.Join(" ", result.Errors.Select(error => error.Value));

    // Records on the invoice what became of its schedule, and sees that it is paid: an invoice charged automatically that
    // got no schedule is charged whole, or sent; one whose payments can't be charged is sent.
    private async Task FinishAsync(IServiceProvider services, string invoiceId, InstallmentPlan plan, string unchargeable, string failure, CancellationToken cancellationToken)
    {
        // The invoice is read again: the plan service saved, which detaches what this scope read before.
        var invoices = services.GetRequiredService<IInvoiceStore>();
        var saved = await invoices.FindByIdAsync(invoiceId, cancellationToken);

        if (saved is null)
        {
            return;
        }

        var now = services.GetRequiredService<IClock>().UtcNow;

        if (plan is not null)
        {
            saved.InstallmentPlanId = plan.ItemId;

            for (var i = 0; i < saved.Schedule.Count && i < plan.Payments.Count; i++)
            {
                saved.Schedule[i].Number = plan.Payments[i].Number;
                saved.Schedule[i].TransactionId = plan.Payments[i].TransactionId;
                saved.Schedule[i].IssuedAmount = plan.Payments[i].Amount;
            }

            AddNote(saved, now, S["The amount due was split into {0} payments, each due on its date.", plan.Payments.Count].Value);

            if (unchargeable is not null)
            {
                AddNote(saved, now, S["The payments are not charged automatically, so the invoice is sent to be paid: {0}", unchargeable].Value);
            }
        }
        else
        {
            AddNote(saved, now, S["The payment schedule could not be set, so the whole amount is due on the due date: {0}", failure].Value);

            if (_logger.IsEnabled(LogLevel.Warning))
            {
                _logger.LogWarning("The payment schedule of invoice '{InvoiceId}' could not be set: {Failure}", invoiceId, failure);
            }
        }

        saved.ModifiedUtc = now;
        await invoices.UpdateAsync(saved, cancellationToken);
        await services.GetRequiredService<ISession>().SaveChangesAsync(cancellationToken);

        // What the invoice owes now comes from its payments.
        await services.GetRequiredService<InvoiceLedgerSync>().SyncAsync(saved, cancellationToken);
        await services.GetRequiredService<ISession>().SaveChangesAsync(cancellationToken);

        if (!saved.AutoCharge)
        {
            return;
        }

        // InvoiceAutoCharge left this invoice to its schedule.
        if (plan is null)
        {
            await services.GetRequiredService<InvoiceAutoCharge>().ChargeOrSendAsync(saved, cancellationToken);
        }
        else if (unchargeable is not null)
        {
            await services.GetRequiredService<InvoiceAutoCharge>().SendAsync(saved.ItemId, cancellationToken);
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
}
