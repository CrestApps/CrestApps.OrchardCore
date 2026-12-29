using System.Globalization;
using CrestApps.OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Users.Services;

/// <summary>
/// A signed-in session as a request of it shows it: whose it is, when it started and when it was last used.
/// </summary>
/// <param name="UserId">The user identifier.</param>
/// <param name="SignedIn">When the person signed in.</param>
/// <param name="LastSeen">When the session was last used.</param>
/// <param name="Settings">The policy the session is held to.</param>
internal sealed record SignedInSession(string UserId, DateTimeOffset SignedIn, DateTimeOffset LastSeen, SessionPolicySettings Settings)
{
    /// <summary>
    /// Gets what tells the session from the user's other sessions, such as one on another device.
    /// </summary>
    public string Key => string.Create(CultureInfo.InvariantCulture, $"{UserId}|{SignedIn.UtcTicks}");
}

/// <summary>
/// The live connections (SignalR hubs) of the sessions on this server, closed when their session ends. A connection is
/// checked only when it opens, so without this it outlived its session: an agent who was signed out kept a heartbeat,
/// and with it their place in routing.
/// </summary>
/// <remarks>
/// A connection closes at the time its session would end, unless a request showed activity in the meantime. When that
/// request went to another server, the connection closes although the session goes on: the page connects again, and its
/// cookie says the session is active. A session that ended can't connect again. Somebody who is active without any
/// request, such as on a call, keeps their connections (<see cref="ISessionActivitySource"/>).
/// </remarks>
internal sealed class SessionConnections : IDisposable
{
    // The policy ends a session once it is past the limit, not at it.
    private static readonly TimeSpan _margin = TimeSpan.FromSeconds(1);

    private static readonly TimeSpan _longestWait = TimeSpan.FromDays(30);

