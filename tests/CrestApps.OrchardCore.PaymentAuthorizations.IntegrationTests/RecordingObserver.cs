using System.Collections.Concurrent;
using CrestApps.OrchardCore.PaymentAuthorizations.Core.Services;
using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using CrestApps.OrchardCore.PaymentAuthorizations.Services;
using YesSql;

namespace CrestApps.OrchardCore.PaymentAuthorizations.IntegrationTests;

/// <summary>
/// What an observer was told, with the state another session read at that moment.
/// </summary>
public sealed class ObservedAuthorizations
{
    private readonly ConcurrentQueue<(string AuthorizationId, string Change, PaymentAuthorizationStatus? Saved)> _changes = new();

    /// <summary>
    /// Adds a change.
    /// </summary>
    public void Add(string authorizationId, string change, PaymentAuthorizationStatus? saved)
        => _changes.Enqueue((authorizationId, change, saved));

    /// <summary>
    /// Gets the changes of an authorization, in order.
    /// </summary>
    public (string Change, PaymentAuthorizationStatus? Saved)[] Of(string authorizationId)
        => [.. _changes.Where(change => change.AuthorizationId == authorizationId).Select(change => (change.Change, change.Saved))];
}

/// <summary>
/// An observer that writes down what it was told and whether that was saved by then.
/// </summary>
public sealed class RecordingObserver : IPaymentAuthorizationObserver
{
    private readonly ObservedAuthorizations _observed;
    private readonly IStore _store;

    public RecordingObserver(
        ObservedAuthorizations observed,
        IStore store)
    {
        _observed = observed;
        _store = store;
    }

    public Task GrantedAsync(PaymentAuthorization authorization, CancellationToken cancellationToken = default)
        => AddAsync(authorization, "Granted", cancellationToken);

    public Task RevokedAsync(PaymentAuthorization authorization, CancellationToken cancellationToken = default)
        => AddAsync(authorization, "Revoked", cancellationToken);

    public Task ExpiredAsync(PaymentAuthorization authorization, CancellationToken cancellationToken = default)
        => AddAsync(authorization, "Expired", cancellationToken);

    private async Task AddAsync(PaymentAuthorization authorization, string change, CancellationToken cancellationToken)
    {
        await using var session = _store.CreateSession();

        var saved = await new PaymentAuthorizationStore(session).FindByIdAsync(authorization.ItemId, cancellationToken);

        _observed.Add(authorization.ItemId, change, saved?.Status);
    }
}
