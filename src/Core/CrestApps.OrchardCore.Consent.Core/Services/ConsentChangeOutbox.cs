using CrestApps.OrchardCore.Consent.Core.Models;
using CrestApps.OrchardCore.WorkQueues;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Consent.Core.Services;

/// <summary>
/// The default <see cref="IConsentChangeOutbox"/>: keeps when the person said it and when the site began to honor it,
/// and one piece of work for each observer, so that one that fails is told again without the others.
/// </summary>
public sealed class ConsentChangeOutbox : IConsentChangeOutbox
{
    private readonly ILeasedWorkQueue<ConsentChangeWork> _queue;
    private readonly ISession _session;
    private readonly IServiceProvider _services;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="ConsentChangeOutbox"/> class.
    /// </summary>
    /// <param name="queue">The queue of observers to tell.</param>
    /// <param name="session">The session of the change.</param>
    /// <param name="services">The services, for the observers: one of them may itself record a change.</param>
    /// <param name="clock">The clock.</param>
    public ConsentChangeOutbox(
        ILeasedWorkQueue<ConsentChangeWork> queue,
        ISession session,
        IServiceProvider services,
        IClock clock)
    {
        _queue = queue;
        _session = session;
        _services = services;
        _clock = clock;
    }

    /// <inheritdoc/>
    public async Task AddAsync(string channel, string address, ConsentChange change, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(change);

        var now = _clock.UtcNow;

        var notice = new ConsentChangeNotice
        {
            Channel = channel,
            Address = ConsentAddresses.Normalize(channel, address),
            OptedOut = change.OptedOut,
            Purpose = change.Purpose,
            Source = change.Source,
            ContactKind = change.ContactKind,
            ContactId = change.ContactId,
            ReceivedOn = change.ReceivedOn ?? channel,
            ReceivedUtc = change.ReceivedUtc ?? now,
            HonoredUtc = now,
        };

        await _session.SaveAsync(new ConsentChangeRecord
        {
            ItemId = IdGenerator.GenerateId(),
            Notice = notice,
        }, cancellationToken: cancellationToken);

        foreach (var observer in _services.GetServices<IConsentChangeObserver>())
        {
            await _queue.EnqueueAsync(new ConsentChangeWork
            {
                ItemId = IdGenerator.GenerateId(),
                Observer = observer.GetType().FullName,
                Notice = notice,
            }, cancellationToken);
        }
    }
}
