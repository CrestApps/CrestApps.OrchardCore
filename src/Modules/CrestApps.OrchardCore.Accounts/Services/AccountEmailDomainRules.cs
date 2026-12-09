using CrestApps.OrchardCore.Accounts.Indexes;

namespace CrestApps.OrchardCore.Accounts.Services;

/// <summary>
/// How the e-mail domains editor reads what was typed: entries split on lines, commas, semicolons and spaces, each made a
/// lower-case domain (an e-mail address gives its domain), entries that are not a domain dropped, and each domain kept
/// once. The editor and the AI tool both call it; which domains an account may claim is checked when the account is
/// saved.
/// </summary>
internal static class AccountEmailDomainRules
{
    private static readonly char[] _separators = ['\n', '\r', ',', ';', ' '];

    /// <summary>
    /// Reads typed entries as domains.
    /// </summary>
    /// <param name="entries">The entries, each of which may hold several separated domains.</param>
    /// <returns>The domains, in the order typed, and the entries that are not a domain.</returns>
    public static (List<string> Domains, List<string> Dropped) Parse(IEnumerable<string> entries)
    {
        var domains = new List<string>();
        var dropped = new List<string>();

        foreach (var entry in (entries ?? []).SelectMany(text => (text ?? string.Empty).Split(_separators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)))
        {
            if (AccountEmailDomainsNormalizer.Normalize(entry) is not { } domain)
            {
                dropped.Add(entry);
            }
            else if (!domains.Contains(domain, StringComparer.Ordinal))
            {
                domains.Add(domain);
            }
        }

        return (domains, dropped);
    }
}
