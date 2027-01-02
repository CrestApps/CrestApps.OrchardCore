using CrestApps.OrchardCore.Core.Deployments;
using System.Globalization;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Rates;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Reports.Designer.DataSources;
using CrestApps.OrchardCore.Webhooks;
using Json.Schema;
using Microsoft.Extensions.DependencyInjection;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Invoicing.Estimates;

/// <summary>
/// Publishes the estimate webhook events, each with a stable id.
/// </summary>
internal sealed class EstimateWebhookObserver : IEstimateObserver
{
    private readonly IWebhookPublisher _publisher;

    public EstimateWebhookObserver(IWebhookPublisher publisher)
    {
        _publisher = publisher;
    }

    public Task SentAsync(Estimate estimate, CancellationToken cancellationToken = default)
        => PublishAsync(InvoicingConstants.WebhookEvents.EstimateSent, estimate, null, $"evt_estimate-sent_{estimate.ItemId}", cancellationToken);

    public Task AcceptedAsync(Estimate estimate, CancellationToken cancellationToken = default)
        => PublishAsync(InvoicingConstants.WebhookEvents.EstimateAccepted, estimate, null, $"evt_estimate-accepted_{estimate.ItemId}", cancellationToken);

    public Task DeclinedAsync(Estimate estimate, CancellationToken cancellationToken = default)
        => PublishAsync(InvoicingConstants.WebhookEvents.EstimateDeclined, estimate, null, $"evt_estimate-declined_{estimate.ItemId}", cancellationToken);

    public Task ExpiredAsync(Estimate estimate, CancellationToken cancellationToken = default)
        => PublishAsync(InvoicingConstants.WebhookEvents.EstimateExpired, estimate, null, $"evt_estimate-expired_{estimate.ItemId}", cancellationToken);

    public Task ConvertedAsync(Estimate estimate, Invoice invoice, CancellationToken cancellationToken = default)
        => PublishAsync(InvoicingConstants.WebhookEvents.EstimateConverted, estimate, new { invoiceId = invoice.ItemId, kind = invoice.Kind.ToString() }, $"evt_estimate-converted_{estimate.ItemId}_{invoice.ItemId}", cancellationToken);

    public Task SectionConvertedAsync(Estimate estimate, EstimateConversionRecord conversion, CancellationToken cancellationToken = default)
        => PublishAsync(InvoicingConstants.WebhookEvents.EstimateSectionConverted, estimate, new { sectionId = conversion.SectionId, target = conversion.Target, targetRef = conversion.TargetRef }, $"evt_estimate-section-converted_{estimate.ItemId}_{conversion.SectionId}", cancellationToken);

    private Task PublishAsync(string eventName, Estimate estimate, object details, string eventId, CancellationToken cancellationToken)
    {
        var party = estimate.BillTo?.Party ?? default;

        return _publisher.PublishAsync(eventName, new
        {
            estimate = new
            {
                id = estimate.ItemId,
                number = estimate.Number,
                status = estimate.Status.ToString(),
                currency = estimate.Currency,
                total = estimate.Totals?.Total ?? 0m,
                billToKind = party.IsEmpty ? null : party.Kind,
                billToId = party.IsEmpty ? null : party.Id,
                billToName = estimate.BillTo?.Contact?.Name,
                expiryDate = estimate.ExpiryDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                acceptedBy = estimate.GetAcceptanceEvidence()?.SignerName,
                invoiceIds = estimate.InvoiceIds.ToArray(),
            },
            details,
        }, eventId, cancellationToken);
    }
}
