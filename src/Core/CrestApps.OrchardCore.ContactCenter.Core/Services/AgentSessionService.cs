using CrestApps.Core.Support;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Models;
using CrestApps.OrchardCore.Telephony;
using Microsoft.Extensions.Logging;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.ContactCenter.Core.Services;

/// <summary>
/// Provides the default implementation of <see cref="IAgentSessionService"/>. Session writes are
/// serialized per user with a distributed lock so concurrent connects, disconnects, and the stale
/// cleanup pass cannot corrupt the connection list.
/// </summary>
public sealed class AgentSessionService : IAgentSessionService
{
    /// <summary>
    /// The number of seconds without a heartbeat after which a session is considered abandoned.
    /// </summary>
    public const int StaleThresholdSeconds = 90;

    /// <summary>
    /// The number of times a connect re-reads and re-applies its change after losing the session's version check to
    /// a concurrent writer.
    /// </summary>
    private const int MaxSessionWriteAttempts = 3;

    /// <summary>
    /// The number of times a disconnect re-reads and re-applies the connection removal before giving up without
    /// throwing. When a sign-in session ends, every connection of the agent's open pages closes at the same moment and
    /// each removal races the others, so it takes as many attempts as there are connections in the worst case.
    /// </summary>
    private const int MaxDisconnectAttempts = 12;

    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromSeconds(30);

