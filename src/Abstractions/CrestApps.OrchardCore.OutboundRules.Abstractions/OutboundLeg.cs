namespace CrestApps.OrchardCore.OutboundRules;

/// <summary>
/// The far end of a call a carrier adapter creates: a telephone number with its permit, or an endpoint of one of the
/// site's own users. An adapter takes a leg instead of a text, so a number without a permit can't be dialed.
/// </summary>
public sealed class OutboundLeg
{
    // Too short to be a number, but never an extension: a dialplan may pass them on to the telephone network.
    private static readonly string[] _emergencyCodes = ["911", "933", "112", "999", "000", "110", "119", "988"];
    private static readonly string[] _sipSchemes = ["sips:", "sip:"];

    private OutboundLeg(
        OutboundPermit permit,
        string role,
        string endpoint)
    {
        Permit = permit;
        Role = role;
        Endpoint = endpoint;
    }

    /// <summary>
    /// Gets the permit of a leg to a telephone number, or <see langword="null"/> for an internal leg.
    /// </summary>
    public OutboundPermit Permit { get; }

    /// <summary>
    /// Gets the part the leg has in the attempt, one of <see cref="OutboundLegRoles"/>.
    /// </summary>
    public string Role { get; }

    /// <summary>
    /// Gets what the carrier dials: the number in E.164 form, or the internal endpoint.
    /// </summary>
    public string Endpoint { get; }

    /// <summary>
    /// Gets whether the leg stays inside the site.
    /// </summary>
    public bool IsInternal => Permit is null;

    /// <summary>
    /// Returns a leg to the number a permit is for.
    /// </summary>
    /// <param name="permit">The permit.</param>
    /// <param name="role">The part the leg has in the attempt; the person the attempt is about by default.</param>
    public static OutboundLeg ToNumber(OutboundPermit permit, string role = OutboundLegRoles.Destination)
    {
        ArgumentNullException.ThrowIfNull(permit);
        ArgumentException.ThrowIfNullOrEmpty(role);

        return new OutboundLeg(permit, role, permit.Destination.Value);
    }

    /// <summary>
    /// Returns a leg to an endpoint of one of the site's own users, such as their browser phone.
    /// </summary>
    /// <param name="endpoint">The endpoint.</param>
    /// <exception cref="ArgumentException">The endpoint is a telephone number, which needs a permit.</exception>
    public static OutboundLeg Internal(string endpoint)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(endpoint);

        if (ReachesTelephoneNumber(endpoint))
        {
            throw new ArgumentException("An internal leg can't reach a telephone number. A number needs a permit: use OutboundLeg.ToNumber.", nameof(endpoint));
        }

        return new OutboundLeg(permit: null, OutboundLegRoles.Agent, endpoint.Trim());
    }

    /// <summary>
    /// Makes the leg of an internal endpoint, when it is one.
    /// </summary>
    /// <param name="endpoint">The endpoint, such as the SIP address of somebody's own phone.</param>
    /// <param name="leg">The leg.</param>
    /// <returns>Whether the endpoint is internal; one that reaches a telephone number, or none at all, isn't.</returns>
    public static bool TryInternal(string endpoint, out OutboundLeg leg)
    {
        leg = string.IsNullOrWhiteSpace(endpoint) || ReachesTelephoneNumber(endpoint) ? null : Internal(endpoint);

        return leg is not null;
    }

    /// <summary>
    /// Returns whether an endpoint reaches a telephone number: a number in any notation, a <c>tel:</c> address, or a
    /// SIP address whose user is one. An emergency code counts as one too.
    /// </summary>
    /// <param name="endpoint">The endpoint.</param>
    public static bool ReachesTelephoneNumber(string endpoint)
    {
        if (string.IsNullOrWhiteSpace(endpoint))
        {
            return false;
        }

        // A SIP user may be written with escapes: %31 is a 1.
        var value = Uri.UnescapeDataString(endpoint).Trim();

        var host = value.IndexOf('@', StringComparison.Ordinal);

        if (host >= 0)
        {
            value = value[..host];
        }

        // A technology and a trunk, such as the PJSIP/, Local/ and PJSIP/trunk/ of Asterisk.
        var technology = value.LastIndexOf('/');

        if (technology >= 0)
        {
            value = value[(technology + 1)..];
        }

        if (value.StartsWith("tel:", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        foreach (var scheme in _sipSchemes)
        {
            if (value.StartsWith(scheme, StringComparison.OrdinalIgnoreCase))
            {
                value = value[scheme.Length..];

                break;
            }
        }

        var parameters = value.IndexOf(';', StringComparison.Ordinal);

        if (parameters >= 0)
        {
            value = value[..parameters];
        }

        var digits = 0;

        foreach (var character in value)
        {
            if (char.IsAsciiDigit(character))
            {
                digits++;
            }
            else if (character is not ('+' or '-' or '.' or ' ' or '(' or ')' or ',' or '*' or '#'))
            {
                return false;
            }
        }

        // An extension is short; a number that reaches the telephone network isn't.
        return digits >= 7 ||
            (digits > 0 && value.StartsWith('+')) ||
            _emergencyCodes.Contains(value, StringComparer.Ordinal);
    }
}
