using CrestApps.OrchardCore.OutboundRules.Services;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.OutboundRules.Core.Services;

/// <summary>
/// Writes what came of an attempt into its decision. A report that can't be written is logged and not thrown: the
/// contact was made already, and it counts as an attempt with an unknown end.
/// </summary>
public sealed class OutboundAttemptReporter :
    IOutboundAttemptReporter,
    IOutboundObligationReporter
{
    // How long to ring and what to say when nobody is there are only due in calls that weren't answered or were abandoned;
    // the dialer measures both.
    private static readonly string[] _dutiesOfThePath =
    [
        OutboundObligationKinds.MinimumRingSeconds,
        OutboundObligationKinds.AbandonedCallMessage,
    ];

    private readonly IOutboundDecisionStore _store;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboundAttemptReporter"/> class.
    /// </summary>
    /// <param name="store">Keeps the decisions.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="logger">The logger.</param>
    public OutboundAttemptReporter(
        IOutboundDecisionStore store,
        IClock clock,
        ILogger<OutboundAttemptReporter> logger)
    {
        _store = store;
        _clock = clock;
        _logger = logger;
    }

    /// <inheritdoc/>
    public Task ReportAsync(
        OutboundPermit permit,
        OutboundAttemptState state,
        string providerReference = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(permit);

        return ChangeAsync(permit.AttemptKey, record =>
        {
            // A report about an older permit says nothing about the newer one.
            if (!string.Equals(record.Permit?.Id, permit.Id, StringComparison.Ordinal))
            {
                return false;
            }

            record.ProviderReference = providerReference ?? record.ProviderReference;

            if (state == OutboundAttemptState.NotAccepted)
            {
                // Nobody was reached, so the attempt can be made again.
                foreach (var role in record.Permit.UsedRoles)
                {
                    record.UsedRoles.Remove(role);
                }

                if (record.UsedRoles.Count > 0)
                {
                    return true;
                }

                record.AttemptedUtc = null;
            }
            else if (state == OutboundAttemptState.Unknown && record.AttemptState == OutboundAttemptState.Accepted)
            {
                return false;
            }

            record.AttemptState = state;

            return true;
        }, cancellationToken);
    }

    /// <inheritdoc/>
    public Task ReportDoneAsync(string attemptKey, string kind, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(kind);

        return ChangeAsync(attemptKey, record =>
        {
            if (!record.DoneObligations.Add(kind))
            {
                return false;
            }

            record.MissedObligations = [.. record.MissedObligations.Where(missed => !string.Equals(missed, kind, StringComparison.Ordinal))];

            return true;
        }, cancellationToken);
    }

    /// <inheritdoc/>
    public Task ReportEndedAsync(string attemptKey, bool wasAnswered, CancellationToken cancellationToken = default)
        => ChangeAsync(attemptKey, record =>
        {
            if (record.EndedUtc is not null)
            {
                return false;
            }

            record.EndedUtc = _clock.UtcNow;

            if (wasAnswered)
            {
                record.MissedObligations = record.Obligations
                    .Select(obligation => obligation.Kind)
                    .Where(kind => !_dutiesOfThePath.Contains(kind) && !record.DoneObligations.Contains(kind))
                    .ToArray();
            }

            return true;
        }, cancellationToken);

    private async Task ChangeAsync(
        string attemptKey,
        Func<Models.OutboundDecisionRecord, bool> change,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(attemptKey))
        {
            return;
        }

        try
        {
            await _store.SaveAsync(attemptKey, create: null, change, cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogError(exception, "What came of an outbound attempt couldn't be stored with its decision.");
        }
    }
}
