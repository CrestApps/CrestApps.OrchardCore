using CrestApps.Core;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Indexes;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Quarantine;

/// <summary>
/// The default <see cref="IEmailQuarantine"/>, stored as documents in the deliverability collection.
/// </summary>
public sealed class EmailQuarantine : IEmailQuarantine
{
    private const string Collection = EmailChannelConstants.DeliverabilityCollectionName;

    private readonly ISession _session;
    private readonly IEnumerable<IEmailQuarantineReleaseHandler> _releaseHandlers;
    private readonly IEnumerable<IEmailQuarantineObserver> _observers;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="EmailQuarantine"/> class.
    /// </summary>
    /// <param name="session">The YesSql session.</param>
    /// <param name="releaseHandlers">The holders that receive released emails.</param>
    /// <param name="observers">The observers told of each change.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="logger">The logger.</param>
    public EmailQuarantine(
        ISession session,
        IEnumerable<IEmailQuarantineReleaseHandler> releaseHandlers,
        IEnumerable<IEmailQuarantineObserver> observers,
        IClock clock,
        ILogger<EmailQuarantine> logger)
    {
        _session = session;
        _releaseHandlers = releaseHandlers;
        _observers = observers;
        _clock = clock;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<EmailQuarantineItem> QuarantineAsync(EmailQuarantineItem item, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);

        item.ItemId ??= UniqueId.GenerateId();
        item.Status = EmailQuarantineStatus.Held;

        if (item.QuarantinedUtc == default)
        {
            item.QuarantinedUtc = _clock.UtcNow;
        }

        await _session.SaveAsync(item, collection: Collection, cancellationToken: cancellationToken);

        _logger.LogWarning(
            "An inbound email to address '{AddressId}' was quarantined ({Cause}).",
            item.AddressId.SanitizeLogValue(),
            item.Cause.SanitizeLogValue());

        foreach (var observer in _observers)
        {
            await observer.QuarantinedAsync(item, cancellationToken);
        }

        return item;
    }

    /// <inheritdoc/>
    public async Task<EmailQuarantineItem> FindAsync(string id, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(id))
        {
            return null;
        }

        return await _session.Query<EmailQuarantineItem, EmailQuarantineIndex>(index => index.ItemId == id, collection: Collection)
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<bool> ReleaseAsync(string id, string decidedBy, CancellationToken cancellationToken = default)
    {
        var item = await FindAsync(id, cancellationToken);

        if (item is null || item.Status != EmailQuarantineStatus.Held)
        {
            return false;
        }

        var handler = _releaseHandlers.FirstOrDefault(candidate => string.Equals(candidate.Holder, item.Holder, StringComparison.Ordinal));

        if (handler is null)
        {
            _logger.LogWarning("The quarantined email '{ItemId}' is held by '{Holder}', which is not enabled, so it was not released.", item.ItemId.SanitizeLogValue(), item.Holder.SanitizeLogValue());

            return false;
        }

        if (!await handler.ReleaseAsync(item, cancellationToken))
        {
            return false;
        }

        await DecideAsync(item, EmailQuarantineStatus.Released, decidedBy, cancellationToken);

        return true;
    }

    /// <inheritdoc/>
    public async Task<bool> DismissAsync(string id, string decidedBy, CancellationToken cancellationToken = default)
    {
        var item = await FindAsync(id, cancellationToken);

        if (item is null || item.Status != EmailQuarantineStatus.Held)
        {
            return false;
        }

        await DecideAsync(item, EmailQuarantineStatus.Dismissed, decidedBy, cancellationToken);

        return true;
    }

    /// <inheritdoc/>
    public async Task<(IReadOnlyList<EmailQuarantineItem> Items, int Total)> PageAsync(EmailQuarantineQuery query, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        query ??= new EmailQuarantineQuery();

        var size = Math.Clamp(pageSize, 1, 200);
        var skip = (Math.Max(1, page) - 1) * size;
        var results = _session.Query<EmailQuarantineItem, EmailQuarantineIndex>(collection: Collection);
        var term = query.Search?.Trim();

        if (!string.IsNullOrEmpty(term))
        {
            var lower = term.ToLowerInvariant();

            results = results.Where(index => index.Sender.Contains(lower) || index.Subject.Contains(term));
        }

        if (!string.IsNullOrEmpty(query.Cause))
        {
            var cause = query.Cause;

            results = results.Where(index => index.Cause == cause);
        }

        if (query.Status is { } status)
        {
            var value = (int)status;

            results = results.Where(index => index.Status == value);
        }

        if (!string.IsNullOrEmpty(query.AddressId))
        {
            var addressId = query.AddressId;

            results = results.Where(index => index.AddressId == addressId);
        }

        var total = await results.CountAsync(cancellationToken);
        var items = await results
            .OrderByDescending(index => index.QuarantinedUtc)
            .ThenByDescending(index => index.Id)
            .Skip(skip)
            .Take(size)
            .ListAsync(cancellationToken);

        return (items.ToArray(), total);
    }

    /// <inheritdoc/>
    public async Task<int> PruneAsync(DateTime beforeUtc, int batchSize, CancellationToken cancellationToken = default)
    {
        var stale = await _session.Query<EmailQuarantineItem, EmailQuarantineIndex>(index => index.QuarantinedUtc < beforeUtc, collection: Collection)
            .OrderBy(index => index.QuarantinedUtc)
            .Take(Math.Clamp(batchSize, 1, 500))
            .ListAsync(cancellationToken);

        var count = 0;

        foreach (var item in stale)
        {
            _session.Delete(item, Collection);
            count++;
        }

        return count;
    }

    private async Task DecideAsync(EmailQuarantineItem item, EmailQuarantineStatus status, string decidedBy, CancellationToken cancellationToken)
    {
        item.Status = status;
        item.DecidedUtc = _clock.UtcNow;
        item.DecidedBy = decidedBy;

        await _session.SaveAsync(item, collection: Collection, cancellationToken: cancellationToken);

        foreach (var observer in _observers)
        {
            await observer.DecidedAsync(item, cancellationToken);
        }
    }
}
