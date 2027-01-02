using CrestApps.OrchardCore.Consent.Core.Indexes;
using CrestApps.OrchardCore.Consent.StopRequests;
using OrchardCore;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Consent.Core.Services;

/// <summary>
/// The default <see cref="IStopRequestService"/>, over YesSql.
/// </summary>
public sealed class DefaultStopRequestService : IStopRequestService
{
    /// <summary>
    /// The source a stop that somebody confirmed is recorded with.
    /// </summary>
    public const string Source = "StopRequest";

    private readonly ISession _session;
    private readonly IServiceProvider _services;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultStopRequestService"/> class.
    /// </summary>
    /// <param name="session">The YesSql session.</param>
    /// <param name="services">The services, for the consent service: it isn't needed to ask whether a message waits.</param>
    /// <param name="clock">The clock.</param>
    public DefaultStopRequestService(
        ISession session,
        IServiceProvider services,
        IClock clock)
    {
        _session = session;
        _services = services;
        _clock = clock;
    }

    /// <inheritdoc/>
    public async Task<StopRequest> AddAsync(StopRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        request.Address = ConsentAddresses.Normalize(request.Channel, request.Address);
        request.Text = Cut(request.Text?.Trim());

        if (string.IsNullOrEmpty(request.Address))
        {
            return null;
        }

        var waiting = await Query(request.Address, StopRequestState.Open).FirstOrDefaultAsync(cancellationToken);

        if (waiting is not null)
        {
            // The same message can be heard twice: by the inbox and by the conversation it belongs to.
            if (!string.IsNullOrEmpty(request.Text) && waiting.Text?.Contains(request.Text, StringComparison.Ordinal) != true)
            {
                waiting.Text = Cut($"{waiting.Text}\n{request.Text}");
            }

            waiting.ContactKind ??= request.ContactKind;
            waiting.ContactId ??= request.ContactId;
            await _session.SaveAsync(waiting, cancellationToken: cancellationToken);

            return waiting;
        }

        request.ItemId = IdGenerator.GenerateId();
        request.State = StopRequestState.Open;
        request.ReceivedUtc = request.ReceivedUtc == default ? _clock.UtcNow : request.ReceivedUtc;
        await _session.SaveAsync(request, cancellationToken: cancellationToken);

        return request;
    }

    /// <inheritdoc/>
    public async Task<bool> IsWaitingAsync(string address, CancellationToken cancellationToken = default)
        => !string.IsNullOrWhiteSpace(address) && await Query(address.Trim(), StopRequestState.Open).CountAsync(cancellationToken) > 0;

    /// <inheritdoc/>
    public async Task<StopRequest> GetAsync(string id, CancellationToken cancellationToken = default)
        => string.IsNullOrEmpty(id)
            ? null
            : await _session.Query<StopRequest, StopRequestIndex>(index => index.ItemId == id).FirstOrDefaultAsync(cancellationToken);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<StopRequest>> FindAsync(string address, CancellationToken cancellationToken = default)
        => string.IsNullOrWhiteSpace(address)
            ? []
            : (await _session
                .Query<StopRequest, StopRequestIndex>(index => index.Address == address)
                .OrderByDescending(index => index.ReceivedUtc)
                .ListAsync(cancellationToken)).ToArray();

    /// <inheritdoc/>
    public async Task<(IReadOnlyList<StopRequest> Requests, int Count)> ListAsync(StopRequestState state, int skip, int take, CancellationToken cancellationToken = default)
    {
        var query = _session.Query<StopRequest, StopRequestIndex>(index => index.State == state);
        var count = await query.CountAsync(cancellationToken);

        // The one that waited longest is read first.
        var ordered = state == StopRequestState.Open
            ? query.OrderBy(index => index.ReceivedUtc).ThenBy(index => index.ItemId)
            : query.OrderByDescending(index => index.ReceivedUtc).ThenBy(index => index.ItemId);

        return ((await ordered.Skip(skip).Take(take).ListAsync(cancellationToken)).ToArray(), count);
    }

    /// <inheritdoc/>
    public async Task<bool> DecideAsync(string id, bool isStop, string userId, CancellationToken cancellationToken = default)
    {
        var request = await GetAsync(id, cancellationToken);

        if (request is null || request.State != StopRequestState.Open)
        {
            return false;
        }

        request.State = isStop ? StopRequestState.Stop : StopRequestState.NotAStop;
        request.DecidedUtc = _clock.UtcNow;
        request.DecidedByUserId = userId;
        await _session.SaveAsync(request, cancellationToken: cancellationToken);

        if (isStop && _services.GetService(typeof(IConsentService)) is IConsentService consent)
        {
            await consent.RecordAsync(request.Channel, request.Address, new ConsentChange
            {
                OptedOut = true,
                Source = Source,
                ContactKind = request.ContactKind,
                ContactId = request.ContactId,
                ReceivedUtc = request.ReceivedUtc,
                ReceivedOn = request.Channel,
            }, cancellationToken);
        }

        return true;
    }

    private IQuery<StopRequest, StopRequestIndex> Query(string address, StopRequestState state)
        => _session.Query<StopRequest, StopRequestIndex>(index => index.Address == address && index.State == state);

    private static string Cut(string text)
        => text is { Length: > StopRequest.MaximumTextLength } ? text[..StopRequest.MaximumTextLength] : text;
}
