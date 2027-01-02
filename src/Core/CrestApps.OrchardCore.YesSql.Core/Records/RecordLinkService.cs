using System.Security.Claims;
using CrestApps.OrchardCore.Records;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.YesSql.Core.Records;

/// <summary>
/// The default <see cref="IRecordLinkService"/>: checks the kind and both records through their sources, keeps one
/// link per pair and kind through <see cref="IRecordLinkStore"/>, and tells the observers.
/// </summary>
public sealed class RecordLinkService : IRecordLinkService
{
    private readonly IRecordLinkStore _store;
    private readonly IRecordDirectory _directory;
    private readonly IEnumerable<IRecordLinkObserver> _observers;
    private readonly IClock _clock;
    private readonly RecordLinkOptions _options;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="RecordLinkService"/> class.
    /// </summary>
    /// <param name="store">The link store.</param>
    /// <param name="directory">The record sources, which say who may view each record.</param>
    /// <param name="observers">The observers of links made and removed.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="options">The registered link kinds.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public RecordLinkService(
        IRecordLinkStore store,
        IRecordDirectory directory,
        IEnumerable<IRecordLinkObserver> observers,
        IClock clock,
        IOptions<RecordLinkOptions> options,
        IStringLocalizer<RecordLinkService> stringLocalizer)
    {
        _store = store;
        _directory = directory;
        _observers = observers;
        _clock = clock;
        _options = options.Value;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task<RecordLinkResult> LinkAsync(RecordRef from, RecordRef to, string kind, ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        var errors = await CheckAsync(from, to, kind, user, cancellationToken);

        if (errors.Count > 0)
        {
            return new RecordLinkResult { Errors = errors };
        }

        var registered = _options.Find(kind);
        var (link, created) = await _store.AddAsync(new RecordLink
        {
            From = from,
            To = to,
            Kind = registered.Kind,
            CreatedById = user.FindFirstValue(ClaimTypes.NameIdentifier),
            CreatedUtc = _clock.UtcNow,
        }, cancellationToken);

        if (created)
        {
            foreach (var observer in _observers)
            {
                await observer.LinkedAsync(link, cancellationToken);
            }
        }

        return new RecordLinkResult { Link = link, Changed = created };
    }

    /// <inheritdoc/>
    public async Task<RecordLinkResult> UnlinkAsync(RecordRef from, RecordRef to, string kind, ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        var errors = await CheckAsync(from, to, kind, user, cancellationToken);

        if (errors.Count > 0)
        {
            return new RecordLinkResult { Errors = errors };
        }

        if (await _store.FindAsync(from, to, _options.Find(kind).Kind, cancellationToken) is not { } link)
        {
            return new RecordLinkResult();
        }

        await _store.RemoveAsync(link, cancellationToken);

        foreach (var observer in _observers)
        {
            await observer.UnlinkedAsync(link, cancellationToken);
        }

        return new RecordLinkResult { Link = link, Changed = true };
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<RecordLinkView>> GetLinksAsync(RecordRef record, ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        if (record.IsEmpty || user is null)
        {
            return [];
        }

        var views = new List<RecordLinkView>();
        var visible = new Dictionary<RecordRef, bool>();

        foreach (var link in await _store.ListAsync(record, cancellationToken))
        {
            var outgoing = RecordLink.Same(link.From, record);
            var other = outgoing ? link.To : link.From;

            if (!visible.TryGetValue(other, out var canView))
            {
                visible[other] = canView = await CanViewAsync(other, user, cancellationToken);
            }

            if (canView)
            {
                views.Add(new RecordLinkView(link, other, outgoing ? link.Kind : _options.InverseOf(link.Kind)));
            }
        }

        return views;
    }

    /// <inheritdoc/>
    public async Task<bool> ExistsAsync(RecordRef from, RecordRef to, string kind, CancellationToken cancellationToken = default)
        => await _store.FindAsync(from, to, _options.Find(kind)?.Kind ?? kind, cancellationToken) is not null;

    private async Task<List<string>> CheckAsync(RecordRef from, RecordRef to, string kind, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var errors = new List<string>();

        if (user?.Identity?.IsAuthenticated != true)
        {
            errors.Add(S["Only a signed-in person can link records."]);

            return errors;
        }

        if (from.IsEmpty || to.IsEmpty)
        {
            errors.Add(S["Choose the two records to link."]);

            return errors;
        }

        if (RecordLink.Same(from, to))
        {
            errors.Add(S["A record can't be linked to itself."]);

            return errors;
        }

        if (_options.Find(kind) is null)
        {
            errors.Add(S["The link kind {0} doesn't exist.", kind ?? string.Empty]);

            return errors;
        }

        if (!await CanViewAsync(from, user, cancellationToken) || !await CanViewAsync(to, user, cancellationToken))
        {
            errors.Add(S["You may not view both records, so you can't change their link."]);
        }

        return errors;
    }

    // A source may answer for its whole kind, so the record itself must also exist: nothing links to a missing record.
    private async Task<bool> CanViewAsync(RecordRef record, ClaimsPrincipal user, CancellationToken cancellationToken)
        => _directory.GetSource(record.Kind) is { } source &&
            await source.CanViewAsync(user, record.Id, cancellationToken) &&
            (await source.GetSummariesAsync([record.Id], cancellationToken)).ContainsKey(record.Id);
}
