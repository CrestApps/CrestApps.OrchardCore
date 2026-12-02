using System.Net.Mail;

namespace CrestApps.OrchardCore.Emails;

/// <summary>
/// The one rule for comparing, checking and de-duplicating e-mail addresses, so every module matches an address the
/// same way (consent, coupons, mailing lists, contacts, the e-mail channel and its suppression list). Two spellings of
/// the same mailbox must meet, or one customer's e-mails fork into several threads and an opt-out is missed.
/// </summary>
public static class EmailAddresses
{
    /// <summary>
    /// The longest address a mail server accepts (RFC 5321 path limit).
    /// </summary>
    public const int MaxLength = 254;

    private const string MailtoPrefix = "mailto:";

    private static readonly string[] _gmailDomains = ["gmail.com", "googlemail.com"];

    /// <summary>
    /// Brings an email address into its canonical form: the bare address, without a display name, a <c>mailto:</c>
    /// prefix or surrounding angle brackets, trimmed and in lower case.
    /// </summary>
    /// <remarks>
    /// The local part of an address is case-sensitive by the letter of RFC 5321, but no mail system in use treats it
    /// so, and every contact center and help desk matches addresses without regard to case. Sub-addresses
    /// (<c>name+tag@</c>) are kept, because they are how many people route their own mail.
    /// </remarks>
    /// <param name="address">The address as it was received or typed, for example <c>"Ann Lee" &lt;Ann@Example.com&gt;</c>.</param>
    /// <returns>The canonical address, or <see langword="null"/> when <paramref name="address"/> is empty.</returns>
    public static string Normalize(string address)
    {
        if (string.IsNullOrWhiteSpace(address))
        {
            return null;
        }

        var value = address.Trim();

        // A display-name form ("Ann" <ann@example.com>) keeps the address between its angle brackets: the first '<'
        // outside a quoted string, to the '>' that ends the value. A quoted local part may itself hold angle brackets
        // ("<jane@bigcorp.com>"@attacker.com), and reading those as the address would let a sender take on someone else's.
        var open = IndexOfUnquoted(value, '<');

        if (open >= 0 && value[^1] == '>')
        {
            value = value.Substring(open + 1, value.Length - open - 2).Trim();
        }

        if (value.StartsWith(MailtoPrefix, StringComparison.OrdinalIgnoreCase))
        {
            value = value.Substring(MailtoPrefix.Length);

            // A mailto link can carry a query (?subject=...), which is not part of the address.
            var query = value.IndexOf('?');

            if (query >= 0)
            {
                value = value.Substring(0, query);
            }
        }

        // A stray angle bracket left at either end of a typed address (<ann@example.com) is repaired. Quotes are never
        // removed: a sender can write "jane@bigcorp.com" or 'jane@bigcorp.com' as its whole address, which is not
        // jane@bigcorp.com to any mail system, and stripping the quotes would make it so here. IsUsable refuses them.
        value = value.Trim().Trim('<', '>').Trim();

        return value.Length == 0
            ? null
            : value.ToLowerInvariant();
    }

