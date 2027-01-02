using System.Globalization;
using System.Text;

namespace CrestApps.OrchardCore.TenantHierarchy;

/// <summary>
/// The rules for host names that any tenant made for somebody else must follow, whoever makes it.
/// </summary>
public static class TenantAddresses
{
    /// <summary>
    /// The host labels mail, name, sign-in, file transfer and hosting panel services answer on. A site named after one would take
    /// that name under the domain of the operator, where mail clients, single sign-on or a control panel look for the operator.
    /// </summary>
    public static readonly IReadOnlySet<string> ReservedHostLabels = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "www", "mail", "email", "webmail", "smtp", "imap", "pop", "pop3", "mx", "ns", "ns1", "ns2", "ns3", "ns4", "dns",
        "autodiscover", "autoconfig", "sso", "auth", "oauth", "identity", "cpanel", "whm", "webdisk", "plesk", "ftp", "sftp",
        "vpn", "remote", "owa", "ews", "exchange", "lyncdiscover", "sip", "activesync", "rpc", "mapi", "oab", "ecp",
        "well-known", "_well-known",

        // Browsers and operating systems look these names up on their own: wpad for a proxy configuration, isatap for a
        // tunnel router. A buyer's site answering on one under the operator's domain would be handed that traffic.
        "wpad", "isatap", "localhost",
    };

    /// <summary>
    /// Suggests a host label for a display name: lowercase letters and digits, words joined by hyphens.
    /// </summary>
    /// <param name="displayName">The display name.</param>
    /// <param name="maximumLength">The longest label to return.</param>
    public static string SuggestLabel(string displayName, int maximumLength)
    {
        if (string.IsNullOrWhiteSpace(displayName))
        {
            return string.Empty;
        }

        var builder = new StringBuilder();
        var pendingHyphen = false;

        foreach (var character in displayName.Normalize(NormalizationForm.FormD))
        {
            var lower = char.ToLowerInvariant(character);

            if (lower is (>= 'a' and <= 'z') or (>= '0' and <= '9'))
            {
                if (pendingHyphen && builder.Length > 0)
                {
                    builder.Append('-');
                }

                builder.Append(lower);
                pendingHyphen = false;
            }
            else if (char.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
            {
                pendingHyphen = true;
            }

            if (builder.Length >= maximumLength)
            {
                break;
            }
        }

        return builder.ToString().Trim('-');
    }
}
