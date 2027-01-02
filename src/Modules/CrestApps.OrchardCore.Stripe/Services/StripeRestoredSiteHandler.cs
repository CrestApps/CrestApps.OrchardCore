using System.Globalization;
using CrestApps.OrchardCore.Hosting;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Stripe.Core;
using CrestApps.OrchardCore.Stripe.Endpoints;
using CrestApps.OrchardCore.Stripe.Indexes;
using CrestApps.OrchardCore.Stripe.Models;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using CrestApps.OrchardCore.YesSql.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Modules;
using Stripe;
using YesSql;

namespace CrestApps.OrchardCore.Stripe.Services;

/// <summary>
/// Asks Stripe what happened since the moment a site was restored to, and handles each event as its webhook would have. So
/// a renewal that was paid meanwhile keeps its subscription, and an invoice whose saved card was charged isn't charged
/// again.
/// </summary>
public sealed class StripeRestoredSiteHandler : IRestoredSiteHandler
{
    private const int PageSize = 100;

    // Stripe lists the events of the last 30 days.
    private static readonly TimeSpan _eventsKept = TimeSpan.FromDays(30);

    // The clocks of two servers differ, and an event already handled is left out.
    private static readonly TimeSpan _margin = TimeSpan.FromMinutes(10);

    private readonly StripeClient _client;
    private readonly IOptionsMonitor<StripeOptions> _options;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="StripeRestoredSiteHandler"/> class.
    /// </summary>
    /// <param name="client">The Stripe API.</param>
    /// <param name="options">The Stripe settings.</param>
    /// <param name="scopeFactory">Makes a scope for each event.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="logger">The logger.</param>
    public StripeRestoredSiteHandler(
        StripeClient client,
        IOptionsMonitor<StripeOptions> options,
        IServiceScopeFactory scopeFactory,
        IClock clock,
        ILogger<StripeRestoredSiteHandler> logger)
    {
        _client = client;
        _options = options;
        _scopeFactory = scopeFactory;
        _clock = clock;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task CatchUpAsync(DateTime restorePointUtc, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(_options.CurrentValue.ApiKey))
        {
            return;
        }

        if (restorePointUtc < _clock.UtcNow - _eventsKept)
        {
            _logger.LogWarning("The site was restored to {RestorePoint:O}, and Stripe lists only the events of the last 30 days. Compare the older payments in the Stripe dashboard with the site.", restorePointUtc);
        }

        var failed = 0;

        foreach (var stripeEvent in await ListEventsAsync(restorePointUtc - _margin, cancellationToken))
        {
            try
            {
                await UnitOfWork.RunAsync(_scopeFactory, services => HandleAsync(services, stripeEvent, cancellationToken));
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // The others are handled all the same, as one that fails may not be about a payment that matters.
                _logger.LogError(exception, "The Stripe event '{EventId}' of type '{EventType}' could not be handled after the site was restored.", stripeEvent.Id, stripeEvent.Type);
                failed++;
            }
        }

        if (failed > 0)
        {
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"{failed} events of Stripe could not be handled."));
        }
    }

    // Oldest first, as they happened. Stripe answers newest first.
    private async Task<List<Event>> ListEventsAsync(DateTime sinceUtc, CancellationToken cancellationToken)
    {
        var events = new List<Event>();
        var options = new EventListOptions
        {
            Created = new DateRangeOptions { GreaterThanOrEqual = sinceUtc },
            Types = [.. CreateWebhookEndpoint.SupportedEvents],
            Limit = PageSize,
        };

        await foreach (var stripeEvent in new EventService(_client).ListAutoPagingAsync(options, cancellationToken: cancellationToken))
        {
            events.Add(stripeEvent);
        }

        events.Reverse();

        return events;
    }

    private async Task HandleAsync(IServiceProvider services, Event stripeEvent, CancellationToken cancellationToken)
    {
        var session = services.GetRequiredService<ISession>();

        if (await session.QueryIndex<ProcessedStripeWebhookEventIndex>(index => index.EventId == stripeEvent.Id).FirstOrDefaultAsync(cancellationToken) is not null)
        {
            return;
        }

        if (stripeEvent.Type == EventTypes.PaymentIntentSucceeded && stripeEvent.Data.Object is PaymentIntent payment)
        {
            await RecordAsync(services, payment, cancellationToken);
        }

        await CreateWebhookEndpoint.DispatchAsync(stripeEvent, services.GetServices<IPaymentEvent>(), cancellationToken);
        await session.SaveAsync(new ProcessedStripeWebhookEvent
        {
            EventId = stripeEvent.Id,
            EventType = stripeEvent.Type,
            ProcessedUtc = _clock.UtcNow,
        }, cancellationToken: cancellationToken);
    }

    private async Task RecordAsync(IServiceProvider services, PaymentIntent payment, CancellationToken cancellationToken)
    {
        // A Stripe account can serve more than this site, and a renewal comes with its invoice.
        if (payment.Metadata?.GetValueOrDefault(StripeAttemptMetadata.AttemptId) is not { Length: > 0 } attemptId || services.GetService<IRestoredPaymentRecorder>() is not { } payments)
        {
            return;
        }

        var restored = new RestoredPayment
        {
            PaymentAttemptId = attemptId,
            SessionId = payment.Metadata.GetValueOrDefault(StripeAttemptMetadata.SessionId),
            ReferenceType = payment.Metadata.GetValueOrDefault(StripeAttemptMetadata.ReferenceType),
            ReferenceId = payment.Metadata.GetValueOrDefault(StripeAttemptMetadata.ReferenceId),
            ProviderKey = StripeConstants.ProcessorKey,
            ProviderReference = payment.Id,
            GatewayMode = payment.Livemode ? GatewayMode.Live : GatewayMode.Testing,
            Amount = decimal.TryParse(payment.Metadata.GetValueOrDefault(StripeAttemptMetadata.Amount), NumberStyles.Number, CultureInfo.InvariantCulture, out var amount)
                ? amount
                : StripeCurrency.FromMinorUnits(payment.AmountReceived, payment.Currency),
            Currency = payment.Currency?.ToUpperInvariant(),
            IsOffSession = payment.Metadata.GetValueOrDefault(StripeCheckoutPaymentProvider.OffSessionMetadataKey) == "true",
            PaidUtc = payment.Created.ToUniversalTime(),
        };

        if (!await payments.RecordAsync(restored, cancellationToken))
        {
            _logger.LogWarning(
                "Stripe took the payment '{PaymentIntentId}' of {Amount} {Currency} after the moment the site was restored to, and the site no longer has what it was for. Look at it in the Stripe dashboard.",
                payment.Id,
                restored.Amount,
                restored.Currency);
        }
    }
}