    private readonly Lock _lock = new();
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);

    // The connections of each session that were told to close and whose hub didn't finish with them yet.
    private readonly Dictionary<string, HashSet<string>> _closing = new(StringComparer.Ordinal);
    private readonly TimeProvider _timeProvider;
    private readonly Func<SignedInSession, Task<DateTimeOffset?>> _findLastActivity;
    private bool _disposed;

    /// <summary>
    /// Initializes a new instance of the <see cref="SessionConnections"/> class.
    /// </summary>
    /// <param name="timeProvider">The time provider.</param>
    /// <param name="findLastActivity">Asked when the person of an idle session was last active; it must not throw.</param>
    public SessionConnections(TimeProvider timeProvider, Func<SignedInSession, Task<DateTimeOffset?>> findLastActivity = null)
    {
        _timeProvider = timeProvider;
        _findLastActivity = findLastActivity;
    }

    /// <summary>
    /// Adds a connection that closes with its session.
    /// </summary>
    /// <param name="session">The session the connection was opened with.</param>
    /// <param name="connectionId">The connection identifier.</param>
    /// <param name="close">Closes the connection.</param>
    public void Add(SignedInSession session, string connectionId, Action close)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentException.ThrowIfNullOrEmpty(connectionId);
        ArgumentNullException.ThrowIfNull(close);

        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            if (_entries.TryGetValue(session.Key, out var entry))
            {
                if (session.LastSeen > entry.Session.LastSeen)
                {
                    entry.Session = session;
                    Schedule(entry);
                }
            }
            else
            {
                entry = new Entry { Session = session };
                entry.Timer = _timeProvider.CreateTimer(_ => OnDue(entry), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
                _entries[session.Key] = entry;
                Schedule(entry);
            }

            entry.Connections[connectionId] = close;
        }
    }

    /// <summary>
    /// Forgets a connection that closed, once its hub finished with it.
    /// </summary>
    /// <param name="session">The session the connection was opened with.</param>
    /// <param name="connectionId">The connection identifier.</param>
    public void Remove(SignedInSession session, string connectionId)
    {
        ArgumentNullException.ThrowIfNull(session);

        lock (_lock)
        {
            if (_closing.TryGetValue(session.Key, out var closing) && closing.Remove(connectionId) && closing.Count == 0)
            {
                _closing.Remove(session.Key);
            }

            if (_entries.TryGetValue(session.Key, out var entry) && entry.Connections.Remove(connectionId) && entry.Connections.Count == 0)
            {
                Forget(entry);
            }
        }
    }

    /// <summary>
    /// Records that the session was used, so its connections stay open.
    /// </summary>
    /// <param name="session">The session with its latest activity.</param>
    public void Touch(SignedInSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        lock (_lock)
        {
            if (_entries.TryGetValue(session.Key, out var entry) && session.LastSeen > entry.Session.LastSeen)
            {
                entry.Session = session;
                Schedule(entry);
            }
        }
    }

    /// <summary>
    /// Closes the connections of a session that ended.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <returns>The identifiers of its connections on this server, those that are still closing included.</returns>
    public IReadOnlyCollection<string> End(SignedInSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        Entry entry;
        string[] connectionIds;

        lock (_lock)
        {
            if (_entries.TryGetValue(session.Key, out entry))
            {
                Forget(entry);
            }

            connectionIds = _closing.TryGetValue(session.Key, out var closing) ? [.. closing] : [];
        }

        if (entry is not null)
        {
            Close(entry);
        }

        return connectionIds;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        lock (_lock)
        {
            _disposed = true;

            foreach (var entry in _entries.Values)
            {
                entry.Timer.Dispose();
            }

            _entries.Clear();
            _closing.Clear();
        }
    }

    private void OnDue(Entry entry)
    {
        SignedInSession idle = null;

        lock (_lock)
        {
            // Closed, ended or replaced while the timer was on its way.
            if (!_entries.TryGetValue(entry.Session.Key, out var current) || !ReferenceEquals(current, entry))
            {
                return;
            }

            var decision = SessionPolicy.Evaluate(entry.Session.Settings, _timeProvider.GetUtcNow(), entry.Session.SignedIn, entry.Session.LastSeen);

            if (decision is not (SessionPolicyDecision.Idle or SessionPolicyDecision.Expired))
            {
                Schedule(entry);

                return;
            }

            if (decision == SessionPolicyDecision.Idle && _findLastActivity is not null)
            {
                idle = entry.Session;
            }
            else
            {
                Forget(entry);
            }
        }

        if (idle is null)
        {
            Close(entry);
        }
        else
        {
            _ = CloseUnlessActiveAsync(entry, idle);
        }
    }

    private async Task CloseUnlessActiveAsync(Entry entry, SignedInSession idle)
    {
        var lastActivity = await _findLastActivity(idle);

        lock (_lock)
        {
            if (!_entries.TryGetValue(idle.Key, out var current) || !ReferenceEquals(current, entry))
            {
                return;
            }

            if (lastActivity > entry.Session.LastSeen)
            {
                entry.Session = entry.Session with { LastSeen = lastActivity.Value };
            }

            // Evaluated again, since a request may have shown activity in the meantime.
            var decision = SessionPolicy.Evaluate(entry.Session.Settings, _timeProvider.GetUtcNow(), entry.Session.SignedIn, entry.Session.LastSeen);

            if (decision is not (SessionPolicyDecision.Idle or SessionPolicyDecision.Expired))
            {
                Schedule(entry);

                return;
            }

            Forget(entry);
        }

        Close(entry);
    }

    private void Schedule(Entry entry)
    {
        if (SessionPolicy.GetEnd(entry.Session.Settings, entry.Session.SignedIn, entry.Session.LastSeen) is not { } end)
        {
            return;
        }

        var wait = end + _margin - _timeProvider.GetUtcNow();

        // A timer can't wait much longer than 49 days, and a limit set outside the settings form may be longer. A timer
        // that fires early is scheduled again.
        if (wait > _longestWait)
        {
            wait = _longestWait;
        }

        entry.Timer.Change(wait > TimeSpan.Zero ? wait : TimeSpan.Zero, Timeout.InfiniteTimeSpan);
    }

    // Its connections, none when the last one just closed, count as closing until their hub finished with them.
    private void Forget(Entry entry)
    {
        _entries.Remove(entry.Session.Key);
        entry.Timer.Dispose();

        if (entry.Connections.Count == 0)
        {
            return;
        }

        if (!_closing.TryGetValue(entry.Session.Key, out var closing))
        {
            closing = new HashSet<string>(StringComparer.Ordinal);
            _closing[entry.Session.Key] = closing;
        }

        closing.UnionWith(entry.Connections.Keys);
    }

    // Only once the entry is forgotten, so nothing adds a connection to it any more.
    private static void Close(Entry entry)
    {
        foreach (var close in entry.Connections.Values.ToArray())
        {
            close();
        }
    }

    private sealed class Entry
    {
        public SignedInSession Session { get; set; }

        public ITimer Timer { get; set; }

        public Dictionary<string, Action> Connections { get; } = new(StringComparer.Ordinal);
    }
}