    // The index of the first occurrence of a character outside a quoted string, honoring backslash escapes in quotes.
    private static int IndexOfUnquoted(string value, char character)
    {
        var quoted = false;

        for (var i = 0; i < value.Length; i++)
        {
            var current = value[i];

            if (quoted && current == '\\')
            {
                i++;

                continue;
            }

            if (current == '"')
            {
                quoted = !quoted;

                continue;
            }

            if (!quoted && current == character)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    /// Returns whether the value, as a person typed it into a form, is one plain e-mail address (no display name, no
    /// list), with a domain that has a dot, no longer than <see cref="MaxLength"/>. An address read from a message or a
    /// record is checked with <see cref="IsUsable"/> instead.
    /// </summary>
    /// <param name="address">The address to check.</param>
    public static bool IsValid(string address)
    {
        if (string.IsNullOrWhiteSpace(address))
        {
            return false;
        }

        var trimmed = address.Trim();

        if (trimmed.Length > MaxLength || trimmed.Any(char.IsWhiteSpace))
        {
            return false;
        }

        if (!MailAddress.TryCreate(trimmed, out var parsed) || !string.Equals(parsed.Address, trimmed, StringComparison.Ordinal))
        {
            return false;
        }

        var host = parsed.Host;

        return !string.IsNullOrEmpty(parsed.User)
            && host.Contains('.', StringComparison.Ordinal)
            && !host.StartsWith('.')
            && !host.EndsWith('.');
    }

    /// <summary>
    /// Returns a key that is the same for the aliases of one mailbox: the normalized address with a <c>+tag</c> removed
    /// from the local part, and, for Gmail, the dots removed and <c>googlemail.com</c> read as <c>gmail.com</c>. Use it
    /// only to notice that one person signed up again (for example to give a welcome offer once); never send to it.
    /// </summary>
    /// <param name="address">The address as the person typed it.</param>
    public static string AbuseKey(string address)
    {
        var normalized = Normalize(address);

        if (normalized is null)
        {
            return null;
        }

        var at = normalized.LastIndexOf('@');

        if (at <= 0 || at == normalized.Length - 1)
        {
            return normalized;
        }

        var local = normalized[..at];
        var domain = normalized[(at + 1)..];
        var plus = local.IndexOf('+', StringComparison.Ordinal);

        if (plus > 0)
        {
            local = local[..plus];
        }

        if (_gmailDomains.Contains(domain, StringComparer.Ordinal))
        {
            local = local.Replace(".", string.Empty, StringComparison.Ordinal);
            domain = _gmailDomains[0];
        }

        return $"{local}@{domain}";
    }

    /// <summary>
    /// Returns each address as it was given, trimmed, and in its canonical form: the values to look for where an address
    /// may be stored as it was typed (a contact's primary email) or in its canonical form (a destination, a message, the
    /// delivery log). The values are kept apart by exact spelling, because PostgreSQL and SQLite compare text by case,
    /// so a canonical form that differs from the given one only in case is a value of its own.
    /// </summary>
    /// <param name="addresses">The addresses, in any form <see cref="Normalize"/> accepts.</param>
    /// <returns>The distinct spellings; empty when no address was given.</returns>
    public static string[] WithCanonicalForms(IEnumerable<string> addresses)
        => (addresses ?? [])
            .Where(address => !string.IsNullOrWhiteSpace(address))
            .SelectMany(address => new[] { address.Trim(), Normalize(address) })
            .Where(value => !string.IsNullOrEmpty(value))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

    /// <summary>
    /// Determines whether an address read from a message, a provider or a stored record, in any form <see cref="Normalize"/>
    /// accepts, is shaped like an email address: one <c>@</c> with a local part before it and a
    /// dotted host name of letters, digits and hyphens after it, and no whitespace, double quotes or angle brackets. A
    /// quoted local part is legal but unused by real mailboxes, and it is how a sender would dress one address up as
    /// another; so is a single quote around the address, which leaves a domain with no DMARC policy of its own. The
    /// provider is the authority on whether the mailbox exists.
    /// </summary>
    /// <param name="address">The address to check, in any form <see cref="Normalize"/> accepts.</param>
    /// <returns><see langword="true"/> when the address is usable.</returns>
    public static bool IsUsable(string address)
    {
        var normalized = Normalize(address);

        if (string.IsNullOrEmpty(normalized) ||
            normalized.Length > MaxLength ||
            normalized.Any(character => char.IsWhiteSpace(character) || character is '<' or '>' or '"'))
        {
            return false;
        }

        var at = normalized.IndexOf('@');

        if (at <= 0 || at != normalized.LastIndexOf('@') || at == normalized.Length - 1)
        {
            return false;
        }

        var localPart = normalized.Substring(0, at);
        var domain = normalized.Substring(at + 1);

        // An apostrophe is legal inside a local part (o'brien@example.com), but not around it.
        if (localPart[0] == '\'' || localPart[^1] == '\'')
        {
            return false;
        }

        return domain.All(character => char.IsLetterOrDigit(character) || character is '.' or '-') &&
            domain.Contains('.') &&
            !domain.StartsWith('.') &&
            !domain.EndsWith('.') &&
            !domain.Contains("..", StringComparison.Ordinal);
    }
}
