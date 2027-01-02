using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Indexes;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using YesSql;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Inbound;

/// <summary>
/// The default <see cref="IEmailInboundSenderWindowStore"/>, in the deliverability collection. A window is read and
/// written in a session of its own and committed at once, inside the caller's lock, so the next email of the sender
/// reads it on any node; the caller's unit of work is neither committed early nor detached by it.
/// </summary>
public sealed class EmailInboundSenderWindowStore : IEmailInboundSenderWindowStore, IAsyncDisposable
{
    private const string Collection = EmailChannelConstants.DeliverabilityCollectionName;

    private readonly ISession _session;
    private readonly IStore _store;
    private ISession _windowSession;

    /// <summary>
    /// Initializes a new instance of the <see cref="EmailInboundSenderWindowStore"/> class.
    /// </summary>
    /// <param name="session">The YesSql session of the unit of work, for the pruning.</param>
    /// <param name="store">The YesSql store, for the session each window is committed in.</param>
    public EmailInboundSenderWindowStore(ISession session, IStore store)
    {
        _session = session;
        _store = store;
    }

    /// <inheritdoc/>
    public async Task<EmailInboundSenderWindow> FindAsync(string id, CancellationToken cancellationToken = default)
        => await WindowSession().Query<EmailInboundSenderWindow, EmailInboundSenderWindowIndex>(index => index.ItemId == id, collection: Collection)
            .FirstOrDefaultAsync(cancellationToken);

    /// <inheritdoc/>
    public async Task SaveAsync(EmailInboundSenderWindow window, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(window);

        var session = WindowSession();

        await session.SaveAsync(window, collection: Collection, cancellationToken: cancellationToken);
        await session.SaveChangesAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (_windowSession is not null)
        {
            await _windowSession.DisposeAsync();
            _windowSession = null;
        }
    }

    private ISession WindowSession()
        => _windowSession ??= _store.CreateSession();

    /// <inheritdoc/>
    public async Task<int> DeleteOlderThanAsync(DateTime beforeUtc, int batchSize, CancellationToken cancellationToken = default)
    {
        var stale = await _session.Query<EmailInboundSenderWindow, EmailInboundSenderWindowIndex>(index => index.LastReceivedUtc < beforeUtc, collection: Collection)
            .Take(Math.Clamp(batchSize, 1, 500))
            .ListAsync(cancellationToken);

        var count = 0;

        foreach (var window in stale)
        {
            _session.Delete(window, Collection);
            count++;
        }

        return count;
    }
}
