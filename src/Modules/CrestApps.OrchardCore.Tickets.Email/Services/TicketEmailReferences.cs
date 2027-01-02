using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using CrestApps.Core.Security;

namespace CrestApps.OrchardCore.Tickets.Email.Services;

/// <summary>
/// The signed reference a ticket's e-mails carry, <c>[ref:{ticket id}.{signature}]</c>, which a reply quotes back and so
/// threads to its ticket even when the mail client dropped the thread headers. The signature is a keyed hash with the
/// tenant's key, so a reference cannot be made up to post into another person's ticket.
/// </summary>
public sealed partial class TicketEmailReferences
{
    private const int SignatureLength = 16;

    private readonly IKeyedHasher _hasher;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketEmailReferences"/> class.
    /// </summary>
    /// <param name="hasher">The tenant's keyed hasher.</param>
    public TicketEmailReferences(IKeyedHasher hasher)
    {
        _hasher = hasher;
    }

    /// <summary>
    /// Makes the reference of a ticket, as it is written in its e-mails.
    /// </summary>
    /// <param name="ticketId">The ticket's content item identifier.</param>
    /// <returns>The reference, such as <c>[ref:4x1y….a1b2c3d4e5f6a7b8]</c>.</returns>
    public string Create(string ticketId)
    {
        ArgumentException.ThrowIfNullOrEmpty(ticketId);

        return $"[ref:{ticketId}.{Sign(ticketId)}]";
    }

    /// <summary>
    /// Finds the ticket a reference in some texts names, when its signature is right.
    /// </summary>
    /// <param name="texts">The texts to look in, such as the reply, the quoted history and the subject.</param>
    /// <returns>The ticket's content item identifier, or <see langword="null"/>.</returns>
    public string Find(params string[] texts)
    {
        foreach (var text in texts ?? [])
        {
            if (string.IsNullOrEmpty(text))
            {
                continue;
            }

            foreach (Match match in ReferencePattern().Matches(text))
            {
                var ticketId = match.Groups["id"].Value;
                var expected = Sign(ticketId);

                if (CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(match.Groups["sig"].Value)))
                {
                    return ticketId;
                }
            }
        }

        return null;
    }

    private string Sign(string ticketId)
    {
        var hash = _hasher.Hash(TicketsEmailConstants.ReferencePurpose, ticketId) ?? string.Empty;
        var letters = new string(hash.Where(char.IsAsciiLetterOrDigit).ToArray()).ToLowerInvariant();

        return letters.Length >= SignatureLength
            ? letters[..SignatureLength]
            : letters.PadRight(SignatureLength, '0');
    }

    [GeneratedRegex(@"\[ref:(?<id>[A-Za-z0-9]{10,40})\.(?<sig>[a-z0-9]{16})\]", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ReferencePattern();
}
