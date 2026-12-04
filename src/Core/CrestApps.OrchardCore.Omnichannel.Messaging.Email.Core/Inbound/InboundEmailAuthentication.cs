using System.Text;
using CrestApps.OrchardCore.Omnichannel.Core;
using MimeKit.Cryptography;
using CrestApps.OrchardCore.Emails;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Inbound;

/// <summary>
/// Reads whether an inbound email's <c>From</c> domain was authenticated (DMARC, or a DKIM signature aligned with it) from
/// what the system that received the email reported. Only a report the receiving side wrote is worth anything: a sender
/// can put any header it likes into its own email.
/// </summary>
public static class InboundEmailAuthentication
{
    /// <summary>
    /// The header a receiving mail system stamps with its authentication results (RFC 8601).
    /// </summary>
    public const string AuthenticationResultsHeader = "Authentication-Results";

    /// <summary>
    /// Determines whether an <c>Authentication-Results</c> header reports a DMARC pass for the domain of
    /// <paramref name="fromAddress"/>, for example
    /// <c>mx.example.net; spf=pass smtp.mailfrom=contoso.com; dmarc=pass action=none header.from=contoso.com</c>.
    /// </summary>
    /// <remarks>
    /// Read it only from a header the receiving system added (the topmost one, from a mailbox host that always adds it),
    /// never from one a webhook passes on unchecked, since the sender may have written that one. Pass the header's raw
    /// text, not its decoded value: the host copies text the sender chose (such as the envelope sender) into its own
    /// header, and decoding an encoded word in it can turn it into a result of its own. The header is read with MimeKit's
    /// RFC 8601 parser, which honors quoted strings and comments; a header it cannot read counts as no pass, and so does
    /// one with any DMARC result that is not a pass.
    /// </remarks>
    /// <param name="authenticationResults">The header's raw value.</param>
    /// <param name="fromAddress">The email's <c>From</c> address.</param>
    /// <returns><see langword="true"/> when DMARC passed for the <c>From</c> domain.</returns>
    public static bool HasDmarcPass(string authenticationResults, string fromAddress)
    {
        var domain = GetDomain(fromAddress);

        if (domain is null || !TryParse(authenticationResults, out var results))
        {
            return false;
        }

        var dmarc = results.Results
            .Where(result => string.Equals(result.Method, "dmarc", StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (dmarc.Count == 0 || dmarc.Any(result => !string.Equals(result.Result, "pass", StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        return dmarc.Any(result => result.Properties.Any(property =>
            string.Equals(property.PropertyType, "header", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(property.Property, "from", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(property.Value?.Trim('"', '\'', '<', '>'), domain, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>
    /// Determines whether SendGrid's Inbound Parse <c>dkim</c> field, such as <c>{@contoso.com : pass}</c>, reports a
    /// passing DKIM signature by the domain of <paramref name="fromAddress"/>: a signature aligned with the <c>From</c>
    /// domain, which is what DMARC asks for.
    /// </summary>
    /// <param name="sendGridDkim">The field's value.</param>
    /// <param name="fromAddress">The email's <c>From</c> address.</param>
    /// <returns><see langword="true"/> when a signature by the <c>From</c> domain passed.</returns>
    public static bool HasAlignedDkimPass(string sendGridDkim, string fromAddress)
    {
        var domain = GetDomain(fromAddress);

        if (string.IsNullOrWhiteSpace(sendGridDkim) || domain is null)
        {
            return false;
        }

        foreach (var entry in sendGridDkim.Trim().Trim('{', '}').Split([',', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = entry.LastIndexOf(':');

            if (separator <= 0)
            {
                continue;
            }

            var signer = entry[..separator].Trim().TrimStart('@');
            var result = entry[(separator + 1)..].Trim();

            if (string.Equals(signer, domain, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(result, "pass", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Picks the <c>Authentication-Results</c> header to believe out of an email's headers, topmost first.
    /// </summary>
    /// <remarks>
    /// With no trusted server, the topmost header is taken: a mailbox host that checks DMARC adds its own above any the
    /// sender wrote. With one, only a header whose <c>authserv-id</c> (its first word, RFC 8601) is that server's is taken,
    /// the topmost of them, so on a host that adds no header the sender's own is never read instead. A host removes the
    /// headers that arrive claiming its own <c>authserv-id</c>, as RFC 8601 asks.
    /// </remarks>
    /// <param name="headers">The raw values of the email's <c>Authentication-Results</c> headers, topmost first.</param>
    /// <param name="trustedServerId">The <c>authserv-id</c> of the server whose results are believed, or
    /// <see langword="null"/> to take the topmost header.</param>
    /// <returns>The header's value, or <see langword="null"/> when no header may be believed.</returns>
    internal static string SelectAuthenticationResults(IEnumerable<string> headers, string trustedServerId)
    {
        if (headers is null)
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(trustedServerId))
        {
            return headers.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
        }

        var trusted = trustedServerId.Trim();

        return headers.FirstOrDefault(value => string.Equals(GetServerId(value), trusted, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Reads the <c>authserv-id</c> an <c>Authentication-Results</c> header starts with, such as <c>mx.google.com</c>.
    /// </summary>
    /// <param name="authenticationResults">The header's value.</param>
    /// <returns>The identifier, or <see langword="null"/> when the header names none (Microsoft 365 writes none).</returns>
    internal static string GetServerId(string authenticationResults)
        => TryParse(authenticationResults, out var results) && !string.IsNullOrEmpty(results.AuthenticationServiceIdentifier)
            ? results.AuthenticationServiceIdentifier
            : null;

    private static string GetDomain(string address)
    {
        var normalized = EmailAddresses.Normalize(address);
        var at = normalized?.LastIndexOf('@') ?? -1;

        return at > 0 && at < normalized.Length - 1 ? normalized[(at + 1)..] : null;
    }

    private static bool TryParse(string authenticationResults, out AuthenticationResults results)
    {
        results = null;

        return !string.IsNullOrWhiteSpace(authenticationResults) &&
            AuthenticationResults.TryParse(Encoding.UTF8.GetBytes(authenticationResults), out results);
    }
}
