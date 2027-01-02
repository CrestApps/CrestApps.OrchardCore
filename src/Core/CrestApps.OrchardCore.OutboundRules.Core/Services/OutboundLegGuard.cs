using CrestApps.OrchardCore.OutboundRules.Core.Telemetry;
using CrestApps.OrchardCore.OutboundRules.Services;
using CrestApps.OrchardCore.PhoneNumbers;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.OutboundRules.Core.Services;

/// <summary>
/// Uses permits. The use is written with a version check before the adapter calls its carrier, so of two nodes with the
/// same permit one is told no.
/// </summary>
public sealed class OutboundLegGuard : IOutboundLegGuard
{
    private readonly IOutboundDecisionStore _store;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboundLegGuard"/> class.
    /// </summary>
    /// <param name="store">Keeps the decisions.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="logger">The logger.</param>
    public OutboundLegGuard(
        IOutboundDecisionStore store,
        IClock clock,
        ILogger<OutboundLegGuard> logger)
    {
        _store = store;
        _clock = clock;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task UseAsync(
        OutboundLeg leg,
        string channel,
        PhoneNumber callerId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(leg);
        ArgumentException.ThrowIfNullOrEmpty(channel);

        if (leg.IsInternal)
        {
            return;
        }

        var permit = leg.Permit;

        if (!string.Equals(permit.Channel, channel, StringComparison.OrdinalIgnoreCase))
        {
            throw Refuse(OutboundPermitProblem.OtherChannel, "The permit is for another channel.");
        }

        if (!MayShow(permit, callerId))
        {
            throw Refuse(OutboundPermitProblem.CallerIdNotPermitted, "The permit doesn't allow the number to show.");
        }

        OutboundPermitProblem? problem = null;

        try
        {
            var record = await _store.SaveAsync(
                permit.AttemptKey,
                create: null,
                record =>
                {
                    var nowUtc = _clock.UtcNow;
                    problem = GetProblem(record.Permit, permit, leg.Role, nowUtc);

                    if (problem is not null)
                    {
                        return false;
                    }

                    record.Permit.UsedRoles.Add(leg.Role);
                    record.UsedRoles[leg.Role] = nowUtc;
                    record.AttemptedUtc ??= nowUtc;
                    record.AttemptState = OutboundAttemptState.Unknown;

                    return true;
                },
                cancellationToken);

            if (record is null)
            {
                problem = OutboundPermitProblem.NotFound;
            }
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogError(exception, "The use of an outbound permit couldn't be stored, so the contact isn't made.");

            throw Refuse(OutboundPermitProblem.Unavailable, "The use of the permit couldn't be stored.");
        }

        if (problem is OutboundPermitProblem found)
        {
            throw Refuse(found, found switch
            {
                OutboundPermitProblem.Expired => "The permit ended before the contact was made.",
                OutboundPermitProblem.AlreadyUsed => "The permit was used already.",
                _ => "A newer decision took the permit's place.",
            });
        }
    }

    private static OutboundPermitProblem? GetProblem(Models.OutboundPermitState state, OutboundPermit permit, string role, DateTime nowUtc)
    {
        if (state is null || !string.Equals(state.Id, permit.Id, StringComparison.Ordinal))
        {
            return OutboundPermitProblem.NotFound;
        }

        if (state.ExpiresUtc <= nowUtc)
        {
            return OutboundPermitProblem.Expired;
        }

        return state.UsedRoles.Contains(role) ? OutboundPermitProblem.AlreadyUsed : null;
    }

    // Without a number the carrier shows its own default, which only fits a permit that names none.
    private static bool MayShow(OutboundPermit permit, PhoneNumber callerId)
        => permit.CallerId == callerId || (callerId.HasValue && permit.PermittedCallerIds.Contains(callerId));

    private static OutboundPermitException Refuse(OutboundPermitProblem problem, string message)
    {
        OutboundRulesTelemetry.RecordPermitRefusal(problem);

        return new OutboundPermitException(problem, message);
    }
}
