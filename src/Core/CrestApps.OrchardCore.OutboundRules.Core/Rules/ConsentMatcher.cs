using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.Consent.Grants;
using CrestApps.OrchardCore.OutboundRules.Data.Parameters;
using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.OutboundRules.Models;

namespace CrestApps.OrchardCore.OutboundRules.Core.Rules;

/// <summary>
/// Compares a consent on record with what a contact needs.
/// </summary>
public static class ConsentMatcher
{
    // How far a consent got before it failed: the one that failed last explains best what is missing.
    private static readonly string[] _order =
    [
        OutboundReasonCodes.ConsentMissing,
        OutboundReasonCodes.ConsentForAnotherChannel,
        OutboundReasonCodes.ConsentForAnotherPurpose,
        OutboundReasonCodes.ConsentForAnotherSeller,
        OutboundReasonCodes.ConsentRevoked,
        OutboundReasonCodes.ConsentEnded,
        OutboundReasonCodes.ConsentTooWeak,
        OutboundReasonCodes.ConsentLacksTechnology,
        OutboundReasonCodes.Passed,
    ];

    /// <summary>
    /// Returns the consent that serves, or why none does.
    /// </summary>
    /// <param name="grants">The consents on record.</param>
    /// <param name="request">The contact.</param>
    /// <param name="parameters">What the rule needs.</param>
    /// <param name="nowUtc">The time the contact is judged for.</param>
    public static (string ReasonCode, ConsentGrantFact Grant) Find(
        IEnumerable<ConsentGrantFact> grants,
        OutboundContactRequest request,
        ConsentParameters parameters,
        DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(grants);
        ArgumentNullException.ThrowIfNull(parameters);

        var best = OutboundReasonCodes.ConsentMissing;
        ConsentGrantFact bestGrant = null;

        foreach (var grant in grants)
        {
            var reason = Judge(grant, request, parameters, nowUtc);

            if (Array.IndexOf(_order, reason) > Array.IndexOf(_order, best))
            {
                best = reason;
                bestGrant = grant;
            }
        }

        return (best, bestGrant);
    }

    /// <summary>
    /// Returns the consent that sets a rule aside, or <see langword="null"/>.
    /// </summary>
    /// <param name="waivers">The consents that do.</param>
    /// <param name="grants">The consents on record.</param>
    /// <param name="request">The contact.</param>
    /// <param name="nowUtc">The time the contact is judged for.</param>
    public static ConsentGrantFact FindWaiver(
        IEnumerable<ConsentWaiver> waivers,
        IReadOnlyCollection<ConsentGrantFact> grants,
        OutboundContactRequest request,
        DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(waivers);

        foreach (var waiver in waivers)
        {
            foreach (var grant in grants ?? [])
            {
                if (JudgeBasics(grant, request, nowUtc) is not null)
                {
                    continue;
                }

                // A dealing the law names, such as a purchase, is proven by a record of that dealing only. Without a
                // name any consent of that kind or a stronger one serves.
                var serves = waiver.Kind == ConsentGrantKind.Implied && !string.IsNullOrEmpty(waiver.Basis)
                    ? grant.Kind == ConsentGrantKind.Implied && string.Equals(waiver.Basis, grant.Basis, StringComparison.OrdinalIgnoreCase)
                    : grant.Kind >= waiver.Kind;

                if (serves && (waiver.WithinMonths is null || nowUtc < grant.GivenUtc.AddMonths(waiver.WithinMonths.Value)))
                {
                    return grant;
                }
            }
        }

        return null;
    }

    private static string Judge(
        ConsentGrantFact grant,
        OutboundContactRequest request,
        ConsentParameters parameters,
        DateTime nowUtc)
    {
        var problem = JudgeBasics(grant, request, nowUtc);

        if (problem is not null)
        {
            return problem;
        }

        if (grant.Kind < parameters.Kind)
        {
            return OutboundReasonCodes.ConsentTooWeak;
        }

        if (grant.Kind == ConsentGrantKind.Implied)
        {
            if (string.IsNullOrEmpty(grant.Basis) || !TryGetMonths(parameters.ImpliedMonths, grant.Basis, out var months))
            {
                return OutboundReasonCodes.ConsentTooWeak;
            }

            if (nowUtc >= grant.GivenUtc.AddMonths(months))
            {
                return OutboundReasonCodes.ConsentEnded;
            }
        }

        if (parameters.NamesTechnology && !NamesTechnologies(grant, request))
        {
            return OutboundReasonCodes.ConsentLacksTechnology;
        }

        return OutboundReasonCodes.Passed;
    }

    private static string JudgeBasics(ConsentGrantFact grant, OutboundContactRequest request, DateTime nowUtc)
    {
        if (!string.Equals(grant.Channel, request.Channel, StringComparison.OrdinalIgnoreCase))
        {
            return OutboundReasonCodes.ConsentForAnotherChannel;
        }

        if (!CoversPurpose(grant, request.Purpose))
        {
            return OutboundReasonCodes.ConsentForAnotherPurpose;
        }

        if (!string.Equals(grant.Seller ?? string.Empty, request.Seller ?? string.Empty, StringComparison.OrdinalIgnoreCase))
        {
            return OutboundReasonCodes.ConsentForAnotherSeller;
        }

        if (grant.RevokedUtc is not null && grant.RevokedUtc <= nowUtc)
        {
            return OutboundReasonCodes.ConsentRevoked;
        }

        if (grant.EndsUtc is not null && grant.EndsUtc <= nowUtc)
        {
            return OutboundReasonCodes.ConsentEnded;
        }

        return null;
    }

    private static bool CoversPurpose(ConsentGrantFact grant, string purpose)
        => grant.Purposes.Contains(purpose, StringComparer.OrdinalIgnoreCase) ||
            // Who agreed to be sold something also agreed to be told something.
            (string.Equals(purpose, ConsentPurposes.Informational, StringComparison.OrdinalIgnoreCase) &&
                grant.Purposes.Contains(ConsentPurposes.Marketing, StringComparer.OrdinalIgnoreCase));

    private static bool NamesTechnologies(ConsentGrantFact grant, OutboundContactRequest request)
    {
        var isCall = string.Equals(request.Channel, ConsentChannels.Phone, StringComparison.OrdinalIgnoreCase);

        return Names(OutboundTechnology.ArtificialVoice, isCall && (request.Technology == OutboundTechnology.None || (request.Technology & (OutboundTechnology.ArtificialVoice | OutboundTechnology.AIConversation)) != 0)) &&
            Names(OutboundTechnology.PrerecordedVoice, isCall && request.Technology.HasFlag(OutboundTechnology.PrerecordedVoice)) &&
            Names(OutboundTechnology.AutomatedDialing, request.Technology == OutboundTechnology.None || (request.Technology & (OutboundTechnology.AutomatedDialing | OutboundTechnology.BulkMessage)) != 0);

        bool Names(OutboundTechnology technology, bool isNeeded)
            => !isNeeded || grant.Technologies.Contains(technology.ToString(), StringComparer.OrdinalIgnoreCase);
    }

    private static bool TryGetMonths(Dictionary<string, int> months, string basis, out int value)
    {
        // Read from JSON the dictionary has lost its comparer.
        foreach (var (name, count) in months)
        {
            if (string.Equals(name, basis, StringComparison.OrdinalIgnoreCase))
            {
                value = count;

                return true;
            }
        }

        value = 0;

        return false;
    }
}
