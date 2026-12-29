using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using CrestApps.OrchardCore.Tickets.Email.Indexes;
using CrestApps.OrchardCore.Tickets.Email.Models;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Tickets.Email.Services;

/// <summary>
/// The e-mail threads of tickets: which ticket an e-mail's <c>Message-ID</c> belongs to, and the address and headers a
/// ticket's answers thread under.
/// </summary>
public interface ITicketEmailThreads
{
    /// <summary>
    /// Finds the e-mails of tickets' threads that have one of some <c>Message-ID</c>s. A sender chooses the id of their
    /// e-mail, so several tickets may have one with the same id, and one the site did not send proves nothing by itself.
    /// </summary>
    /// <param name="messageIds">The <c>Message-ID</c>s, the most relevant first.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The e-mails in the order of the ids, those the site sent before the others with the same id. Each id is
    /// looked up only when the e-mails before it were read, so a caller who stops early asks for no more.</returns>
    IAsyncEnumerable<TicketEmailMessage> FindMessagesAsync(IEnumerable<string> messageIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the e-mail thread of a ticket.
    /// </summary>
    /// <param name="ticketId">The ticket.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The thread, or <see langword="null"/> when the ticket did not come by e-mail.</returns>
    Task<TicketEmailThread> GetThreadAsync(string ticketId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records an e-mail of a ticket's thread.
    /// </summary>
    /// <param name="ticketId">The ticket.</param>
    /// <param name="addressId">The address the thread's mail goes through, recorded when the thread starts.</param>
    /// <param name="messageId">The e-mail's <c>Message-ID</c>.</param>
    /// <param name="subject">The e-mail's subject, recorded when the thread starts.</param>
    /// <param name="outbound">Whether the site sent it.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The thread.</returns>
    Task<TicketEmailThread> RecordAsync(string ticketId, string addressId, string messageId, string subject, bool outbound, CancellationToken cancellationToken = default);
}

/// <summary>
/// The default <see cref="ITicketEmailThreads"/>, kept in the service desk's collection, in the caller's unit of work.
/// </summary>
public sealed class TicketEmailThreads : ITicketEmailThreads
{
    /// <summary>
    /// The most <c>Message-ID</c>s kept for a thread's <c>References</c> header.
    /// </summary>
    public const int MaxReferences = 20;

    private const string Collection = TicketsConstants.CollectionName;

    private readonly ISession _session;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketEmailThreads"/> class.
    /// </summary>
    /// <param name="session">The YesSql session.</param>
    /// <param name="clock">The clock.</param>
    public TicketEmailThreads(ISession session, IClock clock)
    {
        _session = session;
        _clock = clock;
    }

    /// <summary>
    /// Makes the key a <c>Message-ID</c> is indexed under: the id without angle brackets, or its hash when it is longer
    /// than the index keeps.
    /// </summary>
    /// <param name="messageId">The <c>Message-ID</c>.</param>
    /// <returns>The key, or <see langword="null"/> when empty.</returns>
    public static string Key(string messageId)
    {
        var trimmed = messageId?.Trim().Trim('<', '>').Trim();

        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        return trimmed.Length <= TicketEmailMessageIndex.MessageIdLength
            ? trimmed
            : "sha256:" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(trimmed)));
    }

    /// <inheritdoc/>
    public async IAsyncEnumerable<TicketEmailMessage> FindMessagesAsync(IEnumerable<string> messageIds, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        foreach (var key in (messageIds ?? []).Select(Key).Where(key => key is not null).Distinct(StringComparer.Ordinal).Take(MaxReferences + 1))
        {
            var messages = await _session.Query<TicketEmailMessage, TicketEmailMessageIndex>(index => index.MessageId == key, collection: Collection)
                .ListAsync(cancellationToken);

            foreach (var message in messages.OrderByDescending(message => message.IsOutbound).ThenBy(message => message.Id))
            {
                yield return message;
            }
        }
    }

    /// <summary>
    /// Gets the e-mail thread of a ticket.
    /// </summary>
    /// <param name="ticketId">The ticket.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The thread, or <see langword="null"/> when the ticket did not come by e-mail.</returns>
    public async Task<TicketEmailThread> GetThreadAsync(string ticketId, CancellationToken cancellationToken = default)
        => string.IsNullOrEmpty(ticketId)
            ? null
            : await _session.Query<TicketEmailThread, TicketEmailThreadIndex>(index => index.TicketId == ticketId, collection: Collection)
                .FirstOrDefaultAsync(cancellationToken);

    /// <summary>
    /// Records an e-mail of a ticket's thread: the ticket is found by it later, and the next answer replies to it.
    /// </summary>
    /// <param name="ticketId">The ticket.</param>
    /// <param name="addressId">The address the thread's mail goes through, recorded when the thread starts.</param>
    /// <param name="messageId">The e-mail's <c>Message-ID</c>.</param>
    /// <param name="subject">The e-mail's subject, recorded when the thread starts.</param>
    /// <param name="outbound">Whether the site sent it.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The thread.</returns>
    public async Task<TicketEmailThread> RecordAsync(string ticketId, string addressId, string messageId, string subject, bool outbound, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(ticketId);

        var now = _clock.UtcNow;
        var thread = await GetThreadAsync(ticketId, cancellationToken) ?? new TicketEmailThread
        {
            TicketId = ticketId,
            AddressId = addressId,
            Subject = subject,
            CreatedUtc = now,
        };

        thread.AddressId ??= addressId;

        var key = Key(messageId);

        if (key is not null)
        {
            if (!thread.References.Contains(key, StringComparer.Ordinal))
            {
                thread.References.Add(key);

                if (thread.References.Count > MaxReferences)
                {
                    // The first e-mail stays: it is the thread's root, which mail clients group by.
                    thread.References.RemoveAt(1);
                }
            }

            thread.LastMessageId = key;

            await _session.SaveAsync(new TicketEmailMessage
            {
                MessageId = key,
                TicketId = ticketId,
                IsOutbound = outbound,
                CreatedUtc = now,
            }, collection: Collection, cancellationToken: cancellationToken);
        }

        await _session.SaveAsync(thread, collection: Collection, cancellationToken: cancellationToken);

        return thread;
    }
}