    private readonly IAgentSessionManager _sessionManager;
    private readonly IAgentProfileManager _agentManager;
    private readonly IAgentPresenceManager _presenceManager;
    private readonly IContactCenterAuditRecorder _auditRecorder;
    private readonly IDistributedLock _distributedLock;
    private readonly IContactCenterScopeExecutor _scopeExecutor;
    private readonly IClock _clock;
    private readonly IEnumerable<ISoftPhoneCredentialRevoker> _credentialRevokers;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgentSessionService"/> class.
    /// </summary>
    /// <param name="sessionManager">The agent session manager.</param>
    /// <param name="agentManager">The agent profile manager.</param>
    /// <param name="presenceManager">The agent presence manager used to sign out abandoned sessions.</param>
    /// <param name="auditRecorder">The recorder connections, disconnections and lost heartbeats are written through.</param>
    /// <param name="distributedLock">The distributed lock used to serialize per-user session writes.</param>
    /// <param name="scopeExecutor">The scope executor used to commit heartbeat stamps in their own unit of work.</param>
    /// <param name="clock">The clock used to stamp session activity.</param>
    /// <param name="credentialRevokers">The soft-phone credential revokers invoked when an abandoned session is cleaned up.</param>
    /// <param name="logger">The logger used to record stale-session cleanup diagnostics.</param>
    public AgentSessionService(
        IAgentSessionManager sessionManager,
        IAgentProfileManager agentManager,
        IAgentPresenceManager presenceManager,
        IContactCenterAuditRecorder auditRecorder,
        IDistributedLock distributedLock,
        IContactCenterScopeExecutor scopeExecutor,
        IClock clock,
        IEnumerable<ISoftPhoneCredentialRevoker> credentialRevokers,
        ILogger<AgentSessionService> logger)
    {
        _sessionManager = sessionManager;
        _agentManager = agentManager;
        _presenceManager = presenceManager;
        _auditRecorder = auditRecorder;
        _distributedLock = distributedLock;
        _scopeExecutor = scopeExecutor;
        _clock = clock;
        _credentialRevokers = credentialRevokers;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<AgentSession> ConnectAsync(string userId, string connectionId, string userName, string displayName, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(userId);
        ArgumentException.ThrowIfNullOrEmpty(connectionId);

        (var locker, var locked) = await _distributedLock.TryAcquireLockAsync(GetLockKey(userId), _lockTimeout, _lockExpiration);

        if (!locked)
        {
            throw new InvalidOperationException($"The Contact Center agent session for user '{userId}' is currently being updated.");
        }

        await using var acquiredLock = locker;

        var profile = await _agentManager.FindByUserIdAsync(userId, cancellationToken);

        // The lock orders connects against each other, but it cannot make them safe on its own: the store's
        // version check runs when the shell scope commits, after the lock is released, so two connections opened
        // at once -- the workspace and the docked agent bar on one page -- both read the same version and one lost
        // the check at commit. The hub then aborted that connection and the page showed itself disconnected. The
        // write is therefore applied in its own unit of work, which commits before the lock is released, and
        // retried against the newest version on a conflict, as a disconnect is.
        AgentSession session = null;
        var connectionAdded = false;
        var now = _clock.UtcNow;

        for (var attempt = 1; attempt <= MaxSessionWriteAttempts; attempt++)
        {
            try
            {
                now = _clock.UtcNow;

                await _scopeExecutor.ExecuteAsync<IAgentSessionManager>(async manager =>
                {
                    var current = await manager.FindByUserIdAsync(userId, cancellationToken);
                    var isNew = current is null;

                    if (isNew)
                    {
                        current = await manager.NewAsync(cancellationToken: cancellationToken);
                        current.UserId = userId;
                        current.CreatedUtc = now;
                        current.ConnectedUtc = now;
                    }

                    connectionAdded = ApplyConnection(current, connectionId, userName, displayName, profile, now);

                    if (isNew)
                    {
                        await manager.CreateAsync(current, cancellationToken: cancellationToken);
                    }
                    else
                    {
                        await manager.UpdateAsync(current, cancellationToken: cancellationToken);
                    }

                    session = current;
                });

                break;
            }
            catch (ConcurrencyException) when (attempt < MaxSessionWriteAttempts)
            {
                session = null;
            }
        }

        // A reconnect on a connection already in the list is the same connection, not a new one.
        if (connectionAdded && profile is not null)
        {
            await RecordSessionAsync(ContactCenterConstants.Events.AgentConnected, profile, session, connectionId, reason: null, now, closesSession: false, cancellationToken);
        }

        return session;
    }

    // Adds the connection to the session and refreshes what the session mirrors from the agent. Returns whether the
    // connection is new to the session.
    private static bool ApplyConnection(AgentSession session, string connectionId, string userName, string displayName, AgentProfile profile, DateTime nowUtc)
    {
        var connectionAdded = !session.ConnectionIds.Contains(connectionId);

        if (connectionAdded)
        {
            session.ConnectionIds.Add(connectionId);
        }

        session.ConnectionLastSeenUtc ??= new Dictionary<string, DateTime>();
        session.ConnectionLastSeenUtc[connectionId] = nowUtc;
        session.ConnectedUtc ??= nowUtc;
        session.IsOnline = session.ConnectionIds.Count > 0;
        session.LastHeartbeatUtc = nowUtc;
        session.ModifiedUtc = nowUtc;

        if (!string.IsNullOrEmpty(userName))
        {
            session.UserName = userName;
        }

        if (!string.IsNullOrEmpty(displayName))
        {
            session.DisplayName = displayName;
        }

        if (profile is not null)
        {
            session.QueueIds = AgentEntitlementUtilities.FilterEntitled(profile.QueueIds, profile.AllowedQueueIds);
            session.CampaignIds = AgentEntitlementUtilities.FilterEntitled(profile.CampaignIds, profile.AllowedCampaignIds);

            if (string.IsNullOrEmpty(session.DisplayName))
            {
                session.DisplayName = profile.DisplayName;
            }
        }

        return connectionAdded;
    }

    /// <inheritdoc/>
    public async Task<AgentSession> DisconnectAsync(string userId, string connectionId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(userId);
        ArgumentException.ThrowIfNullOrEmpty(connectionId);

        // Removing a connection id races the heartbeat, connect, membership sync, and stale-cleanup writers
        // that all rewrite the same session document. A distributed lock cannot make that safe here: the
        // store's version check runs when the shell scope commits, which is after any lock this method could
        // release, so the removal is applied in its own unit of work that commits before returning. That keeps
        // a lost version check contained here instead of surfacing it at the hub's OnDisconnectedAsync commit,
        // where it crashed the disconnect and left the connection stranded in the list -- keeping an agent who
        // had gone away looking online. Unlike a heartbeat, a disconnect must not be dropped on a conflict, so
        // it retries: each attempt re-reads the current session and re-applies the removal against the newest
        // committed version.
        AgentSession result = null;
        var removed = false;

        for (var attempt = 1; attempt <= MaxDisconnectAttempts; attempt++)
        {
            if (attempt > 1)
            {
                // Apart from each other, so removals that collided don't collide again.
                await Task.Delay(Random.Shared.Next(5, 25) * attempt, cancellationToken);
            }

            try
            {
                await _scopeExecutor.ExecuteAsync<IAgentSessionManager>(async manager =>
                {
                    var session = await manager.FindByUserIdAsync(userId, cancellationToken);

                    if (session is null)
                    {
                        return;
                    }

                    removed = session.ConnectionIds.Remove(connectionId);
                    session.ConnectionLastSeenUtc.Remove(connectionId);
                    session.IsOnline = session.ConnectionIds.Count > 0;
                    session.ModifiedUtc = _clock.UtcNow;

                    if (!session.IsOnline)
                    {
                        session.LastDisconnectedUtc = _clock.UtcNow;
                    }

                    await manager.UpdateAsync(session, cancellationToken: cancellationToken);

                    result = session;
                });

                if (removed && result is not null)
                {
                    var profile = await _agentManager.FindByUserIdAsync(userId, cancellationToken);

                    if (profile is not null)
                    {
                        await RecordSessionAsync(ContactCenterConstants.Events.AgentDisconnected, profile, result, connectionId, reason: null, _clock.UtcNow, closesSession: false, cancellationToken);
                    }
                }

                return result;
            }
            catch (ConcurrencyException)
            {
                // Another writer committed a newer session between the read and this commit. Re-read and
                // re-apply the removal on the next attempt so the connection is not left stranded in the list.
                result = null;
                removed = false;
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                // YesSql runs identical queries that are in flight at the same time once and hands each the result,
                // so this read can share the one a request on the closing connection made (the agent bar's
                // GetSnapshot, say) and be canceled when that request is. The removal itself was not canceled, and
                // dropping it left the connection in the list. Re-read and re-apply it on the next attempt.
                result = null;
                removed = false;
            }
        }

        // Every attempt lost the version check or was canceled with a query it shared, so the connection could not
        // be removed. Return without throwing so the hub disconnect does not crash; the stale-cleanup pass
        // reconciles a connection list that a sustained write storm left behind.
        _logger.LogWarning(
            "Could not remove Contact Center connection '{ConnectionId}' for user '{UserId}' after {Attempts} attempts because each lost the session version check or was canceled.",
            connectionId.SanitizeLogValue(),
            userId.SanitizeLogValue(),
            MaxDisconnectAttempts);

        return null;
    }

    /// <inheritdoc/>
    public Task<AgentSession> HeartbeatAsync(string userId, CancellationToken cancellationToken = default)
        => HeartbeatAsync(userId, connectionId: null, cancellationToken);

    /// <inheritdoc/>
    public async Task<AgentSession> HeartbeatAsync(string userId, string connectionId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(userId);

        // A heartbeat rewrites the whole session document to move one timestamp, and it arrives from every
        // connected agent on a timer, so it is by far the most frequent write this service performs — and the
        // document it writes also carries the connection list that connect and disconnect maintain. Two things
        // therefore have to hold, and they pull against each other. The heartbeat must not overwrite a
        // connection list it read before a concurrent connect committed, which is what the store's
        // document-version check exists to prevent; and losing that check must not surface to the agent, whose
        // hub call would fail on a timer for a write that carries no information the agent needs.
        //
        // Neither a lock nor a second read on the ambient unit of work delivers this. Writes here are staged,
        // not committed: the version check runs when the shell scope commits, which is after any lock this
        // method could take has been released, so two heartbeats can serialize perfectly against each other and
        // still collide at commit. And a second read on the ambient session is answered from its identity map,
        // so it returns the instance already read rather than the row a concurrent connect committed.
        //
        // The stamp is applied in its own unit of work instead. A child scope has its own session, so the read
        // genuinely reflects what is committed and the connection list written back is the current one, and it
        // commits before returning, so a lost version check is raised here rather than thrown at the agent.
        var stampedUtc = _clock.UtcNow;
        AgentSession stamped = null;

        try
        {
            await _scopeExecutor.ExecuteAsync<IAgentSessionManager>(async manager =>
            {
                var current = await manager.FindByUserIdAsync(userId, cancellationToken);

                if (current is null)
                {
                    return;
                }

                current.LastHeartbeatUtc = stampedUtc;
                current.ModifiedUtc = stampedUtc;

                if (!string.IsNullOrEmpty(connectionId))
                {
                    PruneSilentConnections(current, connectionId, stampedUtc);
                }

                await manager.UpdateAsync(current, cancellationToken: cancellationToken);

                stamped = current;
            });
        }
        catch (ConcurrencyException)
        {
            // Losing the version check means another writer (connect, disconnect, the cleanup pass, or a
            // membership sync) committed a newer version of this session while the stamp was in flight.
            // Retrying is wrong: connect and the cleanup pass already carry a newer heartbeat, so a retry
            // would write an older timestamp over a newer one. Disconnect and membership sync do not advance
            // the heartbeat, so a heartbeat lost to one of them records no liveness — that is tolerated
            // because neither fires on a timer and the stale threshold spans several heartbeat intervals.
            stamped = null;
        }

        // Read back on the caller's unit of work, so the caller is told what that unit of work sees, including
        // when the stamp lost its race or the session had already been signed out.
        return stamped is null
            ? await _sessionManager.FindByUserIdAsync(userId, cancellationToken)
            : stamped;
    }

    // Records the heartbeat's connection as alive and drops every other connection not heard from within the stale
    // threshold. A connection with no last-seen time was recorded before connections were tracked individually, or
    // outlived a server restart; either way it has not heartbeated since, so it goes too.
    private static void PruneSilentConnections(AgentSession session, string connectionId, DateTime nowUtc)
    {
        session.ConnectionLastSeenUtc ??= new Dictionary<string, DateTime>();
        session.ConnectionLastSeenUtc[connectionId] = nowUtc;

        if (!session.ConnectionIds.Contains(connectionId))
        {
            session.ConnectionIds.Add(connectionId);
        }

        var cutoff = nowUtc.AddSeconds(-StaleThresholdSeconds);

        foreach (var id in session.ConnectionIds.ToArray())
        {
            if (string.Equals(id, connectionId, StringComparison.Ordinal))
            {
                continue;
            }

            if (!session.ConnectionLastSeenUtc.TryGetValue(id, out var lastSeen) || lastSeen < cutoff)
            {
                session.ConnectionIds.Remove(id);
                session.ConnectionLastSeenUtc.Remove(id);
            }
        }

        session.IsOnline = session.ConnectionIds.Count > 0;
    }

    /// <inheritdoc/>
    public async Task<AgentDesktopSnapshot> BuildSnapshotAsync(string userId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(userId);

        var profile = await _agentManager.FindByUserIdAsync(userId, cancellationToken);
        var session = await _sessionManager.FindByUserIdAsync(userId, cancellationToken);

        var snapshot = new AgentDesktopSnapshot
        {
            UserId = userId,
            ServerTimeUtc = _clock.UtcNow,
        };

        if (session is not null)
        {
            snapshot.IsOnline = session.IsOnline;
            snapshot.LastHeartbeatUtc = session.LastHeartbeatUtc;
            snapshot.DisplayName = session.DisplayName;
        }

        if (profile is not null)
        {
            snapshot.HasProfile = true;
            snapshot.PresenceStatus = profile.PresenceStatus.ToString();
            snapshot.PresenceReason = profile.PresenceReason;
            snapshot.RequestedPresenceStatus = profile.RequestedPresenceStatus?.ToString();
            snapshot.ActiveReservationId = profile.ActiveReservationId;
            snapshot.DialHoldReservationId = profile.DialHoldReservationId;
            snapshot.QueueIds = AgentEntitlementUtilities.FilterEntitled(profile.QueueIds, profile.AllowedQueueIds);
            snapshot.CampaignIds = AgentEntitlementUtilities.FilterEntitled(profile.CampaignIds, profile.AllowedCampaignIds);

            if (string.IsNullOrEmpty(snapshot.DisplayName))
            {
                snapshot.DisplayName = profile.DisplayName;
            }
        }

        if (string.IsNullOrEmpty(snapshot.DisplayName))
        {
            snapshot.DisplayName = userId;
        }

        return snapshot;
    }

    /// <inheritdoc/>
    public async Task<int> ExpireStaleAsync(CancellationToken cancellationToken = default)
    {
        var cutoff = _clock.UtcNow.AddSeconds(-StaleThresholdSeconds);
        var stale = await _sessionManager.GetStaleAsync(cutoff, cancellationToken);
        var count = 0;

        foreach (var candidate in stale)
        {
            if (string.IsNullOrEmpty(candidate.UserId))
            {
                continue;
            }

            (var locker, var locked) = await _distributedLock.TryAcquireLockAsync(GetLockKey(candidate.UserId), _lockTimeout, _lockExpiration);

            if (!locked)
            {
                continue;
            }

            await using var acquiredLock = locker;

            var session = await _sessionManager.FindByUserIdAsync(candidate.UserId, cancellationToken);

            if (session is null || (session.LastHeartbeatUtc.HasValue && session.LastHeartbeatUtc.Value >= cutoff))
            {
                continue;
            }

            var profile = await _agentManager.FindByUserIdAsync(session.UserId, cancellationToken);

            // The agent was last heard from at the last heartbeat, not when this sweep noticed, so both the lost
            // contact and the sign-off it causes are dated by it: the time in between is not time worked.
            var lastHeardUtc = session.LastHeartbeatUtc ?? session.ModifiedUtc ?? _clock.UtcNow;

            if (profile is not null)
            {
                await RecordSessionAsync(ContactCenterConstants.Events.AgentHeartbeatLost, profile, session, connectionId: null, "session-expired", lastHeardUtc, closesSession: true, cancellationToken);
            }

            if (profile is not null && profile.PresenceStatus != AgentPresenceStatus.Offline)
            {
                // Take the agent offline but leave their queue and campaign memberships intact. A lapsed
                // heartbeat means the agent stopped being reachable, not that they chose to stop working, and
                // routing already refuses anyone who is not Available with a live session. Signing them out here
                // instead stranded agents in an "Available but signed into nothing" state: the agent bar happily
                // restores presence to Available on reconnect, but nothing restores the memberships, so routing
                // silently skipped them with "no agents are currently available for this queue".
                await _presenceManager.MarkOfflineAsync(session.UserId, "session-expired", new AgentStateChangeContext
                {
                    Actor = ContactCenterActor.System,
                    Source = AgentStateChangeSources.SessionExpired,
                    AgentSessionId = session.ItemId,
                    ChangedUtc = lastHeardUtc,
                }, cancellationToken);
            }

            // A session can reach this cleanup path purely by cookie expiry, which never raises a sign-out and so
            // never revokes the agent's browser soft-phone credentials. Revoke them here so the durable backstop
            // tears down the same credentials the interactive sign-out flow would have.
            await SoftPhoneCredentialRevocation.RevokeForUserAsync(_credentialRevokers, session.UserId, "session-expired", _logger, cancellationToken);

            await _sessionManager.DeleteAsync(session, cancellationToken);
            count++;
        }

        return count;
    }

    private Task RecordSessionAsync(
        string eventType,
        AgentProfile profile,
        AgentSession session,
        string connectionId,
        string reason,
        DateTime occurredUtc,
        bool closesSession,
        CancellationToken cancellationToken)
    {
        // A lapsed session is lost as a whole, so none of its connections are open after the event; a connect or
        // disconnect leaves whatever the session still holds.
        var data = new AgentSessionEventData
        {
            AgentId = profile.ItemId,
            UserId = session.UserId,
            AgentSessionId = session.ItemId,
            ConnectionId = connectionId,
            OpenConnectionCount = closesSession ? 0 : session.ConnectionIds.Count,
            LastHeartbeatUtc = session.LastHeartbeatUtc,
            Reason = reason,
            OccurredUtc = occurredUtc,
        };

        var actor = closesSession
            ? ContactCenterActor.System
            : ContactCenterActor.Agent(session.UserId);

        return _auditRecorder.RecordAgentSessionAsync(eventType, data, actor, cancellationToken);
    }

    private static string GetLockKey(string userId)
    {
        return $"ContactCenterAgentSession:{userId}";
    }
}
