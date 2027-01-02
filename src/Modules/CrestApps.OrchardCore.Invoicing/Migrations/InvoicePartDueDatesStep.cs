using CrestApps.OrchardCore.Invoicing.Core.Indexes;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.YesSql.Core.Migrations;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.Logging;
using YesSql;

namespace CrestApps.OrchardCore.Invoicing.Migrations;

/// <summary>
/// Saves the open invoices with a payment schedule again, with what each part still owes on the ledger, so the ones issued before the index held the day of the oldest part
/// still owed are found as overdue once a part is late.
/// </summary>
/// <remarks>
/// It runs in the background, some invoices a minute from where the last run got to, until none is left. It only
/// writes what the ledger says, so running it again is harmless.
/// </remarks>
internal sealed class InvoicePartDueDatesStep : IResumableStep
{
    /// <summary>
    /// The step's name.
    /// </summary>
    internal const string StepName = "Invoicing.PartDueDates";

    private const int OpenStatus = (int)InvoiceStatus.Open;

    private readonly ISession _session;
    private readonly InvoiceLedgerSync _ledger;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="InvoicePartDueDatesStep"/> class.
    /// </summary>
    /// <param name="session">The YesSql session.</param>
    /// <param name="ledger">Reads what the parts still owe from the ledger.</param>
    /// <param name="logger">The logger.</param>
    public InvoicePartDueDatesStep(
        ISession session,
        InvoiceLedgerSync ledger,
        ILogger<InvoicePartDueDatesStep> logger)
    {
        _session = session;
        _ledger = ledger;
        _logger = logger;
    }

    /// <inheritdoc/>
    public string Name => StepName;

    /// <inheritdoc/>
    public Task<bool> RunAsync(ResumableStepContext context, CancellationToken cancellationToken = default)
        => CatalogIndexBackfill.RunBatchAsync<Invoice, InvoiceIndex>(
            _session,
            InvoicingConstants.CollectionName,
            context,
            async (invoice, token) =>
            {
                if (invoice.Schedule is not { Count: > 0 })
                {
                    return false;
                }

                // An invoice from before kept what a part owed as it was when it was last opened.
                await _ledger.ReadPartsAsync(invoice, token);

                return true;
            },
            _logger,
            index => index.Status == OpenStatus,
            cancellationToken: cancellationToken);
}
