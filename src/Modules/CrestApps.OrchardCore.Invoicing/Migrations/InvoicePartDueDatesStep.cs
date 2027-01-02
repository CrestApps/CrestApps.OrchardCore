using CrestApps.OrchardCore.Invoicing.Core.Indexes;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.YesSql.Core.Migrations;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.Logging;
using YesSql;

namespace CrestApps.OrchardCore.Invoicing.Migrations;

/// <summary>
/// Saves the open invoices with a payment schedule again, so the ones issued before the index held the day of the oldest part
/// still owed are found as overdue once a part is late.
/// </summary>
/// <remarks>
/// It runs in the background, some invoices a minute from where the last run got to, until none is left. Nothing of an
/// invoice changes, so running it again is harmless.
/// </remarks>
internal sealed class InvoicePartDueDatesStep : IResumableStep
{
    /// <summary>
    /// The step's name.
    /// </summary>
    internal const string StepName = "Invoicing.PartDueDates";

    private const int OpenStatus = (int)InvoiceStatus.Open;

    private readonly ISession _session;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="InvoicePartDueDatesStep"/> class.
    /// </summary>
    /// <param name="session">The YesSql session.</param>
    /// <param name="logger">The logger.</param>
    public InvoicePartDueDatesStep(
        ISession session,
        ILogger<InvoicePartDueDatesStep> logger)
    {
        _session = session;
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
            invoice => invoice.Schedule is { Count: > 0 },
            _logger,
            index => index.Status == OpenStatus,
            cancellationToken: cancellationToken);
}
