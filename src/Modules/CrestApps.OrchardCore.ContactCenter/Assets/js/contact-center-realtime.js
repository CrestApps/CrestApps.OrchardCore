/*
 * Contact Center real-time client helper.
 *
 * A thin convenience wrapper around the Microsoft SignalR client for connecting to the Contact Center
 * hub (`ContactCenterHub`). It manages the connection, sends periodic heartbeats so the server does not
 * consider the agent session stale, retrieves the reconnect snapshot, and dispatches the strongly-typed
 * server callbacks (`PresenceChanged`, `OfferReceived`, `OfferRevoked`, `QueueStatsChanged`, `InteractionChanged`).
 *
 * Usage:
 *   const client = window.contactCenterRealTime.connect({
 *       hubUrl: '/path/to/hub',
 *       onSnapshot: (snapshot) => { ... },
 *       onPresenceChanged: (n) => { ... },
 *       onOfferReceived: (n) => { ... },
 *       onOfferRevoked: (n) => { ... },
 *       onQueueStatsChanged: (n) => { ... },
 *       onInteractionChanged: (n) => { ... },
 *       onSessionEnded: () => { ... }
 *   });
 *
 * The connection ends with the person's session. It is not tried again then until they signed in again (see the Resources
 * module's session/session-monitor.js), and onSessionEnded says so in place of onDisconnected.
 */
import { pageSession } from '../../../CrestApps.OrchardCore.Resources/Assets/js/session/page-session.js';

(function (window) {
    'use strict';

    var DEFAULT_HEARTBEAT_INTERVAL_MS = 30000;

    // The hub carries the agent's presence, so the client never stops trying to reach it: SignalR's default schedule
    // gives up after about 42 seconds, which a server restart outlasts, and the agent then stays offline to routing
    // until the page is reloaded.
    var RECONNECT_DELAYS_MS = [0, 2000, 5000, 10000, 20000, 30000];

    function reconnectDelayMs(previousRetryCount) {
        var index = Math.max(0, Math.min(previousRetryCount || 0, RECONNECT_DELAYS_MS.length - 1));

        return RECONNECT_DELAYS_MS[index];
    }

    function noop() { }

    function connect(options) {
        options = options || {};

        if (!window.signalR) {
            throw new Error('The SignalR client library is not loaded. Require the "signalr" resource first.');
        }

        if (!options.hubUrl) {
            throw new Error('A "hubUrl" option is required to connect to the Contact Center hub.');
        }

        var connection = new window.signalR.HubConnectionBuilder()
            .withUrl(options.hubUrl)
            .withAutomaticReconnect({
                nextRetryDelayInMilliseconds: function (retryContext) {
                    return reconnectDelayMs(retryContext.previousRetryCount);
                }
            })
            .build();

        var session = pageSession();
        var stopped = false;
        var restartAttempt = 0;
        var restartTimer = null;

        connection.on('PresenceChanged', options.onPresenceChanged || noop);
        connection.on('OfferReceived', options.onOfferReceived || noop);
        connection.on('OfferRevoked', options.onOfferRevoked || noop);
        connection.on('QueueStatsChanged', options.onQueueStatsChanged || noop);
        connection.on('RecordingStateChanged', options.onRecordingStateChanged || noop);
        connection.on('InteractionChanged', options.onInteractionChanged || noop);
        connection.on('CallQualityAlert', options.onCallQualityAlert || noop);
        connection.on('MembershipChanged', function () {
            loadSnapshot().catch(function () { });
        });

        var heartbeatIntervalMs = options.heartbeatIntervalMs || DEFAULT_HEARTBEAT_INTERVAL_MS;
        var heartbeatTimer = null;

        function startHeartbeat() {
            stopHeartbeat();
            heartbeatTimer = window.setInterval(function () {
                connection.invoke('Heartbeat').catch(function () { });
            }, heartbeatIntervalMs);
        }

        function stopHeartbeat() {
            if (heartbeatTimer) {
                window.clearInterval(heartbeatTimer);
                heartbeatTimer = null;
            }
        }

        function loadSnapshot() {
            return connection.invoke('GetSnapshot').then(function (snapshot) {
                if (typeof options.onSnapshot === 'function') {
                    options.onSnapshot(snapshot);
                }

                return snapshot;
            });
        }

        connection.onreconnected(function (connectionId) {
            startHeartbeat();

            if (typeof options.onConnected === 'function') {
                options.onConnected();
            }

            loadSnapshot()
                .then(function (snapshot) {
                    if (typeof options.onReconnected === 'function') {
                        options.onReconnected(connectionId, snapshot);
                    }
                })
                .catch(function () { });
        });

        connection.onreconnecting(function (error) {
            stopHeartbeat();
            session.check();

            if (typeof options.onReconnecting === 'function') {
                options.onReconnecting(error);
            }
        });

        connection.onclose(function (error) {
            stopHeartbeat();

            // Said by the session's own handler below.
            if (session.isEnded()) {
                return;
            }

            session.check();

            if (typeof options.onDisconnected === 'function') {
                options.onDisconnected(error);
            }

            // A connection the page did not stop is started again: automatic reconnect does not cover a start
            // that never succeeded, nor a connection the server closed outright.
            if (!stopped) {
                scheduleRestart();
            }
        });

        var resolveStarted;
        var started = new Promise(function (resolve) {
            resolveStarted = resolve;
        });

        function scheduleRestart() {
            if (restartTimer || stopped || session.isEnded()) {
                return;
            }

            restartTimer = window.setTimeout(function () {
                restartTimer = null;
                restartAttempt++;
                startConnection();
            }, reconnectDelayMs(restartAttempt + 1));
        }

        function startConnection() {
            var isRestart = restartAttempt > 0;

            return connection.start().then(function () {
                restartAttempt = 0;
                startHeartbeat();

                if (typeof options.onConnected === 'function') {
                    options.onConnected();
                }

                return loadSnapshot().catch(function () { }).then(function (snapshot) {
                    if (isRestart && typeof options.onReconnected === 'function') {
                        options.onReconnected(connection.connectionId, snapshot);
                    }

                    resolveStarted(snapshot);
                });
            }).catch(function (error) {
                if (session.isEnded()) {
                    return;
                }

                if (typeof options.onError === 'function') {
                    options.onError(error);
                }

                scheduleRestart();
                session.check();
            });
        }

        session.onEnded(function () {
            if (stopped) {
                return;
            }

            stopHeartbeat();

            if (restartTimer) {
                window.clearTimeout(restartTimer);
                restartTimer = null;
            }

            connection.stop().catch(function () { });

            if (typeof options.onSessionEnded === 'function') {
                options.onSessionEnded();
            } else if (typeof options.onDisconnected === 'function') {
                options.onDisconnected();
            }
        });

        session.onResumed(function () {
            if (!stopped) {
                restartAttempt = Math.max(1, restartAttempt);
                startConnection();
            }
        });

        startConnection();

        return {
            connection: connection,
            started: started,
            getSnapshot: loadSnapshot,
            watchQueue: function (queueId) {
                return connection.invoke('WatchQueue', queueId);
            },
            unwatchQueue: function (queueId) {
                return connection.invoke('UnwatchQueue', queueId);
            },
            stop: function () {
                stopped = true;
                stopHeartbeat();

                if (restartTimer) {
                    window.clearTimeout(restartTimer);
                    restartTimer = null;
                }

                return connection.stop();
            }
        };
    }

    window.contactCenterRealTime = {
        connect: connect
    };
})(window);
