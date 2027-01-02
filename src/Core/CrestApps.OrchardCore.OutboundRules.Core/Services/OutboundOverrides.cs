using System.Security.Claims;
using CrestApps.OrchardCore.OutboundRules.Core.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.OutboundRules.Core.Services;

/// <summary>
/// Lets a person set the refusal of their own call aside. It counts for one number and one attempt, needs a reason, ends
/// by itself, and stays with the decision. Nobody can set aside a stop, an emergency number or rules that ran out, and
/// no program can set anything aside.
/// </summary>
public sealed class OutboundOverrides
{
    /// <summary>
    /// The most characters a reason has.
    /// </summary>
    public const int MaximumReasonLength = 500;

    private static readonly TimeSpan _lifetime = TimeSpan.FromMinutes(15);

    private readonly IOutboundDecisionStore _store;
    private readonly IAuthorizationService _authorizationService;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboundOverrides"/> class.
    /// </summary>
    /// <param name="store">The decisions.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public OutboundOverrides(
        IOutboundDecisionStore store,
        IAuthorizationService authorizationService,
        IClock clock,
        IStringLocalizer<OutboundOverrides> stringLocalizer)
    {
        _store = store;
        _authorizationService = authorizationService;
        _clock = clock;
        S = stringLocalizer;
    }

    /// <summary>
    /// Returns whether a user may set refusals aside: a person who signed in themselves and has the permission.
    /// </summary>
    /// <param name="user">The user.</param>
    public async Task<bool> MayOverrideAsync(ClaimsPrincipal user)
        => user is not null &&
            user.Identities.Any(identity => identity.IsAuthenticated && identity.AuthenticationType == IdentityConstants.ApplicationScheme) &&
            await _authorizationService.AuthorizeAsync(user, OutboundRulesPermissions.OverrideOutboundRules);

    /// <summary>
    /// Sets aside every refusal of an attempt the user made, so that they can make the same attempt again.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="decisionId">The decision that refused.</param>
    /// <param name="reason">Why the contact is right all the same.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    public async Task<OutboundOverrideResult> CreateAsync(
        ClaimsPrincipal user,
        string decisionId,
        string reason,
        CancellationToken cancellationToken = default)
    {
        if (!await MayOverrideAsync(user))
        {
            return Forbidden();
        }

        var given = reason?.Trim();

        if (string.IsNullOrEmpty(given))
        {
            return Failed(S["Say why the call is right all the same."]);
        }

        if (given.Length > MaximumReasonLength)
        {
            return Failed(S["The reason is at most {0} characters.", MaximumReasonLength]);
        }

        var userId = user.FindFirstValue(ClaimTypes.NameIdentifier);
        var known = await _store.FindByIdAsync(decisionId, cancellationToken);

        // Somebody else's attempt is answered like one that doesn't exist.
        if (known?.Request is null || string.IsNullOrEmpty(userId) || !string.Equals(known.Request.ActorUserId, userId, StringComparison.Ordinal))
        {
            return Forbidden();
        }

        var wasSetAside = false;

        await _store.SaveAsync(known.AttemptKey, create: null, record =>
        {
            wasSetAside = false;

            var refusals = record.ToDecision().OverridableResults;

            if (refusals.Count == 0 ||
                record.AttemptedUtc is not null ||
                record.Request.Technology.IsAutomated() ||
                !record.Request.Destination.HasValue)
            {
                return false;
            }

            wasSetAside = true;

            var nowUtc = _clock.UtcNow;

            record.Overrides =
            [
                .. record.Overrides,
                .. refusals.Select(refusal => refusal.RuleId).Distinct(StringComparer.Ordinal).Select(ruleId => new OutboundOverride
                {
                    RuleId = ruleId,
                    Destination = record.Request.Destination,
                    Reason = given,
                    UserId = userId,
                    UserName = user.Identity?.Name,
                    CreatedUtc = nowUtc,
                    ExpiresUtc = nowUtc + _lifetime,
                }),
            ];

            return true;
        }, cancellationToken);

        return wasSetAside ? new OutboundOverrideResult() : Failed(S["This refusal is final. The call can't be made."]);
    }

    private OutboundOverrideResult Forbidden()
        => new()
        {
            Error = S["You can't set this refusal aside."],
            IsForbidden = true,
        };

    private static OutboundOverrideResult Failed(LocalizedString error)
        => new() { Error = error };
}
