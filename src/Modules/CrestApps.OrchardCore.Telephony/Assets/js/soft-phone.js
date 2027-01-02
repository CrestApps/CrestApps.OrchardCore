/*
 * Provider-agnostic soft phone client.
 *
 * Connects to the Telephony SignalR hub and drives the floating soft phone UI. The widget can be
 * dragged, remembers its position and open state, reflects the provider/connection status, shows a
 * call history, and reaches the same provider implementation regardless of which telephony provider
 * is configured server-side.
 */
import { pageSession } from '../../../CrestApps.OrchardCore.Resources/Assets/js/session/page-session.js';
import { formatPhoneNumber, normalizeDialNumber } from './soft-phone/format.js';
import {
    QUALITY_POOR_LOSS_PERCENT,
    QUALITY_POOR_MOS,
    QUALITY_SILENT_MIC_SAMPLES,
    estimateMos,
    isCaptureSilent,
    parseWebRtcStats,
    readJitterBufferMs,
    windowedMicrophoneLevel,
} from './soft-phone/quality.js';
import {
    LEVEL_SILENT,
    captureProbeNeedsRebuild,
    createLevelProbe,
    inboundProbeNeedsRebuild,
    isTrackDeliverable,
    probeLevel,
    selectReceiveTrack,
} from './soft-phone/level-probe.js';
import { createHoldAudioController, findAudioSender } from './soft-phone/hold-audio.js';
import { describeProviderError, getProviderErrorName, getProviderErrorText } from './soft-phone/provider-errors.js';
import { connectedAtFor, durationMeta, formatCallStatus, formatElapsed } from './soft-phone/call-status.js';
import {
    captureWithFallback,
    isVirtualAudioDevice,
    resolveDeviceLabel,
    shouldFallBackToDefaultSpeaker,
} from './soft-phone/audio-devices.js';
import { clampBoostDb, createBoostPipeline, describeBoost } from './soft-phone/mic-boost.js';
import {
    RAW_CAPTURE_SILENT_LEVEL,
    clampVoiceIsolationEngine,
    clampVoiceIsolationStrength,
    createVoiceIsolationPipeline,
    describeVoiceIsolation,
    isVoiceIsolationSupported,
} from './soft-phone/voice-isolation.js';
import { clampAutoLevelGainDb } from './soft-phone/auto-level.js';
import { applyPlayoutDelay, clampPlayoutDelay, concealmentPercent } from './soft-phone/playout-delay.js';
import {
    clampSignalingRegion,
    describeSignalingRegion,
    resolveSignalingRegion,
    withSignalingRegion,
} from './soft-phone/signaling-region.js';
import { classifyProviderWarning, describeProviderWarning } from './soft-phone/diagnostics.js';
import { iceServersIncludeTurn, isTelnyxTerminalState, mapTelnyxOutboundState } from './soft-phone/telnyx-state.js';
import { reconnectDelayMs } from './soft-phone/reconnect.js';
import {
    OUTBOUND_SILENCE_MS,
    hasLiveAudioTrack,
    releaseSharedCapture,
    replaceSendTrackOnPeers,
    startOutboundAudioMonitor,
} from './soft-phone/send-audio.js';
import {
    holdCommandRoute,
    isAgentHeld,
    pruneAgentHolds,
    reconcileAgentHold,
    rememberAgentHold,
    resolveReportedState,
} from './soft-phone/agent-hold.js';
import {
    conferenceMuted,
    isAgentMuted,
    muteGroupCallIds,
    pruneAgentMutes,
    reconcileAgentMute,
    rememberAgentMute,
} from './soft-phone/agent-mute.js';
import {
    OFFER_LEG_CAPABILITY,
    classifyOfferLeg,
    forgetAcceptedOffer,
    readOfferLegTag,
    rememberAcceptedOffer,
} from './soft-phone/offer-leg.js';
import {
    forgetAnsweredElsewhereCall,
    forgetUnacceptedOfferCall,
    planOfferCallReport,
    rememberAnsweredElsewhereCall,
    rememberUnacceptedOfferCall,
} from './soft-phone/offer-report.js';
import {
    EXTENSION_CALL_KEY,
    armAutoAnswer,
    autoAnswerOfferKey,
    canArmForAcceptedOffer,
    createAutoAnswerArm,
    disarmAutoAnswer,
    disarmOtherOffers,
    isDestinationLeg,
    shouldAutoAnswerInboundLeg,
} from './soft-phone/auto-answer.js';
import {
    createPredictiveStandby,
    noteAcceptedReservation,
    noteStandbyLeg,
    readStandbyLegTag,
    setPredictiveStandby,
    shouldAnswerAcceptedReservationLeg,
    shouldStandbyAnswerLeg,
    wasStandbyLegSeen,
} from './soft-phone/predictive-standby.js';
import {
    anyMonitorLegTalks,
    armMonitorLeg,
    claimMonitorLegArm,
    createMonitorLegArms,
    describeMonitorLegMedia,
    disarmMonitorLeg,
    holdsMonitorLeg,
    monitorLegAction,
    monitorLegReplaces,
    planMonitorCallPromotion,
    planMonitorLegPromotion,
    readMonitorLegMedia,
    readMonitorLegTag,
} from './soft-phone/monitor-leg.js';
import {
    planEntryEnd,
    planEntryStart,
    planNumberField,
    resolveDialTarget,
    resolvePeerNumber,
} from './soft-phone/dial-target.js';
import {
    BRIDGED_DIAL_LEG_CAPABILITY,
    bridgedDialRequest,
    planKeypadDial,
    sharedMicrophoneEnabled,
    shouldDialFromBrowser,
} from './soft-phone/keypad-dial.js';
import {
    OFFER_CHANNEL_NAME,
    OFFER_HANDLED_MESSAGE,
    readOfferHandledMessage,
    shouldRingForOffer,
} from './soft-phone/offer-ring.js';
import {
    RINGBACK_CADENCE,
    createRingbackMemory,
    forgetRemoteParty,
    isRemotePartyRinging,
    noteRemoteParty,
    planRingback,
    pruneRemoteParties,
    ringbackTimeLeftMs,
} from './soft-phone/ringback.js';
import {
    REGISTRATION_RETRY_MS,
    REGISTRATION_TIMEOUT_MS,
    answerClickAction,
    credentialToReportOnReconnect,
    guardRegistration,
    holdsLiveProviderCall,
    isAnswerInProgress,
    planMicrophoneLossRecovery,
    planRegistrationSelfHeal,
    planSessionEndRelease,
    registrationRetryDelay,
    shouldReportRegistrationFailure,
    shouldStartRegistration,
} from './soft-phone/registration.js';
import {
    ANSWER_REGISTRATION_TIMEOUT_MS,
    answerButtonView,
    isOfferActionPending,
    isOfferSettled,
    offerActionClick,
    rememberSettledOffer,
} from './soft-phone/answer-state.js';
import {
    allLegs,
    canConferenceCall,
    createCallLegs,
    forgetLeg,
    legAfterEnd,
    needsCallListResync,
    noteBrowserLeg,
    notePlatformLeg,
    planPlatformReport,
    replaceLeg,
    unreportedLiveLegs,
} from './soft-phone/call-legs.js';
import {
    applyConferenceMemory,
    buildActiveCallsHtml,
    conferenceAfterMerge,
    conferenceLegsWithoutParticipants,
    conferenceMembers,
    createConferenceMemory,
    forgetConferenceCall,
    isOneConference,
    markParticipantLeft,
    planConferenceEnd,
    planConferenceHangup,
    planMerge,
    rememberConference,
    visibleConferenceCalls,
} from './soft-phone/conference.js';
import { planInCallControls } from './soft-phone/in-call-controls.js';
import { carryCallParty, createCallPartyMemory, forgetCallParty, friendlyCallLabel } from './soft-phone/call-labels.js';
import {
    buildKeypadExtensionResultsHtml,
    keypadExtensionMatches,
    resolveKeypadExtension,
} from './soft-phone/keypad-search.js';
import {
    readExtension,
    transferBlockedReason,
    transferModes,
    transferRefusalMessage,
} from './soft-phone/transfer-target.js';
import { createTransferPanel } from './soft-phone/transfer-panel.js';
import {
    callExtensionNumber,
    createExtensionDirectory,
    describeExtension,
    extensionDirectoryEntries,
    extensionName,
    ownExtensions,
    shouldReloadExtensions,
    storeExtensionEntries,
} from './soft-phone/extension-names.js';
import {
    carryCallContext,
    createCallContextMemory,
    createTransferService,
    forgetCallContext,
    resolveServiceTarget,
    serviceDirectoryEntries,
    serviceModes,
} from './soft-phone/transfer-service.js';
import {
    consultCommandResult,
    consultFromCall,
    consultRequest,
    providerTransferRequest,
    readTransferLegTag,
    shouldHoldBeforeTransfer,
} from './soft-phone/bridged-transfer.js';
import { enhancePhoneInput, readPhoneInput } from './soft-phone/phone-input.js';
import { showInAppConfirm } from './soft-phone/in-app-confirm.js';
import {
    createCallNotifiers,
    deliverCallState,
    endAllCalls,
    findVanishedCalls,
    isCallTracked,
    journalCallConnected,
    journalCallEnded,
    journalCallSettled,
    journalCallStarted,
    planCallHeartbeat,
    planOwedCallEnds,
    planShownBrowserCalls,
    readCallJournal,
    trackCall,
} from './soft-phone/browser-calls.js';
import {
    acquireRemoteElement,
    createRemoteElementPool,
    rekeyRemoteElement,
    releaseAllRemoteElements,
    releaseRemoteElement,
    remoteElementFor,
} from './soft-phone/remote-elements.js';
import { incomingCardActionLabels } from './soft-phone/incoming-card.js';
import {
    HOST_BRIDGE_PROTOCOL,
    HOST_PAGE_MESSAGES,
    buildIncomingCallMessage,
    createHostDelegation,
    findHostChannel,
} from './soft-phone/host-bridge.js';
import { VOICEMAIL_ROUTES, voicemailRoute } from './soft-phone/voicemail-route.js';
import {
    classifyMicrophoneError,
    describeBrowserError,
    describeMicrophoneFacts,
} from './soft-phone/microphone-errors.js';
import { offerRingStopDelayMs } from './soft-phone/offer-deadline.js';
import { INBOUND_RING_ACTIONS, inboundRingAction, offerDeclinesRing } from './soft-phone/ring-policy.js';
import {
    deleteVoicemailsInTurn,
    describeVoicemailDeleteFailures,
    voicemailDeleteFailureText,
} from './soft-phone/voicemail-delete.js';

(function () {
    'use strict';

    // The parts of the soft phone with no DOM and no provider in them live in Assets/js/soft-phone/*.js, as ES
    // modules this file imports (above), so one source file runs both in the browser and under the JavaScript unit
    // tests (`npm test`) —
    // which is the point of the split: this file is far too large to test, and those parts are the ones where a
    // silent arithmetic or mapping mistake reaches an agent as a wrong number on screen or a call that looks
    // connected when it is ringing.











    var setPredictiveStandbyFor = setPredictiveStandby;
    var armMonitorLegFor = armMonitorLeg;
    var disarmMonitorLegFor = disarmMonitorLeg;




    var ownExtensionsOf = ownExtensions;







    // Must match the CrestApps.OrchardCore.Telephony.Models.TelephonyCapabilities flags enum.
    var CAPABILITIES = {
        Dial: 1,
        Hangup: 1 << 1,
        Hold: 1 << 2,
        Resume: 1 << 3,
        Mute: 1 << 4,
        Transfer: 1 << 5,
        Merge: 1 << 6,
        SendDigits: 1 << 7,
        ReceiveCalls: 1 << 8,
        Voicemail: 1 << 9,
        Directory: 1 << 10,
        BridgedDial: 1 << 14
    };

    var AUDIO_MODES = {
        None: 0,
        Browser: 1,
        ExternalDevice: 2
    };

    // The widget config renders the audio mode as its numeric enum value, but the SignalR hub serializes the
    // same enum by name (for example "Browser"). Normalize both forms to the numeric value before comparing.
    function normalizeAudioMode(value) {
        if (typeof value === 'number') {
            return value;
        }

        if (typeof value === 'string') {
            if (Object.prototype.hasOwnProperty.call(AUDIO_MODES, value)) {
                return AUDIO_MODES[value];
            }

            var parsed = parseInt(value, 10);

            return isNaN(parsed) ? -1 : parsed;
        }

        return -1;
    }

    var normalizeState = window.telephonyClient.normalizeCallState;

    function isActive(stateName) {
        return stateName === 'Connecting' || stateName === 'Ringing' || stateName === 'Connected' || stateName === 'OnHold';
    }

    function parseConfig(rootElement) {
        var raw = rootElement.getAttribute('data-config');

        if (!raw) {
            return { hubUrl: '', capabilities: 0, strings: {} };
        }

        try {
            return JSON.parse(raw);
        } catch (e) {
            return { hubUrl: '', capabilities: 0, strings: {} };
        }
    }

    var escapeHtml = window.telephonyClient.escapeHtml;

    function buildRegistrationConfigUrl(config) {
        if (config.registrationConfigUrl) {
            return config.registrationConfigUrl;
        }

        var parts = window.location.pathname.split('/').filter(function (part) {
            return !!part;
        });
        var adminPrefix = parts.length ? parts[0] : 'Admin';

        return '/' + adminPrefix + '/contact-center/agent/soft-phone/registration-config';
    }

    function fetchRegistrationConfig(config) {
        return pageSession().fetch(buildRegistrationConfigUrl(config), {
            method: 'GET',
            credentials: 'same-origin',
            headers: {
                Accept: 'application/json'
            }
        }).then(function (response) {
            if (!response.ok) {
                throw new Error('The browser media registration configuration is unavailable.');
            }

            return response.json();
        });
    }

    function createRemoteStreamSink(setRemoteStream) {
        var remoteStream = new MediaStream();

        return {
            stream: remoteStream,
            addTrack: function (track) {
                remoteStream.addTrack(track);
                setRemoteStream(remoteStream);
            },
            clear: function () {
                remoteStream.getTracks().forEach(function (track) {
                    remoteStream.removeTrack(track);
                    track.stop();
                });
                setRemoteStream(null);
            }
        };
    }

    function createBrowserMediaAdapterRegistry(rootElement, config) {
        var adapters = {};

        /*
         * IBrowserMediaAdapter contract:
         *   adapter(context) -> Promise/session
         *   context: { config, credentials, localStream, remoteAudioElement, setRemoteStream, showError }
         *   session: { handleCallState(call), dispose() }
         *
         * The registry is intentionally scoped to this soft-phone instance/page. Providers add server
         * contributors through shell DI; the browser does not expose a global adapter registry. A provider
         * that ships its own browser media stack registers it on the instance through
         * `registerMediaAdapter`, so one page can host adapters from different providers without a
         * process-wide registry that any script could silently overwrite.
         */
        adapters.sipjs = createSipJsBrowserMediaAdapter(rootElement, config);
        adapters['telnyx-webrtc'] = createTelnyxBrowserMediaAdapter(rootElement, config);

        return adapters;
    }

    function createSipJsBrowserMediaAdapter(rootElement, widgetConfig) {
        return function (context) {
            var sip = window.SIP;

            if (!sip || typeof sip.UserAgent !== 'function') {
                return Promise.reject(new Error('SIP.js is required for the configured browser audio adapter.'));
            }

            return fetchRegistrationConfig(widgetConfig).then(function (registrationConfig) {
                return createSipJsSession(sip, context, registrationConfig);
            });
        };
    }

    function createSipJsSession(sip, context, registrationConfig) {
        var signaling = registrationConfig.signaling || {};
        var credential = registrationConfig.credential || {};
        var ice = registrationConfig.ice || {};
        var media = registrationConfig.media || {};
        var remoteSink = createRemoteStreamSink(context.setRemoteStream);
        var peerConnection = null;
        var activeSession = null;
        var sessions = [];
        var registerer = null;
        var disposed = false;

        if (!signaling.webSocketUrl || !signaling.sipUri || !signaling.authorizationUser || !credential.value) {
            return Promise.reject(new Error('The browser media registration configuration is incomplete.'));
        }

        function getSessionDescriptionHandler(session) {
            return session && session.sessionDescriptionHandler
                ? session.sessionDescriptionHandler
                : null;
        }

        function attachPeerConnection(session) {
            var handler = getSessionDescriptionHandler(session);

            if (!handler || !handler.peerConnection || peerConnection === handler.peerConnection) {
                return;
            }

            peerConnection = handler.peerConnection;
            context.localStream.getTracks().forEach(function (track) {
                var alreadyAdded = peerConnection.getSenders().some(function (sender) {
                    return sender.track === track;
                });

                if (!alreadyAdded) {
                    peerConnection.addTrack(track, context.localStream);
                }
            });

            peerConnection.getReceivers().forEach(function (receiver) {
                if (receiver.track) {
                    remoteSink.addTrack(receiver.track);
                }
            });
            peerConnection.addEventListener('track', function (event) {
                if (event.track) {
                    remoteSink.addTrack(event.track);
                }
            });
        }

        function isUp(session) {
            return session.state !== 'Terminated';
        }

        function wireSession(session) {
            activeSession = session;
            // A call that arrives during another becomes the active one, and the first goes on.
            sessions = sessions.filter(isUp).concat(session);
            attachPeerConnection(session);

            if (session.stateChange && typeof session.stateChange.addListener === 'function') {
                session.stateChange.addListener(function () {
                    attachPeerConnection(session);
                });
            }
        }

        function setMicrophoneEnabled(enabled) {
            context.localStream.getAudioTracks().forEach(function (track) {
                track.enabled = enabled;
            });
        }

        function requestHold(hold) {
            if (!activeSession || typeof activeSession.invite !== 'function') {
                return Promise.resolve();
            }

            var modifiers = hold && sip.Web && sip.Web.holdModifier
                ? [sip.Web.holdModifier]
                : [];

            return Promise.resolve(activeSession.invite({ requestDelegate: {}, sessionDescriptionHandlerModifiers: modifiers })).catch(function () { });
        }

        function terminateSession() {
            if (!activeSession) {
                return Promise.resolve();
            }

            if (typeof activeSession.bye === 'function') {
                return Promise.resolve(activeSession.bye()).catch(function () { });
            }

            if (typeof activeSession.dispose === 'function') {
                return Promise.resolve(activeSession.dispose()).catch(function () { });
            }

            return Promise.resolve();
        }

        var userAgent = new sip.UserAgent({
            uri: sip.UserAgent.makeURI(signaling.sipUri),
            displayName: signaling.displayName || '',
            authorizationUsername: signaling.authorizationUser,
            authorizationPassword: credential.value,
            transportOptions: {
                server: signaling.webSocketUrl
            },
            sessionDescriptionHandlerFactoryOptions: {
                constraints: {
                    audio: true,
                    video: false
                },
                peerConnectionConfiguration: {
                    iceServers: ice.iceServers || [],
                    iceTransportPolicy: ice.iceTransportPolicy || 'all'
                }
            },
            delegate: {
                onInvite: function (invitation) {
                    wireSession(invitation);
                    Promise.resolve(invitation.accept({
                        sessionDescriptionHandlerOptions: {
                            constraints: {
                                audio: true,
                                video: false
                            }
                        }
                    })).then(function () {
                        attachPeerConnection(invitation);
                    }).catch(function (error) {
                        context.showError(error && error.message ? error.message : String(error));
                    });
                }
            }
        });

        registerer = new sip.Registerer(userAgent, {
            expires: Math.max(30, Math.floor((Date.parse(credential.expiresAtUtc) - Date.now()) / 1000))
        });

        return userAgent.start().then(function () {
            return registerer.register();
        }).then(function () {
            return {
                providerConfig: registrationConfig,
                mediaCodecs: media.codecs || [],
                // Whether the browser places its own outbound calls (Telnyx) instead of the server originating
                // a leg to this registered client.
                canOriginate: !!registrationConfig.clientOriginatesCalls,
                outboundCallerId: registrationConfig.outboundCallerId || '',
                // Places an outbound call from the registered browser client and returns a controller. The
                // caller id, when supplied, is presented as the SIP P-Asserted-Identity (required by Telnyx).
                // onState receives soft-phone state names: 'Ringing', 'Connected', 'Disconnected'.
                originate: function (destination, callerId, onState) {
                    var notify = typeof onState === 'function' ? onState : function () { };

                    if (disposed) {
                        notify('Disconnected');

                        return null;
                    }

                    var atIndex = (signaling.sipUri || '').indexOf('@');
                    var domain = atIndex >= 0
                        ? signaling.sipUri.substring(atIndex + 1).replace(/[;>].*$/, '')
                        : 'sip.telnyx.com';
                    var targetUri = sip.UserAgent.makeURI('sip:' + destination + '@' + domain);

                    if (!targetUri) {
                        notify('Disconnected');

                        return null;
                    }

                    var extraHeaders = [];

                    if (callerId) {
                        extraHeaders.push('P-Asserted-Identity: <sip:' + callerId + '@' + domain + '>');
                    }

                    var inviter = new sip.Inviter(userAgent, targetUri, {
                        // Early media is intentionally off: negotiating media on a provisional (183) response
                        // caused the session to terminate mid-ring. Media is set up from the 200 OK on answer.
                        earlyMedia: false,
                        sessionDescriptionHandlerOptions: {
                            constraints: { audio: true, video: false }
                        },
                        extraHeaders: extraHeaders
                    });

                    wireSession(inviter);

                    inviter.stateChange.addListener(function (state) {
                        if (state === 'Established') {
                            setMicrophoneEnabled(true);
                            notify('Connected');
                        } else if (state === 'Terminating' || state === 'Terminated') {
                            notify('Disconnected');
                        }
                    });

                    Promise.resolve(inviter.invite({
                        requestDelegate: {
                            onProgress: function () { notify('Ringing'); },
                            onReject: function () { notify('Disconnected'); }
                        }
                    })).catch(function () {
                        notify('Disconnected');
                    });

                    return {
                        terminate: function () {
                            var currentState = inviter.state;

                            // An established call is ended with BYE; an INVITE that has not been answered yet
                            // must be cancelled (CANCEL), which BYE cannot do.
                            if (currentState === 'Established') {
                                return Promise.resolve(inviter.bye()).catch(function () { });
                            }

                            if (currentState === 'Initial' || currentState === 'Establishing') {
                                return Promise.resolve(inviter.cancel()).catch(function () { });
                            }

                            if (typeof inviter.dispose === 'function') {
                                return Promise.resolve(inviter.dispose()).catch(function () { });
                            }

                            return Promise.resolve();
                        },
                        setHold: function (hold) { return requestHold(hold); },
                        setMute: function (mute) { setMicrophoneEnabled(!mute); return Promise.resolve(); }
                    };
                },
                handleCallState: function (call) {
                    var stateName = normalizeState(call && call.state);

                    if (stateName === 'Disconnected' || stateName === 'Failed' || !call) {
                        return terminateSession();
                    }

                    setMicrophoneEnabled(stateName === 'Connected' && !call.isMuted);

                    if (stateName === 'OnHold') {
                        return requestHold(true);
                    }

                    if (stateName === 'Connected') {
                        return requestHold(false);
                    }

                    return Promise.resolve();
                },
                // Whether a call is up or being set up: tearing the registration down would hang it up.
                hasLiveCalls: function () {
                    return !disposed && sessions.some(isUp);
                },
                dispose: function () {
                    if (disposed) {
                        return Promise.resolve();
                    }

                    disposed = true;
                    remoteSink.clear();

                    return terminateSession()
                        .then(function () {
                            return registerer ? registerer.unregister().catch(function () { }) : null;
                        })
                        .then(function () {
                            return userAgent.stop().catch(function () { });
                        });
                }
            };
        });
    }

    // Determines whether a Telnyx WebRTC error is a benign hang-up failure. When the local side ends a call
    // the SDK tries to send a SIP BYE; if the socket or the remote leg has already gone away that send fails
    // with BYE_SEND_FAILED ("Failed to hang up cleanly"). The call is ending regardless, so this is noise
    // rather than a fault the agent needs to see.
    function isBenignHangupError(error) {
        if (!error) {
            return false;
        }

        var code = error.code || error.name || '';
        var message = error.message || error.error || (typeof error === 'string' ? error : '');
        var haystack = (String(code) + ' ' + String(message)).toUpperCase();

        return haystack.indexOf('BYE_SEND_FAILED') !== -1 || haystack.indexOf('HANG UP CLEANLY') !== -1;
    }

    // Maps configured codec names (for example "opus", "G722", "PCMU") to the { mimeType } shape the Telnyx SDK's
    // preferred_codecs call option expects, which it applies with RTCRtpTransceiver.setCodecPreferences. This
    // only reorders the browser's SDP OFFER; the Telnyx gateway's answer still picks the final codec, so a codec
    // Telnyx does not support on the media path is not negotiated regardless. In practice Telnyx transcodes the
    // WebRTC<->SIP/PSTN/conference legs to G711/G722, so Opus is not negotiated even though the browser offers it;
    // this hook is here so an admin can influence ordering (and so Opus is used automatically if Telnyx ever
    // enables it on the path). Item 2's quality telemetry reports the codec actually negotiated.
    function buildPreferredCodecs(codecs) {
        if (!Array.isArray(codecs) || codecs.length === 0) {
            return null;
        }

        // setCodecPreferences requires full RTCRtpCodec descriptors (mimeType AND clockRate, plus channels for
        // stereo codecs); a bare { mimeType } throws "Required member is undefined" and aborts the call. So build
        // the preference from the browser's real audio codec capabilities, which carry those members. If the
        // browser cannot report capabilities, return null and let the SDK/browser default ordering stand.
        if (typeof RTCRtpSender === 'undefined' || typeof RTCRtpSender.getCapabilities !== 'function') {
            return null;
        }

        var capabilities = RTCRtpSender.getCapabilities('audio');
        var available = (capabilities && capabilities.codecs) || [];

        if (!available.length) {
            return null;
        }

        var ordered = [];

        // Add the configured codecs first, in preference order, matched case-insensitively against the real
        // capabilities (each match is a valid RTCRtpCodec).
        codecs.forEach(function (codec) {
            var name = String(codec || '').trim();

            if (!name) {
                return;
            }

            var mimeType = (/^(audio|video)\//i.test(name) ? name : 'audio/' + name).toLowerCase();

            available.forEach(function (capability) {
                if (capability.mimeType && capability.mimeType.toLowerCase() === mimeType &&
                    ordered.indexOf(capability) === -1) {
                    ordered.push(capability);
                }
            });
        });

        // Append every remaining capability so this only REORDERS the offer and never removes a codec the peer
        // needs (for example telephone-event for DTMF or comfort noise).
        available.forEach(function (capability) {
            if (ordered.indexOf(capability) === -1) {
                ordered.push(capability);
            }
        });

        return ordered.length ? ordered : null;
    }

    function createTelnyxBrowserMediaAdapter(rootElement, widgetConfig) {
        return function (context) {
            var telnyx = window.TelnyxWebRTC;

            if (!telnyx || typeof telnyx.TelnyxRTC !== 'function') {
                return Promise.reject(new Error('The Telnyx WebRTC SDK is required for the configured browser audio adapter.'));
            }

            return fetchRegistrationConfig(widgetConfig).then(function (registrationConfig) {
                return createTelnyxSession(telnyx, context, registrationConfig);
            });
        };
    }

    function createTelnyxSession(telnyx, context, registrationConfig) {
        var signaling = registrationConfig.signaling || {};
        var credential = registrationConfig.credential || {};
        var ice = registrationConfig.ice || {};
        var media = registrationConfig.media || {};
        // Codec preference applied to both outbound newCall and inbound answer (see buildPreferredCodecs).
        var preferredCodecs = buildPreferredCodecs(media.codecs);
        // The page's own remote audio element. Each call plays through an element of its own (see
        // soft-phone/remote-elements.js): the first call gets this one and a call beside it a new one, so a second
        // call never attaches its stream over a held call's.
        var remoteElement = context.remoteAudioElement;
        var remoteElements = createRemoteElementPool(remoteElement, createCallAudioElement, disposeCallAudioElement);
        var pendingElementSequence = 0;

        function createCallAudioElement() {
            if (!remoteElement || !remoteElement.parentNode || typeof document === 'undefined') {
                return null;
            }

            try {
                var element = document.createElement('audio');

                element.autoplay = true;
                element.setAttribute('data-telephony-remote-audio-call', '');

                // Play on the output the agent chose for the page's own element.
                if (remoteElement.sinkId && typeof element.setSinkId === 'function') {
                    Promise.resolve(element.setSinkId(remoteElement.sinkId)).catch(function () { });
                }

                remoteElement.parentNode.insertBefore(element, remoteElement.nextSibling);

                return element;
            } catch (error) {
                return null;
            }
        }

        function disposeCallAudioElement(element) {
            try {
                element.srcObject = null;

                if (element.parentNode) {
                    element.parentNode.removeChild(element);
                }
            } catch (error) { /* best effort */ }
        }

        // The element a call plays through, else the page's own.
        function remoteElementOf(call) {
            return (call && remoteElementFor(remoteElements, call.id)) || remoteElement;
        }

        // Hold audio. Telnyx delivers the caller's audio to this browser, so call.hold() puts the media leg
        // inactive and the caller hears silence. Instead, keep the call up and swap the microphone track on the
        // outbound sender for a hold-audio track (a configured URL, else a quiet comfort tone) so the caller
        // keeps hearing something. A controller is built lazily per call from the media config, so holding one call
        // while another is up never touches the other's sender, and ending one never releases the other's hold; when
        // it or the peer connection is unavailable, applyHold falls back to the provider's native hold.
        var holdAudioByCall = {};

        function holdAudioFor(call) {
            if (typeof createHoldAudioController !== 'function' || !call) {
                return null;
            }

            var key = call.id || '';

            if (!holdAudioByCall[key]) {
                holdAudioByCall[key] = createHoldAudioController({ mediaUrl: media.holdMusicUrl || registrationConfig.holdMusicUrl || '' });
            }

            return holdAudioByCall[key];
        }

        function setRemoteAudioMuted(call, muted) {
            var element = remoteElementOf(call);

            if (element) {
                try { element.muted = !!muted; } catch (error) { /* best effort */ }
            }
        }

        // Put a live call on or off hold with browser-side hold audio, falling back to native hold when there is
        // no controller or no reachable peer connection. On hold the agent's remote audio is muted too, so the
        // parked caller is fully isolated (agent hears the hold silence, caller hears the hold audio).
        function applyHold(call, hold) {
            var peerConnection = call && call.peer && call.peer.instance;
            var holdAudio = holdAudioFor(call);

            if (!holdAudio || !peerConnection) {
                return Promise.resolve(hold ? call.hold() : call.unhold()).catch(function () { });
            }

            if (hold) {
                var micTrack = context.localStream && typeof context.localStream.getAudioTracks === 'function'
                    ? context.localStream.getAudioTracks()[0]
                    : null;

                setRemoteAudioMuted(call, true);

                return holdAudio.engage(peerConnection, micTrack).catch(function () {
                    // Media swap failed; keep the caller from hearing the agent by falling back to native hold.
                    setRemoteAudioMuted(call, false);

                    return Promise.resolve(call.hold()).catch(function () { });
                });
            }

            return holdAudio.release(peerConnection).then(function () {
                setRemoteAudioMuted(call, false);
            }).catch(function () {
                setRemoteAudioMuted(call, false);

                return Promise.resolve(call.unhold()).catch(function () { });
            });
        }

        // Tear a call's hold audio down when it ends -- every call's, when no call is named. Without this, a call
        // that ended while on hold leaves the comfort-tone AudioContext running and the agent's remote audio muted,
        // which is one way a soft phone gets stuck looking held after the call is already gone. Safe to call
        // unconditionally.
        function endHoldAudio(call) {
            var keys = call ? [call.id || ''] : Object.keys(holdAudioByCall);

            keys.forEach(function (key) {
                var holdAudio = holdAudioByCall[key];

                delete holdAudioByCall[key];

                if (holdAudio && holdAudio.isEngaged()) {
                    Promise.resolve(holdAudio.release()).catch(function () { });
                }
            });

            if (call) {
                setRemoteAudioMuted(call, false);

                return;
            }

            setRemoteAudioMuted(null, false);
            Object.keys(remoteElements.byKey).forEach(function (key) {
                try { remoteElements.byKey[key].muted = false; } catch (error) { /* best effort */ }
            });
        }

        // Lets go of what an ended call held: its hold audio and its remote audio element.
        function releaseCallMedia(call) {
            if (!call) {
                return;
            }

            if (holdAudioByCall[call.id || '']) {
                endHoldAudio(call);
            }

            releaseRemoteElement(remoteElements, call.id);
        }

        // Telnyx logs in with the telephony-credential SIP username/password, delivered in the same
        // registration config the SIP.js adapter consumes (authorizationUser + credential.value). The SDK
        // speaks Verto to Telnyx's own WebRTC gateway, so it manages the peer connection, media, and the
        // rtcp-mux/SDP details internally; no SDP workaround is needed on this path.
        var login = signaling.authorizationUser;
        var password = credential.value;

        if (!login || !password) {
            return Promise.reject(new Error('The browser media registration configuration is incomplete.'));
        }

        var currentCall = null;
        // The provider calls this browser holds, kept apart by kind (see soft-phone/call-legs.js): the leg carrying a
        // call the server tracks, which the server's reports drive, and a call placed from the keypad, which has no
        // platform interaction behind it and which those reports must never touch. Which of them is currentCall only
        // says whose events the adapter is listening to; it used to decide which call a server report acted on too,
        // so a keypad call placed on top of a held platform call took every later hold, resume and hang-up meant for
        // the caller's leg.
        var legs = createCallLegs();
        // The state callback of every call this browser placed, or answered for itself, keyed by the provider's call
        // id (see soft-phone/browser-calls.js). It used to be a single callback for "the" outbound call, which the next
        // call placed took over: a call held while the agent dialed another was never heard to end.
        var callNotifiers = createCallNotifiers();
        // An inbound leg that is ringing but has not been answered yet (a direct extension call). It is surfaced
        // to the soft-phone core as an Answer/Decline prompt; until the agent chooses it is not the currentCall.
        var inboundRingingCall = null;
        // Legs the platform rang for a Contact Center offer that is still ringing on screen, handed to the core to
        // hold (unanswered, and not rung as a call of their own) until the agent accepts or declines the offer.
        var heldOfferCalls = [];
        // Legs the platform rang a supervisor's phone on to listen to a call (see soft-phone/monitor-leg.js). The core
        // answers the one it armed for; they are never the current call and never a row in the call list.
        var monitorCalls = [];
        var disposed = false;

        // Media-quality sampler state for the active call. A getStats sample is taken every few seconds while a
        // call is active; the samples feed a rolling summary, a poor-connection signal for the degraded-state
        // UX, and periodic + end-of-call reports to the server. Cleared when the call ends or the session is
        // disposed. This is the early-warning system that would have caught the recent TURN/one-way-audio bug.
        var QUALITY_SAMPLE_INTERVAL_MS = 8000;
        // Only transmit every Nth periodic sample to the server (plus every poor-state change and the final
        // summary), so an 8s sampling cadence does not become 8s of hub traffic per call.
        var QUALITY_TRANSMIT_EVERY = 3;
        var qualityTimer = null;
        var qualityState = null;
        // Watches the live call for audio that stops leaving it (see soft-phone/send-audio.js).
        var outboundMonitor = null;

        // Loudness probes for the two directions, measured in the browser rather than read out of getStats.
        // They cover what getStats cannot: how loud the far end actually is (no browser reports it), and the
        // capture level in browsers that do not implement RTCAudioSourceStats.
        var captureProbe = null;
        // The id of the track the capture probe was built on, kept even when the build failed so a browser
        // that refuses the graph is not asked again every sample -- only when the track changes.
        var captureProbeTrackId = null;
        var captureProbeTrack = null;
        var inboundProbe = null;
        var inboundProbeTrackId = null;

        // The audio track the soft phone is receiving: whatever the live receiver carries, else the remote
        // element's stream. Like the sender, the receiver is the authority: the provider SDK can replace the
        // stream on the remote element during a call, and a probe left on the first one read 0.000 for the rest of
        // the call while the agent could hear the caller.
        function currentReceiveTrack(peer) {
            var receivers = peer && typeof peer.getReceivers === 'function' ? peer.getReceivers() : null;

            var element = remoteElementOf(currentCall);

            return selectReceiveTrack(receivers, element && element.srcObject);
        }

        function startInboundProbe(track) {
            if (inboundProbe) {
                inboundProbe.dispose();
                inboundProbe = null;
            }

            inboundProbeTrackId = track ? track.id : null;

            if (!track) {
                return;
            }

            var element = remoteElementOf(currentCall);

            inboundProbe = createLevelProbe(typeof MediaStream === 'function'
                ? new MediaStream([track])
                : element && element.srcObject);
        }

        // The audio track the far end is hearing: whatever the live sender carries, else the soft phone's own
        // send stream. The sender is the authority because the provider SDK may be sending a track other than
        // the one it was handed, and a probe on the wrong track measures a microphone nobody hears.
        function currentSendTrack(peer) {
            if (peer && typeof peer.getSenders === 'function') {
                var sender = findAudioSender(peer.getSenders());

                if (sender && sender.track) {
                    return sender.track;
                }
            }

            return context.localStream && typeof context.localStream.getAudioTracks === 'function'
                ? context.localStream.getAudioTracks()[0] || null
                : null;
        }

        // (Re)builds the capture probe on one specific track. The probe is given a stream holding that track
        // alone rather than the shared send stream, so what it binds to is exactly the track named here: a
        // MediaStreamAudioSourceNode takes its stream's track once, at construction, and a stream that briefly
        // holds both the old and the new track mid-swap would leave it to the browser which one it picked.
        function startCaptureProbe(track) {
            if (captureProbe) {
                captureProbe.dispose();
                captureProbe = null;
            }

            captureProbeTrackId = track ? track.id : null;
            captureProbeTrack = track || null;

            if (!track) {
                return;
            }

            var stream = typeof MediaStream === 'function' ? new MediaStream([track]) : context.localStream;

            captureProbe = createLevelProbe(stream);
        }

        function startLevelProbes() {
            stopLevelProbes();

            var call = qualityState && qualityState.call;

            startCaptureProbe(currentSendTrack(call && call.peer && call.peer.instance));
            startInboundProbe(currentReceiveTrack(call && call.peer && call.peer.instance));
        }

        // Points the capture probe at the track now being sent, after the soft phone swapped its microphone
        // mid-call. Called once the swap is committed -- the new track on the sender AND the old one stopped --
        // never from inside the sender swap itself: rebuilding there bound the probe to the send stream while it
        // still held the old track, which the commit then stopped, and the probe read 0.000 for the rest of the
        // call while the far end measured the agent at around 0.3. Leaves the inbound probe alone; the far end
        // did not change.
        function refreshCaptureProbe() {
            if (!qualityState) {
                return;
            }

            var call = qualityState.call;

            startCaptureProbe(currentSendTrack(call && call.peer && call.peer.instance));
        }

        function stopLevelProbes() {
            if (captureProbe) {
                captureProbe.dispose();
                captureProbe = null;
            }

            captureProbeTrackId = null;
            captureProbeTrack = null;

            if (inboundProbe) {
                inboundProbe.dispose();
                inboundProbe = null;
            }

            inboundProbeTrackId = null;
        }

        // Records what was negotiated the moment media is up: the audio m= line and codec maps of both the offer
        // Telnyx sent and the answer the browser gave (or vice versa), the direction, and the provider's leg ids.
        // Every call so far had its codec inferred after the fact from an RTP statistic; nothing ever recorded
        // which codecs the far side OFFERED, so "why G722 and not Opus" could not be answered from any log.
        function reportNegotiation(call) {
            if (typeof context.onNegotiated !== 'function') {
                return;
            }

            try {
                var peer = call && call.peer && call.peer.instance;

                if (!peer) {
                    return;
                }

                var audioLines = function (description) {
                    if (!description || !description.sdp) {
                        return '(none)';
                    }

                    var lines = description.sdp.split(/\r?\n/);
                    var kept = [];

                    for (var i = 0; i < lines.length; i++) {
                        if (lines[i].indexOf('m=audio') === 0 || /^a=(rtpmap|fmtp|ptime|maxptime):/.test(lines[i])) {
                            kept.push(lines[i]);
                        }
                    }

                    return kept.join(' ; ');
                };

                var options = call.options || {};
                var text = 'direction=' + (call.direction || '') +
                    ' callId=' + (call.id || '') +
                    ' ccid=' + (options.telnyxCallControlId || '') +
                    ' leg=' + (options.telnyxLegId || '') +
                    ' | remote(' + ((peer.remoteDescription && peer.remoteDescription.type) || '?') + '): ' + audioLines(peer.remoteDescription) +
                    ' | local(' + ((peer.localDescription && peer.localDescription.type) || '?') + '): ' + audioLines(peer.localDescription);

                context.onNegotiated(text);
            } catch (error) { /* diagnostics only */ }
        }

        // Asks the browser to hold less incoming audio before playing it, when the agent (or the operator) has
        // chosen a shorter hold. Applied when media goes live and again whenever the choice changes, since the
        // receiver is only there once the call is up.
        function applyPlayoutDelayToCall(call) {
            if (typeof context.readPlayoutDelay !== 'function') {
                return;
            }

            var seconds = context.readPlayoutDelay();
            var peer = call && call.peer && call.peer.instance;

            if (!peer) {
                return;
            }

            var applied = applyPlayoutDelay(peer, seconds);

            if (applied === 0 && seconds >= 0 && typeof context.onPlayoutDelayUnsupported === 'function') {
                context.onPlayoutDelayUnsupported();
            }
        }

        function startQualitySampler(call) {
            // Already sampling this call, or nothing to sample.
            if (!call || (qualityState && qualityState.call === call)) {
                return;
            }

            stopQualitySampler(false);

            qualityState = {
                call: call,
                callId: (call && (call.id || call.callId)) || '',
                started: Date.now(),
                samples: 0,
                transmitCounter: 0,
                mosSum: 0,
                minMos: Infinity,
                maxLoss: 0,
                lastPacketsReceived: 0,
                lastPacketsLost: 0,
                lastPoor: false,
                finalSent: false,
                // Capture-side state. minMicLevel starts at Infinity so the first sample sets it, and is
                // reported on the summary: it answers "was this agent audible for the whole call?" from the
                // server log alone, which nothing could before.
                lastAudioEnergy: 0,
                // The previous media-source counters, so the reported microphone level covers the window
                // since the last sample rather than one instant of it.
                lastMediaSource: null,
                silentSamples: 0,
                minMicLevel: Infinity,
                captureAlerted: false,
                // The previous raw inbound stats, kept so the jitter-buffer delay can be read over the window
                // since the last sample rather than averaged across the whole call, which would flatten a
                // buffer that only grew late.
                lastInbound: null,
                maxJitterBufferMs: -1,
                last: null
            };

            startLevelProbes();

            qualityTimer = window.setInterval(sampleQuality, QUALITY_SAMPLE_INTERVAL_MS);
            startOutboundWatch(call);
        }

        // Tells the phone when a connected call stops sending, and marks the call's summary. A stall is sampled at once
        // so a call too short for the regular sample still sends a summary that says so.
        function startOutboundWatch(call) {
            outboundMonitor = typeof startOutboundAudioMonitor !== 'function' ? null : startOutboundAudioMonitor({
                readPeer: function () { return call.peer && call.peer.instance; },
                isSuppressed: function () {
                    // This call's own hold audio, looked up without creating one: holding sends a tone, not the mic.
                    var holdAudio = holdAudioByCall[call.id || ''];

                    return (holdAudio && holdAudio.isEngaged()) ||
                        (typeof context.isOutboundSuppressed === 'function' && context.isOutboundSuppressed());
                },
                onStalled: function (info) {
                    if (qualityState && qualityState.call === call) {
                        qualityState.outboundStalled = true;
                        sampleQuality();
                    }

                    if (typeof context.onOutboundAudioStalled === 'function') {
                        context.onOutboundAudioStalled(info);
                    }
                },
                onResumed: function () {
                    if (typeof context.onOutboundAudioResumed === 'function') {
                        context.onOutboundAudioResumed();
                    }
                }
            });
        }

        function sampleQuality() {
            if (!qualityState) {
                return;
            }

            var call = qualityState.call;
            var peer = call && call.peer && call.peer.instance;

            if (!peer || typeof peer.getStats !== 'function') {
                return;
            }

            Promise.resolve(peer.getStats()).then(function (report) {
                if (!qualityState || qualityState.call !== call || !report || typeof report.forEach !== 'function') {
                    return;
                }

                var parsed = parseWebRtcStats(report);
                var inbound = parsed.inbound;

                if (!inbound) {
                    return;
                }

                var packetsReceived = inbound.packetsReceived || 0;
                var packetsLost = inbound.packetsLost || 0;
                var deltaReceived = Math.max(0, packetsReceived - qualityState.lastPacketsReceived);
                var deltaLost = Math.max(0, packetsLost - qualityState.lastPacketsLost);
                var lossPercent = (deltaReceived + deltaLost) > 0
                    ? (deltaLost / (deltaReceived + deltaLost)) * 100
                    : 0;
                var jitterMs = (inbound.jitter || 0) * 1000;
                var rttMs = parsed.pair && typeof parsed.pair.currentRoundTripTime === 'number'
                    ? parsed.pair.currentRoundTripTime * 1000
                    : (parsed.remoteInbound && typeof parsed.remoteInbound.roundTripTime === 'number'
                        ? parsed.remoteInbound.roundTripTime * 1000
                        : 0);
                // Which statistic the round trip came from. A candidate-pair value is a STUN round trip over the
                // media path; the remote-inbound value is RTCP-derived. When one call reported a steady 2.8 s
                // with healthy jitter and loss, nothing recorded which of the two had said so.
                var rttSource = parsed.pair && typeof parsed.pair.currentRoundTripTime === 'number'
                    ? 'candidate-pair'
                    : (parsed.remoteInbound && typeof parsed.remoteInbound.roundTripTime === 'number'
                        ? 'remote-inbound-rtp'
                        : 'none');

                // What Telnyx reports RECEIVING from this browser: the only far-end-side view of the agent's own
                // audio that the browser can see. Loss and jitter here describe the direction the caller hears.
                var remoteInbound = parsed.remoteInbound;
                var remoteFractionLostPercent = remoteInbound && typeof remoteInbound.fractionLost === 'number'
                    ? remoteInbound.fractionLost * 100
                    : -1;
                var remoteJitterMs = remoteInbound && typeof remoteInbound.jitter === 'number'
                    ? remoteInbound.jitter * 1000
                    : -1;

                // The echo canceller's own view of the capture. A wired headset has almost no acoustic echo to
                // cancel, so a canceller that is nonetheless working hard on it is suppressing the agent's voice
                // -- a classic source of a hollow, distant sound that no level measurement can show.
                var echoStatsReported = !!parsed.mediaSource && typeof parsed.mediaSource.echoReturnLoss === 'number';
                var echoReturnLossDb = echoStatsReported ? parsed.mediaSource.echoReturnLoss : 0;
                var echoReturnLossEnhancementDb = echoStatsReported && typeof parsed.mediaSource.echoReturnLossEnhancement === 'number'
                    ? parsed.mediaSource.echoReturnLossEnhancement
                    : 0;

                // Which track the peer connection is actually sending, and whether it is the stream the soft phone
                // captured. The provider SDK is free to ignore the stream it is handed on the answer path and
                // capture its own -- on the browser's default device, with default constraints -- in which case
                // everything the soft phone measures and configures about "its" microphone describes a track
                // the far end never hears. Comparing track identity here is the only direct test of that.
                var sentTrack = null;

                if (typeof peer.getSenders === 'function') {
                    var senders = peer.getSenders();

                    for (var s = 0; s < senders.length; s++) {
                        if (senders[s].track && senders[s].track.kind === 'audio') {
                            sentTrack = senders[s].track;
                            break;
                        }
                    }
                }

                var localTrack = context.localStream && typeof context.localStream.getAudioTracks === 'function'
                    ? context.localStream.getAudioTracks()[0]
                    : null;
                var sentTrackReported = !!sentTrack;
                var sentTrackLabel = sentTrack ? (sentTrack.label || '') : '';
                var sentTrackIsLocalStream = !!(sentTrack && localTrack && sentTrack.id === localTrack.id);

                // Keep the capture probe on the track being sent. The swap paths rebuild it themselves once a
                // new microphone is committed, but anything that changes the send track without passing through
                // them -- the provider SDK swapping its own track, or a swap whose rebuild was lost -- would
                // otherwise leave the probe reading a stopped track as 0.000 for the rest of the call. The
                // window right after a rebuild has no frames yet and reports unknown (-1), not silence. While a
                // call is on hold the sender carries the comfort tone, so the probe follows it there and back:
                // the level reported is always that of what the far end is being sent.
                var probeTarget = sentTrack || localTrack;

                if (captureProbeNeedsRebuild(captureProbeTrackId,
                    probeTarget ? probeTarget.id : null,
                    probeTarget ? probeTarget.readyState : null)) {
                    startCaptureProbe(probeTarget);
                }

                // The provider's own identifiers for this leg, so a browser-side observation can be joined to the
                // server's webhook and command log for the same leg instead of being lined up by timestamp.
                var callOptions = (call && call.options) || {};
                var providerCallControlId = callOptions.telnyxCallControlId || '';
                var providerLegId = callOptions.telnyxLegId || '';
                var providerSessionId = callOptions.telnyxSessionId || '';
                var bytesReceived = inbound.bytesReceived || 0;
                var mos = estimateMos(rttMs, jitterMs, lossPercent);
                var poor = lossPercent > QUALITY_POOR_LOSS_PERCENT ||
                    mos < QUALITY_POOR_MOS ||
                    (bytesReceived === 0 && packetsReceived > 0);

                // The capture side. Everything above measures the direction the agent is listening to, so a call
                // where the caller cannot hear the agent produced a clean bill of health: no loss, low jitter, a
                // good MOS, and not one number describing the microphone.
                var mediaSource = parsed.mediaSource;
                // Whether the browser reported a capture at all. Reporting an absent measurement as 0 would
                // make "this browser does not expose media-source stats" indistinguishable from "this
                // microphone is delivering silence" -- the same conflation that made a dropped round-trip time
                // read as a perfect connection. So an unmeasured capture is -1, and nothing is concluded from
                // it.
                //
                // The level is the RMS across the window since the previous sample, from the cumulative energy
                // counters, not the instantaneous audioLevel: a single reading every eight seconds landed in a
                // pause between words often enough to log Mic=0.000 for an agent the far end could hear.
                var micLevel = windowedMicrophoneLevel(mediaSource, qualityState.lastMediaSource);

                // The raw microphone's peak level since the last sample, where voice isolation meters it ahead of
                // its processing (-1 otherwise). The browser reports no capture statistics for the processed track
                // isolation sends, so every isolated call logged Mic=-1 and nothing showed how loud the agent was
                // before the chain -- the one number that tells a quiet microphone from a chain that lost level.
                // It stands in for the browser's figure when that is missing. It is a peak RMS on the scale of
                // the outgoing level beside it, so the two read directly as "in" and "out" of the chain.
                var rawCapturePeak = typeof context.readRawCapturePeak === 'function' ? context.readRawCapturePeak() : -1;

                if (micLevel < 0 && rawCapturePeak >= 0) {
                    micLevel = rawCapturePeak;
                }

                var captureReported = micLevel >= 0;

                // The gain the automatic voice level applies now (null when it is not running).
                var autoLevelGainDb = typeof context.readAutoLevelGainDb === 'function' ? context.readAutoLevelGainDb() : null;
                var audioEnergy = mediaSource && typeof mediaSource.totalAudioEnergy === 'number' ? mediaSource.totalAudioEnergy : 0;
                var energyDelta = audioEnergy - qualityState.lastAudioEnergy;
                var bytesSent = parsed.outbound && parsed.outbound.bytesSent ? parsed.outbound.bytesSent : 0;
                var packetsSent = parsed.outbound && parsed.outbound.packetsSent ? parsed.outbound.packetsSent : 0;

                // How long the browser held this audio before playing it. Added to the round-trip time, this is
                // the delay the two people on the call actually experience -- and it is the only one of the two
                // that a healthy network does nothing to keep small.
                var jitterBufferMs = readJitterBufferMs(inbound, qualityState.lastInbound);

                // The share of received audio the browser had to invent because a packet arrived after its
                // moment. It is the price of a shorter playout buffer, so it is reported beside the delay: a
                // buffer setting is only worth keeping while this stays near zero.
                var concealment = concealmentPercent(inbound, qualityState.lastInbound);

                // The far end may not have been attached when the call started, and the provider SDK may replace
                // it during the call; keep the inbound probe on the track actually being received.
                var receiveTrack = currentReceiveTrack(call && call.peer && call.peer.instance);

                if (inboundProbeNeedsRebuild(inboundProbeTrackId, receiveTrack)) {
                    startInboundProbe(receiveTrack);
                }

                // Measured loudness in both directions, on the same scale, whatever the browser reports.
                // "The caller sounds far away" is a statement about this number and about nothing else on the
                // report, which is why a call that sounded distant rated Good on every other measurement.
                var inboundLevel = probeLevel(inboundProbe);
                var captureProbeLevel = probeLevel(captureProbe);

                // Why the outgoing level reads what it does: the probe's audio engine state, then the probed
                // track's state and whether it is muted or disabled. An outgoing level of 0.000 on a call the far
                // end could hear is otherwise impossible to explain from the log.
                var captureProbeState = (captureProbe && typeof captureProbe.state === 'function' ? captureProbe.state() : 'none') +
                    '/' + (captureProbeTrack ? captureProbeTrack.readyState : 'no-track') +
                    (captureProbeTrack && captureProbeTrack.muted ? '/muted' : '') +
                    (captureProbeTrack && captureProbeTrack.enabled === false ? '/disabled' : '');

                // The format the microphone is delivering in. Read every sample rather than once, because a
                // Bluetooth headset switches profile when a call claims its microphone -- the value at
                // registration is not the value on the call.
                var captureSettings = typeof context.readCaptureSettings === 'function'
                    ? context.readCaptureSettings()
                    : null;

                qualityState.lastInbound = {
                    jitterBufferDelay: inbound.jitterBufferDelay,
                    jitterBufferEmittedCount: inbound.jitterBufferEmittedCount,
                    concealedSamples: inbound.concealedSamples,
                    totalSamplesReceived: inbound.totalSamplesReceived
                };

                if (jitterBufferMs >= 0) {
                    qualityState.maxJitterBufferMs = Math.max(qualityState.maxJitterBufferMs, jitterBufferMs);
                }

                qualityState.lastPacketsReceived = packetsReceived;
                qualityState.lastPacketsLost = packetsLost;
                qualityState.lastAudioEnergy = audioEnergy;
                qualityState.lastMediaSource = mediaSource
                    ? { totalAudioEnergy: mediaSource.totalAudioEnergy, totalSamplesDuration: mediaSource.totalSamplesDuration }
                    : null;
                qualityState.samples++;
                qualityState.mosSum += mos;
                qualityState.minMos = Math.min(qualityState.minMos, mos);
                qualityState.maxLoss = Math.max(qualityState.maxLoss, lossPercent);
                if (captureReported) {
                    qualityState.minMicLevel = Math.min(qualityState.minMicLevel, micLevel);
                }

                // A capture that delivers nothing across several consecutive samples is a dead microphone, not a
                // pause. Tell the agent once per call: they are on a call the caller cannot hear them on, and
                // today the only way they find out is the caller saying so.
                //
                // Only when the browser actually reported a capture. Warning an agent that their microphone is
                // dead because the measurement is missing would be worse than saying nothing: they would go
                // hunting a device that is working.
                //
                // Where the browser reports no capture statistics at all -- Firefox, where this call was
                // answered -- the probe stands in, so the agent is told about a dead microphone there too
                // instead of the check quietly never firing.
                //
                // With voice isolation on, the send track is gated: it is meant to be near-silent whenever the
                // agent is listening, so judging the microphone by it would call a working headset dead after the
                // caller had talked for half a minute. The isolation chain meters the raw capture ahead of its
                // processing instead, and that reading (taken above) -- digital silence or not -- decides.
                var captureSilent = rawCapturePeak >= 0
                    ? rawCapturePeak <= RAW_CAPTURE_SILENT_LEVEL
                    : captureReported
                        ? isCaptureSilent(micLevel, energyDelta)
                        : (captureProbeLevel >= 0 && captureProbeLevel <= LEVEL_SILENT);

                if (captureSilent) {
                    qualityState.silentSamples++;
                } else {
                    qualityState.silentSamples = 0;
                }

                if (qualityState.silentSamples >= QUALITY_SILENT_MIC_SAMPLES && !qualityState.captureAlerted &&
                    typeof context.onCaptureSilent === 'function') {
                    qualityState.captureAlerted = true;
                    context.onCaptureSilent();
                }

                var sample = {
                    callId: qualityState.callId,
                    direction: (call && call.direction) || '',
                    codec: parsed.codec,
                    localCandidateType: parsed.localCandidateType,
                    remoteCandidateType: parsed.remoteCandidateType,
                    packetsReceived: packetsReceived,
                    packetsLost: packetsLost,
                    lossPercent: lossPercent,
                    jitterMs: jitterMs,
                    rttMs: rttMs,
                    bytesReceived: bytesReceived,
                    micLevel: micLevel,
                    captureReported: captureReported,
                    autoLevelGainDb: typeof autoLevelGainDb === 'number' && isFinite(autoLevelGainDb) ? autoLevelGainDb : null,
                    bytesSent: bytesSent,
                    packetsSent: packetsSent,
                    jitterBufferMs: jitterBufferMs,
                    concealmentPercent: concealment,
                    inboundLevel: inboundLevel,
                    captureProbeLevel: captureProbeLevel,
                    captureProbeState: captureProbeState,
                    sendCodec: parsed.sendCodec,
                    rttSource: rttSource,
                    remoteFractionLostPercent: remoteFractionLostPercent,
                    remoteJitterMs: remoteJitterMs,
                    echoStatsReported: echoStatsReported,
                    echoReturnLossDb: echoReturnLossDb,
                    echoReturnLossEnhancementDb: echoReturnLossEnhancementDb,
                    sentTrackReported: sentTrackReported,
                    sentTrackLabel: sentTrackLabel,
                    sentTrackIsLocalStream: sentTrackIsLocalStream,
                    providerCallControlId: providerCallControlId,
                    providerLegId: providerLegId,
                    providerSessionId: providerSessionId,
                    captureSampleRate: (captureSettings && captureSettings.sampleRate) || 0,
                    captureDevice: typeof context.captureDeviceLabel === 'function' ? context.captureDeviceLabel() : '',
                    captureProcessing: [
                        captureSettings && captureSettings.echoCancellation ? 'ec' : '',
                        captureSettings && captureSettings.noiseSuppression ? 'ns' : '',
                        captureSettings && captureSettings.autoGainControl ? 'agc' : '',
                        // The soft phone's own processing, when set: voice isolation and the gain stage. A caller's
                        // "louder now", "distorted now" or "I can hear the room" has to be readable against what
                        // was active.
                        typeof context.captureChainLabel === 'function' ? context.captureChainLabel() : ''
                    ].filter(Boolean).join('+'),
                    mos: mos,
                    poor: poor
                };
                qualityState.last = sample;

                var poorChanged = poor !== qualityState.lastPoor;

                if (poorChanged) {
                    qualityState.lastPoor = poor;

                    if (typeof context.onConnectionQuality === 'function') {
                        context.onConnectionQuality(poor);
                    }
                }

                qualityState.transmitCounter++;

                if ((poorChanged || (qualityState.transmitCounter % QUALITY_TRANSMIT_EVERY) === 0) &&
                    typeof context.reportCallQuality === 'function') {
                    context.reportCallQuality(buildQualityPayload(sample, false));
                }
            }).catch(function () { /* best effort: a failed sample must never disrupt the call */ });
        }

        function buildQualityPayload(sample, isFinal) {
            var payload = {
                callId: sample.callId,
                direction: sample.direction,
                codec: sample.codec,
                localCandidateType: sample.localCandidateType,
                remoteCandidateType: sample.remoteCandidateType,
                packetsReceived: sample.packetsReceived,
                packetsLost: sample.packetsLost,
                lossPercent: sample.lossPercent,
                jitterMs: sample.jitterMs,
                // The server's contract calls this RoundTripTimeMs. Sending it as "rttMs" bound to nothing, so
                // every sample arrived with a round-trip time of zero while the MOS beside it had been computed
                // from the real one -- a call logged as "Poor" with 0ms round trip and no packet loss, which
                // reads as a scoring bug and hides the actual half-second latency behind it.
                roundTripTimeMs: sample.rttMs,
                bytesReceived: sample.bytesReceived,
                // The capture side, so a call the caller could not hear is visible in the server log rather than
                // only in what the caller says afterwards. A microphone level of -1 with captureReported false
                // means the browser exposed no capture stats: unknown, not silent.
                microphoneLevel: sample.micLevel,
                captureReported: !!sample.captureReported,
                // The automatic voice level's gain in dB at this sample, or null when it is not running. Read
                // beside the microphone and outgoing levels it says whether a quiet call was a quiet microphone
                // the level could not lift (at its ceiling), or one it never saw speech from (still at unity).
                autoLevelGainDb: sample.autoLevelGainDb,
                bytesSent: sample.bytesSent,
                packetsSent: sample.packetsSent,
                // Whether audio stopped leaving this call for a stretch while it was connected, unmuted and not held.
                outboundAudioStalled: !!(qualityState && qualityState.outboundStalled),
                // The delay the browser itself adds on top of the network round trip, and the measured loudness
                // of each direction. All three are -1 when they could not be measured. Together they are what
                // separates "this call sounded bad" from "every number said the call was fine", which is the
                // gap the reports had until now.
                jitterBufferMs: sample.jitterBufferMs,
                // What a shorter playout buffer costs, if anything: audio the browser invented for packets that
                // arrived too late to play. -1 when the browser does not report it.
                concealmentPercent: sample.concealmentPercent,
                inboundLevel: sample.inboundLevel,
                captureProbeLevel: sample.captureProbeLevel,
                captureProbeState: sample.captureProbeState,
                // The capture format, so a call that measured perfectly and sounded wrong can be explained
                // from the server log instead of from a live diagnostics panel nobody had open at the time.
                captureSampleRate: sample.captureSampleRate,
                captureDevice: sample.captureDevice,
                captureProcessing: sample.captureProcessing,
                // The direction the far end hears: the codec the browser sends, what Telnyx reports receiving,
                // the echo canceller's activity, and -- decisively -- whether the track being sent is the stream
                // the soft phone captured at all. Plus the provider's leg ids as the join key to the server log.
                sendCodec: sample.sendCodec,
                rttSource: sample.rttSource,
                remoteFractionLostPercent: sample.remoteFractionLostPercent,
                remoteJitterMs: sample.remoteJitterMs,
                echoStatsReported: !!sample.echoStatsReported,
                echoReturnLossDb: sample.echoReturnLossDb,
                echoReturnLossEnhancementDb: sample.echoReturnLossEnhancementDb,
                sentTrackReported: !!sample.sentTrackReported,
                sentTrackLabel: sample.sentTrackLabel,
                sentTrackIsLocalStream: !!sample.sentTrackIsLocalStream,
                providerCallControlId: sample.providerCallControlId,
                providerLegId: sample.providerLegId,
                providerSessionId: sample.providerSessionId,
                mos: sample.mos,
                poor: sample.poor,
                final: !!isFinal,
                sampleCount: qualityState ? qualityState.samples : 0,
                minMos: qualityState && isFinite(qualityState.minMos) ? qualityState.minMos : sample.mos,
                avgMos: qualityState && qualityState.samples ? qualityState.mosSum / qualityState.samples : sample.mos,
                maxLossPercent: qualityState ? qualityState.maxLoss : sample.lossPercent,
                minMicrophoneLevel: qualityState && isFinite(qualityState.minMicLevel) ? qualityState.minMicLevel : sample.micLevel,
                // The worst the playout delay got at any point, so a call that drifted into walkie-talkie
                // territory late is visible from the summary line alone rather than only from the samples.
                maxJitterBufferMs: qualityState ? qualityState.maxJitterBufferMs : sample.jitterBufferMs,
                durationMs: qualityState ? (Date.now() - qualityState.started) : 0
            };

            return payload;
        }

        function stopQualitySampler(sendFinal) {
            if (qualityTimer) {
                window.clearInterval(qualityTimer);
                qualityTimer = null;
            }

            if (outboundMonitor) {
                // The call is over, so a warning about it is too.
                if (outboundMonitor.isStalled() && typeof context.onOutboundAudioResumed === 'function') {
                    context.onOutboundAudioResumed();
                }

                outboundMonitor.stop();
                outboundMonitor = null;
            }

            if (!qualityState) {
                return;
            }

            // Report the end-of-call summary once, only when at least one sample was taken (a sub-sample-interval
            // call produced no measurements worth summarizing).
            if (sendFinal && !qualityState.finalSent && qualityState.samples > 0 && qualityState.last &&
                typeof context.reportCallQuality === 'function') {
                qualityState.finalSent = true;
                context.reportCallQuality(buildQualityPayload(qualityState.last, true));
            }

            // Clear any lingering poor-connection signal on the core when the call ends.
            if (qualityState.lastPoor && typeof context.onConnectionQuality === 'function') {
                context.onConnectionQuality(false);
            }

            // Release the audio graphs the probes hold. They outlive nothing: a probe left running would keep
            // an AudioContext (and, for the capture probe, a reference to the microphone) alive after the call.
            stopLevelProbes();

            qualityState = null;
        }

        var clientOptions = {
            login: login,
            password: password
        };

        // Only override the Telnyx SDK's built-in ICE servers when the provided set includes a TURN relay.
        // Passing a STUN-only list here REPLACES the SDK's defaults -- which include Telnyx's TURN servers -- and
        // a client behind a restrictive/symmetric NAT then has no relay to receive inbound media: it can send
        // audio but receives nothing (one-way audio), while a client on a permissive NAT still works via STUN.
        // With a STUN-only config we leave the SDK defaults in place so TURN relaying stays available.
        if (Array.isArray(ice.iceServers) && ice.iceServers.length > 0 && iceServersIncludeTurn(ice.iceServers)) {
            clientOptions.iceServers = ice.iceServers;
        }

        // Which of the provider's signaling edges this browser registers on: the agent's own choice, else the
        // tenant setting, else the provider's geo-routing. It can only be set as the client is built, which is
        // why changing it re-registers rather than taking effect on the next call. See signaling-region.js.
        var signalingRegion = resolveSignalingRegion(
            signaling.region,
            typeof context.readSignalingRegion === 'function' ? context.readSignalingRegion() : '');

        withSignalingRegion(clientOptions, signalingRegion);

        var client = new telnyx.TelnyxRTC(clientOptions);

        // Say which edge this registration landed on. Until now nothing did, so an agent on a distant edge had
        // no way to know that was what they were hearing -- and neither did anyone reading the call afterwards.
        if (typeof context.onSignalingRegion === 'function') {
            context.onSignalingRegion(signalingRegion, describeSignalingRegion(signalingRegion));
        }

        // Forgets a call that ended. When a keypad call ends while the platform leg it was placed over is still up,
        // the platform leg becomes current again (else the keypad call held under it), so its own events -- and its
        // hang-up -- are heard. Its audio never moved: each call plays through an element of its own.
        function clearCall(call) {
            var next = legAfterEnd(legs, call);

            if (currentCall !== call) {
                return;
            }

            currentCall = next && next !== call && !isTelnyxTerminalState(next.state) ? next : null;
        }

        // Whether the SDK still has a live call under this call's id. A call the SDK recovered across a reconnect is a
        // new object under the same id, so the registry is asked rather than the object this browser was first handed.
        function isSdkCallLive(callId, fallbackState) {
            var registry = client.calls;

            if (!registry) {
                return !isTelnyxTerminalState(fallbackState);
            }

            var sdkCall = Object.prototype.hasOwnProperty.call(registry, callId) ? registry[callId] : null;

            return !!sdkCall && !isTelnyxTerminalState(sdkCall.state);
        }

        function isBrowserCallLive(call) {
            return !disposed && !!call && isCallTracked(callNotifiers, call.id) && isSdkCallLive(call.id, call.state);
        }

        function findHeldCall(callId) {
            if (currentCall && currentCall.id === callId) {
                return currentCall;
            }

            return allLegs(legs).filter(function (leg) {
                return leg.id === callId;
            })[0] || null;
        }

        // Ends every call this browser placed that the SDK no longer has. A socket that dropped and came back can come
        // back without a call and without a word about it; the phone then went on showing the call, and the platform
        // never heard it end. Returns the ids it ended.
        function sweepVanishedCalls() {
            if (disposed || !client.calls) {
                return [];
            }

            var vanished = findVanishedCalls(callNotifiers, client.calls, isTelnyxTerminalState);

            vanished.forEach(function (callId) {
                var leg = findHeldCall(callId);

                if (typeof context.onCallVanished === 'function') {
                    context.onCallVanished(callId);
                }

                deliverCallState(callNotifiers, callId, 'Disconnected');

                if (!leg) {
                    releaseRemoteElement(remoteElements, callId);

                    return;
                }

                if (leg === currentCall) {
                    stopQualitySampler(true);
                    clearCall(leg);
                } else {
                    forgetLeg(legs, leg);
                }

                releaseCallMedia(leg);
            });

            return vanished;
        }

        // How long after a (re)login the sweep waits, so a call the SDK is still reattaching is not taken for gone.
        var CALL_SWEEP_DELAY_MS = 1500;

        // A single notification handler drives both directions:
        //  * inbound: the server only originates a leg to this registered credential after the agent has
        //    accepted the offer over SignalR, so answering the incoming call here mirrors the SIP.js
        //    passive-answer model;
        //  * outbound: relay the SDK call state to the originate() callback that owns the active call.
        // The Telnyx SDK attaches the remote media to the audio element, but the browser's autoplay policy can
        // block playback -- most notably on an auto-answered inbound call, which happens with no user gesture --
        // leaving the call connected (DTLS up) but silent. Force playback and make sure the element is audible
        // once the call is active. Best-effort: a rejected play() only means this particular attempt was blocked.
        function ensureRemotePlayback(call) {
            var element = remoteElementOf(call);

            if (!element) {
                return;
            }

            try {
                element.muted = false;

                if (typeof element.volume === 'number') {
                    element.volume = 1;
                }

                Promise.resolve(element.play()).catch(function () { });
            } catch (error) { /* best effort */ }
        }

        // Answer an inbound call with the same media options the outbound newCall path uses. Passing the already
        // acquired microphone stream (localStream) plus audio:true is what makes the SDK negotiate a two-way
        // (sendrecv) audio answer and attach the remote audio to remoteElement; answering with only remoteElement
        // left the leg connected (DTLS up) but silent -- no media flowed in either direction.
        function answerInboundCall(call) {
            // A send track that ended since it was captured would carry nothing: take a fresh one first.
            if (!hasLiveAudioTrack(context.localStream) && typeof context.reviveCapture === 'function') {
                Promise.resolve(context.reviveCapture()).catch(function () { }).then(function () {
                    if (!disposed && !isTelnyxTerminalState(call.state)) {
                        answerOnLocalStream(call);
                    }
                });

                return;
            }

            answerOnLocalStream(call);
        }

        function answerOnLocalStream(call) {
            try {
                var answerOptions = {
                    localStream: context.localStream,
                    remoteElement: acquireRemoteElement(remoteElements, call.id),
                    audio: true,
                    video: false
                };

                if (preferredCodecs) {
                    answerOptions.preferred_codecs = preferredCodecs;
                }

                // The SDK's answer() copies only customHeaders and the media elements out of these options; the
                // localStream (and preferred_codecs) it is handed here are silently discarded, and its Peer then
                // calls getUserMedia itself -- {audio:true}, on the browser's default input, with default
                // constraints. So on every inbound call the track the far end heard was whatever Windows had as
                // its default microphone at the moment of answer, while the soft phone's device picker, mono
                // constraint, level meter and telemetry all described a different track. A quality line from a
                // live call read "Capture=... Microphone Array (Intel Smart Sound)" against "Sent=OTHER/Headset
                // Microphone (Realtek)": two devices, one of them a far-field room mic, with nothing on screen to
                // say which the caller was hearing.
                //
                // The Peer reads the stream from call.options, which answer() preserves (it merges into a copy
                // of the existing options). Setting it there, before answering, is the one place the SDK will
                // honour it -- and makes inbound calls send the same stream outbound calls already do.
                if (context.localStream && call.options && typeof call.options === 'object') {
                    call.options.localStream = context.localStream;
                }

                call.answer(answerOptions);
            } catch (error) {
                context.showError(error && error.message ? error.message : String(error));
            }
        }

        // The core's handle on a held offer leg. Answering it makes it the current call, exactly as the auto-answered
        // agent leg of an accepted offer always was; the platform joins it to the caller.
        function createOfferLegController(call) {
            return {
                legId: (call.options && call.options.telnyxCallControlId) || '',
                answer: function () {
                    var index = heldOfferCalls.indexOf(call);

                    if (index >= 0) {
                        heldOfferCalls.splice(index, 1);
                    }

                    if (disposed || isTelnyxTerminalState(call.state)) {
                        return;
                    }

                    currentCall = call;
                    // The caller's audio from here on: the server's reports about their call drive this leg.
                    notePlatformLeg(legs, call);
                    answerInboundCall(call);
                },
                hangup: function () {
                    var index = heldOfferCalls.indexOf(call);

                    if (index >= 0) {
                        heldOfferCalls.splice(index, 1);
                    }

                    try {
                        Promise.resolve(call.hangup()).catch(function () { });
                    } catch (error) { /* best effort: the platform also hangs it up */ }
                }
            };
        }

        // What a supervisor's monitor leg negotiated, sends and receives, reported a few times while it is up. Whether the
        // supervisor could be heard turns on what it sends; whether they hear the call, on what arrives and how loud it
        // is -- live, a supervisor heard nothing, and silence arriving could not be told from nothing arriving.
        var monitorMediaProbes = [];

        function reportMonitorLegMedia(call) {
            if (monitorMediaProbes.indexOf(call) >= 0 || typeof context.reportDiagnostic !== 'function') {
                return;
            }

            monitorMediaProbes.push(call);

            var remaining = 18;
            var previous = null;
            var probe = function () {
                var peer = call && call.peer && call.peer.instance;

                if (disposed || !peer || isTelnyxTerminalState(call.state) || remaining-- <= 0) {
                    monitorMediaProbes.splice(monitorMediaProbes.indexOf(call), 1);

                    return;
                }

                var directions = (typeof peer.getTransceivers === 'function' ? peer.getTransceivers() : []).map(function (transceiver) {
                    var track = transceiver.sender && transceiver.sender.track;

                    var shared = !!(track && context.localStream && typeof context.localStream.getAudioTracks === 'function' &&
                        context.localStream.getAudioTracks().indexOf(track) >= 0);

                    return (transceiver.currentDirection || transceiver.direction || '?') +
                        (track ? '/' + (track.enabled ? 'on' : 'off') + '/' + track.readyState + (shared ? '/shared' : '/own') : '/no-track');
                }).join(',');

                Promise.resolve(typeof peer.getStats === 'function' ? peer.getStats() : null).then(function (stats) {
                    var media = readMonitorLegMedia(stats, previous);

                    previous = media;
                    context.reportDiagnostic(
                        'info',
                        'monitor-leg-media',
                        describeMonitorLegMedia(directions, media),
                        (call.options && call.options.telnyxCallControlId) || '');
                }).catch(function () { });

                setTimeout(probe, 10000);
            };

            setTimeout(probe, 3000);
        }

        // The core's handle on a supervisor's monitor leg: answered on the same media path as any inbound leg, but left out
        // of the current call, so the phone's own calls are untouched by it.
        function createMonitorLegController(call) {
            return {
                legId: (call.options && call.options.telnyxCallControlId) || '',
                isRinging: function () {
                    return !disposed && call.state === 'ringing';
                },
                answer: function () {
                    if (!disposed && !isTelnyxTerminalState(call.state)) {
                        answerInboundCall(call);
                    }
                },
                hangup: function () {
                    return terminateCall(call);
                },
                setMute: function (mute) {
                    try {
                        if (mute) {
                            call.muteAudio();
                        } else {
                            call.unmuteAudio();
                        }
                    } catch (error) { /* best effort */ }
                },
                // The supervisor took the call over on this leg, and it is theirs now: it leaves the monitor legs and is
                // noted as the leg of a call the platform tracks, so the server's reports about it drive it -- mute,
                // hold, digits, hang-up -- like any other call. Returns whether the leg was still up to take.
                promote: function () {
                    // See soft-phone/monitor-leg.js.
                    var promotion = planMonitorCallPromotion(monitorCalls, call, currentCall, disposed || isTelnyxTerminalState(call.state));

                    if (!promotion.promoted) {
                        return false;
                    }

                    currentCall = promotion.current;

                    notePlatformLeg(legs, call);

                    // It is already connected, so none of what a call's connecting starts has run for it.
                    if (call === currentCall && call.state === 'active') {
                        ensureRemotePlayback(call);
                        applyPlayoutDelayToCall(call);
                        startQualitySampler(call);
                    }

                    return true;
                }
            };
        }

        // Best-effort extraction of the calling party from an inbound Telnyx call, used to label the ring
        // prompt. The SDK surfaces it under a few names depending on version; a display name is preferred over
        // a raw number, and both fall back to empty so the core can show a generic "Incoming call".
        function extractCaller(call) {
            var options = (call && call.options) || {};
            var name = call.remoteCallerName || options.remoteCallerName || options.callerName || '';
            var number = call.remoteCallerNumber || options.remoteCallerNumber || options.callerNumber || call.callerNumber || '';

            return { name: name || '', number: number || '' };
        }

        // Hangs up a call this browser placed or answered for itself. When the SDK has let go of it by the time the
        // hang-up settles -- a call already gone at the far end, or a socket that is down -- the end is delivered from
        // here, since no notification may ever come for it.
        function terminateCall(call) {
            endHoldAudio(call);

            var hangup;

            try {
                hangup = Promise.resolve(call.hangup()).catch(function () { });
            } catch (error) {
                hangup = Promise.resolve();
            }

            return hangup.then(function () {
                sweepVanishedCalls();
            });
        }

        // Any provider call ending tells the core, once the handler below has done its bookkeeping: a renewal put off
        // while a call was up can run in the moment before the next leg arrives, which for an agent on a Power campaign
        // -- parked on one leg after another -- is the only idle moment there is.
        client.on('telnyx.notification', function (notification) {
            if (disposed || !notification || notification.type !== 'callUpdate' || !notification.call ||
                !isTelnyxTerminalState(notification.call.state) || typeof context.onProviderCallEnded !== 'function') {
                return;
            }

            window.setTimeout(function () {
                if (!disposed) {
                    context.onProviderCallEnded();
                }
            }, 0);
        });

        client.on('telnyx.notification', function (notification) {
            if (!notification || notification.type !== 'callUpdate' || !notification.call) {
                return;
            }

            var call = notification.call;

            // The SDK stops the stream a call holds right after telling us the call is being torn down; take the
            // shared microphone back first, or every later call on this registration sends a dead track.
            releaseSharedCapture(call, context.localStream);

            // A held offer leg that ends (the platform hung it up because the offer was declined or expired, or it
            // rang out) is reported so the core stops holding it.
            var heldOfferIndex = heldOfferCalls.indexOf(call);

            if (heldOfferIndex >= 0) {
                if (isTelnyxTerminalState(call.state)) {
                    heldOfferCalls.splice(heldOfferIndex, 1);

                    if (typeof context.onOfferLegEnded === 'function') {
                        context.onOfferLegEnded((call.options && call.options.telnyxCallControlId) || '');
                    }
                }

                return;
            }

            // A supervisor's monitor leg: its audio plays once media flows, and its state is the core's to report.
            var monitorIndex = monitorCalls.indexOf(call);

            if (monitorIndex >= 0) {
                if (call.state === 'active') {
                    ensureRemotePlayback(call);
                    reportMonitorLegMedia(call);
                }

                if (isTelnyxTerminalState(call.state)) {
                    monitorCalls.splice(monitorIndex, 1);
                    releaseCallMedia(call);
                }

                if (typeof context.onMonitorLegState === 'function') {
                    context.onMonitorLegState((call.options && call.options.telnyxCallControlId) || '', call.state);
                }

                return;
            }

            if (call.direction === 'inbound' && call.state === 'ringing' &&
                call !== currentCall && call !== inboundRingingCall && !disposed) {
                // The leg the platform rang for an offer that is still ringing on screen. It is the core's to hold
                // or answer, depending on whether the offer has been accepted; it never rings as a call of its own.
                var takeOfferLeg = typeof context.claimOfferLeg === 'function'
                    ? context.claimOfferLeg(call.options || {})
                    : null;

                if (typeof takeOfferLeg === 'function') {
                    heldOfferCalls.push(call);
                    takeOfferLeg(createOfferLegController(call));

                    return;
                }

                // The leg a supervisor's phone is rung on to listen to a call: answered by itself when it is the one
                // this phone asked for, hung up otherwise, and never rung or taken by the ordinary auto-answer.
                var takeMonitorLeg = typeof context.claimMonitorLeg === 'function'
                    ? context.claimMonitorLeg(call.options || {})
                    : null;

                if (typeof takeMonitorLeg === 'function') {
                    monitorCalls.push(call);
                    takeMonitorLeg(createMonitorLegController(call));

                    return;
                }

                // The caller's own bridged leg (an extension call this browser just placed) and a Contact Center
                // leg it just accepted are inbound calls the agent is expecting, so they are answered
                // automatically. An unsolicited inbound leg -- a colleague dialing this agent's extension -- must
                // ring with an Answer/Decline prompt instead of connecting silently.
                // A colleague handing this agent a call rings a leg the platform placed and tracks: it rings like any
                // incoming call, and once answered it is a platform call -- held, transferred and merged through the
                // server, whose reports drive its leg (see soft-phone/bridged-transfer.js).
                var transferLeg = typeof readTransferLegTag === 'function' ? readTransferLegTag(call.options || {}) : null;
                var autoAnswer = !transferLeg && (typeof context.shouldAutoAnswerInbound !== 'function' ||
                    context.shouldAutoAnswerInbound(call.options || {}));

                if (autoAnswer) {
                    currentCall = call;
                    notePlatformLeg(legs, call);
                    answerInboundCall(call);

                    return;
                }

                inboundRingingCall = call;

                var caller = extractCaller(call);
                var controller = {
                    callerName: caller.name,
                    callerNumber: (transferLeg && transferLeg.partyNumber) || caller.number,
                    platformCallId: transferLeg ? transferLeg.legId : '',
                    transferredBy: transferLeg ? transferLeg.transferredBy : '',
                    // Answer the ringing leg and, from here on, drive its state through onState just like an
                    // originated call (so the core sees Connected/Disconnected and can clean up).
                    answer: function (onState) {
                        currentCall = call;

                        // A colleague's direct call: the soft phone drives it through its own session, not the
                        // server's reports. A call handed over is the platform's, and its reports drive the leg.
                        if (transferLeg) {
                            notePlatformLeg(legs, call);
                        } else {
                            noteBrowserLeg(legs, call);
                        }

                        inboundRingingCall = null;
                        trackCall(callNotifiers, call.id, onState);
                        answerInboundCall(call);
                    },
                    // Decline before answer: hang up the ringing leg. Telnyx reports the destination-leg hangup to
                    // the server, whose no-answer handling can still route the caller to voicemail.
                    decline: function () {
                        inboundRingingCall = null;

                        try {
                            call.hangup();
                        } catch (error) { /* best effort */ }
                    },
                    terminate: function () {
                        return terminateCall(call);
                    },
                    setHold: function (hold) {
                        try {
                            return applyHold(call, hold);
                        } catch (error) {
                            return Promise.resolve();
                        }
                    },
                    setMute: function (mute) {
                        try {
                            if (mute) {
                                call.muteAudio();
                            } else {
                                call.unmuteAudio();
                            }
                        } catch (error) { /* best effort */ }

                        return Promise.resolve();
                    },
                    isLive: function () {
                        return isBrowserCallLive(call);
                    }
                };

                if (typeof context.onInboundRing === 'function') {
                    context.onInboundRing(controller);
                } else {
                    // No ring handler is wired: never leave a call silently unanswered -- answer it.
                    controller.answer();
                }

                return;
            }

            // The agent has not answered yet and the caller hung up (or the ring timed out): tell the core to
            // dismiss the Answer/Decline prompt.
            if (call === inboundRingingCall) {
                if (isTelnyxTerminalState(call.state)) {
                    inboundRingingCall = null;

                    if (typeof context.onInboundRingCanceled === 'function') {
                        context.onInboundRingCanceled();
                    }
                }

                return;
            }

            // A call the SDK recovered across a reconnect arrives as a new object under the same id. It takes the old
            // object's place among the legs too, with the call it carried: left there, the dead object kept answering
            // for the call, so the server's reports went to it and the live call never ended on screen.
            if (currentCall && call !== currentCall && call.id && call.id === currentCall.id) {
                replaceLeg(legs, currentCall, call);
                currentCall = call;
            }

            // Once media is flowing, make sure the remote audio is actually playing (see ensureRemotePlayback) and
            // begin sampling media quality for this call.
            if (call === currentCall && call.state === 'active') {
                ensureRemotePlayback(call);
                reportNegotiation(call);
                applyPlayoutDelayToCall(call);
                startQualitySampler(call);

                // A platform leg the phone answered: the agent is on it from now (a parked dialer leg is joined to the
                // customer without another word to the phone), so the shared microphone follows the calls again.
                if (legs.platformLegs.indexOf(call) >= 0 && typeof context.onPlatformLegAnswered === 'function') {
                    context.onPlatformLegAnswered();
                }
            }

            // Every call this browser placed, or answered for itself, reports to its own callback -- a held call under
            // the current one included -- and its end is delivered once.
            var mapped = mapTelnyxOutboundState(call.state);

            if (mapped) {
                deliverCallState(callNotifiers, call.id, mapped);
            }

            if (!isTelnyxTerminalState(call.state)) {
                return;
            }

            if (call === currentCall) {
                // Send the end-of-call quality summary before clearing the call.
                stopQualitySampler(true);
                clearCall(call);
            } else {
                // A leg this browser holds that is not the current call -- the platform leg under a keypad call, or a
                // keypad call held under another -- ended.
                forgetLeg(legs, call);
            }

            releaseCallMedia(call);
        });

        client.on('telnyx.error', function (error) {
            // A failed BYE while hanging up is expected when the call is already tearing down; surfacing it as
            // an error is misleading, so swallow it and keep only a diagnostic trace.
            if (isBenignHangupError(error)) {
                if (window.console && console.debug) {
                    console.debug('[soft-phone] Ignored benign Telnyx hang-up error.', error);
                }

                return;
            }

            // The server never heard of these errors, so an agent's "Failed to send call data" left nothing in the
            // log to explain it. Report the SDK's own words, then show the agent what they mean.
            if (typeof context.reportDiagnostic === 'function') {
                context.reportDiagnostic('error', 'provider-error', getProviderErrorText(error), getProviderErrorName(error));
            }

            context.showError(describeProviderError(error, context.strings));
        });

        // Signaling-health signals for the degraded-state UX (item 6). The SDK owns the socket reconnect
        // (autoReconnect, which we leave enabled); we only observe it. A close/error while the session is live
        // means the SDK is reconnecting, so surface "Reconnecting..."; a re-open clears it. Intentional
        // teardown (dispose/renewal sets `disposed`) must not masquerade as a reconnect.
        function reportSignalingDegraded(active) {
            if (disposed || typeof context.onSignalingDegraded !== 'function') {
                return;
            }

            context.onSignalingDegraded(active);
        }

        client.on('telnyx.socket.close', function () {
            reportSignalingDegraded(true);
        });

        client.on('telnyx.socket.error', function () {
            reportSignalingDegraded(true);
        });

        client.on('telnyx.socket.open', function () {
            reportSignalingDegraded(false);
        });

        // Provider SDK warnings (media/quality advisories such as "Low local microphone audio detected"). Surface
        // them to the core for the Diagnostics tab and server telemetry.
        client.on('telnyx.warning', function (warning) {
            if (!disposed && typeof context.onProviderWarning === 'function') {
                context.onProviderWarning(warning);
            }
        });

        // On every (re)connect, clear any stale transient error banner -- most importantly a LOGIN_FAILED that
        // has since recovered (for example after a brief credential churn), which would otherwise linger on the
        // widget even though the client is connected again.
        client.on('telnyx.ready', function () {
            if (!disposed) {
                context.showError(null);
                reportSignalingDegraded(false);
                // A reconnect can come back without a call and without a word about it. Give a call the SDK is
                // reattaching a moment to land, then end whatever is gone.
                window.setTimeout(sweepVanishedCalls, CALL_SWEEP_DELAY_MS);
            }
        });

        // Resolve the session only once the client has logged in (telnyx.ready); newCall/answer require a
        // live session.
        return new Promise(function (resolve, reject) {
            var settled = false;

            client.on('telnyx.ready', function () {
                if (settled) {
                    return;
                }

                settled = true;
                resolve(buildSession());
            });

            client.on('telnyx.error', function (error) {
                if (settled) {
                    return;
                }

                settled = true;
                reject(new Error((error && (error.error || error.message)) || 'Telnyx WebRTC login failed.'));
            });

            try {
                client.connect();
            } catch (error) {
                if (!settled) {
                    settled = true;
                    reject(error instanceof Error ? error : new Error(String(error)));
                }
            }
        });

        // Returns live diagnostics for the current call: the negotiated SDP and a getStats dump. Used by the
        // gated diagnostics panel to pull ICE/SDP/RTP from a real session on demand (companion tooling), and by
        // the echo/loopback audio test to assert inbound bytesReceived > 0. Best-effort and read-only.
        function getCallDiagnostics() {
            var call = currentCall;
            var peer = call && call.peer && call.peer.instance;

            if (!peer) {
                return Promise.resolve({ available: false, localSdp: '', remoteSdp: '', stats: [] });
            }

            var result = { available: true, localSdp: '', remoteSdp: '', stats: [] };

            try {
                result.localSdp = (peer.localDescription && peer.localDescription.sdp) || '';
                result.remoteSdp = (peer.remoteDescription && peer.remoteDescription.sdp) || '';
            } catch (error) { /* best effort */ }

            if (typeof peer.getStats !== 'function') {
                return Promise.resolve(result);
            }

            return Promise.resolve(peer.getStats()).then(function (report) {
                if (report && typeof report.forEach === 'function') {
                    report.forEach(function (stat) {
                        result.stats.push(stat);
                    });
                }

                return result;
            }).catch(function () {
                return result;
            });
        }

        function buildSession() {
            return {
                providerConfig: registrationConfig,
                mediaCodecs: media.codecs || [],
                // The signaling edge this registration is on, for the diagnostics readout. Empty means the
                // provider's own geo-routing chose it and cannot tell us which one it picked.
                signalingRegion: signalingRegion,
                // The browser places its own outbound calls through the Telnyx SDK.
                canOriginate: true,
                // Reported to the server once registered: this client recognizes and holds the leg the platform
                // rings for an offer that is still ringing, so the platform may ring it early.
                // And it answers, without ringing, the leg the platform rings back to it for a number it dialed.
                clientCapabilities: [OFFER_LEG_CAPABILITY, BRIDGED_DIAL_LEG_CAPABILITY].filter(Boolean),
                outboundCallerId: registrationConfig.outboundCallerId || '',
                // Optional echo/loopback destination for the diagnostics audio test (companion tooling).
                echoTestDestination: registrationConfig.echoTestDestination || '',
                // On-demand live diagnostics (SDP + getStats) for the diagnostics panel and the echo test.
                getDiagnostics: getCallDiagnostics,
                // Ends every call this browser placed that the SDK no longer has; the core asks on every refresh of its
                // call list and after its hub reconnects. Returns the ids it ended.
                reconcileCalls: sweepVanishedCalls,
                // Whether any provider call this registration holds is still up, the ones the core does not list
                // included (a leg parked for a dialer call, a held offer leg, a monitor leg): tearing the registration
                // down would hang them up.
                hasLiveCalls: function () {
                    return !disposed && holdsLiveProviderCall(
                        [currentCall, inboundRingingCall].concat(allLegs(legs), heldOfferCalls, monitorCalls),
                        isTelnyxTerminalState);
                },
                // Whether a leg of a platform call is answered and up while the server has reported no call on it yet:
                // a leg parked for a dialer call, or one just joined to its customer. The agent is on it, so the
                // shared microphone must be live -- the report that would turn it on comes only after the join.
                holdsUnreportedLiveLeg: function () {
                    return !disposed && unreportedLiveLegs(legs, function (leg) {
                        return leg.state === 'active';
                    }).length > 0;
                },
                // Re-applies the playout hint to the live call after the agent changes it.
                refreshPlayoutDelay: function () {
                    if (currentCall) {
                        applyPlayoutDelayToCall(currentCall);
                    }
                },
                // Swaps the outgoing audio track of every leg this phone holds -- the live call and any supervisor's
                // monitor leg -- without renegotiating, for a capture that died or a device the agent picked mid-call.
                // Resolves false when there is no live sender to swap.
                replaceLocalAudioTrack: function (track) {
                    var peers = [currentCall].concat(monitorCalls).filter(function (call, index, calls) {
                        return !!call && calls.indexOf(call) === index && !isTelnyxTerminalState(call.state);
                    }).map(function (call) {
                        return call.peer && call.peer.instance;
                    });

                    // The capture probe is NOT rebuilt here. At this point the soft phone has not yet committed the
                    // swap: its send stream still holds the old track, which it stops only afterwards, so a probe
                    // built now bound to a track that was about to die and read 0.000 for the rest of the call
                    // (observed live: OutLevel=0.000 while the far end measured InLevel around 0.3). The caller
                    // rebuilds it through refreshCaptureProbe once the commit is done.
                    return replaceSendTrackOnPeers(peers, track, findAudioSender).then(function (replaced) {
                        return replaced > 0;
                    });
                },
                // Re-points the capture level probe at the track now being sent, once a mid-call microphone swap
                // has been committed. A no-op when no call is being sampled.
                refreshCaptureProbe: refreshCaptureProbe,
                // Places an outbound call through the Telnyx SDK and returns a controller. onState receives
                // soft-phone state names: 'Ringing', 'Connected', 'Disconnected'.
                originate: function (destination, callerId, onState) {
                    var notify = typeof onState === 'function' ? onState : function () { };

                    if (disposed) {
                        notify('Disconnected');

                        return null;
                    }

                    var call;
                    // The call has no id until the SDK makes it, so its audio element is claimed under a stand-in.
                    var elementKey = 'pending-call-' + (++pendingElementSequence);

                    try {
                        var callOptions = {
                            destinationNumber: destination,
                            callerNumber: callerId || registrationConfig.outboundCallerId || '',
                            // Reuse the microphone stream the soft phone already acquired so the SDK does not
                            // open a second capture for outbound calls.
                            localStream: context.localStream,
                            remoteElement: acquireRemoteElement(remoteElements, elementKey),
                            audio: true,
                            video: false
                        };

                        if (preferredCodecs) {
                            callOptions.preferred_codecs = preferredCodecs;
                        }

                        call = client.newCall(callOptions);
                    } catch (error) {
                        releaseRemoteElement(remoteElements, elementKey);
                        context.showError(error && error.message ? error.message : String(error));
                        notify('Disconnected');

                        return null;
                    }

                    rekeyRemoteElement(remoteElements, elementKey, call.id);
                    currentCall = call;
                    noteBrowserLeg(legs, call);
                    trackCall(callNotifiers, call.id, notify);

                    return {
                        terminate: function () {
                            return terminateCall(call);
                        },
                        // Whether the SDK still has this call live. The core drops a call it shows once this says no.
                        isLive: function () {
                            return isBrowserCallLive(call);
                        },
                        setHold: function (hold) {
                            try {
                                return applyHold(call, hold);
                            } catch (error) {
                                return Promise.resolve();
                            }
                        },
                        setMute: function (mute) {
                            try {
                                if (mute) {
                                    call.muteAudio();
                                } else {
                                    call.unmuteAudio();
                                }
                            } catch (error) { /* best effort */ }

                            return Promise.resolve();
                        }
                    };
                },
                // Applies the server's state for the call it tracks to the leg carrying that call's audio -- never to a
                // call the browser placed itself. Such a call has no platform interaction behind it, so the platform
                // reporting no active call is silence, not an instruction to hang up (manual dials were once dropped
                // the moment the customer answered, when a refresh came back empty), and a terminal report about a
                // platform call is not about it either.
                // view: { wasShown(callId), isShown(callId) } -- which calls the phone showed before the report and
                // shows now; it is what lets a report about one call leave the leg of another alone (see
                // soft-phone/call-legs.js).
                handleCallState: function (serverCall, view) {
                    var plan = planPlatformReport(
                        legs,
                        serverCall ? normalizeState(serverCall.state) : null,
                        serverCall ? serverCall.callId : null,
                        view);
                    var leg = plan.leg;

                    if (plan.action === 'hangup') {
                        // Named, so a call that drops can be told from one the far end hung up.
                        if (typeof context.reportDiagnostic === 'function') {
                            context.reportDiagnostic('info', 'platform-leg-hangup',
                                'The phone hung up the leg of a call the server reported ended (' +
                                (serverCall ? normalizeState(serverCall.state) : 'no call listed') + ').',
                                (serverCall && serverCall.callId) || (leg.options && leg.options.telnyxCallControlId) || '');
                        }

                        if (leg === currentCall) {
                            stopQualitySampler(true);
                        }

                        endHoldAudio(leg);

                        try {
                            leg.hangup();
                        } catch (error) { /* best effort */ }

                        forgetLeg(legs, leg);

                        if (currentCall === leg) {
                            currentCall = null;
                        }

                        return Promise.resolve();
                    }

                    if (plan.action === 'hold') {
                        try {
                            return applyHold(leg, true);
                        } catch (error) {
                            return Promise.resolve();
                        }
                    }

                    if (plan.action === 'resume') {
                        try {
                            if (serverCall.isMuted) {
                                leg.muteAudio();
                            } else {
                                leg.unmuteAudio();
                            }

                            return applyHold(leg, false);
                        } catch (error) {
                            return Promise.resolve();
                        }
                    }

                    return Promise.resolve();
                },
                dispose: function () {
                    if (disposed) {
                        return Promise.resolve();
                    }

                    disposed = true;
                    // Flush the end-of-call quality summary if a call was still live at disposal.
                    stopQualitySampler(true);

                    // Every call this browser still holds goes with the registration, not only the current one.
                    var held = allLegs(legs);

                    if (currentCall && held.indexOf(currentCall) < 0) {
                        held.push(currentCall);
                    }

                    held.forEach(function (call) {
                        try {
                            call.hangup();
                        } catch (error) { /* best effort */ }
                    });

                    // Every call the phone placed is over with the registration, whether or not the SDK gets to say so
                    // before it disconnects: its end is reported now, once.
                    endAllCalls(callNotifiers);
                    endHoldAudio();
                    releaseAllRemoteElements(remoteElements);

                    currentCall = null;
                    legs = createCallLegs();

                    try {
                        return Promise.resolve(client.disconnect()).catch(function () { });
                    } catch (error) {
                        return Promise.resolve();
                    }
                }
            };
        }
    }

    function clamp(value, min, max) {
        return Math.min(Math.max(value, min), max);
    }

    function isFiniteNumber(value) {
        return typeof value === 'number' && isFinite(value);
    }

    // A self-contained inbound-call ringtone synthesized with the Web Audio API, so no audio asset needs to be
    // bundled or fetched (which would also run into the strict CSP). It plays a classic telephone double-ring
    // cadence (two short 440/480 Hz bursts, then a pause) on a loop until stopped. start() is idempotent, so it
    // can be called on every render while a call is ringing. Playback needs the page to have had a user gesture
    // (browser autoplay policy); an agent using the admin has almost always interacted, and if not the ring is
    // simply silent rather than erroring.
    function createRingtonePlayer() {
        var AudioCtx = window.AudioContext || window.webkitAudioContext;
        var ctx = null;
        var oscA = null;
        var oscB = null;
        var gain = null;
        var timer = null;
        var running = false;

        function ringOnce() {
            if (!ctx || !gain) {
                return;
            }

            var now = ctx.currentTime;
            var peak = 0.14;
            var floor = 0.0001;

            gain.gain.cancelScheduledValues(now);
            gain.gain.setValueAtTime(floor, now);
            // First burst.
            gain.gain.exponentialRampToValueAtTime(peak, now + 0.04);
            gain.gain.setValueAtTime(peak, now + 0.4);
            gain.gain.exponentialRampToValueAtTime(floor, now + 0.45);
            // Second burst (double-ring), then a ~2s silence handled by the interval.
            gain.gain.exponentialRampToValueAtTime(peak, now + 0.65);
            gain.gain.setValueAtTime(peak, now + 1.0);
            gain.gain.exponentialRampToValueAtTime(floor, now + 1.05);
        }

        return {
            start: function () {
                if (running || !AudioCtx) {
                    return;
                }

                running = true;

                try {
                    ctx = new AudioCtx();
                    oscA = ctx.createOscillator();
                    oscB = ctx.createOscillator();
                    gain = ctx.createGain();
                    oscA.type = 'sine';
                    oscB.type = 'sine';
                    oscA.frequency.value = 440;
                    oscB.frequency.value = 480;
                    gain.gain.value = 0.0001;
                    oscA.connect(gain);
                    oscB.connect(gain);
                    gain.connect(ctx.destination);
                    oscA.start();
                    oscB.start();

                    if (ctx.state === 'suspended' && typeof ctx.resume === 'function') {
                        ctx.resume().catch(function () { });
                    }

                    ringOnce();
                    timer = window.setInterval(ringOnce, 3000);
                } catch (error) {
                    running = false;
                }
            },
            stop: function () {
                if (!running) {
                    return;
                }

                running = false;

                if (timer) {
                    window.clearInterval(timer);
                    timer = null;
                }

                try {
                    if (gain && ctx) {
                        gain.gain.cancelScheduledValues(ctx.currentTime);
                        gain.gain.setValueAtTime(0.0001, ctx.currentTime);
                    }

                    if (oscA) {
                        oscA.stop();
                    }

                    if (oscB) {
                        oscB.stop();
                    }
                } catch (error) { /* best effort */ }

                try {
                    if (ctx && typeof ctx.close === 'function') {
                        ctx.close();
                    }
                } catch (error) { /* best effort */ }

                ctx = oscA = oscB = gain = null;
            }
        };
    }

    // The ringback the agent hears while a number they dialed rings (see soft-phone/ringback.js), synthesized like the
    // ringtone so nothing is fetched. It plays where the call's audio plays: getSinkId names the agent's chosen speaker,
    // applied when the browser can route an AudioContext. start() and stop() are idempotent.
    function createRingbackPlayer(cadence, getSinkId) {
        var AudioCtx = window.AudioContext || window.webkitAudioContext;
        var frequencies = cadence && cadence.frequencies ? cadence.frequencies : [440, 480];
        var onSeconds = cadence && cadence.onSeconds > 0 ? cadence.onSeconds : 2;
        var offSeconds = cadence && cadence.offSeconds >= 0 ? cadence.offSeconds : 4;
        var ctx = null;
        var oscillators = [];
        var gain = null;
        var timer = null;
        var running = false;

        function ringOnce() {
            if (!ctx || !gain) {
                return;
            }

            var now = ctx.currentTime;
            var peak = 0.1;
            var floor = 0.0001;

            gain.gain.cancelScheduledValues(now);
            gain.gain.setValueAtTime(floor, now);
            gain.gain.exponentialRampToValueAtTime(peak, now + 0.03);
            gain.gain.setValueAtTime(peak, now + onSeconds - 0.03);
            gain.gain.exponentialRampToValueAtTime(floor, now + onSeconds);
        }

        return {
            isRunning: function () {
                return running;
            },
            start: function () {
                if (running || !AudioCtx) {
                    return running;
                }

                running = true;

                try {
                    ctx = new AudioCtx();
                    gain = ctx.createGain();
                    gain.gain.value = 0.0001;
                    gain.connect(ctx.destination);

                    oscillators = frequencies.map(function (frequency) {
                        var oscillator = ctx.createOscillator();

                        oscillator.type = 'sine';
                        oscillator.frequency.value = frequency;
                        oscillator.connect(gain);
                        oscillator.start();

                        return oscillator;
                    });

                    var sinkId = typeof getSinkId === 'function' ? getSinkId() : '';

                    if (sinkId && typeof ctx.setSinkId === 'function') {
                        Promise.resolve(ctx.setSinkId(sinkId)).catch(function () { });
                    }

                    if (ctx.state === 'suspended' && typeof ctx.resume === 'function') {
                        ctx.resume().catch(function () { });
                    }

                    ringOnce();
                    timer = window.setInterval(ringOnce, (onSeconds + offSeconds) * 1000);
                } catch (error) {
                    running = false;
                }

                return running;
            },
            stop: function () {
                if (!running) {
                    return;
                }

                running = false;

                if (timer) {
                    window.clearInterval(timer);
                    timer = null;
                }

                try {
                    if (gain && ctx) {
                        gain.gain.cancelScheduledValues(ctx.currentTime);
                        gain.gain.setValueAtTime(0.0001, ctx.currentTime);
                    }

                    oscillators.forEach(function (oscillator) {
                        oscillator.stop();
                    });
                } catch (error) { /* best effort */ }

                try {
                    if (ctx && typeof ctx.close === 'function') {
                        ctx.close();
                    }
                } catch (error) { /* best effort */ }

                ctx = gain = null;
                oscillators = [];
            }
        };
    }

    function createSoftPhone(rootElement, options) {
        options = options || {};

        var config = parseConfig(rootElement);
        var strings = config.strings || {};
        var capabilities = config.capabilities || 0;
        var storageKey = (config.storageKey || 'telephony-soft-phone') + '-layout';
        var mediaAdapters = createBrowserMediaAdapterRegistry(rootElement, config);

        // The standalone /softphone page (hosted by the CrestApps Soft Phone browser extension) wraps the phone
        // in an element flagged data-softphone-embedded, and -- when the agent answered an inbound call from an
        // OS notification while the phone window was closed -- data-softphone-answer-call-id. Embedded mode
        // renders the phone open and full-window (the page CSS pins it); an answer call id, when present, makes
        // the phone auto-answer that one offer as it arrives (see the one-shot state below).
        var embeddedHost = typeof rootElement.closest === 'function'
            ? rootElement.closest('[data-softphone-embedded]')
            : null;
        var isEmbedded = !!(embeddedHost && embeddedHost.getAttribute('data-softphone-embedded') === 'true');
        var requestedAnswerCallId = embeddedHost
            ? (embeddedHost.getAttribute('data-softphone-answer-call-id') || '').trim()
            : '';

        var signalRFactory = options.signalRFactory || (typeof signalR !== 'undefined' ? signalR : null);

        var dom = {
            toggle: rootElement.querySelector('[data-telephony-toggle]'),
            toggleIcon: rootElement.querySelector('[data-telephony-toggle-icon]'),
            panel: rootElement.querySelector('[data-telephony-panel]'),
            dragHandle: rootElement.querySelector('[data-telephony-drag-handle]'),
            disconnect: rootElement.querySelector('[data-telephony-disconnect]'),
            close: rootElement.querySelector('[data-telephony-close]'),
            status: rootElement.querySelector('[data-telephony-status]'),
            number: rootElement.querySelector('[data-telephony-number]'),
            dialModeToggle: rootElement.querySelector('[data-telephony-dial-mode-toggle]'),
            dialModeLabel: rootElement.querySelector('[data-telephony-dial-mode-label]'),
            extensionHint: rootElement.querySelector('[data-telephony-extension-hint]'),
            keypadResults: rootElement.querySelector('[data-telephony-keypad-results]'),
            error: rootElement.querySelector('[data-telephony-error]'),
            micRetry: rootElement.querySelector('[data-telephony-mic-retry]'),
            settingsToggle: rootElement.querySelector('[data-telephony-settings-toggle]'),
            settingsPanel: rootElement.querySelector('[data-telephony-settings-panel]'),
            settingsBack: rootElement.querySelector('[data-telephony-settings-back]'),
            inputDevice: rootElement.querySelector('[data-telephony-input-device]'),
            outputDevice: rootElement.querySelector('[data-telephony-output-device]'),
            processingEc: rootElement.querySelector('[data-telephony-processing-ec]'),
            processingNs: rootElement.querySelector('[data-telephony-processing-ns]'),
            processingAgc: rootElement.querySelector('[data-telephony-processing-agc]'),
            micBoost: rootElement.querySelector('[data-telephony-mic-boost]'),
            voiceIsolation: rootElement.querySelector('[data-telephony-voice-isolation]'),
            voiceIsolationEngine: rootElement.querySelector('[data-telephony-voice-isolation-engine]'),
            voiceIsolationStrength: rootElement.querySelector('[data-telephony-voice-isolation-strength]'),
            voiceIsolationStatus: rootElement.querySelector('[data-telephony-voice-isolation-status]'),
            voiceIsolationAutoLevel: rootElement.querySelector('[data-telephony-voice-isolation-auto-level]'),
            voiceIsolationOnlyRows: Array.prototype.slice.call(rootElement.querySelectorAll('[data-telephony-voice-isolation-only]')),
            browserProcessingRows: Array.prototype.slice.call(rootElement.querySelectorAll('[data-telephony-browser-processing]')),
            playoutDelay: rootElement.querySelector('[data-telephony-playout-delay]'),
            signalingRegion: rootElement.querySelector('[data-telephony-signaling-region]'),
            signalingRegionStatus: rootElement.querySelector('[data-telephony-signaling-region-status]'),
            outputDeviceRow: rootElement.querySelector('[data-telephony-output-device-row]'),
            diagnosticsTab: rootElement.querySelector('[data-telephony-diagnostics-tab]'),
            diagStatus: rootElement.querySelector('[data-telephony-diag-status]'),
            diagReadout: rootElement.querySelector('[data-telephony-diag-readout]'),
            diagOutput: rootElement.querySelector('[data-telephony-diag-output]'),
            diagEchoInput: rootElement.querySelector('[data-telephony-diag-echo-input]'),
            diagRun: rootElement.querySelector('[data-telephony-diag-run]'),
            diagDump: rootElement.querySelector('[data-telephony-diag-dump]'),
            diagWarnings: rootElement.querySelector('[data-telephony-diag-warnings]'),
            diagWarningsSection: rootElement.querySelector('[data-telephony-diag-warnings-section]'),
            micMeter: rootElement.querySelector('[data-telephony-mic-meter]'),
            micMeterFill: rootElement.querySelector('[data-telephony-mic-meter-fill]'),
            micMeterHint: rootElement.querySelector('[data-telephony-mic-meter-hint]'),
            activeCalls: rootElement.querySelector('[data-telephony-active-calls]'),
            activeCallsList: rootElement.querySelector('[data-telephony-active-calls-list]'),
            keys: Array.prototype.slice.call(rootElement.querySelectorAll('[data-telephony-key]')),
            dial: rootElement.querySelector('[data-telephony-dial]'),
            hold: rootElement.querySelector('[data-telephony-hold]'),
            resume: rootElement.querySelector('[data-telephony-resume]'),
            mute: rootElement.querySelector('[data-telephony-mute]'),
            unmute: rootElement.querySelector('[data-telephony-unmute]'),
            transfer: rootElement.querySelector('[data-telephony-transfer]'),
            transferIcon: rootElement.querySelector('[data-telephony-transfer-icon]'),
            transferLabel: rootElement.querySelector('[data-telephony-transfer-label]'),
            transferPanel: rootElement.querySelector('[data-telephony-transfer-panel]'),
            keypadPanel: rootElement.querySelector('[data-telephony-keypad-panel]'),
            hangup: rootElement.querySelector('[data-telephony-hangup]'),
            hangupLabel: rootElement.querySelector('[data-telephony-hangup-label]'),
            hangupAll: rootElement.querySelector('[data-telephony-hangup-all]'),
            hangupAllLabel: rootElement.querySelector('[data-telephony-hangup-all-label]'),
            callControls: rootElement.querySelector('[data-telephony-call-controls]'),
            callOptions: rootElement.querySelector('[data-telephony-call-options]'),
            keypadToggle: rootElement.querySelector('[data-telephony-keypad-toggle]'),
            addCall: rootElement.querySelector('[data-telephony-add-call]'),
            addCallCancel: rootElement.querySelector('[data-telephony-add-call-cancel]'),
            dialRow: rootElement.querySelector('.telephony-soft-phone__dial-row'),
            body: rootElement.querySelector('[data-telephony-body]'),
            connectPanel: rootElement.querySelector('[data-telephony-connect-panel]'),
            connect: rootElement.querySelector('[data-telephony-connect]'),
            connectError: rootElement.querySelector('[data-telephony-connect-error]'),
            unavailable: rootElement.querySelector('[data-telephony-unavailable]'),
            unavailableText: rootElement.querySelector('[data-telephony-unavailable-text]'),
            keypadView: rootElement.querySelector('[data-telephony-view="keypad"]'),
            history: rootElement.querySelector('[data-telephony-history]'),
            historyList: rootElement.querySelector('[data-telephony-history-list]'),
            footer: rootElement.querySelector('[data-telephony-footer]'),
            tabs: Array.prototype.slice.call(rootElement.querySelectorAll('[data-telephony-tab]')),
            views: Array.prototype.slice.call(rootElement.querySelectorAll('[data-telephony-view]')),
            incoming: rootElement.querySelector('[data-telephony-incoming]'),
            incomingCaller: rootElement.querySelector('[data-telephony-incoming-caller]'),
            incomingQueue: rootElement.querySelector('[data-telephony-incoming-queue]'),
            incomingCards: rootElement.querySelector('[data-telephony-incoming-cards]'),
            incomingAnswer: rootElement.querySelector('[data-telephony-incoming-answer]'),
            incomingVoicemail: rootElement.querySelector('[data-telephony-incoming-voicemail]'),
            incomingIgnore: rootElement.querySelector('[data-telephony-incoming-ignore]'),
            remoteAudio: rootElement.querySelector('[data-telephony-remote-audio]'),
            voicemailAudio: rootElement.querySelector('[data-telephony-voicemail-audio]'),
            voicemailBadge: rootElement.querySelector('[data-telephony-voicemail-badge]'),
            voicemailList: rootElement.querySelector('[data-telephony-voicemail-list]'),
            voicemailPlayer: rootElement.querySelector('[data-telephony-voicemail-player]'),
            voicemailPlayerInfo: rootElement.querySelector('[data-telephony-voicemail-player-info]'),
            voicemailToolbar: rootElement.querySelector('[data-telephony-voicemail-toolbar]'),
            voicemailError: rootElement.querySelector('[data-telephony-voicemail-error]'),
            voicemailDelete: rootElement.querySelector('[data-telephony-voicemail-delete]'),
            voicemailSelectAll: rootElement.querySelector('[data-telephony-voicemail-select-all]')
        };

        var connection = null;
        var currentCall = null;
        var activeCalls = {};
        var conferenceSelections = {};
        // The conferences this phone's merges made, stamped back onto every report of their calls (see
        // soft-phone/conference.js).
        var conferenceMemory = createConferenceMemory();
        // Whom each call is with, from the first report that said, for the reports that do not (see
        // soft-phone/call-labels.js).
        var callParties = createCallPartyMemory();
        // The interaction each Contact Center call names, kept across the provider's reports of it, which name none
        // (see soft-phone/transfer-service.js).
        var callContexts = createCallContextMemory();
        // A Contact Center call is transferred through the Contact Center's own endpoints when the tenant publishes
        // them; every other call through the provider (see soft-phone/transfer-service.js).
        var transferService = createTransferService
            ? createTransferService({ urls: config.transferService || {}, antiForgeryToken: config.antiForgeryToken })
            : null;
        var serviceDirectory = null;

        function serviceTransferCall() {
            return transferService && transferService.applies(currentCall) ? currentCall : null;
        }

        // The transfer panel draws itself into the keypad view (see soft-phone/transfer-panel.js).
        var transferPanel = createTransferPanel(dom.transferPanel, {
            strings: strings,
            escapeHtml: escapeHtml,
            formatNumber: formatPhoneNumber,
            modes: function () {
                return serviceTransferCall() && serviceDirectory ? serviceModes(serviceDirectory) : transferModes(capabilities);
            },
            ownNumbers: function () { return ownOutboundNumbers(); },
            // The agent's own extensions, as the server named them (see soft-phone/extension-names.js).
            ownExtensions: function () { return ownExtensionsOf(extensionDirectory); },
            blockedReason: function () {
                return transferBlockedReason({ call: currentCall, serviceApplies: !!serviceTransferCall() });
            },
            // The keypad's own country-flag field, with the keypad's country (see soft-phone/phone-input.js) -- but not
            // its strict keys, which drop every letter: the panel's field also searches the directory by name.
            enhanceNumberInput: function (input) {
                var settings = phoneInputOptions();

                settings.strictMode = false;

                return enhancePhoneInput(input, settings);
            },
            loadDirectory: function () {
                var call = serviceTransferCall();

                serviceDirectory = null;

                if (!call) {
                    return loadTransferDirectory();
                }

                return transferService.loadDirectory(call).then(function (directory) {
                    serviceDirectory = directory || {};

                    return serviceDirectoryEntries(serviceDirectory, strings);
                }).catch(function (error) {
                    showError(error && error.message ? error.message : String(error));

                    return [];
                });
            },
            // Who a typed extension rings, for "Transfer to extension 2 · Jane Doe".
            extensionName: function (number) {
                return extensionNameFor(number);
            },
            allowNumbers: function () {
                return !serviceTransferCall() || !!(serviceDirectory && serviceDirectory.canTransferExternally && serviceDirectory.allowExternalNumbers);
            },
            resolveTarget: function (panelState) {
                return serviceTransferCall()
                    ? resolveServiceTarget({
                        query: panelState.query,
                        selected: panelState.selected,
                        dialMode: panelState.dialMode,
                        number: panelState.number,
                        mode: panelState.mode,
                        directory: serviceDirectory,
                        ownNumbers: ownOutboundNumbers()
                    })
                    : null;
            },
            transfer: function (target, mode, modeName) {
                var call = serviceTransferCall();

                // The provider is told an extension is one, so it rings the colleague's phone rather than dialing
                // the digits as a phone number.
                if (!call) {
                    return transferThroughProvider(target, mode, modeName);
                }

                if (modeName !== 'warm') {
                    return transferService.transfer(call, target);
                }

                // The consult is heard on this call's own line: an agent who held the caller first would otherwise
                // talk to the colleague through the hold tone. The server holds the caller for the consult.
                return Promise.resolve(call.isOnHold ? resume() : null).then(function () {
                    return transferService.startConsult(call, target);
                });
            },
            getConsult: function (consult) {
                var call = serviceTransferCall();

                return call ? transferService.getConsult(call, consult.id) : providerConsultCommand('GetConsult', consult);
            },
            completeConsult: function (consult) {
                var call = serviceTransferCall();

                return call ? transferService.completeConsult(call, consult.id) : providerConsultCommand('CompleteConsult', consult);
            },
            cancelConsult: function (consult) {
                var call = serviceTransferCall();

                if (call) {
                    return transferService.cancelConsult(call, consult.id);
                }

                // Called off, the call is the agent's again: it comes off the hold it waited on.
                return providerConsultCommand('CancelConsult', consult).then(function (result) {
                    if (result && result.succeeded !== false) {
                        resumeCallAfterTransfer(consult.callId);
                    }

                    return result;
                });
            },
            onChange: function () { render(); }
        });
        var numberIsCallDisplay = false;
        // The call whose label or number the field is showing.
        var numberDisplayCallId = '';
        // What the keypad's extension search list last drew.
        var keypadResultsHtml = '';
        // Whether the number field holds something the agent entered since it last showed a call's number. On hold
        // that entry is the number to add, and a render must not write the held call's number back over it.
        var numberEnteredByAgent = false;
        var callStateRevision = 0;
        var incomingContext = null;
        var incomingHandled = false;
        var incomingAcceptPending = false;
        // The offer an Ignore or Voicemail click is being posted for, and when: { reservationId, at } (see
        // soft-phone/answer-state.js). Its buttons stay disabled until the post fails, and a click landing on the next
        // offer within a double-click of it is not taken as the agent's.
        var offerAction = null;
        // The agent clicked Answer on a phone that had to register first; the accept follows once it has.
        var answerRegistering = false;
        // Offers already over -- revoked, or their call ended -- so a late copy of one never opens the modal.
        var settledOffers = {};
        // The leg the platform rang for the offer on screen, held unanswered until the agent accepts or declines:
        // { reservationId, legId, controller }. And the one answered for an accept that is still being confirmed, so
        // it can be hung up if the accept fails.
        var heldOfferLeg = null;
        var answeredOfferLeg = null;
        // Offers this agent is known to have accepted -- here, in another page, or on another device -- remembered
        // briefly so their leg is answered the moment it arrives rather than held.
        var acceptedOfferIds = {};
        // Each offer's call id, by reservation. The calls of offers withdrawn without an accept here, which the server
        // may go on reporting live (the caller waits on), are kept off the phone (see soft-phone/offer-report.js). And
        // a live report of a ringing offer's call that is held back until somebody accepts the offer, by call id.
        var offerCallIds = {};
        var unacceptedOfferCalls = {};
        var heldBackOfferReports = {};
        // The calls of offers answered on another of the agent's phones, not here: a report that one rings is about the
        // phone that answered it (see soft-phone/offer-report.js).
        var answeredElsewhereCalls = {};
        // Calls the agent put on hold and has not resumed, by call id. With browser audio the hold happens here and
        // the server keeps reporting the call connected, so this, not the server, says whether the call is held.
        var agentHolds = {};
        // Calls the agent muted and has not unmuted, by call id. With browser audio the mute happens here and the
        // server keeps reporting the call unmuted, so this, not the server, says whether the agent is muted.
        var agentMutes = {};
        // The phone system's extensions and who each rings, read from the server once and kept, and the extension each
        // call on screen was placed to (see soft-phone/extension-names.js).
        var extensionDirectory = createExtensionDirectory();
        var extensionDirectoryLoading = null;
        var extensionCallNumbers = {};
        // The Recent list as last shown, so it can be named again once the extensions arrive.
        var lastHistoryItems = null;
        // The calls as they stood before an active-call lookup replaced them, while that lookup is being applied.
        var callsBeforeLookup = null;
        // Audible inbound-call alert, started/stopped from renderIncoming so an away agent hears a ringing call.
        var ringtone = createRingtonePlayer();
        // The ringback while a number the agent dialed rings (soft-phone/ringback.js), started/stopped from syncRingback.
        // It plays through the speaker the call's audio plays through.
        var ringback = createRingbackPlayer(RINGBACK_CADENCE, function () { return selectedOutputDeviceId || ''; });
        var remoteParties = createRingbackMemory();
        var ringbackCallId = null;
        var ringbackExpiryTimer = null;

        // Every open agent page runs its own soft phone, and each rings for the same offer. Answering or declining
        // in one page tells the others through the browser, so they fall silent at once: before this, the pages the
        // agent did not click kept ringing in the headset until the server's own "offer taken" update reached them,
        // a second or so after the call had been answered.
        var offerChannel = typeof BroadcastChannel === 'function'
            ? new BroadcastChannel(OFFER_CHANNEL_NAME)
            : null;

        function announceOfferHandled(answered, reservationId) {
            var id = currentCallId();

            if (!offerChannel || !id) {
                return;
            }

            try {
                offerChannel.postMessage({
                    type: OFFER_HANDLED_MESSAGE,
                    callId: id,
                    reservationId: reservationId || '',
                    answered: !!answered
                });
            } catch (error) { /* another page not hearing it only costs a second of ringing */ }
        }

        if (offerChannel) {
            offerChannel.onmessage = function (event) {
                var handled = readOfferHandledMessage(event && event.data, currentCall ? currentCall.callId : null);

                if (!handled) {
                    return;
                }

                // The page the agent clicked in may not be the one the platform rang: whichever page holds the
                // offer's leg answers it (or hangs it up) the moment it hears.
                if (handled.reservationId) {
                    settleOfferLeg(handled.reservationId, handled.answered);
                }

                if (!handled.marksCurrentCallHandled) {
                    return;
                }

                incomingHandled = true;
                render();
            };
        }

        // A desktop app that embeds the standalone page (WebView2) shows its own incoming-call notification. The page
        // tells it about the ringing call and hides the incoming modal only while the app confirms that notification
        // is on screen; with no confirmation the modal shows as usual (see soft-phone/host-bridge.js).
        var hostChannel = isEmbedded ? findHostChannel(window) : null;
        var hostDelegation = createHostDelegation({
            post: postToHost,
            onChange: function () {
                render();
            },
            isActionUnderWay: function () {
                return answerInProgress();
            }
        });

        function postToHost(message) {
            if (!hostChannel) {
                return;
            }

            try {
                hostChannel.postMessage(message);
            } catch (error) { /* an unconfirmed notification falls back to the modal */ }
        }

        var incomingExpiryTimer = null;
        var requiresAuthentication = false;
        var isConnected = false;
        var isAvailable = false;
        var connectionStatusResolved = false;
        var authenticationScheme = null;
        var authActionPending = false;
        var activeTab = 'keypad';
        var activeCommand = null;
        // The keypad is closed on a connected call until the agent opens it for digits, and Add call holds the current
        // call while the agent enters the number to add: { heldCallId } (see soft-phone/in-call-controls.js).
        var keypadOpen = false;
        var addingCall = null;
        var activeCallsRefreshTimer = null;
        var suppressToggleClick = false;
        // Indefinite SignalR reconnect state. SignalR's automatic reconnect gives up after its default
        // schedule, after which an agent silently stops receiving inbound-call offers until a manual page
        // reload. The custom policy and the manual restart loop below back off but never give up.
        var manualReconnectTimer = null;
        var manualReconnectAttempt = 0;
        var pageUnloading = false;
        var browserAudioPromise = null;
        var browserAudioSession = null;
        var browserAudioHeartbeatTimer = null;
        var localAudioStream = null;
        // Selected audio input/output device ids (item 5 device picker). Null means the browser default. The
        // input id is applied to getUserMedia; the output id is applied to the remote audio element via
        // setSinkId. Both persist per soft-phone instance in localStorage.
        var selectedInputDeviceId = null;
        var selectedOutputDeviceId = null;
        // Mic-permission recovery UX (item 9). The cause of a capture that stays refused until something changes
        // ('site-denied', 'dismissed', 'system-denied', 'insecure', 'policy' or 'not-found'; see
        // soft-phone/microphone-errors.js); drives an actionable message plus a Retry affordance (distinct from a
        // transient error, which is retried on its own). Cleared on a successful capture or when the agent retries.
        var micPermissionState = null;
        // Whether the settings overlay (opened from the header gear) is showing. It holds the audio device
        // pickers off the keypad; it is an overlay, not a footer tab.
        var settingsOpen = false;
        // Controllers for calls the browser originated itself (client-originated providers such as Telnyx),
        // keyed by the synthetic call id. Server-tracked calls are not in this map.
        var browserCallControllers = {};
        // The tab's session storage, where the phone journals each call it placed until the server has confirmed its
        // end (see soft-phone/browser-calls.js). It outlives a reload of the page; it can be missing, or throw.
        var browserCallStorage = (function () {
            try {
                return window.sessionStorage || null;
            } catch (error) {
                return null;
            }
        }());
        // The calls whose end this page has reported, so each is reported once.
        var reportedBrowserCallEnds = {};
        var lastBrowserCallHeartbeatMs = 0;
        // While the phone shows a call it placed itself, it checks that call every few seconds (see watchBrowserCalls).
        var BROWSER_CALL_WATCH_MS = 10 * 1000;
        var browserCallWatchTimer = null;

        // Set by the media adapter's quality sampler (item 2) when the live call's measured quality breaches the
        // poor-connection thresholds, and consumed by the degraded-state UX (item 6). Kept in the core so it
        // survives across adapter calls and can be read by render().
        var connectionQualityPoor = false;

        // Degraded-state UX (item 6). Two independent "trying to recover" signals drive a "Reconnecting..."
        // status: the SignalR hub connection (hubReconnecting) and the provider media socket (mediaReconnecting).
        // Each is toggled only on an actual state change, which debounces the status line so it does not flap.
        var hubReconnecting = false;
        var mediaReconnecting = false;

        // Gated diagnostics tab: a live getStats/SDP view with a microphone level meter, provider warnings, and
        // the echo/loopback audio test. Enabled by the EnableDiagnostics site setting (admins can turn it on at
        // runtime to troubleshoot production, then off) or ad hoc for one session with ?diag=1. lastQualitySample
        // mirrors item 2's most recent measurement for the live readout.
        var diagnosticsEnabled = !!config.enableDiagnostics ||
            /(?:^|[?&])diag=1(?:&|$)/.test(window.location.search || '');
        var lastQualitySample = null;
        var echoTestActive = false;

        // A direct browser-inbound (extension) call that is ringing and awaiting the agent's Answer/Decline
        // choice: { callId, controller }. The controller is the media adapter's handle for answering, declining,
        // and (once answered) controlling the SDK call.
        var browserInboundRing = null;

        // One-shot expectation that the next inbound provider leg belongs to a call this browser is waiting for (an
        // extension call it just placed, or an offer accepted elsewhere), so the media adapter answers it instead of
        // ringing. It names what it is for and is dropped when that is over (see soft-phone/auto-answer.js); a genuine
        // incoming call arriving without it armed still rings.
        var inboundAutoAnswer = createAutoAnswerArm();

        // Standing by for an over-dialing campaign: while the agent is Available and signed in to a campaign, a leg the
        // platform tags with a claim for this phone's user is answered at once, without waiting for the push about the
        // claim (see soft-phone/predictive-standby.js). Set by the Contact Center layer.
        var predictiveStandby = typeof createPredictiveStandby === 'function' ? createPredictiveStandby() : null;

        // The monitor legs this supervisor's phone was told to expect, by token, and the ones it answered (see
        // soft-phone/monitor-leg.js). Separate from the arm above: an engagement never answers anybody's call.
        var monitorLegArms = createMonitorLegArms();
        var monitorLegs = {};
        var monitorLegListeners = [];

        // One-shot auto-answer for the extension "answer from the OS notification" handoff. When the standalone
        // page is opened as /softphone?answerCallId=ID, the phone answers exactly the offer whose call id matches
        // ID, and only once, the moment it surfaces -- whether restored on (re)connect (Contact Center's
        // GetCurrentIncomingOffer) or pushed live (the hub's IncomingCall). A non-matching call is never
        // auto-answered, and if the requested offer never arrives (it expired before the window opened) the phone
        // simply falls through to the normal idle/ringing UI. The exact call-id match is the real guard against
        // answering a stale call; the deadline only disarms the one-shot so it cannot linger past its usefulness.
        var ANSWER_ON_LOAD_WINDOW_MS = 30000;
        var pendingAnswerCallId = requestedAnswerCallId || '';
        var pendingAnswerDeadline = pendingAnswerCallId ? (Date.now() + ANSWER_ON_LOAD_WINDOW_MS) : 0;

        // True from the moment a call is placed until the first real call state arrives (or the attempt
        // fails). While it is set - and no call is active yet - the status line reads "Connecting" instead
        // of sitting on "Ready" during the 1-2s the browser audio session and the server take to acknowledge
        // the dial, so the user can see the call is already in progress. A safety timer clears it if no call
        // ever materializes so the status can never get stranded on "Connecting".
        var pendingDial = false;
        var pendingDialNumber = null;
        var pendingDialTimer = null;

        function beginPendingDial(number) {
            if (pendingDialTimer) {
                window.clearTimeout(pendingDialTimer);
            }

            pendingDial = true;
            pendingDialNumber = number || null;
            pendingDialTimer = window.setTimeout(function () {
                clearPendingDial();
                render();
            }, 30000);
        }

        function clearPendingDial() {
            pendingDial = false;
            pendingDialNumber = null;

            if (pendingDialTimer) {
                window.clearTimeout(pendingDialTimer);
                pendingDialTimer = null;
            }
        }

        // The phone number input is enhanced with intl-tel-input so a national number entered on the
        // keypad is normalized to E.164 (with a country selector) before it is dialed or screened.
        // A country must always be selected, otherwise intl-tel-input cannot resolve a national number
        // to E.164 and getNumber() echoes the raw digits, which the server then rejects as not dialable.
        var telInput = null;
        var initialCountry = resolveInitialCountry();
        var extensionMode = false;

        // The keypad's field and the transfer panel's share these settings, so both read a number the same way.
        function phoneInputOptions() {
            return {
                intlTelInput: window.intlTelInput,
                initialCountry: initialCountry,
                containerClass: 'telephony-soft-phone__number-iti',
                dropdownParent: document.body
            };
        }

        telInput = enhancePhoneInput(dom.number, phoneInputOptions());

        if (telInput) {
            preventCountryDropdownScroll();
        }

        // The country dropdown is detached to document.body so it can escape the panel's bounded,
        // scrollable area. Because that detached list sits outside the normal flow, the browser scrolls
        // the page to the search input the first time intl-tel-input focuses it. Capture the scroll
        // position when the flag is clicked and restore it before the next paint so the page does not jump.
        function preventCountryDropdownScroll() {
            var flagButton = rootElement.querySelector('.iti__selected-country');

            if (!flagButton) {
                return;
            }

            flagButton.addEventListener('click', function () {
                var scrollX = window.scrollX;
                var scrollY = window.scrollY;

                window.requestAnimationFrame(function () {
                    if (window.scrollX !== scrollX || window.scrollY !== scrollY) {
                        window.scrollTo(scrollX, scrollY);
                    }
                });
            });
        }

        function resolveInitialCountry() {
            if (config.defaultCountryCode) {
                return config.defaultCountryCode;
            }

            var candidates = (navigator.languages && navigator.languages.length)
                ? navigator.languages
                : (navigator.language ? [navigator.language] : []);

            for (var i = 0; i < candidates.length; i++) {
                var match = /[-_]([A-Za-z]{2})(?:$|[-_])/.exec(candidates[i] || '');

                if (match) {
                    return match[1].toLowerCase();
                }
            }

            return 'us';
        }

        function getDialNumber() {
            var raw = dom.number ? normalizeDialNumber(dom.number.value) : '';

            // In extension mode the destination is an internal extension, not a dialable phone number,
            // so it is sent verbatim and the country selector is ignored.
            // A phone number is read the way the country-flag field reads one (see soft-phone/phone-input.js).
            return extensionMode ? raw : readPhoneInput(raw, telInput);
        }

        function setNumberDisplay(value) {
            if (!dom.number) {
                return;
            }

            if (value && telInput && typeof telInput.setNumber === 'function') {
                var normalized = normalizeDialNumber(value);

                if (normalized.charAt(0) === '+') {
                    telInput.setNumber(normalized);

                    return;
                }
            }

            dom.number.value = value ? formatPhoneNumber(value) : '';
        }

        function clearNumberInput() {
            // Also drop any lingering dial/call-display state, otherwise the next render() re-fills the input
            // with the previous number (pendingDialNumber / the last call's peer) and clobbers what the user
            // is now typing -- e.g. entering "2" but dialing the previous "6183".
            clearPendingDial();
            numberIsCallDisplay = false;
            numberDisplayCallId = '';
            numberEnteredByAgent = false;

            if (dom.number) {
                dom.number.value = '';
            }

            if (telInput && initialCountry && typeof telInput.setSelectedCountry === 'function') {
                telInput.setSelectedCountry(initialCountry);
            }
        }

        // In extension mode the field is a plain search box, for a name or an extension's digits: the country-flag input
        // drops every key that is not a digit. A phone number goes back into the country-flag field.
        function applyKeypadInputMode() {
            if (!dom.number) {
                return;
            }

            if (extensionMode) {
                if (telInput && typeof telInput.destroy === 'function') {
                    try {
                        telInput.destroy();
                    } catch (error) { /* already gone */ }
                }

                telInput = null;
                dom.number.setAttribute('type', 'text');
                dom.number.setAttribute('inputmode', 'text');
                dom.number.setAttribute('autocomplete', 'off');

                return;
            }

            dom.number.setAttribute('type', 'tel');
            dom.number.setAttribute('inputmode', 'tel');

            if (!telInput) {
                telInput = enhancePhoneInput(dom.number, phoneInputOptions());

                if (telInput) {
                    preventCountryDropdownScroll();
                }
            }
        }

        function setDialMode(isExtension) {
            extensionMode = !!isExtension;
            applyKeypadInputMode();

            rootElement.classList.toggle('telephony-soft-phone--extension', extensionMode);

            if (dom.dialModeToggle) {
                dom.dialModeToggle.setAttribute('aria-pressed', extensionMode ? 'true' : 'false');
            }

            if (dom.dialModeLabel) {
                dom.dialModeLabel.textContent = extensionMode
                    ? (strings.dialPhoneNumber || 'Dial phone number')
                    : (strings.dialExtension || 'Dial extension');
            }

            if (dom.number) {
                dom.number.setAttribute('placeholder', extensionMode
                    ? (strings.extensionSearchPlaceholder || 'Search a name, or enter an extension')
                    : (strings.numberPlaceholder || 'Enter a number'));
                dom.number.setAttribute('aria-label', extensionMode
                    ? (strings.extensionLabel || 'Extension')
                    : (strings.numberLabel || 'Phone number'));
            }

            clearNumberInput();

            // The names shown while an extension is typed.
            if (extensionMode) {
                loadExtensionDirectory(false);
            }

            if (dom.number) {
                dom.number.focus();
            }
        }

        function toggleDialMode() {
            setDialMode(!extensionMode);

            // Switching mode is starting an entry: a held call's number does not come back over the empty field.
            if (currentCall && normalizeState(currentCall.state) === 'OnHold') {
                numberEnteredByAgent = true;
            }

            render();
        }

        // The agent starts an entry over a call's label or number -- a display, never part of what is dialed -- so it
        // is cleared, and the field stays theirs until they leave it empty (see soft-phone/dial-target.js).
        function startNumberEntry() {
            if (planEntryStart({ isCallDisplay: numberIsCallDisplay }) !== 'clear') {
                return;
            }

            clearNumberInput();
            numberEnteredByAgent = true;
            render();
        }

        function has(capability) {
            return (capabilities & capability) === capability;
        }

        function show(element, visible) {
            if (element) {
                element.hidden = !visible;
            }
        }

        function setStatus(text) {
            if (dom.status) {
                dom.status.textContent = text;
            }
        }

        function showError(message) {
            if (!dom.error) {
                return;
            }

            if (message) {
                dom.error.textContent = message;
                dom.error.hidden = false;
                // Surface client-side errors to server telemetry (item 7), throttled/deduped. Kept at warning
                // level so routine input validations do not escalate to error alerts.
                reportDiagnostic('warning', 'client-error', message, null);
            } else {
                dom.error.textContent = '';
                dom.error.hidden = true;
            }
        }

        function isBrowserAudioEnabled() {
            return config.audioMode === AUDIO_MODES.Browser && !!config.browserMediaAdapterName;
        }

        function isOAuth2Authentication() {
            return (authenticationScheme || '').toLowerCase() === 'oauth2';
        }

        function hasLiveCall() {
            return getActiveCalls().some(function (call) {
                return isActive(normalizeState(call && call.state));
            });
        }

        // A call of the phone's own, or a supervisor's monitor leg: media that tearing the registration down would drop.
        // Live, a microphone that failed while the supervisor listened found no call up, registered the phone again, and
        // that hung the monitor leg up.
        // The provider's own calls count too: the server tells the phone of a dialer call only once the agent is joined,
        // so a leg parked for it, or a call whose join was never recorded, is in no list of the phone's.
        function hasLiveMedia() {
            return hasLiveCall() || holdsMonitorLeg(monitorLegs) ||
                (!!browserAudioSession && typeof browserAudioSession.hasLiveCalls === 'function' && browserAudioSession.hasLiveCalls());
        }

        function stopLocalAudioStream() {
            if (sendPipeline) {
                sendPipeline.dispose();
                sendPipeline = null;
            }

            if (sourceAudioStream) {
                sourceAudioStream.getTracks().forEach(function (track) {
                    track.stop();
                });
                sourceAudioStream = null;
            }

            if (!localAudioStream) {
                return;
            }

            localAudioStream.getTracks().forEach(function (track) {
                track.stop();
            });
            localAudioStream = null;
        }

        // The captured microphone outlives any single call: it is acquired once when the phone registers and
        // kept for the life of that registration, which can be an hour of idle time. Over that window the track
        // can die underneath the phone -- the machine sleeps, a Bluetooth headset powers down, the device is
        // unplugged -- and a dead track raises no error anywhere: getUserMedia already succeeded, the stream
        // object is still there, and the provider encodes and sends its silence perfectly happily. The call
        // connects, the agent hears the caller normally, and only the caller knows anything is wrong. These
        // read the track's actual state so that case is caught rather than inferred from a complaint.
        // The captured microphone track as a DEVICE: its label, whether it is still delivering, its settings.
        // That is the raw capture when a boost graph sits between it and the send stream, and the send track
        // itself otherwise -- the boosted output is always 'live' and carries no device label, so reading it
        // here would hide a dead microphone behind a healthy-looking track.
        function getLocalAudioTrack() {
            var track = getSourceAudioTrack();

            if (track) {
                return track;
            }

            if (!localAudioStream || typeof localAudioStream.getAudioTracks !== 'function') {
                return null;
            }

            return localAudioStream.getAudioTracks()[0] || null;
        }

        function localAudioTrackLabel() {
            var track = getLocalAudioTrack();

            return (track && track.label) || '';
        }

        // What the microphone is actually delivering, as opposed to what was asked for.
        //
        // The sample rate is the one to read first. A Bluetooth headset can only run its microphone in
        // hands-free mode, and Windows then delivers capture at 8 kHz (narrowband) or 16 kHz (wideband) instead
        // of 48 kHz -- while the same headset keeps playing back at full quality, so the agent hears a perfect
        // call and the far end hears a thin, hollow, distant voice. Nothing else on the call reflects this: the
        // codec is still negotiated at G722, the bitrate is unchanged, no packets are lost, and the score stays
        // high. The constraints are reported next to it because they were requested, not guaranteed -- and
        // echo cancellation and noise suppression layered on top of a headset's own processing add exactly the
        // hollowness this is trying to explain.
        function localCaptureSettings() {
            var track = getLocalAudioTrack();

            if (!track || typeof track.getSettings !== 'function') {
                return null;
            }

            try {
                return track.getSettings() || null;
            } catch (error) {
                return null;
            }
        }

        // A compact, readable rendering of the capture format for the diagnostics line.
        function describeCaptureSettings() {
            var settings = localCaptureSettings();

            if (!settings) {
                return '';
            }

            var parts = [];

            if (settings.sampleRate) {
                parts.push(Math.round(settings.sampleRate / 1000) + 'kHz');
            }

            if (settings.channelCount) {
                parts.push(settings.channelCount === 1 ? 'mono' : settings.channelCount + 'ch');
            }

            var processing = [];

            if (settings.echoCancellation) {
                processing.push('ec');
            }

            if (settings.noiseSuppression) {
                processing.push('ns');
            }

            if (settings.autoGainControl) {
                processing.push('agc');
            }

            if (processing.length) {
                parts.push(processing.join('+'));
            }

            var chain = captureChainLabel();

            if (chain) {
                parts.push(chain);
            }

            return parts.join(' ');
        }

        // The soft phone's own processing after the browser's: voice isolation (always named, so "off" is as
        // readable as "on"), the automatic voice level with the gain it applies now, and the boost when one is
        // set. "vi=gtcrn+gate+level(+9dB) boost+6".
        function captureChainLabel() {
            var parts = [];

            if (typeof describeVoiceIsolation === 'function') {
                parts.push(describeVoiceIsolation(voiceIsolationState, voiceIsolationEngine, currentAutoLevelGainDb()));
            }

            var boost = describeBoost(micBoostDb);

            if (boost) {
                parts.push(boost);
            }

            return parts.join(' ');
        }

        function isLocalAudioTrackDead() {
            // Nothing captured yet is not a dead capture: the phone simply has not registered.
            if (!localAudioStream) {
                return false;
            }

            return !isTrackDeliverable(getLocalAudioTrack());
        }

        // Watches the captured track for the two ways it stops delivering audio. 'ended' is terminal -- the
        // device is gone and only a fresh getUserMedia can recover. 'mute' means the source stopped feeding the
        // track (a headset switching profile, a device going to sleep) and can recover on its own, so it is
        // reported and surfaced but not acted on destructively.
        function watchLocalAudioTrack() {
            var track = getLocalAudioTrack();

            if (!track) {
                return;
            }

            track.onended = function () {
                handleLocalAudioTrackLost('ended');
            };

            track.onmute = function () {
                handleLocalAudioTrackLost('muted');
            };

            track.onunmute = function () {
                reportDiagnostic('info', 'microphone-restored',
                    'The captured microphone is delivering audio again.', localAudioTrackLabel());

                if (micPermissionState === null) {
                    showError(null);
                }

                startMicMeter();
            };
        }

        // The capture is live but delivering nothing measurable, sustained long enough not to be a pause in the
        // conversation. This is the muted-headset and wrong-device case, which the track state cannot see: the
        // track is 'live' and unmuted, it is simply carrying silence. Worth interrupting the agent for -- the
        // alternative is finding out from the caller, which is how tonight went.
        function handleSilentCapture() {
            var label = localAudioTrackLabel();

            reportDiagnostic('warning', 'microphone-silent',
                'The microphone is live but has delivered no audio for several samples.', label);

            showError(strings.microphoneSilent ||
                'Your microphone is not picking up any sound, so the caller cannot hear you. Check that it is not muted and that the right device is selected.');
        }

        // A fresh capture in place of a send track that has ended, taken without re-registering: re-registering would
        // hang up the offer leg about to be answered on it.
        function reviveSendCapture() {
            if (hasLiveAudioTrack(localAudioStream) || !navigator.mediaDevices ||
                typeof navigator.mediaDevices.getUserMedia !== 'function') {
                return Promise.resolve(false);
            }

            return captureMicrophone().then(function (stream) {
                return buildSendPipeline(stream).then(function (pipeline) {
                    return { stream: stream, pipeline: pipeline };
                });
            }).then(function (capture) {
                commitCapture(capture.stream, capture.pipeline);
                watchLocalAudioTrack();
                reportDiagnostic('warning', 'microphone-revived',
                    'The outgoing microphone track had ended; a fresh capture was taken for the call.', localAudioTrackLabel());

                return true;
            }, function (error) {
                reportDiagnostic('error', 'mic-error', (error && (error.name || error.message)) || 'getUserMedia failed', null);

                return false;
            });
        }

        // Muted, held or not yet connected, the agent's voice is not meant to be on the wire.
        function isOutboundAudioSuppressed() {
            return !currentCall || !!currentCall.isMuted || !!currentCall.isOnHold ||
                normalizeState(currentCall.state) !== 'Connected';
        }

        function outboundAudioWarning() {
            return strings.outboundAudioStalled || 'The caller may not hear you. Check your microphone.';
        }

        // Nothing has left a connected call for several seconds: tell the agent now rather than leave the caller to.
        // A send track that ended is replaced under the call, which is usually the whole fix.
        function handleOutboundAudioStalled(info) {
            var trackState = (info && info.trackState) || 'unknown';

            reportDiagnostic('warning', 'no-outbound-audio',
                'No audio has left this browser for ' + Math.round((OUTBOUND_SILENCE_MS || 5000) / 1000) +
                ' seconds on a connected call (send track ' + trackState + ').', localAudioTrackLabel());
            showError(outboundAudioWarning());

            if (trackState !== 'live' && hasLiveMedia()) {
                switchLocalAudioTrack('ended').catch(function () { });
            }
        }

        function handleOutboundAudioResumed() {
            if (dom.error && dom.error.textContent === outboundAudioWarning()) {
                showError(null);
            }
        }

        function handleLocalAudioTrackLost(reason) {
            reportDiagnostic('warning', 'microphone-lost',
                'The captured microphone stopped delivering audio (' + reason + ').', localAudioTrackLabel());

            // The capture is replaced where it is: a fresh track from the same device selection, swapped onto every
            // sender with replaceTrack (no renegotiation), or into the send stream the next call reads when nothing is
            // up. Re-registering would tear down any call or monitor leg, and live, doing it on every drop of a
            // Bluetooth headset issued a new SIP credential every few minutes, which a leg rung meanwhile was refused
            // on. Only if the swap fails does an idle phone register again; with media up, the agent is told -- they
            // are, at that moment, on a call nobody can hear them on.
            var recovery = planMicrophoneLossRecovery({ liveMedia: hasLiveMedia() });

            switchLocalAudioTrack(reason).catch(function () {
                if (recovery.onFailure === 'warn') {
                    showError(strings.microphoneLostOnCall ||
                        'Your microphone stopped working, so the caller cannot hear you. Check the device and call back.');

                    return;
                }

                showError(strings.microphoneLostIdle ||
                    'Your microphone stopped working and is being reconnected.');
                releaseBrowserAudio();
                registerBrowserAudioForInbound();
            });
        }

        // Switches the captured microphone to the current device selection -- because the agent picked another
        // device, or because the source died -- without disturbing a call in progress.
        //
        // The registration-time stream is kept for the life of the registration, so both cases used to mean the
        // same thing: either tear the whole session down and register again (dropping any live call, and
        // re-issuing the provider credential every time), or do nothing and promise "the next call". Nothing ever
        // honoured that promise -- the old track lived on until the registration was renewed -- so an agent who
        // switched headsets mid-call watched the picker move while the far end kept hearing the old microphone,
        // and still heard it on the next call.
        //
        // A fresh getUserMedia on the selection, swapped onto the live sender with replaceTrack, changes what the
        // far end hears within a packet or two and needs no renegotiation. The new track goes into the SAME
        // MediaStream object, so the adapter (which reads that stream when the next call starts) follows without
        // being told. The call-quality level probe does NOT: a MediaStreamAudioSourceNode binds to the track it
        // was built on, so after a swap it went on reading the stopped old track as 0.000 for the rest of the call
        // while the far end heard the agent fine. It is rebuilt explicitly once the swap is committed, and the
        // meter is restarted below for the same reason. Known edge: a switch made while a call is on hold replaces
        // the hold audio too; unhold then restores the original, now stopped, track. Rare enough to note rather
        // than guard.
        function switchLocalAudioTrack(reason) {
            if (!navigator.mediaDevices || typeof navigator.mediaDevices.getUserMedia !== 'function') {
                return Promise.reject(new Error('Media capture is not available.'));
            }

            return captureMicrophone().then(function (stream) {
                return buildSendPipeline(stream).then(function (pipeline) {
                    return { stream: stream, pipeline: pipeline };
                }, function (error) {
                    stream.getTracks().forEach(function (track) { track.stop(); });
                    throw error;
                });
            }).then(function (capture) {
                // The new send track: the capture itself, or the processing graph's output when voice isolation
                // or a boost is set.
                var stream = capture.stream;
                var pipeline = capture.pipeline;
                var fresh = pipeline.stream.getAudioTracks()[0];

                var abandon = function (error) {
                    pipeline.dispose();
                    stream.getTracks().forEach(function (track) { track.stop(); });
                    throw error;
                };

                if (!fresh) {
                    return abandon(new Error('No audio track was captured.'));
                }

                // Muted before it reaches the sender, when the agent is muted.
                matchMicrophoneToCalls(fresh);

                // Under a live call the sender must take the new track, and a failure there is a failure of the
                // whole switch: leaving the far end on the old track while the meter shows the new one would be
                // exactly the lie this replaces. Idle, the swap into the stream below is enough on its own.
                var replace;

                if (!hasLiveMedia()) {
                    replace = Promise.resolve();
                } else if (browserAudioSession && typeof browserAudioSession.replaceLocalAudioTrack === 'function') {
                    replace = Promise.resolve(browserAudioSession.replaceLocalAudioTrack(fresh)).then(function (replaced) {
                        if (!replaced) {
                            throw new Error('The live call has no outgoing audio track to replace.');
                        }
                    });
                } else {
                    replace = Promise.reject(new Error('The media session cannot replace its outgoing track.'));
                }

                return replace.then(function () {
                    commitCapture(stream, pipeline);

                    // Only now -- the new track on the sender and in the send stream, the old one stopped -- can
                    // the capture probe be rebuilt onto what the far end hears. A probe does not follow a track
                    // swap on its own; see refreshCaptureProbe.
                    if (browserAudioSession && typeof browserAudioSession.refreshCaptureProbe === 'function') {
                        browserAudioSession.refreshCaptureProbe();
                    }

                    watchLocalAudioTrack();
                    reportDiagnostic('info', 'microphone-switched',
                        'The captured microphone was switched (' + reason + ').',
                        localAudioTrackLabel() + ' ' + captureChainLabel());

                    if (micPermissionState === null) {
                        showError(null);
                    }

                    stopMicMeter();
                    startMicMeter();
                    populateDevicePickers();
                    checkForVirtualAudioDevices();
                }, abandon);
            });
        }

        // A capture on the agent's microphone selection. A chosen device that is not there any more -- a Bluetooth headset
        // switched off or out of range -- falls back to the default microphone instead of failing (see
        // soft-phone/audio-devices.js): a call keeps going on the computer's own microphone, and an idle phone stays
        // registered rather than waiting for a Retry click.
        function captureMicrophone() {
            var fallback = null;

            return captureWithFallback(
                function (constraints) {
                    return navigator.mediaDevices.getUserMedia(constraints);
                },
                buildAudioConstraints,
                function () {
                    return selectedInputDeviceId;
                },
                function (missingDeviceId, error) {
                    fallback = { missingDeviceId: missingDeviceId, error: error };
                    selectedInputDeviceId = null;
                    persistDeviceSelection();
                }).then(function (stream) {
                if (fallback) {
                    var track = stream.getAudioTracks()[0];
                    var error = fallback.error;

                    reportDiagnostic('warning', 'microphone-fallback',
                        'The selected microphone is not connected (' + ((error && error.name) || 'error') +
                        '); the default microphone is used instead.',
                        ((track && track.label) || 'default') + ' in place of ' + fallback.missingDeviceId);
                    populateDevicePickers();
                }

                return stream;
            });
        }

        // Builds the microphone capture constraints. The three processing flags (echo cancellation, noise
        // suppression, automatic gain control) are on by default so captured audio is clean without extra
        // configuration. When the agent has picked a specific input device (item 5) it is requested exactly;
        // otherwise the browser's default input is used.
        function buildAudioConstraints() {
            // With voice isolation on, the browser's noise suppression and gain control default to off: the model
            // does a better job of the first, and the second raises the room every time the agent pauses. If
            // isolation cannot run here (an unsupported browser, a model that failed to load, an audio engine
            // waiting for a click), the capture falls back to the browser's own two so the agent is never sent
            // with no noise handling at all.
            var isolationFallback = voiceIsolationSettings.enabled && !isVoiceIsolationExpected();

            // While voice isolation is on, the browser's two are decided by isolation alone: off while the model
            // runs, on only as the fallback. The agent cannot see or change them then (the overlay hides them), so
            // a stored "on" from before isolation was turned on must not stack a second noise suppressor and a
            // second gain stage under the model -- live, that left the agent sounding muffled and pumping.
            var browserNoiseSuppression = voiceIsolationSettings.enabled ? isolationFallback : processingSettings.noiseSuppression;
            var browserGainControl = voiceIsolationSettings.enabled ? isolationFallback : processingSettings.autoGainControl;
            var audio = {
                // Each can be switched off in the settings overlay, live, when a caller reports the agent sounding
                // hollow or processed -- these three are the usual suspects.
                echoCancellation: processingSettings.echoCancellation,
                noiseSuppression: browserNoiseSuppression,
                autoGainControl: browserGainControl,
                // Ask for a single channel. A call is mono end to end, so stereo capture buys nothing and can
                // cost a great deal: headset microphones routed through a shared audio codec are often
                // presented as a stereo pair carrying the microphone on one side and silence on the other, and
                // WebRTC then downmixes (L+R)/2 -- roughly 6 dB of the agent's voice thrown away before it ever
                // reaches the encoder, with automatic gain control pumping to compensate. The far end hears
                // someone thin and distant while every transmitted measurement stays perfect. Asking for mono
                // lets the browser take the channel that carries signal instead of averaging it with one that
                // does not. It is a request, not a requirement, so a device that only offers stereo still works.
                channelCount: 1
            };

            if (selectedInputDeviceId) {
                audio.deviceId = { exact: selectedInputDeviceId };
            }

            // Chrome's own voice isolation, where the platform offers it (ChromeOS today). Asked for only when the
            // browser lists it, so other browsers never see an unknown constraint; it stacks with ours harmlessly.
            if (isVoiceIsolationExpected() && supportsVoiceIsolationConstraint()) {
                audio.voiceIsolation = true;
            }

            return { audio: audio, video: false };
        }

        function supportsVoiceIsolationConstraint() {
            try {
                var supported = navigator.mediaDevices && typeof navigator.mediaDevices.getSupportedConstraints === 'function'
                    ? navigator.mediaDevices.getSupportedConstraints()
                    : null;

                return !!(supported && supported.voiceIsolation);
            } catch (error) {
                return false;
            }
        }

        // ---- Voice isolation (see soft-phone/voice-isolation.js) ----

        // Whether the isolation chain can run in this browser at all: switched on, configured, supported, and not
        // already known to be failing.
        function isVoiceIsolationPossible() {
            return voiceIsolationSettings.enabled &&
                voiceIsolationState !== 'failed' &&
                !!config.voiceIsolationAssetsUrl &&
                typeof createVoiceIsolationPipeline === 'function' &&
                typeof isVoiceIsolationSupported === 'function' &&
                isVoiceIsolationSupported();
        }

        // Whether the next capture is expected to run through the isolation chain: possible, and not waiting for
        // a click on the page to start the audio engine.
        function isVoiceIsolationExpected() {
            return isVoiceIsolationPossible() && voiceIsolationState !== 'pending' && pageHasUserActivation();
        }

        // Whether this page may start an audio engine without waiting for a click. Chrome and Safari keep a new
        // AudioContext suspended -- a graph producing silence -- until the page has had a user gesture, unless the
        // page is allowed to play audio anyway (an extension's own page, a site the browser's media engagement
        // trusts). A page that has had a click is allowed; one that has not is asked directly, with a throwaway
        // context whose state says at once whether it was allowed to start. Once allowed, always allowed.
        var audioEngineAllowed = false;

        function pageHasUserActivation() {
            if (audioEngineAllowed) {
                return true;
            }

            var activation = navigator.userActivation;

            if (!activation || activation.hasBeenActive) {
                audioEngineAllowed = true;

                return true;
            }

            var AudioCtx = window.AudioContext || window.webkitAudioContext;

            if (!AudioCtx) {
                return false;
            }

            try {
                var probe = new AudioCtx();
                var running = probe.state === 'running';

                Promise.resolve(probe.close()).catch(function () { });
                audioEngineAllowed = running;

                return running;
            } catch (error) {
                return false;
            }
        }

        // Builds what a fresh capture sends: through voice isolation when it is on and can run, through the boost
        // alone otherwise. Never rejects -- a failure falls back to the boost (or the raw capture) and is reported.
        function buildSendPipeline(stream) {
            if (!voiceIsolationSettings.enabled) {
                voiceIsolationState = 'off';
                voiceIsolationEngine = '';

                return Promise.resolve(createBoostPipeline(stream, micBoostDb));
            }

            if (!isVoiceIsolationPossible()) {
                if (voiceIsolationState !== 'failed') {
                    markVoiceIsolationFailed('unsupported',
                        !config.voiceIsolationAssetsUrl
                            ? 'No voice isolation asset URL is configured.'
                            : 'This browser does not support AudioWorklet and WebAssembly.');
                }

                return Promise.resolve(createBoostPipeline(stream, micBoostDb));
            }

            // Before the page has had a click the audio engine cannot start, and a graph that is not running sends
            // silence. Wait for the click rather than try: the capture goes out with the browser's processing until
            // then (buildAudioConstraints), and the first click anywhere on the page switches it over.
            if (!pageHasUserActivation() || voiceIsolationState === 'pending') {
                markVoiceIsolationPending();

                return Promise.resolve(createBoostPipeline(stream, micBoostDb));
            }

            // The chain being replaced is still the live one: keep what its level learned before it goes.
            rememberAutoLevelGain();

            return createVoiceIsolationPipeline(stream, {
                engine: voiceIsolationSettings.engine,
                strength: voiceIsolationSettings.strength,
                autoLevel: voiceIsolationSettings.autoLevel,
                autoLevelInitialDb: autoLevelGains[captureDeviceKey(stream)],
                boostDb: micBoostDb,
                assetBaseUrl: config.voiceIsolationAssetsUrl
            }).then(function (pipeline) {
                voiceIsolationState = 'active';
                voiceIsolationEngine = pipeline.engine;
                showVoiceIsolationStatus();

                if (pipeline.engine !== pipeline.requestedEngine) {
                    reportDiagnostic('warning', 'voice-isolation-fallback',
                        'The ' + pipeline.requestedEngine + ' voice isolation model could not load; ' + pipeline.engine + ' is used instead.',
                        pipeline.label);
                }

                reportDiagnostic('info', 'voice-isolation-started',
                    'Voice isolation is running (' + pipeline.engine + ', ' + pipeline.strength + ' strength).',
                    localAudioTrackLabel() + ' ' + captureChainLabel());

                return pipeline;
            }, function (error) {
                var reason = (error && error.voiceIsolationReason) || 'failed';

                if (reason === 'suspended') {
                    // This capture was taken expecting isolation, without the browser's own processing; retake it
                    // with that processing for the wait (the retake sees 'pending' and does not try again).
                    markVoiceIsolationPending();
                    scheduleVoiceIsolationRecapture('voice isolation waiting for a click');
                } else {
                    markVoiceIsolationFailed(reason, (error && error.message) || String(error));
                }

                return createBoostPipeline(stream, micBoostDb);
            });
        }

        // Which microphone a capture is on, as the key the learned auto-level gain is kept under.
        function captureDeviceKey(stream) {
            var track = stream && typeof stream.getAudioTracks === 'function' ? stream.getAudioTracks()[0] : null;
            var settings;

            try {
                settings = track && typeof track.getSettings === 'function' ? track.getSettings() : null;
            } catch (error) {
                settings = null;
            }

            return (settings && settings.deviceId) || (track && track.label) || 'default';
        }

        // The gain the automatic voice level applies now, or null when it is not running.
        function currentAutoLevelGainDb() {
            var gain = sendPipeline && typeof sendPipeline.readAutoLevelGainDb === 'function'
                ? sendPipeline.readAutoLevelGainDb()
                : null;

            return typeof gain === 'number' && isFinite(gain) ? gain : null;
        }

        // Keeps the live level's gain for its microphone, in memory and with the layout.
        function rememberAutoLevelGain() {
            var gain = currentAutoLevelGainDb();

            if (gain === null || !sourceAudioStream) {
                return;
            }

            autoLevelGains[captureDeviceKey(sourceAudioStream)] = typeof clampAutoLevelGainDb === 'function'
                ? Math.round(clampAutoLevelGainDb(gain) * 10) / 10
                : 0;
            saveLayout({ autoLevelGains: autoLevelGains });
        }

        // Isolation could not run. The agent keeps a working capture (without it), the browser's own noise
        // suppression and gain control take over from the next capture on, and the reason goes to the log. The
        // current capture was taken expecting isolation, so it is retaken once now with the fallback processing.
        function markVoiceIsolationFailed(reason, message) {
            var firstFailure = voiceIsolationState !== 'failed';

            voiceIsolationState = 'failed';
            voiceIsolationEngine = '';
            showVoiceIsolationStatus();

            if (!firstFailure) {
                return;
            }

            if (window.console && typeof window.console.warn === 'function') {
                window.console.warn('[soft-phone] voice isolation unavailable (' + reason + '): ' + message);
            }

            reportDiagnostic('warning', 'voice-isolation-unavailable',
                'Voice isolation could not start (' + reason + '): ' + message + ' The browser\'s noise suppression is used instead.',
                localAudioTrackLabel());

            if (reason !== 'unsupported') {
                scheduleVoiceIsolationRecapture('voice isolation unavailable');
            }
        }

        // The audio engine needs a click on the page before it can run. Arms a one-time listener that switches the
        // capture over on the first one.
        function markVoiceIsolationPending() {
            var firstPending = voiceIsolationState !== 'pending';

            voiceIsolationState = 'pending';
            voiceIsolationEngine = '';
            showVoiceIsolationStatus();

            if (firstPending) {
                reportDiagnostic('info', 'voice-isolation-pending',
                    'Voice isolation waits for the first click on the page before it can start; the browser\'s noise suppression is used until then.',
                    localAudioTrackLabel());
            }

            armVoiceIsolationGesture();
        }

        var voiceIsolationGestureArmed = false;

        function armVoiceIsolationGesture() {
            if (voiceIsolationGestureArmed || typeof document === 'undefined') {
                return;
            }

            voiceIsolationGestureArmed = true;

            var onGesture = function () {
                document.removeEventListener('pointerdown', onGesture, true);
                document.removeEventListener('keydown', onGesture, true);
                voiceIsolationGestureArmed = false;

                if (voiceIsolationState !== 'pending' || !voiceIsolationSettings.enabled) {
                    return;
                }

                voiceIsolationState = 'off';

                // Deferred past the click itself, so whatever the click was for runs first.
                window.setTimeout(function () {
                    if (!localAudioStream) {
                        return;
                    }

                    switchLocalAudioTrack('voice isolation ready').catch(function (error) {
                        reportDiagnostic('warning', 'processing-switch-failed',
                            String((error && error.message) || error), localAudioTrackLabel());
                    });
                }, 0);
            };

            document.addEventListener('pointerdown', onGesture, true);
            document.addEventListener('keydown', onGesture, true);
        }

        // Retakes the capture once, after the current switch settles, so a capture taken expecting isolation gets
        // the browser's fallback processing instead.
        function scheduleVoiceIsolationRecapture(reason) {
            window.setTimeout(function () {
                if (!localAudioStream) {
                    return;
                }

                switchLocalAudioTrack(reason).catch(function (error) {
                    reportDiagnostic('warning', 'processing-switch-failed',
                        String((error && error.message) || error), localAudioTrackLabel());
                });
            }, 0);
        }

        // The one-line status under the voice isolation controls.
        function showVoiceIsolationStatus() {
            if (!dom.voiceIsolationStatus) {
                return;
            }

            var text = '';

            if (voiceIsolationSettings.enabled) {
                if (voiceIsolationState === 'pending') {
                    text = strings.voiceIsolationPending ||
                        'Voice isolation starts after your first click on the page.';
                } else if (voiceIsolationState === 'failed') {
                    text = strings.voiceIsolationUnavailable ||
                        'Voice isolation is not available in this browser, so the browser\'s noise suppression is used instead.';
                } else if (voiceIsolationState === 'active') {
                    text = strings.voiceIsolationActive || 'Voice isolation is on.';
                }
            }

            dom.voiceIsolationStatus.textContent = text;
        }

        // Maps a getUserMedia rejection to an actionable error and records the recovery state (item 9). The browser's
        // error name alone is not enough: NotAllowedError is thrown whether the agent blocked the site, dismissed the
        // prompt, or the operating system blocks the browser from every microphone, and each has a different fix. So
        // the facts that tell them apart are gathered first (see soft-phone/microphone-errors.js), the agent is shown
        // the specific reason followed by the browser's own words, and every fact goes to the server log.
        // Resolves to the error to fail with; never retries on its own.
        function categorizeMicError(error) {
            return gatherMicrophoneFacts(error).then(function (facts) {
                var kind = classifyMicrophoneError(facts);
                var guidance = microphoneGuidance(kind);
                var browserError = describeBrowserError(facts);
                var shown = guidance + ' ' + (strings.micBrowserError || 'Browser error:') + ' ' + browserError;

                // A selected input device that has gone away throws OverconstrainedError; drop the stale selection
                // so a retry falls back to the browser default input.
                if (facts.name === 'OverconstrainedError') {
                    selectedInputDeviceId = null;
                    persistDeviceSelection();
                }

                reportDiagnostic('error', MICROPHONE_DIAGNOSTIC_CODES[kind] || 'mic-error',
                    kind + ': ' + browserError, describeMicrophoneFacts(facts));

                setMicPermissionIssue(kind, shown);

                var categorized = new Error(shown);
                categorized.microphoneIssue = kind;

                return categorized;
            });
        }

        var MICROPHONE_DIAGNOSTIC_CODES = {
            'insecure': 'mic-insecure-context',
            'policy': 'mic-policy-blocked',
            'system-denied': 'mic-system-denied',
            'site-denied': 'mic-permission-denied',
            'dismissed': 'mic-prompt-dismissed',
            'not-found': 'mic-not-found',
            'in-use': 'mic-in-use',
            'unknown': 'mic-error'
        };

        function microphoneGuidance(kind) {
            switch (kind) {
                case 'insecure':
                    return strings.micInsecure ||
                        'The microphone only works on a secure (https) address. Open this site over https, then retry.';
                case 'policy':
                    return strings.micPolicyBlocked ||
                        'This page is not allowed to use the microphone: the browser, or the page it is shown inside, blocks it.';
                case 'system-denied':
                    return strings.micSystemDenied ||
                        'Your computer is blocking the browser from using the microphone. On Windows, open Settings > Privacy & security > Microphone and allow microphone access for desktop apps and your browser; on a Mac, allow your browser under System Settings > Privacy & Security > Microphone. Then retry.';
                case 'site-denied':
                    return strings.micPermissionDenied ||
                        'Microphone access is blocked for this site. Click the icon at the left of the address bar, allow the microphone, then retry.';
                case 'dismissed':
                    return strings.micPromptDismissed ||
                        'The browser asked to use the microphone, but the request was dismissed. Click Retry and choose Allow.';
                case 'not-found':
                    return strings.micNotFound ||
                        'No microphone was found. Connect a microphone, then retry.';
                case 'in-use':
                    return strings.micInUse ||
                        'The microphone could not be started. Another application (such as Teams or Zoom) may be using it, or the device stopped responding. Close that application or reconnect the microphone, then retry.';
                default:
                    return strings.micUnknown || 'The microphone could not be started.';
            }
        }

        // What the browser will say about the failure. Every lookup is best effort and bounded: a browser without the
        // Permissions API, or one that never answers, still gets its error classified from what is known.
        function gatherMicrophoneFacts(error) {
            var facts = {
                name: (error && error.name) || '',
                message: (error && error.message) || (error ? String(error) : ''),
                permissionState: null,
                isSecureContext: typeof window.isSecureContext === 'boolean' ? window.isSecureContext : null,
                policyAllowed: readMicrophonePolicy(),
                audioInputCount: null,
                origin: window.location ? window.location.origin : null,
                userAgent: navigator.userAgent || null
            };

            var permission = navigator.permissions && typeof navigator.permissions.query === 'function'
                ? withTimeout(navigator.permissions.query({ name: 'microphone' }).then(function (status) {
                    return status ? status.state : null;
                }), 1000)
                : Promise.resolve(null);

            var inputs = navigator.mediaDevices && typeof navigator.mediaDevices.enumerateDevices === 'function'
                ? withTimeout(navigator.mediaDevices.enumerateDevices().then(function (devices) {
                    return devices.filter(function (device) { return device.kind === 'audioinput'; }).length;
                }), 1000)
                : Promise.resolve(null);

            return Promise.all([permission, inputs]).then(function (results) {
                facts.permissionState = results[0];
                facts.audioInputCount = results[1];

                return facts;
            });
        }

        // Resolves to the promise's value, or to null when it fails or has not answered in time.
        function withTimeout(promise, milliseconds) {
            return new Promise(function (resolve) {
                var timer = window.setTimeout(function () { resolve(null); }, milliseconds);

                promise.then(function (value) {
                    window.clearTimeout(timer);
                    resolve(value);
                }, function () {
                    window.clearTimeout(timer);
                    resolve(null);
                });
            });
        }

        // Whether the page's permissions policy lets it use the microphone at all (false inside an iframe that was not
        // given it), or null when the browser cannot say.
        function readMicrophonePolicy() {
            var policy = document.permissionsPolicy || document.featurePolicy;

            if (!policy || typeof policy.allowsFeature !== 'function') {
                return null;
            }

            try {
                return !!policy.allowsFeature('microphone');
            } catch (e) {
                return null;
            }
        }

        function setMicPermissionIssue(kind, message) {
            // Only a microphone that stays refused until someone changes something (a permission, a setting, a
            // device) holds the phone for the agent's Retry. A busy or failed device is still tried again on its own,
            // backing off, as before; the agent just sees why it is failing meanwhile.
            if (kind !== 'in-use' && kind !== 'unknown') {
                micPermissionState = kind;
            }

            // Show the guidance directly (not through showError, which would double-report the diagnostic) so it
            // appears regardless of which path hit the error: a dial surfaces it through the promise chain, but
            // the idle background registration swallows failures to a debug log.
            if (dom.error) {
                dom.error.textContent = message || microphoneGuidance(kind);
                dom.error.hidden = false;
            }

            render();
        }

        function clearMicPermissionIssue() {
            if (!micPermissionState) {
                return;
            }

            micPermissionState = null;

            if (dom.error && !dom.error.hidden) {
                dom.error.textContent = '';
                dom.error.hidden = true;
            }

            render();
        }

        // Retries microphone capture once after a permission/device failure (item 9). Not a loop: a repeated
        // failure simply re-shows the guidance.
        function retryMicrophone() {
            clearMicPermissionIssue();
            registerBrowserAudioForInbound();
        }

        // ---- Audio device selection (item 5) ----

        // The browser's capture processing (echo cancellation, noise suppression, automatic gain control). Echo
        // cancellation is on by default; the other two are on by default only when voice isolation is off, because
        // the isolation chain replaces the first and the second works against it (see loadDeviceSelection).
        // Persisted with the device selection so an agent who found that one of them made them sound hollow to
        // callers does not have to rediscover it every day. Stored as explicit booleans.
        var processingSettings = { echoCancellation: true, noiseSuppression: false, autoGainControl: false };

        // Microphone boost in decibels (0 = off). When set, the raw capture is routed through a gain stage and a
        // limiter, and the limiter's output is what the call sends. See mic-boost.js for why.
        var micBoostDb = 0;

        // Voice isolation: a speech-enhancement model and a noise gate between the microphone and the call, for an
        // agent on a floor full of other people talking. On by default; see voice-isolation.js. The engine is the
        // model ('gtcrn' or the lighter 'rnnoise'); the strength sets the gate. autoLevel is the automatic voice
        // level that stands in for the browser's gain control, which isolation turns off (see auto-level.js).
        var voiceIsolationSettings = { enabled: true, engine: 'gtcrn', strength: 'medium', autoLevel: true };

        // The gain the automatic voice level had reached, per microphone, so a rebuilt chain -- a settings change,
        // a device switch, a fresh capture for the next call, a reload -- starts where the agent's voice already
        // was instead of climbing from unity through the first words of the call. Persisted with the layout.
        var autoLevelGains = {};

        // What the chain is actually doing, for the readout and the status line: 'off', 'active', 'pending' (the
        // audio engine waits for a click on the page) or 'failed' (it cannot run here). A failure sticks until the
        // agent changes a voice isolation setting, so a broken model is not retried on every device switch.
        var voiceIsolationState = 'off';

        // The model running, which can be the fallback rather than the one chosen.
        var voiceIsolationEngine = '';

        // How long the browser should hold arriving audio before playing it, in seconds (-1 = the browser's own
        // judgement, which is the default). Half of the pause between an agent finishing a sentence and hearing
        // the reply is spent here; see playout-delay.js.
        var playoutDelaySeconds = -1;

        // Which of the provider's signaling edges this agent registers on (empty = follow the tenant setting,
        // and failing that the provider's geo-routing). Unlike every other setting here this one is fixed when
        // the provider client is built, so changing it re-registers. See signaling-region.js.
        var signalingRegion = '';

        // Set when the agent changes the region above: the next time the registration is ensured it is rebuilt
        // rather than reused, through the same path that revokes the credential it replaces.
        var reregisterOnNextEnsure = false;

        // Whether the server took this phone's credential back, which it does when the session ends. Nothing here shows it:
        // the registration looks live and isn't due for renewal, but no call reaches it any more.
        var credentialTakenBack = false;

        // The raw capture from the device -- what the device label, mute/ended state and capture settings are
        // read from -- as distinct from localAudioStream, which is the stream the call SENDS. Without processing
        // the two carry the same track; with voice isolation or a boost, localAudioStream carries the graph's
        // output.
        var sourceAudioStream = null;
        var sendPipeline = null;

        function getSourceAudioTrack() {
            if (!sourceAudioStream || typeof sourceAudioStream.getAudioTracks !== 'function') {
                return null;
            }

            return sourceAudioStream.getAudioTracks()[0] || null;
        }

        // Makes a fresh capture (already routed through its pipeline) the stream the call sends. localAudioStream
        // is a long-lived container that the provider adapter holds a reference to and reads when a call starts,
        // so its identity never changes: tracks are swapped inside it. The previous capture and graph are retired
        // once the new track is in place.
        function commitCapture(stream, pipeline) {
            var previousSource = sourceAudioStream;
            var previousPipeline = sendPipeline;
            var fresh = pipeline.stream.getAudioTracks()[0] || null;

            sourceAudioStream = stream;
            sendPipeline = pipeline;

            if (!localAudioStream) {
                localAudioStream = new MediaStream();
            }

            localAudioStream.getAudioTracks().forEach(function (old) {
                if (old !== fresh) {
                    localAudioStream.removeTrack(old);
                    old.stop();
                }
            });

            if (fresh && localAudioStream.getAudioTracks().indexOf(fresh) === -1) {
                localAudioStream.addTrack(fresh);
            }

            matchMicrophoneToCalls(fresh);

            if (previousPipeline && previousPipeline !== pipeline) {
                previousPipeline.dispose();
            }

            if (previousSource && previousSource !== stream) {
                previousSource.getTracks().forEach(function (track) { track.stop(); });
            }

            return fresh;
        }

        function readProcessingFlag(value, fallback) {
            return typeof value === 'boolean' ? value : fallback;
        }

        function loadDeviceSelection() {
            var layout = loadLayout();
            selectedInputDeviceId = layout.inputDeviceId || null;
            selectedOutputDeviceId = layout.outputDeviceId || null;
            // Voice isolation is on unless the agent turned it off. An agent who has never seen the setting gets
            // it with the browser's noise suppression and gain control off, which is what it is designed to run
            // with -- their stored "on" for those two was only ever the old default.
            var isolationStored = typeof layout.voiceIsolation === 'boolean';
            var isolate = readProcessingFlag(layout.voiceIsolation, true);

            voiceIsolationSettings = {
                enabled: isolate,
                engine: typeof clampVoiceIsolationEngine === 'function' ? clampVoiceIsolationEngine(layout.voiceIsolationEngine) : 'gtcrn',
                strength: typeof clampVoiceIsolationStrength === 'function' ? clampVoiceIsolationStrength(layout.voiceIsolationStrength) : 'medium',
                autoLevel: readProcessingFlag(layout.voiceIsolationAutoLevel, true)
            };
            autoLevelGains = layout.autoLevelGains && typeof layout.autoLevelGains === 'object' ? layout.autoLevelGains : {};
            processingSettings = {
                echoCancellation: readProcessingFlag(layout.echoCancellation, true),
                noiseSuppression: isolationStored ? readProcessingFlag(layout.noiseSuppression, !isolate) : !isolate,
                autoGainControl: isolationStored ? readProcessingFlag(layout.autoGainControl, !isolate) : !isolate
            };
            micBoostDb = clampBoostDb(layout.micBoostDb);
            playoutDelaySeconds = clampPlayoutDelay(
                Object.prototype.hasOwnProperty.call(layout, 'playoutDelaySeconds')
                    ? layout.playoutDelaySeconds
                    : config.playoutDelaySeconds);
            signalingRegion = clampSignalingRegion(layout.signalingRegion);
        }

        function persistDeviceSelection() {
            saveLayout({
                inputDeviceId: selectedInputDeviceId || '',
                outputDeviceId: selectedOutputDeviceId || '',
                echoCancellation: processingSettings.echoCancellation,
                noiseSuppression: processingSettings.noiseSuppression,
                autoGainControl: processingSettings.autoGainControl,
                voiceIsolation: voiceIsolationSettings.enabled,
                voiceIsolationEngine: voiceIsolationSettings.engine,
                voiceIsolationStrength: voiceIsolationSettings.strength,
                voiceIsolationAutoLevel: voiceIsolationSettings.autoLevel,
                micBoostDb: micBoostDb,
                playoutDelaySeconds: playoutDelaySeconds,
                signalingRegion: signalingRegion
            });
        }

        // The signaling-region choice changed. The provider fixes the edge when its client is constructed, so
        // unlike the other audio settings this cannot be applied to what is already running: the registration has
        // to be rebuilt. Doing that under a live call would drop the call, so a call in progress keeps the edge it
        // started on and the agent is told the change waits for it to end -- the same rule the credential renewal
        // already follows. Idle, it re-registers immediately, because an agent who just moved themselves to a
        // nearer edge is trying to fix the call they are about to take.
        function onSignalingRegionChange() {
            signalingRegion = clampSignalingRegion(dom.signalingRegion ? dom.signalingRegion.value : '');
            persistDeviceSelection();

            if (!browserAudioSession) {
                // Nothing registered yet; whatever is stored is read when registration happens.
                return;
            }

            // Hand the rebuild to ensureBrowserAudio rather than tearing down here: it is the path that remembers
            // the credential being replaced and revokes it once the fresh one is registered. Releasing directly
            // would leave the old provider credential live until its own expiry, and there is a cap on how many
            // an agent may hold -- reached, it refuses the login outright.
            reregisterOnNextEnsure = true;

            if (hasLiveMedia()) {
                // The flag stays set, so the rebuild happens the next time the registration is ensured, which is
                // the next call or the next time this agent goes available -- both after this call has ended.
                showError(strings.signalingRegionOnNextCall ||
                    'The connection region will be used the next time you register, once this call ends.');

                return;
            }

            ensureBrowserAudio().catch(function (error) {
                reportDiagnostic('warning', 'signaling-region-register-failed',
                    String((error && error.message) || error), '');
                showError(strings.signalingRegionRegisterFailed ||
                    'The phone could not re-register on the selected connection region.');
            });
        }

        // The playout-delay choice changed. It is applied to the live call at once -- this is the one audio
        // setting whose effect the agent can hear on the call they are already on.
        function onPlayoutDelayChange() {
            playoutDelaySeconds = clampPlayoutDelay(dom.playoutDelay ? dom.playoutDelay.value : -1);
            persistDeviceSelection();

            if (browserAudioSession && typeof browserAudioSession.refreshPlayoutDelay === 'function') {
                browserAudioSession.refreshPlayoutDelay();
            }
        }

        // The boost selector changed: persist and rebuild the capture through the new gain, live if need be.
        function onBoostChange() {
            micBoostDb = clampBoostDb(dom.micBoost ? dom.micBoost.value : 0);
            persistDeviceSelection();

            if (!localAudioStream) {
                return;
            }

            switchLocalAudioTrack('boost changed').catch(function (error) {
                reportDiagnostic('warning', 'processing-switch-failed',
                    String((error && error.message) || error), localAudioTrackLabel());
                showError(strings.processingSwitchFailed ||
                    'The microphone processing change could not be applied on this call.');
            });
        }

        // A voice isolation control changed: persist and rebuild the capture through the new chain, live if need
        // be -- the same A/B as the other processing switches. Turning isolation on turns the browser's noise
        // suppression and gain control off (they fight it: gain control raises the room in every pause), and
        // turning it off gives them back; either can still be changed by hand afterwards.
        function onVoiceIsolationChange(event) {
            var enabled = !!(dom.voiceIsolation && dom.voiceIsolation.checked);
            var toggled = enabled !== voiceIsolationSettings.enabled;

            voiceIsolationSettings = {
                enabled: enabled,
                engine: clampVoiceIsolationEngine(dom.voiceIsolationEngine ? dom.voiceIsolationEngine.value : voiceIsolationSettings.engine),
                strength: clampVoiceIsolationStrength(dom.voiceIsolationStrength ? dom.voiceIsolationStrength.value : voiceIsolationSettings.strength),
                autoLevel: dom.voiceIsolationAutoLevel ? dom.voiceIsolationAutoLevel.checked : voiceIsolationSettings.autoLevel
            };

            if (toggled) {
                processingSettings = {
                    echoCancellation: processingSettings.echoCancellation,
                    noiseSuppression: !enabled,
                    autoGainControl: !enabled
                };
            }

            // Any change is a fresh attempt: a model that failed, or a wait for a click, starts over. The change
            // itself came from a click, so the audio engine may start now.
            voiceIsolationState = 'off';
            voiceIsolationEngine = '';

            persistDeviceSelection();
            syncProcessingControls();
            showVoiceIsolationStatus();

            if (!localAudioStream) {
                return;
            }

            switchLocalAudioTrack(event && event.target === dom.voiceIsolation ? 'voice isolation changed' : 'voice isolation settings changed').catch(function (error) {
                reportDiagnostic('warning', 'processing-switch-failed',
                    String((error && error.message) || error), localAudioTrackLabel());
                showError(strings.processingSwitchFailed ||
                    'The microphone processing change could not be applied on this call.');
            });
        }

        // Reflects the stored processing flags into the settings checkboxes.
        function syncProcessingControls() {
            if (dom.voiceIsolation) {
                dom.voiceIsolation.checked = voiceIsolationSettings.enabled;
            }

            if (dom.voiceIsolationEngine) {
                dom.voiceIsolationEngine.value = voiceIsolationSettings.engine;
                dom.voiceIsolationEngine.disabled = !voiceIsolationSettings.enabled;
            }

            if (dom.voiceIsolationStrength) {
                dom.voiceIsolationStrength.value = voiceIsolationSettings.strength;
                dom.voiceIsolationStrength.disabled = !voiceIsolationSettings.enabled;
            }

            if (dom.voiceIsolationAutoLevel) {
                dom.voiceIsolationAutoLevel.checked = voiceIsolationSettings.autoLevel;
            }

            // The automatic voice level belongs to the isolation chain, so it is offered only while isolation is
            // checked -- the mirror image of the browser's own controls below.
            (dom.voiceIsolationOnlyRows || []).forEach(function (row) {
                row.style.display = voiceIsolationSettings.enabled ? '' : 'none';
            });

            // The browser's noise suppression and gain control are not the agent's to set while voice isolation is
            // checked: off while it runs, and turned on by the phone itself while it waits for a click or cannot run
            // (the status line says which). So they are offered only when isolation is unchecked. Echo cancellation
            // applies either way and stays.
            (dom.browserProcessingRows || []).forEach(function (row) {
                row.style.display = voiceIsolationSettings.enabled ? 'none' : '';
            });

            if (dom.processingEc) {
                dom.processingEc.checked = processingSettings.echoCancellation;
            }

            if (dom.processingNs) {
                dom.processingNs.checked = processingSettings.noiseSuppression;
            }

            if (dom.processingAgc) {
                dom.processingAgc.checked = processingSettings.autoGainControl;
            }

            if (dom.micBoost) {
                dom.micBoost.value = String(micBoostDb);
            }

            if (dom.playoutDelay) {
                dom.playoutDelay.value = String(playoutDelaySeconds);
            }

            if (dom.signalingRegion) {
                dom.signalingRegion.value = signalingRegion;
            }
        }

        // Shows the edge the live registration is actually on. Automatic is the common case and the one worth
        // reporting: it is where the tenant setting, or the provider's own geo-routing, put this agent -- the
        // thing nobody could see before, and the reason a picker exists at all.
        function showSignalingRegion(region, label) {
            if (!dom.signalingRegionStatus) {
                return;
            }

            dom.signalingRegionStatus.textContent = region
                ? (strings.signalingRegionConnected || 'Connected via {0}.').replace('{0}', label)
                : (strings.signalingRegionAutomatic || 'Connected via the region your provider selected.');
        }

        // A processing checkbox changed. Re-capture with the new constraints and swap the track under any live
        // call -- applyConstraints cannot change these on an open capture in Chrome (it is refused or silently
        // ignored), so a fresh capture is the only way, and replaceTrack makes it seamless. This is the A/B an
        // agent needs when a caller says they sound hollow: flip one switch, ask "better?", flip it back.
        function onProcessingChange() {
            processingSettings = {
                echoCancellation: !dom.processingEc || dom.processingEc.checked,
                noiseSuppression: !dom.processingNs || dom.processingNs.checked,
                autoGainControl: !dom.processingAgc || dom.processingAgc.checked
            };
            persistDeviceSelection();

            if (!localAudioStream) {
                return;
            }

            switchLocalAudioTrack('processing changed').catch(function (error) {
                reportDiagnostic('warning', 'processing-switch-failed',
                    String((error && error.message) || error), localAudioTrackLabel());
                showError(strings.processingSwitchFailed ||
                    'The microphone processing change could not be applied on this call.');
            });
        }

        function fillDeviceSelect(select, devices, selectedId, defaultLabel) {
            if (!select) {
                return;
            }

            var html = '<option value="">' + escapeHtml(defaultLabel) + '</option>';

            devices.forEach(function (device, index) {
                var label = device.label || (defaultLabel + ' ' + (index + 1));
                html += '<option value="' + escapeHtml(device.deviceId) + '"' +
                    (device.deviceId === selectedId ? ' selected' : '') + '>' +
                    escapeHtml(label) + '</option>';
            });

            select.innerHTML = html;
            select.value = selectedId || '';
        }

        function outputDeviceSelectionSupported() {
            return !!(dom.remoteAudio && typeof dom.remoteAudio.setSinkId === 'function');
        }

        // Applies the selected output device to the shared remote audio element via setSinkId (feature-detected).
        // An empty id routes back to the system default. The sink sticks on the element across calls, so applying
        // it on selection and after (re)registration is enough.
        function applyOutputDevice() {
            if (!outputDeviceSelectionSupported()) {
                return;
            }

            var sinkId = selectedOutputDeviceId || '';

            // Each call beside the first plays through an element of its own, which only copied the page element's
            // output when it was made; a change, or a fall back to the default, moves those too.
            if (typeof document !== 'undefined') {
                Array.prototype.forEach.call(document.querySelectorAll('audio[data-telephony-remote-audio-call]'), function (element) {
                    if (typeof element.setSinkId === 'function') {
                        Promise.resolve(element.setSinkId(sinkId)).catch(function (error) {
                            reportDiagnostic('warning', 'output-device-failed',
                                'The output device of a call could not be changed: ' + String((error && error.message) || error),
                                sinkId || 'default');
                        });
                    }
                });
            }

            // A failure here used to vanish: the picker moved, the audio stayed where it was, and nothing said
            // so. Now it is reported, and the agent is told the call keeps its current output.
            Promise.resolve(dom.remoteAudio.setSinkId(sinkId)).then(function () {
                reportDiagnostic('info', 'output-device-applied',
                    'Remote audio routed to the selected output device.', selectedOutputDeviceId || 'default');
                checkForVirtualAudioDevices();
            }, function (error) {
                reportDiagnostic('warning', 'output-device-failed',
                    'The selected output device could not be applied: ' + String((error && error.message) || error),
                    selectedOutputDeviceId || 'default');
                showError(strings.outputDeviceFailed ||
                    'The selected speaker could not be applied. The call keeps its current output.');
            });
        }

        // Warns when the microphone or the speaker is a virtual cable, mixer or loopback rather than real hardware.
        // Such a device looks like any other in the lists and breaks a call in a way that looks like the platform's
        // fault: as the microphone it captures the computer's own playback, so the far end hears itself and nobody's
        // voice is sent; as the speaker it plays the call into the cable, so the agent hears nothing. Observed live
        // on an extension call that was silent both ways. The system default is checked too, because that is how a
        // cable is usually reached: set as the Windows default, never picked in the phone.
        function checkForVirtualAudioDevices() {
            if (typeof isVirtualAudioDevice !== 'function' || !navigator.mediaDevices ||
                typeof navigator.mediaDevices.enumerateDevices !== 'function') {
                return;
            }

            var microphone = localAudioTrackLabel();

            navigator.mediaDevices.enumerateDevices().then(function (devices) {
                var speaker = outputDeviceSelectionSupported()
                    ? resolveDeviceLabel(devices, 'audiooutput', selectedOutputDeviceId)
                    : '';

                if (isVirtualAudioDevice(microphone)) {
                    reportDiagnostic('warning', 'virtual-microphone',
                        'The captured microphone is a virtual audio device, not a microphone.', microphone);
                    showError(strings.virtualMicrophone ||
                        'Your microphone is set to a virtual audio device, not a real microphone, so the caller will not hear you and may hear themselves. Choose your headset or microphone in the phone settings.');

                    return;
                }

                if (isVirtualAudioDevice(speaker)) {
                    reportDiagnostic('warning', 'virtual-speaker',
                        'The selected speaker is a virtual audio device, not a speaker.', speaker);
                    showError(strings.virtualSpeaker ||
                        'Your speaker is set to a virtual audio device, so you will not hear the caller. Choose your headset or speakers in the phone settings.');
                }
            }).catch(function () { /* best effort */ });
        }

        // Enumerates audio devices and fills the pickers. Device labels are only exposed once microphone
        // permission has been granted, so the picker is shown only when labels are known and there is a real
        // choice to make.
        function populateDevicePickers() {
            if (!isBrowserAudioEnabled() || !navigator.mediaDevices ||
                typeof navigator.mediaDevices.enumerateDevices !== 'function') {
                return Promise.resolve();
            }

            return navigator.mediaDevices.enumerateDevices().then(function (devices) {
                // Exclude the "default" and "communications" pseudo-devices: they just alias whatever the system
                // default is (which can be a silent virtual cable), so listing them alongside the real devices
                // only adds confusing duplicates. The "Default microphone" option already covers the system
                // default, and the real, unambiguous devices are what an agent needs to pick to fix a bad default.
                function isRealDevice(device) {
                    return device.deviceId !== 'default' && device.deviceId !== 'communications';
                }

                var inputs = devices.filter(function (device) { return device.kind === 'audioinput' && isRealDevice(device); });
                var outputs = devices.filter(function (device) { return device.kind === 'audiooutput' && isRealDevice(device); });
                var sinkSupported = outputDeviceSelectionSupported();

                // The chosen speaker is gone (a headset switched off): the call moves to the default speaker, as the
                // microphone does, rather than playing into a device that is not there.
                if (sinkSupported && shouldFallBackToDefaultSpeaker(outputs, selectedOutputDeviceId)) {
                    var missingDeviceId = selectedOutputDeviceId;

                    selectedOutputDeviceId = null;
                    persistDeviceSelection();
                    applyOutputDevice();
                    reportDiagnostic('warning', 'speaker-fallback',
                        'The selected speaker is not connected; the default speaker is used instead.',
                        'default in place of ' + missingDeviceId);
                }

                fillDeviceSelect(dom.inputDevice, inputs, selectedInputDeviceId, strings.defaultMicrophone || 'Default microphone');

                if (sinkSupported) {
                    fillDeviceSelect(dom.outputDevice, outputs, selectedOutputDeviceId, strings.defaultSpeaker || 'Default speaker');
                }

                if (dom.outputDeviceRow) {
                    dom.outputDeviceRow.hidden = !sinkSupported;
                }
            }).catch(function () { /* best effort */ });
        }

        // Settings overlay (opened from the header gear). It hosts the audio device pickers off the keypad. It is
        // an overlay over the widget body, not a footer tab, so it never adds a tab to the strip.
        function openSettings() {
            settingsOpen = true;
            // Refresh the device lists on open so newly attached devices appear.
            populateDevicePickers();
            render();
        }

        function closeSettings() {
            settingsOpen = false;
            render();
        }

        function toggleSettings() {
            if (settingsOpen) {
                closeSettings();
            } else {
                openSettings();
            }
        }

        function onInputDeviceChange() {
            selectedInputDeviceId = (dom.inputDevice && dom.inputDevice.value) || null;
            persistDeviceSelection();

            // Nothing captured yet: the registration that follows reads the selection when it captures.
            if (!localAudioStream) {
                return;
            }

            // Switch the capture in place, live call or not. Tearing the registration down re-issued the
            // provider credential on every change, and deferring to "the next call" was never actually carried
            // out. Only if the switch fails is the agent told -- with the truth: this call keeps the old device.
            switchLocalAudioTrack('device selected').catch(function (error) {
                reportDiagnostic('warning', 'microphone-switch-failed',
                    String((error && error.message) || error), localAudioTrackLabel());
                showError(strings.microphoneChangeOnNextCall ||
                    'The microphone could not be switched on this call. It will be used on your next call.');
            });
        }

        function onOutputDeviceChange() {
            selectedOutputDeviceId = (dom.outputDevice && dom.outputDevice.value) || null;
            persistDeviceSelection();
            applyOutputDevice();
        }

        function releaseBrowserAudio() {
            browserAudioPromise = null;

            if (browserAudioSession && typeof browserAudioSession.dispose === 'function') {
                Promise.resolve(browserAudioSession.dispose()).catch(function () { });
            }

            browserAudioSession = null;
            // Gone with the registration it was on: the next one is on a credential of its own.
            credentialTakenBack = false;
            stopLocalAudioStream();

            if (dom.remoteAudio) {
                dom.remoteAudio.srcObject = null;
            }
        }

        function setRemoteAudioStream(stream) {
            if (!dom.remoteAudio) {
                return;
            }

            dom.remoteAudio.srcObject = stream || null;

            if (stream && typeof dom.remoteAudio.play === 'function') {
                Promise.resolve(dom.remoteAudio.play()).catch(function () { });
            }
        }

        // The registration config advertises when the provider's browser credential expires. This is a
        // generic part of the SoftPhoneRegistrationConfig contract that each provider fills with its own
        // lifetime, so the renewal below is provider-agnostic: it honors whatever expiry the active provider
        // advertises and does nothing for a provider that advertises no real expiry.
        var BROWSER_AUDIO_HEARTBEAT_MS = 60 * 1000;
        var BROWSER_AUDIO_RENEW_THRESHOLD_MS = 10 * 60 * 1000;
        // A credential whose advertised expiry predates this is treated as carrying no real expiry (an unset
        // or default timestamp) rather than being renewed on every heartbeat.
        var BROWSER_AUDIO_MIN_PLAUSIBLE_EXPIRY_MS = Date.UTC(2000, 0, 1);
        // How close to expiry an ongoing call must be before the agent is warned it may not survive (item 8).
        // The renewal is deferred during a live call because re-registering would drop media, so a call longer
        // than the credential lifetime can lose its registration at expiry; the warning lets the agent redial
        // proactively. It is well inside the renewal threshold so it only fires when renewal has actually been
        // deferred by an in-progress call.
        var BROWSER_AUDIO_EXPIRY_WARNING_MS = 3 * 60 * 1000;
        var credentialExpiryWarned = false;

        function browserAudioExpiryMs(session) {
            var providerConfig = session && session.providerConfig;
            var credential = providerConfig && providerConfig.credential;
            var parsed = credential && credential.expiresAtUtc ? Date.parse(credential.expiresAtUtc) : NaN;

            return isFinite(parsed) ? parsed : null;
        }

        function isBrowserAudioExpiring(session) {
            var expiry = browserAudioExpiryMs(session);

            // No expiry, or an implausible/unset one: the provider does not expire this credential, so it is
            // never renewed.
            if (expiry === null || expiry < BROWSER_AUDIO_MIN_PLAUSIBLE_EXPIRY_MS) {
                return false;
            }

            return (expiry - Date.now()) <= BROWSER_AUDIO_RENEW_THRESHOLD_MS;
        }

        // The provider credential id the session registered with, carried on the registration config so a
        // renewal can revoke the exact credential it supersedes.
        function browserAudioCredentialId(session) {
            var providerConfig = session && session.providerConfig;
            var sessionConfig = providerConfig && providerConfig.session;

            return sessionConfig && sessionConfig.interactionId ? sessionConfig.interactionId : null;
        }

        // Ask the server to tear down a credential this soft phone just superseded during a renewal, so renewed
        // sessions do not leave their predecessor credentials live until natural expiry. Best-effort: a failure
        // only means the old credential lingers until it expires or the per-user cap trims it.
        function revokeSupersededCredential(credentialId) {
            if (!connection || !credentialId) {
                return;
            }

            connection.invoke('RevokeSupersededCredential', credentialId).catch(function () { });
        }

        // Tell the server which credential this client is registered on. Several credentials can be live for
        // one user at once -- a renewal mints a fresh one before its predecessor expires, and a registration
        // that never completes leaves its credential live but unusable -- and only the registered one can
        // receive a call. Without this the server delivers to the newest-issued credential, which Telnyx
        // refuses with SIP 486 when no client is registered on it, so the agent's leg never rings.
        function reportCredentialRegistered(credentialId) {
            if (!connection || !credentialId) {
                return;
            }

            connection.invoke('ReportCredentialRegistered', credentialId).catch(function () { });
        }

        // Tell the server what this client can do on the credential it registered on, so it only rings this browser
        // in ways it understands. A client that reports nothing is rung the way it always was.
        function reportClientCapabilities(credentialId, capabilities) {
            if (!connection || !credentialId || !Array.isArray(capabilities) || !capabilities.length) {
                return;
            }

            connection.invoke('ReportCredentialCapabilities', credentialId, capabilities).catch(function () { });
        }

        function ensureBrowserAudio() {
            if (!isBrowserAudioEnabled()) {
                return Promise.resolve(null);
            }

            var supersededCredentialId = null;

            if (browserAudioSession) {
                // Self-heal on every entry point (placing or answering a call, or becoming available): when
                // the credential is at or near expiry, or the captured microphone has died since it was
                // acquired, re-establish first. Only do so while idle -- re-establishing tears down the
                // provider media client and would drop a live call, so during an active call the current
                // session is kept and the heartbeat renews once it ends.
                //
                // The microphone half matters as much as the credential: a session whose capture has ended is
                // still a perfectly valid session, and reusing it puts the agent on a call nobody can hear
                // them on.
                // The third reason is the agent choosing a different signaling region: the provider fixes the edge
                // when its client is constructed, so a live session cannot be moved -- it has to be rebuilt.
                //
                // A dead capture alone is replaced under the same registration (see soft-phone/registration.js): live,
                // re-registering for it issued a new credential on every drop of a Bluetooth headset, and a supervisor's
                // monitor leg -- no call of the phone's own -- was hung up by one.
                var heal = planRegistrationSelfHeal({
                    expiring: isBrowserAudioExpiring(browserAudioSession),
                    captureDead: isLocalAudioTrackDead(),
                    reregisterRequested: reregisterOnNextEnsure || credentialTakenBack,
                    liveMedia: hasLiveMedia()
                });

                if (heal === 'replace-capture') {
                    var healing = browserAudioSession;

                    return switchLocalAudioTrack('ended').catch(function () { }).then(function () {
                        return healing;
                    });
                }

                if (heal === 'reregister') {
                    // Remember the credential being replaced so it can be revoked once the fresh one is live.
                    supersededCredentialId = browserAudioCredentialId(browserAudioSession);
                    reregisterOnNextEnsure = false;
                    credentialTakenBack = false;
                    releaseBrowserAudio();
                } else {
                    return Promise.resolve(browserAudioSession);
                }
            }

            if (browserAudioPromise) {
                return browserAudioPromise;
            }

            var adapter = mediaAdapters[config.browserMediaAdapterName];

            if (typeof adapter !== 'function') {
                return Promise.reject(new Error(strings.browserAudioUnavailable || 'The configured browser audio adapter is unavailable.'));
            }

            if (!navigator.mediaDevices || typeof navigator.mediaDevices.getUserMedia !== 'function') {
                return Promise.reject(new Error(strings.microphoneUnavailable || 'The microphone is unavailable.'));
            }

            // What the attempt is waiting for, for the log when it stalls; and whether it was given up on, so a stalled
            // step that wakes up does not reach into the next attempt's microphone or registration.
            var stage = 'credential';
            var abandoned = false;
            var startedAt = Date.now();

            reportDiagnostic('info', 'registration-started', 'The phone started registering with the provider.', '');

            var attempt = connection.invoke('GetCredentials').then(function (credentials) {
                if (!credentials ||
                    normalizeAudioMode(credentials.audioMode) !== AUDIO_MODES.Browser ||
                    credentials.browserMediaAdapterName !== config.browserMediaAdapterName) {
                    throw new Error(strings.browserAudioUnavailable || 'The configured browser audio adapter is unavailable.');
                }

                if (abandoned) {
                    throw new Error('The registration was given up on.');
                }

                stage = 'microphone';
                captureInFlight = true;

                return captureMicrophone().then(function (stream) {
                    captureInFlight = false;

                    // The capture becomes the send stream through voice isolation and the boost (each a no-op when
                    // off). Built here, before the abandoned check below, so a late attempt releases it too.
                    return buildSendPipeline(stream).then(function (pipeline) {
                        return { stream: stream, pipeline: pipeline };
                    });
                }, function (mediaError) {
                    captureInFlight = false;

                    // Turn a permission/device rejection into an actionable, categorized error (item 9), once the
                    // facts that name its cause have been gathered.
                    return categorizeMicError(mediaError).then(function (categorized) {
                        throw categorized;
                    });
                }).then(function (capture) {
                    var stream = capture.stream;

                    if (abandoned) {
                        capture.pipeline.dispose();
                        stream.getTracks().forEach(function (track) {
                            track.stop();
                        });

                        // The microphone answered after the attempt was given up on (a permission prompt answered, a
                        // device that woke up): register now rather than at the next retry.
                        reportDiagnostic('info', 'microphone-answered-late',
                            'The microphone answered after the registration waiting for it was given up on; the phone registers again now.', '');
                        window.setTimeout(registerIfUnregistered, 0);

                        throw new Error('The registration was given up on.');
                    }

                    stage = 'provider login';

                    commitCapture(stream, capture.pipeline);
                    // This capture has to survive until the registration is replaced, so watch it for the
                    // device dying underneath it rather than discovering it on the next call.
                    watchLocalAudioTrack();
                    // Capture succeeded: clear any prior mic-permission guidance and refresh the device pickers
                    // (labels are only available now that permission has been granted).
                    clearMicPermissionIssue();
                    populateDevicePickers();
                    applyOutputDevice();
                    checkForVirtualAudioDevices();

                    return Promise.resolve(adapter({
                        credentials: credentials,
                        // The send stream, not the raw capture: through the boost when one is set, and a stable
                        // container whose track is swapped on device or processing changes.
                        localStream: localAudioStream,
                        remoteAudioElement: dom.remoteAudio,
                        setRemoteStream: setRemoteAudioStream,
                        showError: showError,
                        strings: strings,
                        // Lets a client-originated provider (Telnyx) decide, per inbound leg, whether to answer
                        // automatically (the agent's own bridged leg) or ring an Answer/Decline prompt (a direct
                        // extension call from a colleague).
                        shouldAutoAnswerInbound: consumeInboundAutoAnswer,
                        // The leg rung for an offer still ringing on screen: held until the agent accepts or
                        // declines, never rung as a call of its own.
                        claimOfferLeg: claimOfferLeg,
                        onOfferLegEnded: handleOfferLegEnded,
                        // A supervisor's monitor leg: answered by itself only when this phone asked for it.
                        claimMonitorLeg: claimMonitorLeg,
                        onMonitorLegState: handleMonitorLegState,
                        reportDiagnostic: reportDiagnostic,
                        onInboundRing: handleBrowserInboundRing,
                        onInboundRingCanceled: clearBrowserInboundRing,
                        // Media-quality telemetry (item 2): the adapter samples the live peer connection and
                        // reports periodic/final summaries and a poor-connection signal back through these.
                        reportCallQuality: reportCallQuality,
                        onConnectionQuality: setConnectionQualityPoor,
                        // Degraded-state UX (item 6): the adapter reports when its signaling socket drops and is
                        // reconnecting so the status line can show "Reconnecting..." for a media outage too.
                        onSignalingDegraded: setMediaReconnecting,
                        // Diagnostics: provider SDK warnings (e.g. "Low local microphone audio detected") are
                        // collected for the Diagnostics tab and forwarded to server telemetry.
                        onProviderWarning: addProviderWarning,
                        // The SDK no longer had a call the phone placed, and never said it ended; the adapter ended it.
                        onCallVanished: function (callId) {
                            reportDiagnostic('info', 'browser-call-vanished',
                                'The provider SDK no longer had a call the phone placed; the phone ended it.', callId);
                        },
                        // The capture went silent mid-call: the microphone is live as far as the browser is
                        // concerned but is delivering nothing, so the caller cannot hear the agent.
                        onCaptureSilent: handleSilentCapture,
                        // A provider call ended: a credential renewal held off while it was up runs now, if nothing
                        // else is up, rather than on the next heartbeat, by when the next leg has usually arrived.
                        onProviderCallEnded: renewBrowserAudioIfNeeded,
                        // A leg of a platform call was answered: the microphone follows the calls again, so the agent
                        // is heard from their first word rather than from the server's report of the join.
                        onPlatformLegAnswered: function () {
                            if (localAudioStream) {
                                localAudioStream.getAudioTracks().forEach(matchMicrophoneToCalls);
                            }

                            // Its call's report is on its way; should it never land, the list read finds the call.
                            scheduleActiveCallsRefresh();
                        },
                        // Nothing is leaving a connected call: the caller cannot hear the agent. See send-audio.js.
                        reviveCapture: reviveSendCapture,
                        isOutboundSuppressed: isOutboundAudioSuppressed,
                        onOutboundAudioStalled: handleOutboundAudioStalled,
                        onOutboundAudioResumed: handleOutboundAudioResumed,
                        // The capture format, read at sample time rather than at registration: a Bluetooth
                        // headset changes it when the call takes its microphone, so reading it once up front
                        // would record the format the call is not using.
                        readCaptureSettings: localCaptureSettings,
                        captureDeviceLabel: localAudioTrackLabel,
                        captureChainLabel: captureChainLabel,
                        // The raw microphone's peak level since the last read when voice isolation meters it, so
                        // the dead-microphone check is not fooled by the gate closing while the agent listens.
                        readRawCapturePeak: function () {
                            return sendPipeline && typeof sendPipeline.readSourcePeak === 'function'
                                ? sendPipeline.readSourcePeak()
                                : -1;
                        },
                        // The automatic voice level's current gain, for the call quality report.
                        readAutoLevelGainDb: currentAutoLevelGainDb,
                        readPlayoutDelay: function () { return playoutDelaySeconds; },
                        // This agent's signaling-edge choice. The adapter resolves it against the tenant setting
                        // it receives in the registration config.
                        readSignalingRegion: function () { return signalingRegion; },
                        // Which edge the registration actually landed on, once resolved.
                        onSignalingRegion: function (region, label) {
                            showSignalingRegion(region, label);
                            // Sent as the provider client is built, before it has logged in: registration-completed
                            // is what says the phone is reachable.
                            reportDiagnostic('info', 'signaling-region',
                                region ? 'Registering on the ' + label + ' signaling edge.'
                                    : 'Registering on the signaling edge chosen by the provider.', '');
                        },
                        onPlayoutDelayUnsupported: function () {
                            reportDiagnostic('info', 'playout-delay-unsupported',
                                'This browser does not support a playout delay hint; the call keeps its own buffering.', '');
                        },
                        // The negotiated SDP at connect, forwarded as a diagnostic so the codecs each side offered
                        // are on the server for the call, next to the webhook and command log for its legs.
                        onNegotiated: function (text) {
                            if (window.console && typeof window.console.info === 'function') {
                                window.console.info('[soft-phone] negotiated ' + text);
                            }

                            reportDiagnostic('info', 'sdp-negotiated', text, localAudioTrackLabel());
                        }
                    }));
                });
            });

            browserAudioPromise = guardRegistration(attempt, REGISTRATION_TIMEOUT_MS, function () {
                return stage;
            }, function (late) {
                // A stalled attempt that finished after it was given up on holds a provider client nobody else knows
                // of; left up, it would compete with the registration that replaced it.
                if (late && typeof late.dispose === 'function') {
                    Promise.resolve(late.dispose()).catch(function () { });
                }

                reportDiagnostic('warning', 'registration-late',
                    'A registration that had been given up on finished late; it was let go.', stage);
            }).then(function (session) {
                browserAudioSession = session || {};
                // A fresh credential is live: reset the one-time expiry warning so a subsequent long call warns
                // again against the new expiry (item 8).
                credentialExpiryWarned = false;

                // Registration completed on this credential, so it is the one the platform must deliver to.
                reportCredentialRegistered(browserAudioCredentialId(browserAudioSession));
                reportClientCapabilities(browserAudioCredentialId(browserAudioSession), browserAudioSession.clientCapabilities);
                reportDiagnostic('info', 'registration-completed',
                    'The phone registered with the provider in ' + (Date.now() - startedAt) + ' ms' +
                    (registrationFailures ? ', after ' + registrationFailures + ' failed attempt(s)' : '') + '.',
                    browserAudioCredentialId(browserAudioSession) || '');
                registrationFailures = 0;
                lastRegistrationFailure = '';

                // A renewal replaced a still-live credential; revoke that predecessor now that the fresh
                // session is registered (unless, defensively, the server handed back the same credential id).
                if (supersededCredentialId &&
                    supersededCredentialId !== browserAudioCredentialId(browserAudioSession)) {
                    revokeSupersededCredential(supersededCredentialId);
                }

                return browserAudioSession;
            }).catch(function (error) {
                abandoned = true;
                releaseBrowserAudio();

                // Until now a failed or stalled registration left no trace but the browser console: the server only saw
                // a phone that asked for a credential and went quiet, and the platform went on ringing the one it had
                // registered before. Said, and tried again shortly rather than at the next heartbeat.
                // A blocked or missing microphone fails every attempt the same way: the agent's Retry is the way back. A
                // microphone request still open is waited on (see soft-phone/registration.js); anything else is tried
                // again, backing off.
                registrationFailures += 1;

                var retrying = !micPermissionState;
                var failure = (error && error.message) || String(error);
                var retryDelay = registrationRetryDelay(registrationFailures);

                if (shouldReportRegistrationFailure(registrationFailures, failure, lastRegistrationFailure)) {
                    reportDiagnostic('warning', error && error.registrationTimedOut ? 'registration-timeout' : 'registration-failed',
                        failure + ' Attempt ' + registrationFailures + ' in a row; ' +
                        (!retrying
                            ? 'it is tried again once the agent clicks Retry.'
                            : captureInFlight
                                ? 'it registers once the microphone answers.'
                                : 'it is tried again in ' + Math.round(retryDelay / 1000) + ' seconds.'), stage);
                }

                lastRegistrationFailure = failure;

                // Nothing else tells the agent their phone cannot take calls: a microphone that does not answer is
                // usually a permission prompt waiting for them, or another app holding the device.
                if (error && error.registrationTimedOut && error.stage === 'microphone') {
                    showError(strings.microphoneNotResponding ||
                        'Your microphone is not responding, so this phone cannot take calls. Allow microphone access if the browser asks, or close other apps using the microphone.');
                }

                if (retrying) {
                    scheduleRegistrationRetry(retryDelay);
                }

                throw error;
            }).finally(function () {
                browserAudioPromise = null;
            });

            return browserAudioPromise;
        }

        // One retry at a time, soon after a registration failed or stalled. registerIfUnregistered decides whether it is
        // still needed (a blocked microphone, a hub that is down or a registration that has since succeeded skip it).
        var registrationRetryTimer = null;

        // Consecutive failed or stalled registrations, and the last failure said, for backing off and for keeping a phone
        // that cannot register from writing the same warning every half minute.
        var registrationFailures = 0;
        var lastRegistrationFailure = '';

        // Whether a microphone request a registration made is still open.
        var captureInFlight = false;

        function scheduleRegistrationRetry(delayMs) {
            if (registrationRetryTimer || pageUnloading) {
                return;
            }

            registrationRetryTimer = window.setTimeout(function () {
                registrationRetryTimer = null;
                registerIfUnregistered();
            }, typeof delayMs === 'number' && delayMs > 0 ? delayMs : REGISTRATION_RETRY_MS);
        }

        function renewBrowserAudioIfNeeded() {
            if (!isBrowserAudioEnabled()) {
                return;
            }

            // Nothing registered at all is the worst case of an expiring credential: register again.
            if (!browserAudioSession) {
                registerIfUnregistered();

                return;
            }

            // Nothing to do until the credential is near expiry, or was taken back.
            if (!credentialTakenBack && !isBrowserAudioExpiring(browserAudioSession)) {
                credentialExpiryWarned = false;

                return;
            }

            // Never renew mid-call or mid-monitoring (re-establishing would drop the active media session); the renewal
            // is retried on the next heartbeat once the line clears. If the credential is very close to expiring, warn
            // the agent once that a very long call may drop so they can redial proactively (item 8).
            if (hasLiveMedia()) {
                maybeWarnCredentialExpiry();

                return;
            }

            // ensureBrowserAudio re-establishes with a freshly issued credential (its self-heal releases the
            // expiring session first). Failures are kept quiet here because this runs in the background; a
            // genuine problem surfaces the next time the agent places or answers a call.
            ensureBrowserAudio().catch(function (error) {
                if (window.console && console.debug) {
                    console.debug('[soft-phone] Browser audio credential renewal failed.', error);
                }
            });
        }

        // Warns the agent, once per credential, when an in-progress call is within the warning window of the
        // credential expiry. The soft phone cannot renew mid-call without dropping media, so the honest
        // mitigation is to tell the agent a very long call may drop and let them redial. The flag resets when a
        // fresh credential is established (ensureBrowserAudio) or the credential is no longer expiring.
        function maybeWarnCredentialExpiry() {
            if (credentialExpiryWarned) {
                return;
            }

            var expiry = browserAudioExpiryMs(browserAudioSession);

            if (expiry === null || (expiry - Date.now()) > BROWSER_AUDIO_EXPIRY_WARNING_MS) {
                return;
            }

            credentialExpiryWarned = true;
            reportDiagnostic('warning', 'credential-expiry-approaching',
                'Active call approaching browser credential expiry', null);
            showError(strings.callCredentialExpiring ||
                'This call is nearing its session limit. If it drops, redial to reconnect.');
        }

        function startBrowserAudioHeartbeat() {
            if (browserAudioHeartbeatTimer || !isBrowserAudioEnabled()) {
                return;
            }

            browserAudioHeartbeatTimer = window.setInterval(renewBrowserAudioIfNeeded, BROWSER_AUDIO_HEARTBEAT_MS);
        }

        function stopBrowserAudioHeartbeat() {
            if (browserAudioHeartbeatTimer) {
                window.clearInterval(browserAudioHeartbeatTimer);
                browserAudioHeartbeatTimer = null;
            }
        }

        // Register the browser with the provider as soon as the soft phone connects -- not lazily on the first
        // dial -- and keep it registered, so an idle agent can still RECEIVE inbound extension/queue calls.
        // Without this the browser only registers for the duration of a call it places (and disconnects right
        // after), so a colleague dialing an idle agent's extension reaches an unregistered endpoint and the
        // call is cleared before it can ring.
        function registerBrowserAudioForInbound() {
            if (!isBrowserAudioEnabled()) {
                return;
            }

            ensureBrowserAudio().catch(function (error) {
                if (window.console && console.debug) {
                    console.debug('[soft-phone] Could not pre-register browser audio for inbound calls.', error);
                }
            });
        }

        // Registers a phone that holds no registration -- an offer is ringing, or the heartbeat found it lapsed (a
        // failed registration, a torn-down provider client) -- so the platform has a live endpoint to ring before
        // the agent clicks anything. See soft-phone/registration.js.
        function registerIfUnregistered() {
            if (typeof shouldStartRegistration !== 'function' || !shouldStartRegistration({
                browserAudioEnabled: isBrowserAudioEnabled(),
                registered: !!browserAudioSession,
                registering: !!browserAudioPromise,
                microphoneBlocked: !!micPermissionState,
                captureInFlight: captureInFlight,
                hubConnected: !!connection && connection.state === 'Connected'
            })) {
                return;
            }

            registerBrowserAudioForInbound();
        }

        // shownBefore: the calls the phone showed before the report was applied, by call id. Omitted, the calls it
        // shows now stand in for them, which is right for any report that did not just take a call off the screen.
        function notifyBrowserAudio(call, shownBefore) {
            // Browser-originated calls drive their own SIP session directly; the passive-answer bridging here
            // must not touch them (it would toggle the mic or terminate the live session).
            if (call && call.browserOriginated) {
                return;
            }

            if (!browserAudioSession || !localAudioStream) {
                return;
            }

            var before = shownBefore || activeCalls;

            // The media first: the report ties a leg to its call there, and the microphone then reads that.
            if (typeof browserAudioSession.handleCallState === 'function') {
                Promise.resolve(browserAudioSession.handleCallState(call || null, {
                    wasShown: function (callId) { return !!(callId && before[callId]); },
                    isShown: function (callId) { return !!(callId && activeCalls[callId]); }
                })).catch(function (error) {
                    showError(error && error.message ? error.message : String(error));
                });
            }

            var microphoneEnabled = microphoneEnabledAfter(call);

            localAudioStream.getAudioTracks().forEach(function (track) {
                track.enabled = microphoneEnabled;
            });
        }

        // A snapshot of the calls the phone shows, to hand notifyBrowserAudio once a report has changed them.
        function shownCallsSnapshot() {
            var snapshot = {};

            Object.keys(activeCalls).forEach(function (callId) {
                snapshot[callId] = activeCalls[callId];
            });

            return snapshot;
        }

        // Whether the shared microphone should be live after a report about `call`. The microphone is shared by every
        // call the phone holds -- a call placed from the keypad, and each of the platform's calls on a leg of its own --
        // so a report about one call decides it only while that call is the one the agent is talking on (see
        // soft-phone/keypad-dial.js).
        function microphoneEnabledAfter(call) {
            // A supervisor talking on a monitor leg (coaching, joining, or on a call they took over) is heard on the same
            // microphone; a monitor leg is no call of the phone's own, so the calls alone would keep it off.
            if (anyMonitorLegTalks(monitorLegs)) {
                return true;
            }

            var others = getActiveCalls().filter(function (active) {
                return active && (!call || active.callId !== call.callId);
            }).map(function (active) {
                return {
                    callId: active.callId,
                    state: normalizeState(active.state),
                    isMuted: !!active.isMuted,
                    isOnHold: !!active.isOnHold,
                    browserOriginated: !!active.browserOriginated
                };
            });
            var reported = call ? { callId: call.callId, state: normalizeState(call.state), isMuted: !!call.isMuted, isOnHold: !!call.isOnHold } : null;
            var enabled = sharedMicrophoneEnabled(
                reported,
                others,
                function (entry) { return isAgentHeld(agentHolds, entry.callId); });

            // A leg the phone answered whose call the server has not reported yet is a call the agent is on -- a dialer
            // leg joined to its customer, whose report comes a moment after the join -- so it is heard. Regression: the
            // microphone stayed off from the last call until that report arrived, and the agent's "hello" never
            // reached the customer, who heard silence and hung up. A connected call reported muted still mutes it.
            if (!enabled && !(reported && reported.state === 'Connected') &&
                !!browserAudioSession && typeof browserAudioSession.holdsUnreportedLiveLeg === 'function' &&
                browserAudioSession.holdsUnreportedLiveLeg()) {
                return true;
            }

            return enabled;
        }

        // A capture that replaces the send track mid-call starts enabled; left so, a new or revived microphone turned
        // the agent's voice back on under a mute. It takes the state the calls give it instead.
        function matchMicrophoneToCalls(track) {
            if (track && hasLiveMedia()) {
                track.enabled = microphoneEnabledAfter(currentCall);
            }
        }

        function invokeWithBrowserAudio(method, payload) {
            return ensureBrowserAudio().then(function () {
                return invoke(method, payload);
            }).catch(function (error) {
                showError(error && error.message ? error.message : String(error));

                return null;
            });
        }

        // Places an outbound call. When the active provider delivers audio to this browser and expects the
        // browser to originate its own calls (Telnyx), the call is dialed directly from the registered SIP
        // client; otherwise the server places it over the hub as before.
        function placeCall(number, isExtension) {
            // Show "Connecting" immediately so the placed call is visible during the round trip, rather than
            // leaving the status on "Ready" until the browser audio session and the server catch up. The real
            // call state (browser-originated below, or the server's first CallStateChanged) takes over as soon
            // as it arrives, and a failure clears it right away.
            beginPendingDial(number);
            // The number to add has been dialed: the phone is back to its calls.
            addingCall = null;
            keypadOpen = false;
            render();

            // A hub command that fails resolves with { succeeded: false } rather than rejecting, so the
            // optimistic "Connecting" state must be cleared here too -- otherwise the status line stays
            // stranded on "Connecting" after an error (for example an unavailable extension) until the safety
            // timer eventually fires.
            function settleDial(result) {
                if (!result || result.succeeded === false) {
                    clearPendingDial();
                    render();
                }

                return result;
            }

            function failDial(error) {
                clearPendingDial();
                render();
                showError(error && error.message ? error.message : String(error));

                return null;
            }

            // Internal extension calls are resolved and bridged server-side, but the caller's own browser must
            // be registered first: the provider rings this browser and then bridges it to the target. Ensure
            // (and renew, if the credential has lapsed) the browser audio session before asking the hub to place
            // the call, so a stale caller credential self-heals instead of failing with "you must be signed in".
            // In a non-browser audio mode ensureBrowserAudio resolves to null and the hub places the call as
            // before.
            if (isExtension) {
                // The provider rings this browser's own leg first and then bridges it to the target; that inbound
                // leg is expected, so arm the media adapter to answer it automatically rather than ring for it.
                armAutoAnswer(inboundAutoAnswer, EXTENSION_CALL_KEY, Date.now());

                // A refused extension call rings nothing back: the arm goes, or it answers the next caller instead.
                return ensureBrowserAudio().then(function () {
                    return invoke('DialExtension', { extension: number });
                }).then(function (result) {
                    if (!result || result.succeeded === false) {
                        disarmAutoAnswer(inboundAutoAnswer, EXTENSION_CALL_KEY);
                    }

                    return settleDial(result);
                }).catch(function (error) {
                    disarmAutoAnswer(inboundAutoAnswer, EXTENSION_CALL_KEY);

                    return failDial(error);
                });
            }

            // A provider that connects keypad dials itself rings this browser's own leg for the number, exactly as an
            // extension call does, so the call is one the platform can transfer and merge; the phone answers that leg
            // without ringing. When the provider says it cannot -- and only then, because nothing was dialed -- the
            // phone dials the number itself (see soft-phone/keypad-dial.js).
            function placeBridgedCall(session) {
                armAutoAnswer(inboundAutoAnswer, EXTENSION_CALL_KEY, Date.now());

                return invoke('Dial', bridgedDialRequest(number, browserAudioCredentialId(session))).then(function (result) {
                    if (shouldDialFromBrowser(result, session)) {
                        disarmAutoAnswer(inboundAutoAnswer, EXTENSION_CALL_KEY);
                        showError(null);
                        reportDiagnostic('warning', 'bridged-dial-unavailable',
                            'The provider could not connect a keypad dial through this phone; it was dialed from the browser.', '');
                        originateBrowserCall(session, number);

                        return null;
                    }

                    if (!result || result.succeeded === false) {
                        disarmAutoAnswer(inboundAutoAnswer, EXTENSION_CALL_KEY);
                    }

                    return settleDial(result);
                });
            }

            return ensureBrowserAudio().then(function (session) {
                var route = planKeypadDial({
                    bridgedDial: has(CAPABILITIES.BridgedDial),
                    session: session,
                    credentialId: browserAudioCredentialId(session)
                });

                if (route === 'bridge') {
                    return placeBridgedCall(session);
                }

                if (route === 'browser') {
                    originateBrowserCall(session, number);

                    return null;
                }

                return invoke('Dial', { to: number, isExtension: isExtension }).then(settleDial);
            }).catch(failDial);
        }

        function originateBrowserCall(session, number) {
            var callId = 'browser-' + Date.now();
            var call = {
                callId: callId,
                state: 'Connecting',
                direction: 'Outbound',
                to: number,
                from: session.outboundCallerId || '',
                startedUtc: new Date().toISOString(),
                isMuted: false,
                isOnHold: false,
                browserOriginated: true,
                metadata: {}
            };

            upsertActiveCall(call, true);
            render();

            var controller = session.originate(number, session.outboundCallerId, function (stateName) {
                var existing = activeCalls[callId];

                if (!existing) {
                    return;
                }

                if (stateName === 'Connected') {
                    existing.everConnected = true;
                    journalCallConnected(browserCallStorage, callId);
                }

                // Preserve a local hold state (the SIP session has no distinct hold signal to the UI).
                if (!(stateName === 'Connected' && existing.isOnHold)) {
                    existing.state = stateName;
                }

                if (stateName === 'Disconnected') {
                    reportBrowserCallEnded(callId, existing.everConnected);
                    removeActiveCall(callId);
                    delete browserCallControllers[callId];
                    // The call ended; if the credential is at/near expiry (a call longer than its lifetime
                    // deferred renewal), renew now rather than waiting for the next heartbeat tick (item 8).
                    renewBrowserAudioIfNeeded();
                } else {
                    upsertActiveCall(existing, false);
                }

                render();
            });

            if (controller) {
                browserCallControllers[callId] = controller;

                // A browser-originated call is placed directly through the provider SDK and never passes through
                // a server "Dial" action, so report it to the hub to record call history -- otherwise it would be
                // missing from the Recent tab. Best-effort: history is not essential to the call itself. The call is
                // journaled until the server has its end, so neither a reload nor a hub outage can lose that end.
                journalCallStarted(browserCallStorage, callId);

                if (connection) {
                    connection.invoke('RecordBrowserCall', callId, call.to, call.from).catch(function () { });
                }

                // Checked from here on, and reported still up, until it ends.
                watchBrowserCalls();
            } else {
                clearPendingDial();
                removeActiveCall(callId);
                render();
            }
        }

        function currentBrowserController() {
            return currentCall && currentCall.browserOriginated
                ? browserCallControllers[currentCall.callId] || null
                : null;
        }

        // Tell the server a browser-originated call ended, so its history interaction is settled to a final
        // outcome instead of lingering "in progress" (which would keep it out of completed history and let the
        // reconciler delete it as an orphan). Each call's end is reported once; it stays in the journal until the
        // server confirms it, so an end the hub could not take is sent again on the next connect.
        function reportBrowserCallEnded(callId, connected) {
            if (!callId || reportedBrowserCallEnds[callId]) {
                return;
            }

            reportedBrowserCallEnds[callId] = true;
            journalCallEnded(browserCallStorage, callId, connected);
            sendBrowserCallEnded(callId, connected);
        }

        function sendBrowserCallEnded(callId, connected) {
            if (!connection || !callId) {
                return;
            }

            connection.invoke('RecordBrowserCallEnded', callId, !!connected).then(function () {
                journalCallSettled(browserCallStorage, callId);
            }).catch(function () { });
        }

        // Sends every end still owed: those a hub outage kept from landing, and the calls of a page that went away
        // mid-call, whose sessions went with it.
        function flushOwedBrowserCallEnds() {
            var live = planShownBrowserCalls(getActiveCalls(), browserCallControllers).keep;

            planOwedCallEnds(readCallJournal(browserCallStorage), live).forEach(function (owed) {
                reportedBrowserCallEnds[owed.callId] = true;
                sendBrowserCallEnded(owed.callId, owed.connected);
            });
        }

        // Drops every browser-placed call the phone shows that has no live session behind it any more, and reports its
        // end: the phone must never show a call that no longer exists. The media adapter first ends the calls its SDK
        // has lost, through each call's own callback. Returns whether any call was dropped.
        function reconcileShownBrowserCalls() {
            if (browserAudioSession && typeof browserAudioSession.reconcileCalls === 'function') {
                try {
                    browserAudioSession.reconcileCalls();
                } catch (error) { /* best effort */ }
            }

            var plan = planShownBrowserCalls(getActiveCalls(), browserCallControllers);

            plan.ended.forEach(function (callId) {
                var call = activeCalls[callId];

                reportDiagnostic('info', 'browser-call-reconciled',
                    'A call the phone showed had no live session behind it; it was ended.', callId);

                // A colleague's call the agent answered is on the platform's own record; only a placed call is reported.
                if (call && !call.browserInbound) {
                    reportBrowserCallEnded(callId, !!call.everConnected);
                }

                removeActiveCall(callId);
                delete browserCallControllers[callId];
            });

            return plan.ended.length > 0;
        }

        // While the phone shows a call it placed itself, checks it every few seconds: a call whose session is gone is
        // dropped (and its end reported), and the server is told which calls are still up. The hub's own call-list
        // refresh runs only for calls the server tracks, and a call the SDK lost without a word would otherwise stay on
        // screen for good. Stops by itself once no such call is shown.
        function watchBrowserCalls() {
            if (browserCallWatchTimer) {
                return;
            }

            reportBrowserCallsAlive();

            browserCallWatchTimer = window.setInterval(function () {
                var shown = getActiveCalls().some(function (call) {
                    return call && call.browserOriginated;
                });

                if (!shown) {
                    window.clearInterval(browserCallWatchTimer);
                    browserCallWatchTimer = null;

                    return;
                }

                if (reconcileShownBrowserCalls()) {
                    render();
                }

                reportBrowserCallsAlive();
            }, BROWSER_CALL_WATCH_MS);
        }

        // Tells the server which of the calls this browser placed are still up, so it can settle one the phone stopped
        // reporting (a page that crashed, an app that was closed mid-call). Throttled; see planCallHeartbeat.
        function reportBrowserCallsAlive() {
            var plan = planCallHeartbeat(getActiveCalls(), lastBrowserCallHeartbeatMs, Date.now());

            if (!plan || !connection) {
                return;
            }

            lastBrowserCallHeartbeatMs = Date.now();
            connection.invoke('ReportBrowserCallsAlive', plan.callIds, plan.connectedCallIds).catch(function () { });
        }

        // Forwards a browser-measured media-quality report (item 2) to the server for observability and
        // alerting. Best-effort: telemetry must never disrupt the call.
        function reportCallQuality(payload) {
            if (payload) {
                lastQualitySample = payload;

                if (diagnosticsEnabled) {
                    updateDiagnosticsReadout();
                }
            }

            if (connection && payload) {
                connection.invoke('ReportCallQuality', payload).catch(function () { });
            }
        }

        // Records the media adapter's poor-connection signal for the degraded-state UX (item 6). A change
        // re-renders so the status line updates promptly, and it debounces internally by ignoring no-op updates.
        function setConnectionQualityPoor(poor) {
            var next = !!poor;

            if (next === connectionQualityPoor) {
                return;
            }

            connectionQualityPoor = next;
            render();
        }

        // Throttled/deduped client diagnostics (item 7). Client-side failures are reported to the server so they
        // become alertable rather than only visible in the agent's console. A given level+code+message is sent at
        // most once per dedupe window, and total volume is capped per minute, so a flapping error cannot flood
        // the hub.
        var DIAGNOSTIC_DEDUPE_MS = 60 * 1000;
        var DIAGNOSTIC_MAX_PER_MINUTE = 20;
        var diagnosticRecent = {};
        var diagnosticWindowStart = 0;
        var diagnosticWindowCount = 0;

        function reportDiagnostic(level, code, message, context) {
            if (!connection) {
                return;
            }

            var now = Date.now();
            var key = (level || '') + '|' + (code || '') + '|' + (message || '');

            if (diagnosticRecent[key] && (now - diagnosticRecent[key]) < DIAGNOSTIC_DEDUPE_MS) {
                return;
            }

            // Rolling per-minute cap across all diagnostics.
            if ((now - diagnosticWindowStart) >= 60000) {
                diagnosticWindowStart = now;
                diagnosticWindowCount = 0;
            }

            if (diagnosticWindowCount >= DIAGNOSTIC_MAX_PER_MINUTE) {
                return;
            }

            diagnosticWindowCount++;
            diagnosticRecent[key] = now;

            // Bound the dedupe map over a long session by dropping entries older than the dedupe window.
            if (Object.keys(diagnosticRecent).length > 200) {
                Object.keys(diagnosticRecent).forEach(function (existing) {
                    if ((now - diagnosticRecent[existing]) >= DIAGNOSTIC_DEDUPE_MS) {
                        delete diagnosticRecent[existing];
                    }
                });
            }

            connection.invoke('ReportClientDiagnostic', level || 'warning', code || 'client-error',
                message || '', context || '').catch(function () { });
        }

        // ---- Gated diagnostics + echo/loopback audio test (companion tooling) ----

        function setDiagStatus(text) {
            if (dom.diagStatus) {
                dom.diagStatus.textContent = text || '';
            }
        }

        // ---- Microphone level meter (Diagnostics tab) ----
        // A live meter of the microphone the soft phone is (or would be) capturing. It reads the actual input
        // level, so a flat bar while speaking immediately reveals a silent/wrong input device -- the exact class
        // of problem that is otherwise painful to diagnose (a virtual-cable default, a muted device, etc.).
        var micMeterCtx = null;
        var micMeterAnalyser = null;
        var micMeterSink = null;
        var micMeterRaf = null;
        var micMeterOwnStream = null;
        var micMeterData = null;

        function startMicMeter() {
            if (!dom.micMeter || !dom.micMeterFill || micMeterCtx) {
                return;
            }

            var AudioCtx = window.AudioContext || window.webkitAudioContext;

            if (!AudioCtx || !navigator.mediaDevices || typeof navigator.mediaDevices.getUserMedia !== 'function') {
                if (dom.micMeterHint) {
                    dom.micMeterHint.textContent = strings.micMeterUnavailable || 'Microphone metering is not available in this browser.';
                }

                return;
            }

            function attach(stream) {
                try {
                    micMeterCtx = new AudioCtx();
                    var source = micMeterCtx.createMediaStreamSource(stream);
                    micMeterAnalyser = micMeterCtx.createAnalyser();
                    micMeterAnalyser.fftSize = 512;
                    source.connect(micMeterAnalyser);

                    // Firefox only processes a graph that reaches the destination, so an analyser left hanging
                    // reads silence forever -- a meter that stays flat no matter how loudly the agent talks,
                    // which is the one reading it exists to rule out. Route it there through a silent gain so
                    // the graph runs without the agent hearing their own microphone.
                    micMeterSink = micMeterCtx.createGain();
                    micMeterSink.gain.value = 0;
                    micMeterAnalyser.connect(micMeterSink);
                    micMeterSink.connect(micMeterCtx.destination);

                    micMeterData = new Float32Array(micMeterAnalyser.fftSize);

                    // Show which device is actually being captured. A wrong/virtual default (for example
                    // "CABLE Output (VB-Audio Virtual Cable)") shows up here immediately, next to a flat meter.
                    // The raw capture carries the device label; the boosted send track does not.
                    var track = getSourceAudioTrack() || stream.getAudioTracks()[0];

                    if (dom.micMeterHint && track) {
                        // A track that has ended or been muted produces exactly the same flat bar as a
                        // microphone nobody is speaking into, so name the difference instead of leaving the
                        // agent to conclude the meter is broken.
                        if (track.readyState !== 'live') {
                            dom.micMeterHint.textContent = strings.micMeterEnded ||
                                'This microphone has stopped and needs to be reconnected.';
                        } else if (track.muted) {
                            dom.micMeterHint.textContent = strings.micMeterMuted ||
                                'This microphone is delivering no audio right now.';
                        } else {
                            dom.micMeterHint.textContent = (strings.micMeterUsing || 'Using:') + ' ' +
                                (track.label || strings.defaultMicrophone || 'Default microphone');
                        }
                    }

                    micMeterTick();
                } catch (error) { /* best effort */ }
            }

            // Prefer the soft phone's own captured mic so the meter reflects exactly what a call uses; when idle
            // and not yet registered, open a dedicated capture with the same constraints (selected device).
            if (localAudioStream) {
                attach(localAudioStream);
            } else {
                navigator.mediaDevices.getUserMedia(buildAudioConstraints()).then(function (stream) {
                    if (activeTab === 'diagnostics' && !micMeterCtx) {
                        micMeterOwnStream = stream;
                        attach(stream);
                    } else {
                        stream.getTracks().forEach(function (track) { track.stop(); });
                    }
                }).catch(function () {
                    if (dom.micMeterHint) {
                        dom.micMeterHint.textContent = strings.micMeterDenied || 'Allow microphone access to see the input level.';
                    }
                });
            }
        }

        function micMeterTick() {
            if (!micMeterAnalyser || !dom.micMeterFill) {
                return;
            }

            micMeterAnalyser.getFloatTimeDomainData(micMeterData);

            var sum = 0;

            for (var i = 0; i < micMeterData.length; i++) {
                sum += micMeterData[i] * micMeterData[i];
            }

            var rms = Math.sqrt(sum / micMeterData.length);
            // Speech RMS is roughly 0..0.3; scale to a 0..100% bar with headroom.
            var pct = Math.min(100, Math.round(rms * 400));
            dom.micMeterFill.style.width = pct + '%';
            dom.micMeterFill.classList.toggle('is-active', pct > 3);
            micMeterRaf = window.requestAnimationFrame(micMeterTick);
        }

        function stopMicMeter() {
            if (micMeterRaf) {
                window.cancelAnimationFrame(micMeterRaf);
                micMeterRaf = null;
            }

            if (micMeterCtx) {
                try {
                    micMeterCtx.close();
                } catch (error) { /* best effort */ }

                micMeterCtx = null;
            }

            micMeterAnalyser = null;
            micMeterSink = null;
            micMeterData = null;

            if (micMeterOwnStream) {
                micMeterOwnStream.getTracks().forEach(function (track) { track.stop(); });
                micMeterOwnStream = null;
            }

            if (dom.micMeterFill) {
                dom.micMeterFill.style.width = '0%';
                dom.micMeterFill.classList.remove('is-active');
            }
        }

        // ---- Provider warnings (Diagnostics tab) ----
        // Warnings the provider SDK raises (for example Telnyx "Low local microphone audio detected") are
        // collected here so they can be seen in the Diagnostics tab and are also forwarded (deduped) to server
        // telemetry, turning a console-only signal into an alertable one.
        var providerWarnings = [];

        function addProviderWarning(warning) {
            if (!warning) {
                return;
            }

            var text = describeProviderWarning(warning);
            // A pause-driven warning (the far end quiet for three seconds) is information, not a fault; it is
            // shown and logged as such so the warnings that do matter are not buried under it.
            var level = classifyProviderWarning(warning);

            providerWarnings.unshift(new Date().toLocaleTimeString() + '  ' + (level === 'info' ? '(info) ' : '') + text);

            if (providerWarnings.length > 20) {
                providerWarnings.length = 20;
            }

            // The captured device goes with it: "Low local microphone audio detected" is only actionable next to
            // the name of the microphone it was detected on.
            reportDiagnostic(level, 'provider-warning', text, localAudioTrackLabel());
            renderProviderWarnings();
        }

        function renderProviderWarnings() {
            if (!dom.diagWarnings || !dom.diagWarningsSection) {
                return;
            }

            dom.diagWarningsSection.hidden = providerWarnings.length === 0;
            dom.diagWarnings.textContent = providerWarnings.join('\n');
        }

        // Renders the most recent media-quality sample (item 2) into the diagnostics panel so live ICE/codec/RTP
        // can be watched from any real session.
        function updateDiagnosticsReadout() {
            if (!dom.diagReadout) {
                return;
            }

            var sample = lastQualitySample;

            if (!sample) {
                dom.diagReadout.textContent = strings.diagNoData || 'No active call to measure.';

                return;
            }

            // Read the payload's own key names: this is the sample as sent, so renaming rttMs to
            // roundTripTimeMs for the server quietly turned the panel's round trip into a dash.
            dom.diagReadout.textContent = [
                'MOS ' + (sample.mos ? sample.mos.toFixed(2) : '-'),
                'loss ' + (sample.lossPercent != null ? sample.lossPercent.toFixed(1) : '-') + '%',
                'jitter ' + (sample.jitterMs != null ? Math.round(sample.jitterMs) : '-') + 'ms',
                'rtt ' + (sample.roundTripTimeMs != null ? Math.round(sample.roundTripTimeMs) : '-') + 'ms',
                // The browser's own playout delay, alongside the network round trip. On a call that feels
                // delayed these two are the whole story, and only one of them was ever shown.
                'buffer ' + (sample.jitterBufferMs >= 0 ? Math.round(sample.jitterBufferMs) + 'ms' : 'n/a'),
                // Read these two together: a shorter buffer is only an improvement while concealment stays low.
                'conceal ' + (sample.concealmentPercent >= 0 ? sample.concealmentPercent.toFixed(1) + '%' : 'n/a'),
                // Measured loudness of each direction. "They sound far away" is this number, in
                // ('in' being what the agent hears) and nothing else.
                'in ' + (sample.inboundLevel >= 0 ? sample.inboundLevel.toFixed(3) : 'n/a'),
                'out ' + (sample.captureProbeLevel >= 0 ? sample.captureProbeLevel.toFixed(3) : 'n/a'),
                // The capture side, next to everything else: a healthy call the far end cannot hear looks
                // perfect on every number except this one. Unmeasured reads as "n/a" rather than as zero.
                'mic ' + (sample.captureReported && sample.microphoneLevel != null
                    ? sample.microphoneLevel.toFixed(3)
                    : 'n/a'),
                // The automatic voice level's gain: with "mic" (the raw microphone, under voice isolation) and
                // "out" (what is sent), this shows where between the two the agent's level was made up.
                'level ' + (typeof sample.autoLevelGainDb === 'number'
                    ? (sample.autoLevelGainDb >= 0 ? '+' : '') + sample.autoLevelGainDb.toFixed(1) + 'dB'
                    : 'off'),
                'bytesSent ' + (sample.bytesSent != null ? sample.bytesSent : '-'),
                'bytesRecv ' + (sample.bytesReceived != null ? sample.bytesReceived : '-'),
                'codec ' + (sample.codec || '-'),
                'send ' + (sample.sendCodec || '-'),
                // Whether the far end is hearing the soft phone's own capture or a track the provider SDK
                // acquired on its own. "OTHER" here means every microphone setting on this page is describing
                // a track nobody is listening to.
                'sent ' + (sample.sentTrackReported
                    ? (sample.sentTrackIsLocalStream ? 'soft-phone stream' : 'OTHER: ' + (sample.sentTrackLabel || '?'))
                    : 'n/a'),
                'echo ' + (sample.echoStatsReported
                    ? 'erl ' + sample.echoReturnLossDb.toFixed(1) + 'dB erle ' + sample.echoReturnLossEnhancementDb.toFixed(1) + 'dB'
                    : 'n/a'),
                'remote loss ' + (sample.remoteFractionLostPercent >= 0 ? sample.remoteFractionLostPercent.toFixed(1) + '%' : 'n/a'),
                'ice ' + (sample.localCandidateType || '-') + '/' + (sample.remoteCandidateType || '-'),
                // The microphone the call is actually on. An agent wearing a headset whose soft phone is
                // capturing a webcam's far-field array sounds distant and hollow to the far end while
                // everything they hear is perfect -- and nothing else on this line would show it.
                'mic device ' + (localAudioTrackLabel() || '-'),
                // The format that microphone is actually capturing in. A headset that drops to 8 or 16 kHz to
                // free its microphone sounds thin and far away to the far end while every other number here
                // stays perfect, so this is the line to read when a call measures well and sounds wrong.
                'capture ' + (describeCaptureSettings() || '-')
            ].join('  •  ');
        }

        // Dumps the live SDP + getStats for the current call into the diagnostics output on demand.
        function dumpDiagnostics() {
            if (!dom.diagOutput) {
                return;
            }

            if (!browserAudioSession || typeof browserAudioSession.getDiagnostics !== 'function') {
                dom.diagOutput.textContent = strings.diagUnavailable || 'Diagnostics are not available for this provider.';

                return;
            }

            dom.diagOutput.textContent = strings.diagCollecting || 'Collecting...';

            browserAudioSession.getDiagnostics().then(function (diag) {
                if (!diag || !diag.available) {
                    dom.diagOutput.textContent = strings.diagNoData || 'No active call to measure.';

                    return;
                }

                var lines = ['=== getStats ==='];

                (diag.stats || []).forEach(function (stat) {
                    try {
                        lines.push(JSON.stringify(stat));
                    } catch (error) { /* skip unserializable entries */ }
                });

                lines.push('', '=== local SDP ===', diag.localSdp || '(none)', '', '=== remote SDP ===', diag.remoteSdp || '(none)');
                dom.diagOutput.textContent = lines.join('\n');
            }).catch(function () {
                dom.diagOutput.textContent = strings.diagUnavailable || 'Diagnostics are not available.';
            });
        }

        // Runs the echo/loopback audio test: places a call to the configured echo destination and asserts that
        // inbound audio flows back (bytesReceived > 0), so an agent can verify audio without a second person.
        function runEchoTest() {
            if (echoTestActive) {
                return;
            }

            var dest = (browserAudioSession && browserAudioSession.echoTestDestination) || '';

            if (dom.diagEchoInput && dom.diagEchoInput.value && dom.diagEchoInput.value.trim()) {
                dest = dom.diagEchoInput.value.trim();
            }

            if (!dest) {
                setDiagStatus(strings.echoTestNoDestination || 'Configure an audio test destination in the provider settings first.');

                return;
            }

            if (hasBlockingActiveCall()) {
                setDiagStatus(strings.echoTestBusy || 'End the current call before running the audio test.');

                return;
            }

            echoTestActive = true;
            setDiagStatus(strings.echoTestRunning || 'Running audio test...');

            ensureBrowserAudio().then(function (session) {
                if (!session || !session.canOriginate || typeof session.originate !== 'function') {
                    echoTestActive = false;
                    setDiagStatus(strings.echoTestUnavailable || 'The audio test is not available for this provider.');

                    return;
                }

                startEchoTestCall(session, dest);
            }).catch(function (error) {
                echoTestActive = false;
                setDiagStatus((strings.echoTestFailed || 'Audio test failed.') + ' ' +
                    (error && error.message ? error.message : String(error)));
            });
        }

        function startEchoTestCall(session, dest) {
            var settled = false;
            var checkTimer = null;

            function finish(pass, detail) {
                if (settled) {
                    return;
                }

                settled = true;

                if (checkTimer) {
                    window.clearTimeout(checkTimer);
                }

                echoTestActive = false;

                try {
                    if (controller) {
                        controller.terminate();
                    }
                } catch (error) { /* best effort */ }

                var label = pass
                    ? (strings.echoTestPass || 'Audio test passed')
                    : (strings.echoTestFail || 'Audio test failed');
                setDiagStatus(label + (detail ? ' — ' + detail : ''));
            }

            var controller = session.originate(dest, session.outboundCallerId, function (stateName) {
                if (stateName === 'Connected' && !checkTimer) {
                    setDiagStatus(strings.echoTestMeasuring || 'Connected. Measuring round-trip audio...');
                    // Give media a few seconds to flow, then assert inbound audio is arriving.
                    checkTimer = window.setTimeout(function () {
                        checkEchoResult(session, finish);
                    }, 6000);
                } else if (stateName === 'Disconnected') {
                    finish(false, strings.echoTestEndedEarly || 'the call ended before audio was confirmed');
                }
            });

            if (!controller) {
                finish(false, strings.echoTestNoPlace || 'could not place the test call');
            }
        }

        function checkEchoResult(session, finish) {
            if (typeof session.getDiagnostics !== 'function') {
                // Connected but we cannot read stats: treat as an inconclusive pass (the call did connect).
                finish(true, strings.echoTestConnectedNoStats || 'connected (stats unavailable)');

                return;
            }

            session.getDiagnostics().then(function (diag) {
                var bytes = 0;

                (diag.stats || []).forEach(function (stat) {
                    if (stat.type === 'inbound-rtp' && (stat.kind === 'audio' || stat.mediaType === 'audio')) {
                        bytes = stat.bytesReceived || 0;
                    }
                });

                finish(bytes > 0, 'bytesReceived=' + bytes);
            }).catch(function () {
                finish(false, strings.echoTestNoStats || 'could not read audio stats');
            });
        }

        // Arm the one-shot expectation that the next inbound provider leg is the Contact Center leg for the offer
        // (`reservationId`) the agent just accepted elsewhere, so the media adapter answers it automatically rather
        // than ringing it as an unsolicited incoming call and tearing it down. The arm is for that offer alone.
        //   acceptedUserId, ownUserId - who the accept names, and this phone's user: a callback or a preview dial never
        //   rings here, so its accept is how the phone learns of it (see soft-phone/auto-answer.js).
        function armInboundAutoAnswer(reservationId, acceptedUserId, ownUserId) {
            // The leg of a claim made while standing by already reached this phone; the push about the claim came after
            // it. Arming now would answer whatever leg came next, for a call that is not this one.
            if (reservationId && typeof wasStandbyLegSeen === 'function' && wasStandbyLegSeen(predictiveStandby, reservationId, Date.now())) {
                return;
            }

            // Only for this phone's own offer: the Contact Center layer hears of other agents' accepts too.
            if (!canArmForAcceptedOffer(reservationId, offerCallIds, acceptedUserId, ownUserId)) {
                reportDiagnostic('info', 'auto-answer-arm-refused',
                    'An accept of an offer this phone was never offered did not arm it to answer the next leg.', reservationId || '');

                return;
            }

            var now = Date.now();

            armAutoAnswer(inboundAutoAnswer, autoAnswerOfferKey(reservationId), now);

            // The arm lasts seconds, and the leg of a call placed for this agent rings only once the customer answers.
            // That leg is tagged with the reservation, which is remembered so it is answered whenever it comes.
            if (typeof noteAcceptedReservation === 'function') {
                noteAcceptedReservation(predictiveStandby, reservationId, ownUserId || (predictiveStandby && predictiveStandby.userId) || '', now);
            }
        }

        // Called by the media adapter for each inbound provider leg to decide whether to auto-answer. Only an arm
        // decides, once: the offer the agent just accepted, an offer accepted from the docked agent bar, or a call this
        // phone just placed. "The agent answered" is not one -- it outlived the call it was about and had every later
        // colleague's call answered on arrival (see soft-phone/auto-answer.js).
        function consumeInboundAutoAnswer(options) {
            var leg = options || {};
            var now = Date.now();

            if (predictiveStandby && typeof shouldStandbyAnswerLeg === 'function') {
                var standbyReservationId = shouldStandbyAnswerLeg(predictiveStandby, leg, now, {
                    onCall: !!currentCall && !isRingingInbound()
                });

                if (standbyReservationId) {
                    noteStandbyLeg(predictiveStandby, standbyReservationId, now);

                    // An arm the push about this claim already set is spent by this leg too.
                    disarmAutoAnswer(inboundAutoAnswer, autoAnswerOfferKey(standbyReservationId));
                    reportDiagnostic('info', 'standby-leg-answered',
                        'Answered at once the leg of a call this agent was claimed for while standing by for a campaign.', standbyReservationId);

                    return true;
                }

                // The leg of a call placed for this agent under a reservation the phone heard accepted for its user:
                // answered whenever it comes, however long the customer took to pick up.
                var acceptedReservationId = typeof shouldAnswerAcceptedReservationLeg === 'function'
                    ? shouldAnswerAcceptedReservationLeg(predictiveStandby, leg, now)
                    : '';

                if (acceptedReservationId) {
                    noteStandbyLeg(predictiveStandby, acceptedReservationId, now);
                    disarmAutoAnswer(inboundAutoAnswer, autoAnswerOfferKey(acceptedReservationId));
                    reportDiagnostic('info', 'accepted-leg-answered',
                        'Answered at once the leg of a call placed under a reservation this agent accepted.', acceptedReservationId);

                    return true;
                }

                // A claim's leg the standby did not take (the phone was busy, or not standing by) still reached this
                // phone: remember it, so the push about the claim does not arm the phone for a leg that never comes.
                var tag = readStandbyLegTag(leg);

                if (tag.reservationId) {
                    noteStandbyLeg(predictiveStandby, tag.reservationId, now);
                }
            }

            // What the arm was before this leg spends it, for the diagnostic below.
            var armKey = inboundAutoAnswer ? inboundAutoAnswer.key : '';
            var armLapsedMs = armKey && now >= inboundAutoAnswer.until ? now - inboundAutoAnswer.until : 0;

            if (shouldAutoAnswerInboundLeg(inboundAutoAnswer, now, leg)) {
                return true;
            }

            // A leg that will ring as a call of its own. A colleague's call or a call handed over is expected to; any
            // other leg -- above all one tagged for a reservation -- is the platform's leg of a call this phone did not
            // know to expect, rung as a second line with nobody on it. Say why, so it can be traced.
            if (!leg.transferLeg && !isDestinationLeg(leg)) {
                var legTag = readStandbyLegTag(leg);
                var why = armKey
                    ? (armLapsedMs > 0 ? 'arm for ' + armKey + ' lapsed ' + armLapsedMs + ' ms before the leg' : 'arm for ' + armKey + ' was live')
                    : 'no arm';

                reportDiagnostic(legTag.reservationId ? 'warning' : 'info', 'inbound-leg-unsolicited',
                    'An inbound leg rang as an unsolicited call (' + why + ').',
                    legTag.reservationId ? 'reservation=' + legTag.reservationId + ' user=' + legTag.agentUserId : '');
            }

            return false;
        }

        // The Contact Center layer says whether the agent stands by for an over-dialing campaign (Available and signed in
        // to a campaign), and who the agent is. Dropping the standby keeps it for a short grace period.
        function setPredictiveStandby(armed, userId) {
            if (!predictiveStandby || typeof setPredictiveStandbyFor !== 'function') {
                return false;
            }

            return setPredictiveStandbyFor(predictiveStandby, !!armed, userId || '', Date.now());
        }

        // The Contact Center layer says the agent is held for a dial accepted under `reservationId` for `userId`, this
        // phone's user: the leg of that call, rung once the customer answers, is answered at once. The accept's own push
        // is what told the phone before, and a phone that missed it (reloaded, reconnected, opened during the dial) rang
        // the leg with Answer/Decline. The presence push and the snapshot read at every connect both carry the hold.
        function noteAcceptedDialHold(reservationId, userId) {
            if (!reservationId || !userId || typeof noteAcceptedReservation !== 'function') {
                return;
            }

            noteAcceptedReservation(predictiveStandby, reservationId, userId, Date.now());
        }

        // A supervisor's engagement: the platform is about to ring this phone with a leg carrying `token`. `info` is
        // handed back with the leg's events ({ interactionId, agentName, mode }).
        function armMonitorLeg(token, info) {
            return armMonitorLegFor(monitorLegArms, token, Date.now(), info);
        }

        // The engagement is over before its leg arrived, or its leg is to be let go.
        function disarmMonitorLeg(token) {
            disarmMonitorLegFor(monitorLegArms, token);
        }

        // The engagement's mode changed (or it was taken over): the microphone follows whether the supervisor is heard.
        function setMonitorLegMode(token, mode) {
            var leg = token ? monitorLegs[token] : null;
            var arm = token && Object.prototype.hasOwnProperty.call(monitorLegArms, token) ? monitorLegArms[token] : null;
            var holder = leg || arm;

            if (!holder) {
                return false;
            }

            holder.info = Object.assign({}, holder.info || {}, { mode: mode });
            matchMicrophoneToMonitorLegs();

            return true;
        }

        function matchMicrophoneToMonitorLegs() {
            if (!localAudioStream) {
                return;
            }

            var enabled = microphoneEnabledAfter(null);
            var tracks = localAudioStream.getAudioTracks();

            tracks.forEach(function (track) {
                track.enabled = enabled;
            });

            // Whether a supervisor was heard is what a live report of "nobody heard me" turns on: said once per change.
            var modes = Object.keys(monitorLegs).map(function (token) {
                return (monitorLegs[token].info && monitorLegs[token].info.mode) || '?';
            }).join(',');
            var live = tracks.filter(function (track) {
                return track.readyState === 'live';
            }).length;
            var reported = (enabled ? 'on' : 'off') + '|' + modes + '|' + live;

            if (modes && reported !== lastReportedMonitorMicrophone) {
                lastReportedMonitorMicrophone = reported;
                reportDiagnostic(
                    'info',
                    'monitor-leg-microphone',
                    'The supervisor\'s microphone is ' + (enabled ? 'on' : 'off') + ' (' + live + ' live track(s)) for mode ' + modes + '.',
                    modes);
            }
        }

        var lastReportedMonitorMicrophone = null;

        function hangupMonitorLeg(token) {
            var leg = token ? monitorLegs[token] : null;

            if (leg && leg.controller) {
                Promise.resolve(leg.controller.hangup()).catch(function () { });
            }
        }

        // The supervisor took the call over on the leg held for `token`: it becomes a call of this phone's own, listed and
        // muted, held and hung up like any other. Live, a supervisor who took a call over had only a banner for it.
        // Returns whether the leg was taken.
        function promoteMonitorLeg(token) {
            // Taken out of the monitor legs here (see soft-phone/monitor-leg.js).
            var leg = planMonitorLegPromotion(monitorLegs, token);

            if (!leg) {
                reportDiagnostic('warning', 'monitor-leg-promote-missed',
                    'The call the supervisor took over is not held by this phone, so it could not be listed.', token || '');

                return false;
            }

            // No monitor leg talks any more: the microphone follows the phone's calls, this one included.
            matchMicrophoneToMonitorLegs();

            var promoted = !!leg.controller.promote();

            reportDiagnostic(promoted ? 'info' : 'warning', promoted ? 'monitor-leg-promoted' : 'monitor-leg-promote-failed',
                promoted
                    ? 'The call the supervisor took over is a call of this phone now.'
                    : 'The leg the supervisor took the call over on had already ended.',
                leg.legId || '');

            refreshActiveCalls().catch(function () { });

            return promoted;
        }

        function onMonitorLeg(listener) {
            if (typeof listener === 'function') {
                monitorLegListeners.push(listener);
            }
        }

        function emitMonitorLeg(event) {
            monitorLegListeners.forEach(function (listener) {
                try {
                    listener(event);
                } catch (error) { /* a listener's failure is its own */ }
            });
        }

        // Called by the media adapter for an inbound leg: a handler for a monitor leg, or null for any other leg.
        function claimMonitorLeg(options) {
            var tag = readMonitorLegTag(options || {});

            if (!tag) {
                return null;
            }

            return function (controller) {
                settleMonitorLeg(tag, controller, Date.now());
            };
        }

        // The real-time message and the provider's invite race; a leg that arrives first waits a moment for its arm.
        function settleMonitorLeg(tag, controller, arrivedAt) {
            // The leg a takeover moves the engagement to: answered in place of the one held, which the platform lets go.
            if (monitorLegReplaces(monitorLegs, tag)) {
                if (!controller.isRinging()) {
                    return;
                }

                monitorLegs[tag.token] = { controller: controller, legId: tag.legId, info: monitorLegs[tag.token].info };
                reportDiagnostic('info', 'monitor-leg-replaced', 'The phone answered the leg its engagement moved to.', tag.legId || '');
                matchMicrophoneToMonitorLegs();
                controller.answer();

                return;
            }

            var action = monitorLegAction(monitorLegArms, tag, Date.now(), arrivedAt);

            if (action === 'wait' && controller.isRinging()) {
                window.setTimeout(function () {
                    settleMonitorLeg(tag, controller, arrivedAt);
                }, 150);

                return;
            }

            var arm = action === 'answer' ? claimMonitorLegArm(monitorLegArms, tag, Date.now()) : null;

            if (!arm || !controller.isRinging()) {
                reportDiagnostic('info', 'monitor-leg-refused', 'A monitor leg this phone did not ask for was hung up.', tag.legId || '');
                Promise.resolve(controller.hangup()).catch(function () { });

                return;
            }

            monitorLegs[tag.token] = { controller: controller, legId: tag.legId, info: arm.info };
            reportDiagnostic('info', 'monitor-leg-answered', 'The phone answered the monitor leg it asked for.', tag.legId || '');
            matchMicrophoneToMonitorLegs();
            controller.answer();
            emitMonitorLeg({ type: 'answering', token: tag.token, legId: tag.legId, info: arm.info });
        }

        function handleMonitorLegState(legId, state) {
            var token = Object.keys(monitorLegs).find(function (candidate) {
                return monitorLegs[candidate].legId === legId;
            });

            if (!token) {
                return;
            }

            var leg = monitorLegs[token];

            if (isTelnyxTerminalState(state)) {
                delete monitorLegs[token];
                matchMicrophoneToMonitorLegs();
                emitMonitorLeg({ type: 'ended', token: token, legId: legId, info: leg.info });
            } else if (state === 'active') {
                matchMicrophoneToMonitorLegs();
                emitMonitorLeg({ type: 'connected', token: token, legId: legId, info: leg.info });
            }
        }

        // The offer on screen, as the offer-leg rules need it.
        function currentOfferDescriptor() {
            var properties = incomingContext && incomingContext.properties;

            if (!properties || !properties.reservationId) {
                return null;
            }

            return {
                reservationId: properties.reservationId,
                agentLegId: properties.agentLegId || '',
                accepting: incomingAcceptPending || incomingHandled
            };
        }

        // Called by the media adapter for each inbound provider leg. Returns null for a leg that is not an offer's
        // (the usual auto-answer/ring rules apply), otherwise a function the adapter hands the leg's controller to.
        function claimOfferLeg(options) {
            if (typeof readOfferLegTag !== 'function' || typeof classifyOfferLeg !== 'function') {
                return null;
            }

            var decision = classifyOfferLeg(readOfferLegTag(options), currentOfferDescriptor(), acceptedOfferIds, Date.now());

            if (!decision) {
                return null;
            }

            return function (controller) {
                if (decision.action === 'answer') {
                    answerOfferLeg(decision.reservationId, controller);

                    return;
                }

                // One offer rings at a time. A leg still held for an earlier one belongs to an offer that is over.
                if (heldOfferLeg && heldOfferLeg.reservationId !== decision.reservationId) {
                    hangupHeldOfferLeg(heldOfferLeg.reservationId);
                }

                heldOfferLeg = {
                    reservationId: decision.reservationId,
                    legId: controller.legId || '',
                    controller: controller
                };

                reportDiagnostic('info', 'offer-leg-held',
                    'Holding the leg rung for the ringing offer until it is accepted or declined.', decision.reservationId);
            };
        }

        function answerOfferLeg(reservationId, controller) {
            answeredOfferLeg = { reservationId: reservationId, legId: controller.legId || '', controller: controller };
            // The leg an accept is waiting for has arrived; nothing else should be auto-answered on its behalf.
            disarmAutoAnswer(inboundAutoAnswer, autoAnswerOfferKey(reservationId));

            try {
                controller.answer();
            } catch (error) {
                showError(error && error.message ? error.message : String(error));
            }
        }

        // Answers the held leg of an offer the agent accepted. Returns whether this page was holding it.
        function answerHeldOfferLeg(reservationId) {
            if (!heldOfferLeg || (reservationId && heldOfferLeg.reservationId !== reservationId)) {
                return false;
            }

            var held = heldOfferLeg;
            heldOfferLeg = null;
            answerOfferLeg(held.reservationId, held.controller);

            return true;
        }

        function hangupHeldOfferLeg(reservationId) {
            if (!heldOfferLeg || (reservationId && heldOfferLeg.reservationId !== reservationId)) {
                return;
            }

            var held = heldOfferLeg;
            heldOfferLeg = null;

            try {
                held.controller.hangup();
            } catch (error) { /* best effort: the platform also hangs it up */ }
        }

        // An accept that failed: the leg answered for it is on a call nobody will join.
        function hangupAnsweredOfferLeg(reservationId) {
            hangupHeldOfferLeg(reservationId);

            if (!answeredOfferLeg || (reservationId && answeredOfferLeg.reservationId !== reservationId)) {
                return;
            }

            var answered = answeredOfferLeg;
            answeredOfferLeg = null;

            try {
                answered.controller.hangup();
            } catch (error) { /* best effort */ }
        }

        function handleOfferLegEnded(legId) {
            if (heldOfferLeg && (!legId || heldOfferLeg.legId === legId)) {
                heldOfferLeg = null;
            }

            if (answeredOfferLeg && (!legId || answeredOfferLeg.legId === legId)) {
                answeredOfferLeg = null;
            }
        }

        // Something outside this page settled an offer: another page, another device, or the server. Accepted, its
        // leg is answered here if this page holds it; otherwise it is hung up. Returns whether a held leg was
        // answered.
        function settleOfferLeg(reservationId, accepted) {
            if (!reservationId) {
                return false;
            }

            if (accepted) {
                if (typeof rememberAcceptedOffer === 'function') {
                    rememberAcceptedOffer(acceptedOfferIds, reservationId, Date.now());
                }

                var answered = answerHeldOfferLeg(reservationId);
                applyHeldBackOfferReport(offerCallIds[reservationId]);

                return answered;
            }

            if (typeof forgetAcceptedOffer === 'function') {
                forgetAcceptedOffer(acceptedOfferIds, reservationId);
            }

            // Nobody here took the offer: the leg held for it, or answered for an accept that did not stand, is on a
            // call this agent is not joining, and an expectation armed for its leg is for an offer that is over.
            hangupAnsweredOfferLeg(reservationId);
            disarmAutoAnswer(inboundAutoAnswer, autoAnswerOfferKey(reservationId));
            releaseUnacceptedOfferCall(reservationId);

            return false;
        }

        // The offer's call is not this phone's any more. The server may go on reporting it live -- the caller is still
        // on the line, waiting for another agent or leaving a voicemail -- and none of that is shown here. A ringing
        // copy is left to clearIncomingOffer, so the prompt and the call leave together.
        function releaseUnacceptedOfferCall(reservationId) {
            var callId = offerCallIds[reservationId];

            delete offerCallIds[reservationId];

            if (!callId) {
                return;
            }

            delete heldBackOfferReports[callId];
            rememberUnacceptedOfferCall(unacceptedOfferCalls, callId, Date.now());
            releaseShownCall(callId);
        }

        // Takes a server-tracked call off the phone if it is showing as live.
        function releaseShownCall(callId) {
            var shown = callId ? activeCalls[callId] : null;

            if (shown && !shown.browserOriginated && normalizeState(shown.state) !== 'Ringing') {
                removeActiveCall(callId);
                render();
            }
        }

        // The offer on screen, as a server report about its call is read against (see soft-phone/offer-report.js).
        function ringingOfferForReports() {
            var properties = incomingContext && incomingContext.properties;
            var reservationId = properties && properties.reservationId;

            if (!reservationId || !offerCallIds[reservationId]) {
                return null;
            }

            return {
                callId: offerCallIds[reservationId],
                reservationId: reservationId,
                accepting: incomingAcceptPending || incomingHandled
            };
        }

        // 'apply', 'keep-ringing' or 'ignore' for a server report of a call's state.
        function planServerCallReport(call) {
            if (!call || !call.callId || typeof planOfferCallReport !== 'function') {
                return 'apply';
            }

            var plan = planOfferCallReport(
                { callId: call.callId, stateName: normalizeState(call.state) },
                ringingOfferForReports(),
                acceptedOfferIds,
                unacceptedOfferCalls,
                Date.now(),
                answeredElsewhereCalls);

            if (plan === 'keep-ringing') {
                if (!heldBackOfferReports[call.callId]) {
                    reportDiagnostic('warning', 'offer-call-live-before-accept',
                        'The server reported the call of a ringing offer as ' + normalizeState(call.state) +
                        ' before anyone accepted it; the offer keeps ringing.', call.callId);
                }

                heldBackOfferReports[call.callId] = call;
            }

            return plan;
        }

        // A report held back while the offer rang, shown once the offer is accepted -- after the Contact Center layer
        // has cleared the ringing prompt, which it does right after settling the offer.
        function applyHeldBackOfferReport(callId) {
            var report = callId ? heldBackOfferReports[callId] : null;

            if (!report) {
                return;
            }

            delete heldBackOfferReports[callId];
            Promise.resolve().then(function () {
                if (planServerCallReport(report) !== 'apply') {
                    return;
                }

                upsertActiveCall(report, true);
                render();
                notifyBrowserAudio(report);
                scheduleActiveCallsRefresh();
            });
        }

        // The server says an offer this agent was ringing for was answered -- by this page or any other. The pages
        // that did not answer stop ringing now, rather than when the durable offer update reaches them.
        function handleOfferAnswered(callId, reservationId) {
            var answeredHeldLeg = settleOfferLeg(reservationId, true);
            var ringing = !!(currentCall && isRingingInbound() && (!callId || currentCall.callId === callId));

            var answeringHere = ringing && (incomingAcceptPending || incomingHandled);

            // Answered on another of the agent's phones: the platform goes on to report the call ringing while it
            // connects that phone, which must not ring here again.
            if (!answeringHere && callId) {
                rememberAnsweredElsewhereCall(answeredElsewhereCalls, callId, Date.now());
            }

            // The page that made the accept finishes it itself, and a page another page already told has stopped.
            if (!ringing || incomingAcceptPending || incomingHandled) {
                return;
            }

            // The accept was made elsewhere. When this page is holding no leg for it, the platform may still ring this
            // browser at accept time, and that leg is expected.
            if (!answeredHeldLeg) {
                armInboundAutoAnswer(reservationId);
            }

            clearIncomingOffer();
        }

        // Surface a ringing direct extension call as an Answer/Decline prompt, reusing the incoming-call modal
        // that Contact Center offers use. There is no server-side offer here (no reservation/accept URL); the
        // agent's choice acts directly on the provider SDK through the adapter controller.
        function handleBrowserInboundRing(controller) {
            if (!controller) {
                return;
            }

            // One ringing call at a time (see soft-phone/ring-policy.js). The agent on a call, or another incoming call
            // already ringing here -- an offer or an earlier leg -- keeps the prompt, and the new leg is declined rather
            // than stacked on top of it as a second ringing call.
            if (inboundRingAction({
                onCall: hasBlockingActiveCall(),
                ringing: isRingingInbound(),
                answering: incomingAcceptPending || incomingHandled
            }) === INBOUND_RING_ACTIONS.decline) {
                reportDiagnostic('info', 'inbound-leg-declined-busy',
                    'Declined an incoming leg because another call is ringing or on the line.', controller.platformCallId || '');

                try {
                    controller.decline();
                } catch (e) { /* best effort */ }

                return;
            }

            // An earlier leg still on record but no longer shown: decline it, so no leg is left ringing unseen.
            if (browserInboundRing) {
                clearBrowserInboundRing({ decline: true });
            }

            // A call a colleague is handing over is the platform's own call, under the id of the leg it rings: the
            // server tracks it and this user's history already has it, so from here on it is a call like a keypad dial.
            var platform = !!controller.platformCallId;
            var callId = platform ? controller.platformCallId : 'browser-in-' + Date.now();
            browserInboundRing = { callId: callId, controller: controller, platform: platform };

            var call = {
                callId: callId,
                state: 'Ringing',
                direction: 'Inbound',
                from: platform
                    ? controller.callerNumber || controller.callerName || ''
                    : controller.callerName || controller.callerNumber || '',
                to: '',
                startedUtc: new Date().toISOString(),
                isMuted: false,
                isOnHold: false,
                browserOriginated: !platform,
                browserInbound: !platform,
                metadata: {}
            };

            upsertActiveCall(call, true);

            // A direct extension call carries no Contact Center offer context. A call handed over says who by.
            incomingContext = platform && controller.transferredBy
                ? { properties: { queue: (strings.transferredBy || 'Transferred by {0}').replace('{0}', controller.transferredBy) } }
                : null;
            incomingHandled = false;
            incomingAcceptPending = false;
            setActiveTab('keypad');
            render();
        }

        // Answer the ringing browser-inbound call: hand control to the adapter and wire the SDK call's state back
        // into the active-call UI (Connected/Disconnected), then keep the controller for the in-call buttons.
        function answerBrowserInboundRing() {
            if (!browserInboundRing) {
                return;
            }

            var ring = browserInboundRing;
            browserInboundRing = null;
            incomingHandled = true;

            var existing = activeCalls[ring.callId];

            if (existing) {
                existing.state = 'Connecting';
                upsertActiveCall(existing, true);
            }

            // A call handed over by a colleague is held, muted and transferred through the server, like a keypad dial;
            // only a colleague's direct call is driven through the SDK here.
            if (!ring.platform) {
                browserCallControllers[ring.callId] = ring.controller;
                watchBrowserCalls();
            }

            togglePanel(true);

            try {
                ring.controller.answer(function (stateName) {
                    var live = activeCalls[ring.callId];

                    if (!live) {
                        return;
                    }

                    if (!(stateName === 'Connected' && live.isOnHold)) {
                        live.state = stateName;
                    }

                    if (stateName === 'Disconnected') {
                        removeActiveCall(ring.callId);
                        delete browserCallControllers[ring.callId];

                        // The answer was for this call; with it over, nothing is being answered.
                        if (!currentCall) {
                            incomingHandled = false;
                        }
                        // Renew the credential now if this (possibly very long) answered call outlasted it (item 8).
                        renewBrowserAudioIfNeeded();
                    } else {
                        upsertActiveCall(live, false);
                    }

                    render();
                });
            } catch (error) {
                showError(error && error.message ? error.message : String(error));
                removeActiveCall(ring.callId);
                delete browserCallControllers[ring.callId];
            }

            render();
        }

        // Dismiss the ringing browser-inbound call, optionally declining it on the SDK. Used both when the agent
        // ignores/sends it to voicemail and when the caller cancels before it is answered.
        function clearBrowserInboundRing(options) {
            if (!browserInboundRing) {
                return;
            }

            options = options || {};
            var ring = browserInboundRing;
            browserInboundRing = null;

            if (options.decline) {
                try {
                    ring.controller.decline();
                } catch (e) { /* best effort */ }
            }

            removeActiveCall(ring.callId);
            incomingHandled = false;
            render();
        }

        function isBrowserInboundRinging() {
            return !!(browserInboundRing && currentCall && currentCall.callId === browserInboundRing.callId);
        }

        function showView(name) {
            dom.views.forEach(function (view) {
                show(view, view.getAttribute('data-telephony-view') === name);
            });
        }

        function setBodyVisible(visible) {
            if (dom.body) {
                dom.body.hidden = !visible;
            }
        }

        function syncViewHeight() {
            if (!dom.panel || dom.panel.hidden || !dom.keypadView) {
                return;
            }

            var previousHidden = dom.keypadView.hidden;
            var previousPosition = dom.keypadView.style.position;
            var previousVisibility = dom.keypadView.style.visibility;
            var previousPointerEvents = dom.keypadView.style.pointerEvents;
            var previousInset = dom.keypadView.style.inset;

            if (previousHidden) {
                dom.keypadView.hidden = false;
                dom.keypadView.style.position = 'absolute';
                dom.keypadView.style.inset = '0 auto auto 0';
                dom.keypadView.style.visibility = 'hidden';
                dom.keypadView.style.pointerEvents = 'none';
            }

            var height = Math.ceil(dom.keypadView.getBoundingClientRect().height || dom.keypadView.scrollHeight || 0);

            if (previousHidden) {
                dom.keypadView.hidden = previousHidden;
                dom.keypadView.style.position = previousPosition;
                dom.keypadView.style.inset = previousInset;
                dom.keypadView.style.visibility = previousVisibility;
                dom.keypadView.style.pointerEvents = previousPointerEvents;
            }

            if (height > 0) {
                rootElement.style.setProperty('--telephony-view-height', height + 'px');
            }
        }

        function activeTabExists() {
            return dom.tabs.some(function (tab) {
                return tab.getAttribute('data-telephony-tab') === activeTab;
            });
        }

        function ensureActiveTab() {
            if (activeTabExists()) {
                return;
            }

            activeTab = dom.tabs.length ? dom.tabs[0].getAttribute('data-telephony-tab') : 'keypad';
        }

        function isTelephonyTab(tab) {
            return tab === 'keypad' || tab === 'history' || tab === 'voicemail' || tab === 'diagnostics';
        }

        function hasExtensionTabs() {
            return dom.tabs.some(function (tab) {
                return !isTelephonyTab(tab.getAttribute('data-telephony-tab'));
            });
        }

        // ---- Call timer ----
        // When each active call was first seen connected (ms since epoch), by call id. Kept outside the call
        // objects because the server replaces those on every state refresh.
        var callConnectedAt = {};
        var callTimerInterval = null;

        function currentCallElapsedSeconds() {
            var connectedAt = currentCall && currentCall.callId ? callConnectedAt[currentCall.callId] : null;

            return typeof connectedAt === 'number' ? (Date.now() - connectedAt) / 1000 : null;
        }

        // Ticks the header once a second while a call has a running clock; stops the moment none does. Only the
        // status text is refreshed on each tick -- a full render every second would re-lay out the whole widget.
        function scheduleCallTimer() {
            var running = currentCallElapsedSeconds() !== null;

            if (running && !callTimerInterval) {
                callTimerInterval = window.setInterval(function () {
                    var elapsed = currentCallElapsedSeconds();

                    if (elapsed === null) {
                        scheduleCallTimer();

                        return;
                    }

                    // Reconnect and poor-connection overlays own the header while they last; the clock resumes
                    // with the next render once they clear.
                    var tickState = normalizeState(currentCall && currentCall.state);
                    var tickLive = tickState === 'Connected' || tickState === 'OnHold';

                    if (!hubReconnecting && !mediaReconnecting && !(connectionQualityPoor && tickLive)) {
                        setStatus(formatCallStatus(statusTextForCall(currentCall), elapsed));
                    }

                    tickLineTimers();
                }, 1000);
            } else if (!running && callTimerInterval) {
                window.clearInterval(callTimerInterval);
                callTimerInterval = null;
            }
        }

        function statusTextForState(stateName) {
            var key = stateName.charAt(0).toLowerCase() + stateName.slice(1);

            return strings[key] || stateName;
        }

        function statusTextForCall(call) {
            if (metadataBoolean(call, 'isConference')) {
                return strings.inConference || 'In conference';
            }

            // The agent's own leg is up, but the number they dialed is still ringing: not connected to anybody yet.
            if (remotePartyRinging(call)) {
                return strings.ringing || 'Ringing...';
            }

            return statusTextForState(normalizeState(call && call.state));
        }

        // A line's label: whom it is with -- the person an extension rings, the number, the caller -- never an id.
        function lineLabel(call) {
            return friendlyCallLabel(
                callDisplayLabel(call),
                isContactCenterCall(call) ? (strings.caller || 'Caller') : (strings.participant || 'Participant'));
        }

        // A line's state in the active-call list: Active, On hold, or what the header would say.
        function lineStateText(call) {
            if (!metadataBoolean(call, 'isConference') && normalizeState(call && call.state) === 'Connected' && !remotePartyRinging(call)) {
                return strings.lineActive || 'Active';
            }

            return statusTextForCall(call);
        }

        function lineStateKind(call) {
            var stateName = normalizeState(call && call.state);

            return stateName === 'OnHold' ? 'held' : stateName === 'Connected' ? 'active' : 'pending';
        }

        function lineElapsedText(callId) {
            var connectedAt = callConnectedAt[callId];

            return typeof connectedAt === 'number' ? formatElapsed((Date.now() - connectedAt) / 1000) : '';
        }

        // Ticks each line's clock in place; the list itself is only redrawn when something about it changes.
        function tickLineTimers() {
            if (!dom.activeCallsList) {
                return;
            }

            Array.prototype.forEach.call(dom.activeCallsList.querySelectorAll('[data-telephony-line-timer]'), function (timer) {
                var text = lineElapsedText(timer.getAttribute('data-telephony-line-timer'));

                if (text) {
                    timer.textContent = text;
                }
            });
        }

        // Never the tenant's own number: the agent's leg of a bridged call is placed from it (see soft-phone/dial-target.js).
        function getPeerNumber(call) {
            return resolvePeerNumber(call, ownOutboundNumbers());
        }

        // Reads the phone system's extensions and who each rings, once, and again only when the copy has aged (see
        // soft-phone/extension-names.js); `force` reads it now. Resolves to the copy, as it stands if the read fails.
        function loadExtensionDirectory(force) {
            if (!connection || connection.state !== 'Connected') {
                return Promise.resolve(extensionDirectory);
            }

            if (extensionDirectoryLoading) {
                return extensionDirectoryLoading;
            }

            if (!force && !shouldReloadExtensions(extensionDirectory, Date.now())) {
                return Promise.resolve(extensionDirectory);
            }

            extensionDirectoryLoading = connection.invoke('GetExtensionDirectory').then(function (result) {
                if (result && result.succeeded !== false) {
                    storeExtensionEntries(extensionDirectory, result.entries || [], Date.now(), result.ownExtensions || []);
                    render();

                    if (activeTab === 'history' && lastHistoryItems) {
                        renderHistory(lastHistoryItems);
                    }
                }

                return extensionDirectory;
            }).catch(function () {
                return extensionDirectory;
            }).finally(function () {
                extensionDirectoryLoading = null;
            });

            return extensionDirectoryLoading;
        }

        function extensionNameFor(number) {
            return extensionName(extensionDirectory, number);
        }

        // How a call is named on screen: "Jane Doe · ext 2" for a call to an extension, else the other party's number.
        function callDisplayLabel(call) {
            var extension = callExtensionNumber(call);

            if (extension) {
                return describeExtension(strings, extensionNameFor(extension), extension, getPeerNumber(call));
            }

            return formatPhoneNumber(getPeerNumber(call));
        }

        // A later report of a call may not carry the extension it was placed to; the first one that did is remembered.
        function rememberExtensionCall(call) {
            var extension = callExtensionNumber(call);

            if (extension) {
                extensionCallNumbers[call.callId] = extension;
            } else if (extensionCallNumbers[call.callId]) {
                call.metadata = call.metadata || {};
                call.metadata.extensionNumber = extensionCallNumbers[call.callId];
            }
        }

        // While an extension is typed on the keypad, the name of whoever it rings, under the field.
        function renderExtensionHint() {
            if (!dom.extensionHint) {
                return;
            }

            // Only while the agent is entering an extension: not over a call on screen (a held one excepted, since the
            // agent may be entering an extension to add).
            var callState = currentCall ? normalizeState(currentCall.state) : 'Idle';
            var entering = !numberIsCallDisplay && (!isActive(callState) || callState === 'OnHold');
            var name = extensionMode && entering && dom.number
                ? extensionNameFor(readExtension(dom.number.value))
                : '';

            dom.extensionHint.textContent = name;
            dom.extensionHint.hidden = !name;
            renderKeypadResults(extensionMode && entering && dom.number ? dom.number.value : '', name);
        }

        // The extensions matching a name typed in extension mode, each dialing its extension when picked (see
        // soft-phone/keypad-search.js). An extension typed in full whose person the hint already names needs no list.
        function renderKeypadResults(query, hintedName) {
            if (!dom.keypadResults) {
                return;
            }

            var matches = keypadExtensionMatches(extensionDirectory, query, strings);

            if (hintedName && matches.length === 1) {
                matches = [];
            }

            var html = buildKeypadExtensionResultsHtml(matches, strings, escapeHtml);

            // Redrawn only when the list changes, so a render between press and release never swallows a pick.
            if (keypadResultsHtml !== html) {
                dom.keypadResults.innerHTML = html;
                keypadResultsHtml = html;
            }

            dom.keypadResults.hidden = !html;
        }

        function dialPickedExtension(extension) {
            if (!extension || activeCommand || (currentCall && normalizeState(currentCall.state) !== 'OnHold')) {
                return;
            }

            clearNumberInput();
            showError(null);
            placeCall(extension, true);
        }

        function metadataBoolean(call, key) {
            if (!call || !call.metadata || !Object.prototype.hasOwnProperty.call(call.metadata, key)) {
                return false;
            }

            var value = call.metadata[key];

            return value === true || value === 1 || value === 'true' || value === 'True';
        }

        function getActiveCalls() {
            return Object.keys(activeCalls).map(function (callId) {
                return activeCalls[callId];
            }).filter(function (call) {
                return call && isActive(normalizeState(call.state));
            }).sort(function (left, right) {
                return Date.parse(right.startedUtc || 0) - Date.parse(left.startedUtc || 0);
            });
        }

        function selectCurrentCall(call) {
            if (!call) {
                currentCall = null;

                return;
            }

            activeCalls[call.callId] = call;
            currentCall = call;
        }

        function removeActiveCall(callId) {
            if (!callId) {
                return;
            }

            delete activeCalls[callId];
            delete conferenceSelections[callId];
            delete callConnectedAt[callId];
            rememberAgentHold(agentHolds, callId, false);
            rememberAgentMute(agentMutes, callId, false);
            delete extensionCallNumbers[callId];
            forgetConferenceCall(conferenceMemory, callId);
            forgetCallParty(callParties, callId);
            forgetCallContext(callContexts, callId);

            if (currentCall && currentCall.callId === callId) {
                currentCall = visibleConferenceCalls(conferenceMemory, getActiveCalls())[0] || getActiveCalls()[0] || null;
            }

            // The call that kept a credential the server took back is over. After the caller is done with it.
            if (credentialTakenBack && !hasLiveMedia()) {
                window.setTimeout(renewBrowserAudioIfNeeded, 0);
            }
        }

        // The conference this call is in, as calls; [] when it is in none.
        function conferenceCallsOf(callId) {
            return conferenceMembers(conferenceMemory, callId).map(function (id) {
                return activeCalls[id];
            }).filter(Boolean);
        }

        // Hangs up one participant of a conference. When the call is also the agent's own way into the conference (the
        // extension call the conference was made from), the provider hangs up the participant's leg alone and says so:
        // the call stays up, no longer listed. Once nobody is left, the agent's remaining legs are hung up.
        function hangupParticipant(callId) {
            var call = callId ? activeCalls[callId] : null;

            if (!call || !connection || activeCommand) {
                return;
            }

            var metadata = Object.assign({}, call.metadata || {});

            metadata.conferenceParticipant = true;
            activeCommand = 'Hangup';
            render();

            connection.invoke('Hangup', { callId: callId, metadata: metadata }).then(function (result) {
                if (result && result.succeeded !== false && result.call && metadataBoolean(result.call, 'participantLeft')) {
                    showError(null);
                    markParticipantLeft(conferenceMemory, callId);

                    if (currentCall && currentCall.callId === callId) {
                        currentCall = visibleConferenceCalls(conferenceMemory, getActiveCalls())[0] || currentCall;
                    }

                    return;
                }

                // A provider that cannot end the call no longer knows it: it is cleared here rather than left stuck.
                if (!applyCommandResult(result)) {
                    removeActiveCall(callId);
                }
            }).catch(function (error) {
                showError(error && error.message ? error.message : String(error));
                removeActiveCall(callId);
            }).finally(function () {
                activeCommand = null;
                endConferenceWithNobodyLeft();
                render();
            });
        }

        // A conference whose last participant is gone leaves the agent talking to nobody: its legs are hung up.
        function endConferenceWithNobodyLeft() {
            var legs = conferenceLegsWithoutParticipants(conferenceMemory, Object.keys(activeCalls)).map(function (id) {
                return activeCalls[id];
            }).filter(Boolean);

            if (legs.length) {
                hangupAll(legs);
            }
        }

        // Whether a hold on a platform call is performed by this browser, which the provider then cannot see.
        function holdIsPerformedHere() {
            return isBrowserAudioEnabled() && !!browserAudioSession;
        }

        // Applies the agent's own hold to a report of a platform call, so a report that the call is connected does
        // not take the caller off a hold this browser is performing (see soft-phone/agent-hold.js). Browser-placed
        // calls keep their hold on the call object itself and never pass through the server's reports.
        function applyAgentHold(call) {
            if (call.browserOriginated) {
                return;
            }

            // A call already up cannot be ringing again: a report that says so is stale (see
            // resolveReportedState), and is read as the call staying as it was.
            var reportedStateName = normalizeState(call.state);
            var previous = activeCalls[call.callId] || (callsBeforeLookup && callsBeforeLookup[call.callId]);
            var stateName = previous
                ? resolveReportedState(normalizeState(previous.state), reportedStateName)
                : reportedStateName;

            if (stateName !== reportedStateName) {
                reportDiagnostic('info', 'stale-call-state-ignored',
                    'A report that the call is ' + reportedStateName + ' was ignored; the call is already ' + stateName + '.',
                    call.callId);
                call.state = stateName;
            }

            var outcome = reconcileAgentHold(stateName, call.isOnHold, isAgentHeld(agentHolds, call.callId), holdIsPerformedHere());

            rememberAgentHold(agentHolds, call.callId, outcome.agentHeld);

            if (outcome.stateName !== stateName) {
                reportDiagnostic('info', 'agent-hold-kept',
                    'A report that the call is ' + stateName + ' did not end the hold the agent placed.', call.callId);
                call.state = outcome.stateName;
            }

            call.isOnHold = outcome.isOnHold;
        }

        // Whether muting a call is done by this browser -- it disables the microphone it sends -- so the provider cannot
        // see it: a call placed here, or any call whose audio is in the browser.
        function muteIsPerformedHere(call) {
            return !!(call && call.browserOriginated) || holdIsPerformedHere();
        }

        // Applies the agent's own mute to a report of a call, so a report that the call is unmuted -- which is every
        // report once the provider never saw the mute -- does not turn the agent's microphone back on (see
        // soft-phone/agent-mute.js).
        function applyAgentMute(call) {
            var agentMuted = isAgentMuted(agentMutes, call.callId);
            var outcome = reconcileAgentMute(call.isMuted, agentMuted, muteIsPerformedHere(call));

            if (outcome.isMuted !== !!call.isMuted && agentMuted) {
                reportDiagnostic('info', 'agent-mute-kept',
                    'A report that the call is unmuted did not end the mute the agent placed.', call.callId);
            }

            rememberAgentMute(agentMutes, call.callId, outcome.agentMuted);
            call.isMuted = outcome.isMuted;
        }

        function upsertActiveCall(call, select) {
            if (!call || !call.callId) {
                return;
            }

            carryCallParty(callParties, call);
            applyAgentHold(call);
            applyAgentMute(call);
            rememberExtensionCall(call);
            carryCallContext(callContexts, call);
            // A provider that keeps no conference on its calls reports a merged call as a call of its own.
            applyConferenceMemory(conferenceMemory, call);

            var stateName = normalizeState(call.state);

            if (!isActive(stateName)) {
                removeActiveCall(call.callId);

                return;
            }

            activeCalls[call.callId] = call;

            if (select || !currentCall || currentCall.callId === call.callId) {
                currentCall = call;
            }
        }

        // ---- Layout persistence and dragging ----

        function loadLayout() {
            try {
                var layout = JSON.parse(localStorage.getItem(storageKey)) || {};

                if (Object.prototype.hasOwnProperty.call(layout, 'phoneNumber')) {
                    localStorage.removeItem(storageKey);

                    return {};
                }

                return layout;
            } catch (e) {
                return {};
            }
        }

        function saveLayout(patch) {
            try {
                var layout = loadLayout();
                Object.assign(layout, patch);
                localStorage.setItem(storageKey, JSON.stringify(layout));
            } catch (e) {
                // Ignore storage errors (for example private browsing).
            }
        }

        function applyRootPosition(left, top) {
            rootElement.style.left = left + 'px';
            rootElement.style.top = top + 'px';
            rootElement.style.right = 'auto';
            rootElement.style.bottom = 'auto';
        }

        function getAvailablePositionRange() {
            var toggleRect = rootElement.getBoundingClientRect();
            var toggleWidth = toggleRect.width || 56;
            var toggleHeight = toggleRect.height || 56;
            var margin = 8;

            // Keep the toggle on screen so the widget can be dragged to any edge, including the far
            // right and over other widgets such as the AI chat widget.
            var maxLeft = Math.max(margin, window.innerWidth - toggleWidth - margin);
            var maxTop = Math.max(margin, window.innerHeight - getActionBarHeight() - toggleHeight - margin);
            var minLeft = margin;
            var minTop = margin;

            if (dom.panel && !dom.panel.hidden) {
                var panelRect = dom.panel.getBoundingClientRect();
                var panelWidth = panelRect.width || toggleWidth;
                var panelHeight = panelRect.height || 0;

                // The panel is anchored to the right of the toggle and floats above it, so it extends
                // to the left and up. Keep the panel within the viewport so its header stays grabbable.
                minLeft = Math.min(maxLeft, Math.max(margin, panelWidth - toggleWidth + margin));
                minTop = Math.min(maxTop, panelHeight + (2.5 * margin));
            }

            return {
                minLeft: minLeft,
                minTop: minTop,
                maxLeft: maxLeft,
                maxTop: maxTop
            };
        }

        // Admin edit pages fix their Save and Cancel buttons to the bottom of the screen in Orchard Core's action bar.
        // A dragged or restored phone stays above that bar, so it never covers those buttons.
        function getActionBarHeight() {
            var actionBar = document.querySelector('.action-bar-bottom');

            // A hidden bar measures 0, so it reserves nothing.
            return actionBar ? actionBar.getBoundingClientRect().height : 0;
        }

        function clampPosition(left, top) {
            var range = getAvailablePositionRange();

            return {
                left: clamp(left, range.minLeft, range.maxLeft),
                top: clamp(top, range.minTop, range.maxTop)
            };
        }

        function createStoredPosition(left, top) {
            var range = getAvailablePositionRange();
            var leftSpan = Math.max(0, range.maxLeft - range.minLeft);
            var topSpan = Math.max(0, range.maxTop - range.minTop);

            return {
                left: left,
                top: top,
                leftRatio: leftSpan === 0 ? 0 : (left - range.minLeft) / leftSpan,
                topRatio: topSpan === 0 ? 0 : (top - range.minTop) / topSpan
            };
        }

        function resolveStoredPosition(storedPosition) {
            if (!storedPosition) {
                return null;
            }

            var range = getAvailablePositionRange();
            var left = Number(storedPosition.left);
            var top = Number(storedPosition.top);
            var leftRatio = Number(storedPosition.leftRatio);
            var topRatio = Number(storedPosition.topRatio);

            if (Number.isFinite(leftRatio)) {
                left = range.minLeft + Math.max(0, range.maxLeft - range.minLeft) * leftRatio;
            }

            if (Number.isFinite(topRatio)) {
                top = range.minTop + Math.max(0, range.maxTop - range.minTop) * topRatio;
            }

            if (!Number.isFinite(left) || !Number.isFinite(top)) {
                return null;
            }

            return clampPosition(left, top);
        }

        function persistPosition() {
            var rect = rootElement.getBoundingClientRect();

            saveLayout({
                position: createStoredPosition(rect.left, rect.top)
            });
        }

        function applyDefaultPosition() {
            // Place the soft phone beside the AI chat widget, when present, so they do not overlap.
            var chatToggle = document.querySelector('.ai-chat-widget-toggle');

            if (!chatToggle) {
                return;
            }

            var chatRect = chatToggle.getBoundingClientRect();
            var size = rootElement.getBoundingClientRect();
            var width = size.width || 56;
            var left = chatRect.left - width - 14;

            if (left < 8) {
                left = chatRect.right + 14;
            }

            var position = clampPosition(left, chatRect.top);
            applyRootPosition(position.left, position.top);
        }

        function restoreLayout() {
            var layout = loadLayout();

            if (typeof layout.activeTab === 'string' && layout.activeTab.length) {
                activeTab = layout.activeTab;
            }

            // Embedded in the standalone /softphone page: the phone always renders open and full-window (the page
            // CSS pins it), so ignore the saved floating open/position state -- the phone is not a draggable
            // bubble here, and applying a stored corner position would fight the page layout.
            if (isEmbedded) {
                if (dom.panel) {
                    dom.panel.hidden = false;
                }

                return;
            }

            if (layout.open && dom.panel) {
                dom.panel.hidden = false;
            }

            if (layout.position && isFiniteNumber(Number(layout.position.left))) {
                var position = resolveStoredPosition(layout.position);

                if (position) {
                    applyRootPosition(position.left, position.top);
                }
            } else {
                applyDefaultPosition();
            }
        }

        function restorePosition() {
            var layout = loadLayout();

            if (layout.position) {
                var storedPosition = resolveStoredPosition(layout.position);

                if (storedPosition) {
                    applyRootPosition(storedPosition.left, storedPosition.top);

                    return;
                }
            }

            if (rootElement.style.left) {
                var rect = rootElement.getBoundingClientRect();
                var position = clampPosition(rect.left, rect.top);
                applyRootPosition(position.left, position.top);
            }
        }

        function attachDrag(handle, dragOptions) {
            if (!handle) {
                return;
            }

            dragOptions = dragOptions || {};
            var pointerId = null;
            var startX = 0;
            var startY = 0;
            var startLeft = 0;
            var startTop = 0;
            var dragged = false;

            function onMove(event) {
                if (pointerId === null || event.pointerId !== pointerId) {
                    return;
                }

                var deltaX = event.clientX - startX;
                var deltaY = event.clientY - startY;

                if (!dragged && Math.hypot(deltaX, deltaY) < 4) {
                    return;
                }

                dragged = true;
                var position = clampPosition(startLeft + deltaX, startTop + deltaY);
                applyRootPosition(position.left, position.top);
            }

            function onUp() {
                if (pointerId === null) {
                    return;
                }

                document.removeEventListener('pointermove', onMove);
                document.removeEventListener('pointerup', onUp);
                document.removeEventListener('pointercancel', onUp);
                rootElement.classList.remove('telephony-soft-phone--dragging');
                pointerId = null;

                if (dragged) {
                    persistPosition();

                    if (dragOptions.suppressClick) {
                        suppressToggleClick = true;
                    }
                }
            }

            handle.addEventListener('pointerdown', function (event) {
                if (event.button !== 0) {
                    return;
                }

                if (dragOptions.ignoreButtons && event.target.closest('button, a, input, textarea, select')) {
                    return;
                }

                var rect = rootElement.getBoundingClientRect();
                applyRootPosition(rect.left, rect.top);
                pointerId = event.pointerId;
                dragged = false;
                startX = event.clientX;
                startY = event.clientY;
                startLeft = rect.left;
                startTop = rect.top;
                rootElement.classList.add('telephony-soft-phone--dragging');
                document.addEventListener('pointermove', onMove);
                document.addEventListener('pointerup', onUp);
                document.addEventListener('pointercancel', onUp);
            });
        }

        // ---- Rendering ----

        function updateTabs() {
            dom.tabs.forEach(function (tab) {
                var selected = tab.getAttribute('data-telephony-tab') === activeTab;
                tab.classList.toggle('is-active', selected);
                tab.setAttribute('aria-selected', selected ? 'true' : 'false');
            });
        }

        function persistActiveTab() {
            saveLayout({ activeTab: activeTab });
        }

        function setActiveTab(tab) {
            activeTab = tab;
            persistActiveTab();
            render();

            if (tab === 'history') {
                loadHistory();
            } else if (tab === 'voicemail') {
                // Voicemails stay unread until the caller opens one (clicks its body); opening the list no longer
                // marks them all read.
                loadVoicemails();
            } else if (tab === 'diagnostics') {
                // Start the live microphone level meter and refresh the readout while the tab is open.
                startMicMeter();
                updateDiagnosticsReadout();
            }

            // The mic meter only needs to run while the Diagnostics tab is visible.
            if (tab !== 'diagnostics') {
                stopMicMeter();
            }
        }

        function renderActiveCalls() {
            if (!dom.activeCalls || !dom.activeCallsList) {
                return;
            }

            // A participant who left while their leg carries the agent in the conference is not listed.
            var calls = visibleConferenceCalls(conferenceMemory, getActiveCalls());
            // While a call is being added the held call stays in sight, so the agent knows who is waiting.
            show(dom.activeCalls, calls.length > 1 || !!addingCall || calls.some(function (call) { return metadataBoolean(call, 'isConference'); }));

            var plan = currentMergePlan();
            var canMergeCalls = has(CAPABILITIES.Merge);

            // A checkbox beside every line, the conference's participants, the other calls, and the Merge action for
            // the ticked ones (see soft-phone/conference.js).
            dom.activeCallsList.innerHTML = buildActiveCallsHtml({
                calls: calls.map(function (call) {
                    var callId = call.callId || '';
                    var lineState = normalizeState(call.state);

                    // Each line keeps its own clock from the first moment it was seen connected, current or not.
                    // A line whose number is still ringing has nobody on it yet: no clock, and nothing to merge.
                    var lineAnswered = (lineState === 'Connected' || lineState === 'OnHold') && !remotePartyRinging(call);

                    callConnectedAt[callId] = connectedAtFor(
                        lineAnswered,
                        callConnectedAt[callId],
                        Date.now());

                    return {
                        callId: callId,
                        number: lineLabel(call),
                        state: lineStateText(call),
                        stateKind: lineStateKind(call),
                        elapsed: lineElapsedText(callId),
                        current: !!(currentCall && currentCall.callId === callId),
                        // A line still connecting or ringing cannot be merged: nobody has answered it yet.
                        selectable: canMergeCalls && canConferenceCall(call) && lineAnswered,
                        unselectableReason: !canConferenceCall(call) ? 'browser-call' : lineAnswered ? '' : 'not-answered',
                        selected: !!conferenceSelections[callId],
                        inConference: metadataBoolean(call, 'isConference'),
                        canHangup: has(CAPABILITIES.Hangup)
                    };
                }),
                merge: {
                    offered: plan.offered && canMergeCalls,
                    canMerge: plan.canMerge,
                    selectedCount: plan.selectedCount,
                    addsToConference: plan.addsToConference,
                    allSelected: plan.allSelected,
                    blocked: canMergeCalls ? plan.blocked : '',
                    numbers: plan.calls.map(function (call) {
                        return lineLabel(call);
                    })
                }
            }, strings, escapeHtml);

            Array.prototype.forEach.call(dom.activeCallsList.querySelectorAll('[data-telephony-call-select]'), function (button) {
                button.addEventListener('click', function () {
                    var callId = button.getAttribute('data-telephony-call-select');

                    if (activeCalls[callId]) {
                        selectCurrentCall(activeCalls[callId]);
                        render();
                    }
                });
            });

            Array.prototype.forEach.call(dom.activeCallsList.querySelectorAll('[data-telephony-conference-call]'), function (checkbox) {
                checkbox.addEventListener('change', function () {
                    var callId = checkbox.getAttribute('data-telephony-conference-call');

                    if (checkbox.checked) {
                        conferenceSelections[callId] = true;
                        selectCurrentCall(activeCalls[callId]);
                    } else {
                        delete conferenceSelections[callId];
                    }

                    render();
                });
            });

            Array.prototype.forEach.call(dom.activeCallsList.querySelectorAll('[data-telephony-merge-select-all]'), function (checkbox) {
                checkbox.addEventListener('change', function () {
                    conferenceSelections = {};

                    if (checkbox.checked) {
                        plan.eligibleCallIds.forEach(function (callId) {
                            conferenceSelections[callId] = true;
                        });
                    }

                    render();
                });
            });

            Array.prototype.forEach.call(dom.activeCallsList.querySelectorAll('[data-telephony-participant-hangup]'), function (button) {
                button.disabled = !!activeCommand;
                button.addEventListener('click', function () {
                    hangupParticipant(button.getAttribute('data-telephony-participant-hangup'));
                });
            });

            Array.prototype.forEach.call(dom.activeCallsList.querySelectorAll('[data-telephony-merge-calls]'), function (button) {
                button.disabled = !!activeCommand || !plan.canMerge;
                button.addEventListener('click', merge);
            });
        }

        // The number field: the current call's label or number, the number being dialed, or the agent's own entry. A
        // call's label is shown for that call only, so it goes when the call does, even while a held call with nothing
        // of its own to show is current again (see soft-phone/dial-target.js).
        function renderNumberField(stateName, active) {
            if (currentCall && active) {
                // The dial has materialized into a real call, so the pending-dial state is done. Clear it now rather than
                // letting its 30s timer keep it alive, or the old number would come back over a fresh entry.
                clearPendingDial();
            }

            // Add call gave the agent an empty field for the number to add: the held call's label never comes back over it.
            if (addingCall) {
                return;
            }

            var field = planNumberField({
                callId: currentCall ? currentCall.callId : '',
                stateName: stateName,
                peerNumber: currentCall ? getPeerNumber(currentCall) : '',
                // A call to an extension is shown as the person it rings, never run through the number formatter.
                extensionLabel: currentCall && callExtensionNumber(currentCall) ? callDisplayLabel(currentCall) : '',
                agentEntered: numberEnteredByAgent,
                isCallDisplay: numberIsCallDisplay,
                displayCallId: numberDisplayCallId,
                pendingDial: pendingDial,
                pendingDialNumber: pendingDialNumber
            });

            if (field.action === 'clear') {
                clearNumberInput();

                return;
            }

            if (field.action === 'keep') {
                return;
            }

            // Never an id in the field: a call whose report names nobody shows nothing rather than its own id.
            if (!friendlyCallLabel(field.value, '')) {
                return;
            }

            if (field.action === 'label') {
                dom.number.value = field.value;
            } else {
                setNumberDisplay(field.value);
            }

            numberIsCallDisplay = true;
            numberDisplayCallId = field.callId;

            if (field.action !== 'pending') {
                numberEnteredByAgent = false;
            }
        }

        // Which in-call controls to show for the current call (see soft-phone/in-call-controls.js).
        function inCallControlsFor(stateName, active, transferOpen, selectedConferenceCallIds) {
            var visibleCalls = visibleConferenceCalls(conferenceMemory, getActiveCalls());
            var isConference = metadataBoolean(currentCall, 'isConference');

            return planInCallControls({
                active: active,
                stateName: stateName,
                muted: !!(currentCall && currentCall.isMuted),
                // A ringing inbound offer is answered or declined through the incoming panel, so the call controls wait
                // until that call actually connects rather than sitting beside the answer and decline actions.
                ringingOffer: isRingingInbound() && !incomingHandled,
                lineCount: getActiveCalls().length,
                isConference: isConference,
                conferenceParties: isConference && currentCall
                    ? conferenceCallsOf(currentCall.callId).filter(function (call) { return visibleCalls.indexOf(call) !== -1; }).length
                    : 0,
                keypadOpen: keypadOpen,
                addingCall: !!addingCall,
                transferOpen: transferOpen,
                numberIsCallDisplay: numberIsCallDisplay,
                canHold: has(CAPABILITIES.Hold),
                canResume: has(CAPABILITIES.Resume),
                canMute: has(CAPABILITIES.Mute),
                canHangup: has(CAPABILITIES.Hangup),
                canDial: has(CAPABILITIES.Dial),
                canTransfer: transferModes(capabilities).length > 0 &&
                    (!isConference || (selectedConferenceCallIds || []).length === 1)
            });
        }

        function applyInCallControls(controls) {
            var inConference = controls.endAll.kind === 'conference';

            show(dom.callControls, controls.callControls);
            show(dom.callOptions, controls.options);
            show(dom.dialRow, controls.dial || controls.cancelAdd);
            show(dom.dial, controls.dial);
            show(dom.addCallCancel, controls.cancelAdd);
            show(dom.mute, controls.mute.visible && !controls.mute.pressed);
            show(dom.unmute, controls.mute.visible && controls.mute.pressed);
            show(dom.hold, controls.hold.visible && !controls.hold.pressed);
            show(dom.resume, controls.hold.visible && controls.hold.pressed);
            show(dom.keypadToggle, controls.keypad.visible);
            show(dom.hangup, controls.hangup.visible);
            show(dom.transfer, controls.transfer);
            show(dom.addCall, controls.addCall.visible);
            show(dom.hangupAll, controls.endAll.visible);

            if (dom.keypadToggle) {
                dom.keypadToggle.setAttribute('aria-pressed', controls.keypad.pressed ? 'true' : 'false');
                dom.keypadToggle.title = controls.keypad.pressed
                    ? (strings.hideKeypad || 'Hide the keypad')
                    : (strings.showKeypad || 'Show the keypad to send digits');
            }

            // In a conference the others stay in, Hang up is the agent leaving it.
            var leave = controls.hangup.kind === 'leave';
            var hangupText = leave ? (strings.leaveConference || 'Leave') : (strings.hangup || 'Hang up');

            if (dom.hangup) {
                dom.hangup.setAttribute('aria-label', hangupText);
                dom.hangup.title = leave
                    ? (strings.leaveConferenceTitle || 'Leave the conference. The others stay connected.')
                    : hangupText;
            }

            if (dom.hangupLabel) {
                dom.hangupLabel.textContent = hangupText;
            }

            var endAllText = inConference ? (strings.endForAll || 'End for all') : (strings.endAllCalls || 'End all');

            if (dom.hangupAll) {
                dom.hangupAll.setAttribute('aria-label', endAllText);
                dom.hangupAll.title = inConference
                    ? (strings.endForAllTitle || 'End the conference for everyone in it')
                    : (strings.endAllCallsTitle || 'Hang up every call');
            }

            if (dom.hangupAllLabel) {
                dom.hangupAllLabel.textContent = endAllText;
            }
        }

        function currentMergePlan() {
            return planMerge(visibleConferenceCalls(conferenceMemory, getActiveCalls()), conferenceSelections, {
                stateOf: function (call) { return normalizeState(call && call.state); },
                isConference: function (call) { return metadataBoolean(call, 'isConference'); }
            });
        }

        // Whether the other party of a call is still being rung: the agent's leg is up, the number is not.
        function remotePartyRinging(call) {
            return !!(call && call.callId) && isRemotePartyRinging(remoteParties, call.callId, Date.now());
        }

        // Plays the ringback while the number the agent is on rings, and stops it the moment it answers, goes, the agent
        // hangs up, holds it or moves to another call. Called on every render; start() and stop() are idempotent, and
        // each start and stop is reported once.
        function syncRingback() {
            var plan = planRingback(remoteParties, currentCall ? {
                callId: currentCall.callId,
                state: normalizeState(currentCall.state),
                isOnHold: !!currentCall.isOnHold,
                browserOriginated: !!currentCall.browserOriginated
            } : null, {
                nowMs: Date.now(),
                isHeld: !!(currentCall && isAgentHeld(agentHolds, currentCall.callId))
            });

            if (plan.play) {
                if (ringbackCallId !== currentCall.callId) {
                    stopRingback(ringbackCallId ? 'other-call' : '');
                    ringbackCallId = currentCall.callId;
                    ringback.start();
                    reportDiagnostic('info', 'ringback-started',
                        'The number is ringing; playing a ringback tone until it answers.', ringbackCallId);
                }

                scheduleRingbackExpiry(ringbackTimeLeftMs(remoteParties, ringbackCallId, Date.now()));

                return;
            }

            // The plan is about the call shown now; a ringback for a call that ended or is no longer shown says so.
            var reason = plan.reason;

            if (ringbackCallId && !activeCalls[ringbackCallId]) {
                reason = 'call-ended';
            } else if (ringbackCallId && (!currentCall || currentCall.callId !== ringbackCallId)) {
                reason = 'other-call';
            } else if (hubReconnecting && reason === 'not-ringing') {
                reason = 'hub-lost';
            }

            stopRingback(reason);
        }

        function stopRingback(reason) {
            if (ringbackExpiryTimer) {
                window.clearTimeout(ringbackExpiryTimer);
                ringbackExpiryTimer = null;
            }

            if (!ringbackCallId) {
                return;
            }

            var callId = ringbackCallId;

            ringbackCallId = null;
            ringback.stop();
            reportDiagnostic('info', 'ringback-stopped', 'Ringback stopped: ' + (reason || 'stopped') + '.', callId);
        }

        // A ringback the server never ends stops by itself (RINGBACK_MAX_MS); nothing else would render at that moment.
        function scheduleRingbackExpiry(timeLeftMs) {
            if (ringbackExpiryTimer || typeof timeLeftMs !== 'number') {
                return;
            }

            ringbackExpiryTimer = window.setTimeout(function () {
                ringbackExpiryTimer = null;
                render();
            }, timeLeftMs + 50);
        }

        function render() {
            renderIncoming();
            syncRingback();
            ensureActiveTab();
            renderExtensionHint();

            // The mic-permission Retry affordance (item 9) is shown whenever a permission/device issue is
            // outstanding, independent of the connection state below.
            if (dom.micRetry) {
                show(dom.micRetry, !!micPermissionState);
            }

            // The gated Diagnostics tab is shown only when diagnostics are enabled (site setting or ?diag=1).
            if (dom.diagnosticsTab) {
                show(dom.diagnosticsTab, diagnosticsEnabled);
            }

            // The header gear opens the settings overlay, offered only when the soft phone uses browser audio
            // (the only setting today is audio device selection).
            if (dom.settingsToggle) {
                show(dom.settingsToggle, isBrowserAudioEnabled());
            }

            // The settings overlay replaces the body/footer while open (like the connect panel). The header
            // stays visible so the gear, back, and close controls remain reachable.
            if (settingsOpen && isBrowserAudioEnabled()) {
                show(dom.settingsPanel, true);
                show(dom.connectPanel, false);
                show(dom.unavailable, false);
                setBodyVisible(false);
                show(dom.footer, false);

                return;
            }

            if (dom.settingsPanel) {
                show(dom.settingsPanel, false);
            }

            var stateName = currentCall ? normalizeState(currentCall.state) : 'Idle';
            var active = isActive(stateName);
            var connected = stateName === 'Connected';
            var liveMedia = connected || stateName === 'OnHold';
            var canDial = !active || stateName === 'OnHold';
            var selectedConferenceCallIds = Object.keys(conferenceSelections).filter(function (callId) {
                return !!activeCalls[callId];
            });
            // A transfer being asked for, or a consult under way, keeps the panel up while its consult call connects.
            var transferBusy = transferPanel.isBusy();

            if (transferPanel.isOpen() && !liveMedia && !transferBusy) {
                transferPanel.close();
            }

            var transferOpen = transferPanel.isOpen();

            // A call being added is over once the held call it was added to is gone, and the keypad closes with the call.
            if (addingCall && !activeCalls[addingCall.heldCallId]) {
                addingCall = null;
            }

            if (!active) {
                keypadOpen = false;
            }

            var controls = inCallControlsFor(stateName, active, transferOpen, selectedConferenceCallIds);

            renderActiveCalls();
            show(dom.transferPanel, transferOpen && (liveMedia || transferBusy));
            show(dom.keypadPanel, controls.showKeypad);

            if (dom.transfer) {
                var transferButtonText = transferOpen
                    ? (strings.keypad || 'Keypad')
                    : (strings.transfer || 'Transfer');

                dom.transfer.title = transferButtonText;
                dom.transfer.setAttribute('aria-label', transferButtonText);
            }

            if (dom.transferIcon) {
                dom.transferIcon.className = transferOpen
                    ? 'fa-solid fa-grip'
                    : 'fa-solid fa-arrow-right-arrow-left';
            }

            if (dom.transferLabel) {
                dom.transferLabel.textContent = transferOpen
                    ? (strings.keypad || 'Keypad')
                    : (strings.transfer || 'Transfer');
            }

            if (dom.toggleIcon) {
                dom.toggleIcon.className = 'fa-solid fa-phone';
            }

            var canDisconnectProvider = connectionStatusResolved &&
                requiresAuthentication &&
                isConnected &&
                isOAuth2Authentication();

            show(dom.disconnect, canDisconnectProvider);

            if (dom.disconnect) {
                dom.disconnect.disabled = !!authActionPending;
            }

            if (dom.connect) {
                dom.connect.disabled = !!authActionPending;
            }

            var notAvailable = connectionStatusResolved && !isAvailable;
            var needsConnect = connectionStatusResolved && isAvailable && requiresAuthentication && !isConnected;

            // Pending: the provider and connection status have not resolved yet. Keep the keypad and the
            // status messages hidden so the widget never briefly flashes the keypad before the real state
            // (unavailable, connect, or operating) is known.
            if (!connectionStatusResolved && !active) {
                show(dom.unavailable, false);
                show(dom.connectPanel, false);
                showView(null);
                setBodyVisible(false);
                show(dom.footer, hasExtensionTabs());
                updateTabs();

                return;
            }

            // Unavailable: no provider configured. Keep contributed tabs reachable.
            if (notAvailable && !active) {
                var showUnavailable = isTelephonyTab(activeTab);

                if (dom.unavailableText) {
                    dom.unavailableText.textContent = strings.notConfigured || 'No telephony provider is configured.';
                }

                setBodyVisible(true);
                show(dom.unavailable, showUnavailable);
                show(dom.connectPanel, false);
                showView(showUnavailable ? null : activeTab);
                show(dom.footer, hasExtensionTabs());
                updateTabs();
                setStatus(strings.notReady || 'Not Ready');
                syncViewHeight();

                return;
            }

            show(dom.unavailable, false);

            // Needs a per-user connection (for example OAuth). Keep contributed tabs reachable. The body is
            // collapsed while the connect panel is shown so the widget keeps its normal height instead of
            // stacking the connect panel above an empty, height-reserving body.
            if (needsConnect && !active) {
                var showConnect = isTelephonyTab(activeTab);

                show(dom.connectPanel, showConnect);
                setBodyVisible(!showConnect);
                showView(showConnect ? null : activeTab);
                show(dom.footer, hasExtensionTabs());
                updateTabs();
                setStatus(strings.notConnected || 'Not connected');

                if (!showConnect) {
                    syncViewHeight();
                }

                return;
            }

            show(dom.connectPanel, false);
            setBodyVisible(true);

            // Operating state: show the footer tabs and the selected view (keypad or recent calls).
            show(dom.footer, true);
            updateTabs();
            showView(activeTab);

            if (currentCall) {
                clearPendingDial();
            }

            var baseStatus = currentCall
                ? statusTextForCall(currentCall)
                : (pendingDial ? (strings.connecting || 'Connecting') : (strings.idle || 'Ready'));

            // The agent answered -- the phone is registering, accepting, or waiting for the call to connect: say so,
            // rather than "Ringing" on.
            if (currentCall && isRingingInbound() && (answerInProgress() || incomingHandled)) {
                baseStatus = strings.connecting || 'Connecting';
            }

            // Degraded-state overlays (item 6). A hub or media reconnect takes precedence so the agent sees the
            // soft phone is trying to recover; a measured poor connection is surfaced while media is live. Both
            // signals are toggled only on a real state change, so the status does not flap.
            if (hubReconnecting || mediaReconnecting) {
                baseStatus = pageSession().isEnded()
                    ? strings.signedOut || 'Signed out'
                    : strings.reconnecting || 'Reconnecting...';
            } else if (connectionQualityPoor && liveMedia) {
                baseStatus = strings.poorConnection || 'Poor connection';
            }

            // The elapsed time of the current call, from the first moment it was seen connected. Recorded here,
            // in the one place every call state passes through -- server-tracked and browser-originated alike --
            // so the clock is the same however the call was placed.
            if (currentCall && currentCall.callId) {
                // A number still ringing has not been talked to yet: its clock starts when it answers.
                callConnectedAt[currentCall.callId] = connectedAtFor(
                    (stateName === 'Connected' || stateName === 'OnHold') && !remotePartyRinging(currentCall),
                    callConnectedAt[currentCall.callId],
                    Date.now());
            }

            setStatus(formatCallStatus(baseStatus, currentCallElapsedSeconds()));
            scheduleCallTimer();

            if (dom.number) {
                renderNumberField(stateName, active);
            }

            // The number field may have just stopped showing the call, which is what offers the dial button on hold.
            controls = inCallControlsFor(stateName, active, transferOpen, selectedConferenceCallIds);
            applyInCallControls(controls);

            if (dom.number) {
                // While a call is being added the field is the agent's from the start, even before the hold lands.
                var numberDisabled = (!canDial && !addingCall) || !!activeCommand || (pendingDial && !currentCall);

                if (telInput && typeof telInput.setDisabled === 'function') {
                    telInput.setDisabled(numberDisabled);
                } else {
                    dom.number.disabled = numberDisabled;
                }

                if (dom.dialModeToggle) {
                    dom.dialModeToggle.disabled = numberDisabled;
                }
            }

            [
                dom.dial,
                dom.hangup,
                dom.hold,
                dom.resume,
                dom.mute,
                dom.unmute,
                dom.transfer,
                dom.hangupAll,
                dom.keypadToggle,
                dom.addCallCancel
            ].forEach(function (button) {
                if (button) {
                    button.disabled = !!activeCommand;
                }
            });

            if (dom.addCall) {
                // Left focusable while it cannot be used, so its title says why; a press says so too.
                dom.addCall.disabled = !!activeCommand;
                dom.addCall.setAttribute('aria-disabled', controls.addCall.disabledReason ? 'true' : 'false');
                dom.addCall.title = controls.addCall.disabledReason
                    ? (strings.addCallNeedsHold || 'This phone cannot hold the call, so another call cannot be added.')
                    : (strings.addCallTitle || 'Put this call on hold and dial another number');
            }

            dom.keys.forEach(function (button) {
                button.disabled = (active && stateName !== 'Connected' && stateName !== 'OnHold') || !!activeCommand;
            });

            // Add call puts the cursor in the empty field as soon as it takes input (the hold's round trip disables it).
            if (addingCall && addingCall.focus && dom.number && !dom.number.disabled && !dom.number.hidden) {
                addingCall.focus = false;
                dom.number.focus();
            }

            syncViewHeight();
        }

        // ---- Call operations ----

        function applyCommandResult(result) {
            if (!result) {
                return false;
            }

            if (result.succeeded === false) {
                showError(result.error || (strings.failed || 'Call failed'));

                return false;
            }

            showError(null);

            if (result.call) {
                var resultState = normalizeState(result.call.state);
                var ended = resultState === 'Disconnected' || resultState === 'Failed';
                var shownBeforeCommand = shownCallsSnapshot();

                upsertActiveCall(result.call, true);
                render();
                // A call the command ended is handed to the media as ended, so the leg carrying it is hung up even when
                // the call now current is another one -- a call placed from the keypad, which the media must not touch.
                notifyBrowserAudio(ended ? result.call : currentCall, shownBeforeCommand);
                scheduleActiveCallsRefresh();
            }

            return true;
        }

        function applyActiveCallsLookup(result, expectedRevision) {
            if (!result || result.succeeded === false) {
                return null;
            }

            if (expectedRevision !== callStateRevision) {
                return currentCall;
            }

            // Before the browser-placed calls are carried over, drop any the SDK no longer has, and tell the server
            // which are still up.
            reconcileShownBrowserCalls();
            reportBrowserCallsAlive();

            var calls = result.calls || [];
            var previousCallId = currentCall ? currentCall.callId : null;

            // The server does not track browser-originated calls, so a server active-calls lookup must not
            // erase them; carry them over so a poll during a live browser call cannot blank the UI.
            var preservedBrowserCalls = Object.keys(activeCalls)
                .map(function (id) { return activeCalls[id]; })
                .filter(function (call) { return call && call.browserOriginated; });

            // The list replaces the calls wholesale, but what the phone already knew about each call still decides how
            // a stale report about it is read.
            var shownBeforeLookup = activeCalls;
            callsBeforeLookup = activeCalls;
            activeCalls = {};

            try {
                calls.forEach(function (call) {
                    var plan = planServerCallReport(call);

                    if (plan === 'keep-ringing') {
                        // The offer's ringing copy stays as it was; the live report waits for an accept.
                        if (callsBeforeLookup && callsBeforeLookup[call.callId]) {
                            upsertActiveCall(callsBeforeLookup[call.callId], false);
                        }

                        return;
                    }

                    if (plan === 'apply') {
                        upsertActiveCall(call, false);
                    }
                });

                preservedBrowserCalls.forEach(function (call) {
                    upsertActiveCall(call, false);
                });
            } finally {
                callsBeforeLookup = null;
            }

            // A held call the server no longer reports is over; its hold goes with it, and its place in a conference.
            pruneAgentHolds(agentHolds, Object.keys(activeCalls));
            pruneAgentMutes(agentMutes, Object.keys(activeCalls));
            Object.keys(conferenceMemory.members).forEach(function (callId) {
                if (!activeCalls[callId]) {
                    forgetConferenceCall(conferenceMemory, callId);
                }
            });
            Object.keys(callContexts).forEach(function (callId) {
                if (!activeCalls[callId]) {
                    forgetCallContext(callContexts, callId);
                }
            });

            currentCall = previousCallId && activeCalls[previousCallId]
                ? activeCalls[previousCallId]
                : getActiveCalls()[0] || null;

            if (!currentCall) {
                incomingHandled = false;
            }

            render();
            // An empty list ends only a leg whose call the phone was showing and no longer is: a dialer leg the server
            // does not list yet is the call the agent just answered (see soft-phone/call-legs.js).
            notifyBrowserAudio(currentCall, shownBeforeLookup);

            // Do NOT tear down the browser registration when the last call ends: the soft phone stays registered
            // with the provider so it can receive the next inbound extension/queue call while idle. The
            // registration is released only on an explicit disconnect/sign-out or when the hub connection closes.

            scheduleActiveCallsRefresh();

            return currentCall;
        }

        function refreshActiveCalls() {
            if (!connection) {
                return Promise.resolve(null);
            }

            var expectedRevision = callStateRevision;

            return connection.invoke('GetActiveCalls').then(function (result) {
                return applyActiveCallsLookup(result, expectedRevision);
            });
        }

        function clearActiveCallsRefresh() {
            if (!activeCallsRefreshTimer) {
                return;
            }

            window.clearTimeout(activeCallsRefreshTimer);
            activeCallsRefreshTimer = null;
        }

        // Whether the media session holds an answered leg of a platform call that no reported call accounts for: a dialer
        // leg parked or just joined to its customer, whose report is on its way -- or was missed.
        function holdsUnreportedLiveLeg() {
            return !!browserAudioSession && typeof browserAudioSession.holdsUnreportedLiveLeg === 'function' &&
                browserAudioSession.holdsUnreportedLiveLeg();
        }

        function scheduleActiveCallsRefresh() {
            clearActiveCallsRefresh();

            // A live leg with nothing on screen keeps the list read too, so a call whose report was missed comes back
            // on its own, with its buttons, instead of after a reload (see soft-phone/call-legs.js).
            if (!connection || !needsCallListResync(getActiveCalls().length, holdsUnreportedLiveLeg())) {
                return;
            }

            activeCallsRefreshTimer = window.setTimeout(function () {
                activeCallsRefreshTimer = null;

                refreshActiveCalls().catch(function (error) {
                    showError(error && error.message ? error.message : String(error));
                    scheduleActiveCallsRefresh();
                });
            }, config.activeCallRefreshInterval || 5000);
        }

        function invoke(method, payload) {
            if (!connection) {
                return Promise.reject(new Error('Not connected.'));
            }

            if (activeCommand) {
                return Promise.resolve(null);
            }

            activeCommand = method;
            render();

            return connection.invoke(method, payload).then(function (result) {
                applyCommandResult(result);

                return result;
            }).catch(function (error) {
                showError(error && error.message ? error.message : String(error));

                throw error;
            }).finally(function () {
                activeCommand = null;
                render();
            });
        }

        function currentCallId() {
            return currentCall ? currentCall.callId : null;
        }

        function currentCallReference() {
            var id = currentCallId();

            if (!id) {
                return null;
            }

            return {
                callId: id,
                metadata: currentCall && currentCall.metadata ? currentCall.metadata : null
            };
        }

        // The tenant's own outbound caller ids: a call added from the keypad to one of them only rings the tenant back.
        function ownOutboundNumbers() {
            return [browserAudioSession && browserAudioSession.outboundCallerId].filter(Boolean);
        }

        function dial() {
            // An extension is read from what was typed -- its digits, or the one person a name narrows the directory to
            // (see soft-phone/keypad-search.js) -- never from the digits scattered through a name or a call's label.
            if (extensionMode && !numberIsCallDisplay) {
                var picked = resolveKeypadExtension(extensionDirectory, dom.number ? dom.number.value : '', strings);

                if (picked.refused) {
                    reportDiagnostic('info', 'dial-refused', 'A dial was refused: ' + picked.refused + '.', '');
                    showError(picked.refused === 'empty'
                        ? (strings.extensionRequired || 'Enter an extension to call.')
                        : transferRefusalMessage(strings, picked.refused));

                    return;
                }

                dialPickedExtension(picked.extension);

                return;
            }

            // Only a number the agent entered. While a call is held the field keeps showing that call's number, and
            // for a call the platform bridged here that is the tenant's own caller id (see soft-phone/dial-target.js).
            var target = resolveDialTarget({
                number: getDialNumber(),
                isCallDisplay: numberIsCallDisplay,
                liveCall: hasLiveCall(),
                ownNumbers: extensionMode ? [] : ownOutboundNumbers(),
                isExtension: extensionMode,
                ownExtensions: ownExtensionsOf(extensionDirectory)
            });

            if (target.refused) {
                reportDiagnostic('info', 'dial-refused', 'A dial was refused: ' + target.refused + '.', '');
                showError(target.refused === 'own-extension'
                    ? (strings.ownExtension || 'That\'s your own extension.')
                    : target.refused === 'own-number'
                        ? (strings.dialOwnNumber || 'That is this phone system\'s own number. Enter the number you want to add to the call.')
                        : (strings.dialNumberRequired || 'Enter the number you want to add to the call.'));

                return;
            }

            var number = target.number;

            if (extensionMode) {
                // An internal extension call requires an extension to be entered.
                if (!number) {
                    showError(strings.extensionRequired || 'Enter an extension to call.');

                    return;
                }
            } else {
                // A phone call requires a complete, valid number. intl-tel-input validates completeness, so an
                // incomplete entry (for example "702499") is rejected here instead of being dialed as raw digits.
                var canValidate = telInput && typeof telInput.isValidNumber === 'function';

                if ((canValidate && !telInput.isValidNumber()) || !number) {
                    showError(strings.invalidNumber || 'Enter a valid phone number to call.');

                    return;
                }
            }

            clearNumberInput();
            numberIsCallDisplay = false;

            placeCall(number, extensionMode);
        }

        function dialNumber(number, isExtension) {
            if (!number) {
                return;
            }

            setActiveTab('keypad');
            togglePanel(true);

            // Align the dial mode with the entry being called back (setDialMode also clears the input), so an
            // extension entry redials in extension mode and a phone entry in phone mode.
            setDialMode(!!isExtension);
            numberIsCallDisplay = false;

            placeCall(isExtension ? number : normalizeDialNumber(number), !!isExtension);
        }

        // Add call: the current call goes on hold and the agent gets an empty field for the number to add, with Back to
        // call to return to it (see soft-phone/in-call-controls.js).
        function startAddCall() {
            var call = currentCall;
            var stateName = call ? normalizeState(call.state) : 'Idle';

            if (!call || activeCommand || (stateName !== 'Connected' && stateName !== 'OnHold')) {
                return;
            }

            if (stateName === 'Connected' && !has(CAPABILITIES.Hold)) {
                showError(strings.addCallNeedsHold || 'This phone cannot hold the call, so another call cannot be added.');

                return;
            }

            if (transferPanel.isOpen()) {
                transferPanel.close();
            }

            keypadOpen = false;
            addingCall = { heldCallId: call.callId, focus: true };
            clearNumberInput();
            numberEnteredByAgent = true;
            showError(null);

            if (stateName === 'Connected') {
                setCurrentCallHold(true);
            }

            render();
        }

        // Back to call: the entry goes and the held call is taken off hold.
        function cancelAddCall() {
            var held = addingCall ? activeCalls[addingCall.heldCallId] : null;

            addingCall = null;
            clearNumberInput();
            showError(null);

            if (held) {
                selectCurrentCall(held);

                if (normalizeState(held.state) === 'OnHold') {
                    setCurrentCallHold(false);
                }
            }

            render();
        }

        function hangup() {
            var controller = currentBrowserController();

            if (controller) {
                Promise.resolve(controller.terminate()).catch(function () { });

                return;
            }

            var call = currentCallReference();

            if (!call) {
                return;
            }

            // The agent hanging up a conference leaves it, and the others stay connected; with only one other party left,
            // it ends (see soft-phone/conference.js).
            if (conferenceCallsOf(call.callId).length > 1) {
                leaveConference(call.callId);

                return;
            }

            var callId = call.callId;

            // If the provider cannot end the call -- for example a stale call restored from the server that the
            // provider no longer knows about -- clear it locally so the soft phone recovers instead of staying
            // stuck "in a call", which blocks the keypad (it sends DTMF) and the dialer.
            invoke('Hangup', call).then(function (result) {
                if (result && result.succeeded === false) {
                    removeActiveCall(callId);
                    render();
                }
            }).catch(function () {
                removeActiveCall(callId);
                render();
            });
        }


        // A Contact Center call names its interaction; its caller is never hung up by the agent leaving a conference.
        function isContactCenterCall(call) {
            var interactionId = call && call.metadata ? call.metadata.interactionId : null;

            return interactionId != null && String(interactionId) !== '';
        }

        // Takes the agent out of the conference `callId` is in: each of the agent's calls in it is hung up flagged as
        // leaving, so the provider hangs up the agent's own leg alone and the others stay connected. A Contact Center
        // caller's call stays on the phone as a line of its own.
        function leaveConference(callId) {
            var plan = planConferenceHangup(conferenceMemory, getActiveCalls(), callId, { isContactCenterCall: isContactCenterCall });
            var callsOf = function (ids) {
                return ids.map(function (id) { return activeCalls[id]; }).filter(Boolean);
            };

            if (plan.action === 'end') {
                return hangupAll(callsOf(plan.endCallIds));
            }

            if (plan.action !== 'leave') {
                return Promise.resolve(null);
            }

            plan.keepCallIds.forEach(function (id) {
                forgetConferenceCall(conferenceMemory, id);
            });

            return hangupAll(callsOf(plan.leaveCallIds), { leave: true });
        }

        // Disconnect all: ends every call, and a conference for everyone in it, once the agent confirms -- the others lose
        // the call too, so it is asked inside the phone first, starting on the answer that keeps them talking.
        function endAllCalls() {
            var calls = getActiveCalls();

            if (!calls.length || activeCommand) {
                return Promise.resolve(false);
            }

            var conference = currentCall ? planConferenceEnd(conferenceMemory, calls, currentCall.callId) : null;
            var message = conference
                ? String(strings.endForAllConfirm || 'End the call for everyone? All {0} participants will be disconnected.').replace('{0}', conference.partyCount)
                : String(strings.endAllCallsConfirm || 'Hang up all {0} calls?').replace('{0}', calls.length);

            return showInAppConfirm(dom.panel, {
                message: message,
                confirmLabel: conference ? (strings.endForAll || 'End for all') : (strings.endAllCalls || 'End all'),
                cancelLabel: strings.keepTalking || 'Keep Talking',
                before: dom.body,
                focusCancel: true
            }).then(function (confirmed) {
                if (!confirmed) {
                    return false;
                }

                return hangupAll(getActiveCalls(), conference ? { endConference: conference } : null).then(function () {
                    return true;
                });
            });
        }

        // Hangs up every call, or only the calls given (a conference's).
        //   flags - { leave } to take the agent out of a conference, leaving its parties connected; { endConference } to
        //           end that conference for everyone first (see planConferenceEnd).
        function hangupAll(only, flags) {
            flags = flags || {};

            var calls = Array.isArray(only) ? only : getActiveCalls();

            // End browser-originated calls directly on their SIP sessions; they have no server-side call.
            calls.filter(function (call) {
                return call.browserOriginated;
            }).forEach(function (call) {
                var controller = browserCallControllers[call.callId];

                if (controller) {
                    Promise.resolve(controller.terminate()).catch(function () { });
                }
            });

            var serverCalls = calls.filter(function (call) {
                return !call.browserOriginated;
            });

            if (!connection || !serverCalls.length || activeCommand) {
                return Promise.resolve(null);
            }

            activeCommand = 'HangupAll';
            render();

            return Promise.all(serverCalls.map(function (call) {
                var metadata = call.metadata || null;

                if (flags.leave || (flags.endConference && flags.endConference.primaryCallId === call.callId)) {
                    metadata = Object.assign({}, call.metadata || {});

                    if (flags.leave) {
                        metadata.conferenceLeave = true;
                    } else {
                        metadata.conferenceEnd = true;
                        metadata.conferenceName = flags.endConference.conferenceName || metadata.conferenceName || '';
                    }
                }

                return connection.invoke('Hangup', {
                    callId: call.callId,
                    metadata: metadata
                });
            })).then(function (results) {
                results.forEach(applyCommandResult);

                return results;
            }).catch(function (error) {
                showError(error && error.message ? error.message : String(error));

                throw error;
            }).finally(function () {
                activeCommand = null;
                render();
            });
        }

        // Holds or resumes the current call. A call the server tracks always goes through the hub -- the server
        // records the hold time, and its answer drives the hold audio on the leg carrying the call -- and a call this
        // browser placed itself is held on its own session. Hold and resume share this path, so the two can never
        // take different routes for the same call (see holdCommandRoute in soft-phone/agent-hold.js).
        function setCurrentCallHold(onHold) {
            var controller = currentBrowserController();
            var route = holdCommandRoute(currentCall, !!controller);

            if (route === 'local') {
                Promise.resolve(controller.setHold(onHold)).catch(function () { });
                currentCall.isOnHold = onHold;
                currentCall.state = onHold ? 'OnHold' : 'Connected';
                upsertActiveCall(currentCall, true);
                render();

                return;
            }

            var call = route === 'hub' ? currentCallReference() : null;

            if (!call) {
                return;
            }

            if (onHold) {
                // Remembered before the round trip, so a report that crosses it cannot take the caller off hold; a
                // hold the server refused is forgotten again.
                rememberAgentHold(agentHolds, call.callId, true);
                settleHoldCommand(invoke('Hold', call), call.callId, false);

                return;
            }

            // Only the agent ends their own hold. A resume the server refused leaves the call held.
            var wasHeld = isAgentHeld(agentHolds, call.callId);

            rememberAgentHold(agentHolds, call.callId, false);
            settleHoldCommand(invoke('Resume', call), call.callId, wasHeld);
        }

        function hold() {
            setCurrentCallHold(true);
        }

        // Undoes the remembered hold change when the command did not go through.
        function settleHoldCommand(pending, callId, heldIfRefused) {
            Promise.resolve(pending).then(function (result) {
                if (!result || result.succeeded === false) {
                    rememberAgentHold(agentHolds, callId, heldIfRefused);
                }
            }, function () {
                rememberAgentHold(agentHolds, callId, heldIfRefused);
            });
        }

        function resume() {
            setCurrentCallHold(false);
        }

        // Mutes or unmutes the agent on the call shown -- and, in a conference, on every call of it, since the agent speaks
        // into all of them through one microphone. Where the mute happens in this browser it is remembered and applied
        // before the server is told, so no report that crosses the command, or follows it, can undo it
        // (see soft-phone/agent-mute.js).
        function setCurrentCallMute(muted) {
            if (!currentCall) {
                return;
            }

            var controller = currentBrowserController();
            var local = !!controller || muteIsPerformedHere(currentCall);

            if (local) {
                muteGroupCallIds(getActiveCalls(), currentCall).forEach(function (callId) {
                    rememberAgentMute(agentMutes, callId, muted);

                    if (activeCalls[callId]) {
                        activeCalls[callId].isMuted = muted;
                    }
                });

                currentCall.isMuted = muted;
            }

            if (controller) {
                controller.setMute(muted);
                render();

                return;
            }

            if (local) {
                render();
                notifyBrowserAudio(currentCall);
            }

            var call = currentCallReference();

            if (call) {
                invoke(muted ? 'Mute' : 'Unmute', call).catch(function () { });
            }
        }

        function mute() {
            setCurrentCallMute(true);
        }

        function unmute() {
            setCurrentCallMute(false);
        }

        function transfer() {
            var id = currentCallId();

            if (!id) {
                return;
            }

            if (transferPanel.isOpen()) {
                transferPanel.close();

                return;
            }

            // The soft phone picks the target in its own panel, never the browser's prompt (see soft-phone/transfer-panel.js).
            transferPanel.open({ callLabel: callDisplayLabel(currentCall) });
        }

        // A transfer the provider carries out itself. On a provider that connects calls on the server, the destination is
        // rung while the caller waits on this call's hold tone, and the panel follows that as a consult -- warm, on a
        // consult call the provider rings back to this phone; blind, until the destination answers or does not (see
        // soft-phone/bridged-transfer.js). Any other provider hands the call over at once, as before.
        function transferThroughProvider(target, mode, modeName) {
            var callId = currentCallId();
            var warm = modeName === 'warm';
            var hold = shouldHoldBeforeTransfer({ bridgedDial: has(CAPABILITIES.BridgedDial), call: currentCall, serviceCall: false })
                ? holdCallForTransfer()
                : Promise.resolve(null);

            return hold.then(function () {
                // A consult rings this phone back, on a leg it answers without ringing, like a keypad dial.
                if (warm) {
                    armAutoAnswer(inboundAutoAnswer, EXTENSION_CALL_KEY, Date.now());
                }

                return invoke('Transfer', providerTransferRequest(callId, target, mode, browserAudioCredentialId(browserAudioSession)));
            }).then(function (result) {
                var consult = result && result.succeeded !== false ? consultFromCall(result.call) : null;

                if (warm && !consult) {
                    disarmAutoAnswer(inboundAutoAnswer, EXTENSION_CALL_KEY);
                }

                return consult ? { succeeded: true, consult: consult } : result;
            });
        }

        function holdCallForTransfer() {
            var call = currentCallReference();

            if (!call) {
                return Promise.resolve(null);
            }

            rememberAgentHold(agentHolds, call.callId, true);

            var pending = invoke('Hold', call);

            settleHoldCommand(pending, call.callId, false);

            return pending;
        }

        // Follows or finishes a transfer the provider is carrying out. Sent straight to the hub: the panel polls while
        // the destination rings, and a poll must neither wait on nor block the agent's own commands.
        function providerConsultCommand(method, consult) {
            if (!connection || !consult || !consult.callId) {
                return Promise.resolve(null);
            }

            return connection.invoke(method, consultRequest(consult)).then(function (result) {
                return consultCommandResult(result, consult);
            }).catch(function (error) {
                return { succeeded: false, error: error && error.message ? error.message : String(error) };
            });
        }

        // The transfer was called off: the call held for it comes off hold, on the leg that carries it.
        function resumeCallAfterTransfer(callId) {
            var call = callId ? activeCalls[callId] : null;

            if (!call || (!call.isOnHold && !isAgentHeld(agentHolds, callId))) {
                return;
            }

            rememberAgentHold(agentHolds, callId, false);
            invoke('Resume', { callId: callId, metadata: call.metadata || null }).then(function (result) {
                if (result && result.succeeded !== false && activeCalls[callId]) {
                    notifyBrowserAudio(activeCalls[callId]);
                }
            }).catch(function () { });
        }

        // The provider's directory entries for the transfer panel, or null when the provider has no directory.
        // A provider without a directory of its own is offered the phone system's extensions, each by the name of the
        // person it rings; with none of those either, there is no directory.
        function loadTransferDirectory() {
            if (!connection) {
                return null;
            }

            if (!has(CAPABILITIES.Directory)) {
                return loadExtensionDirectory(false).then(function (directory) {
                    return extensionDirectoryEntries(directory, strings);
                });
            }

            return connection.invoke('GetDirectory').then(function (result) {
                if (!result || result.succeeded === false) {
                    showError(result && result.error ? result.error : 'Unable to load the provider directory.');

                    return [];
                }

                return result.entries || [];
            }).catch(function (error) {
                showError(error && error.message ? error.message : String(error));

                return [];
            });
        }

        function merge() {
            var plan = currentMergePlan();
            var callIds = plan.callIds;

            // Calls already in one conference: merging them again changes nothing, and the provider would refuse it.
            if (isOneConference(conferenceMemory, callIds)) {
                showError(null);

                return;
            }

            if (!plan.canMerge || callIds.length < 2) {
                showError(strings.selectCallsToMerge || 'Select at least two calls to conference.');

                return;
            }

            // Adding to a running conference names it, so the provider joins the new calls to it rather than making a
            // second one from its first participant.
            var request = { callIds: callIds };
            // The call the agent is talking on as they merge: the conference carries on muted or not as it was.
            var talkingCallId = currentCallId();

            if (plan.addsToConference && plan.conferenceName) {
                request.conferenceName = plan.conferenceName;
            }

            invoke('Merge', request).then(function (result) {
                if (!result || result.succeeded === false) {
                    // The provider may have joined some of the calls before it refused the rest; the calls' own state is
                    // read again rather than guessed. The refusal itself is on the error line.
                    scheduleActiveCallsRefresh();

                    return;
                }

                var conference = conferenceAfterMerge(getActiveCalls(), plan, result, {
                    isConference: function (call) { return metadataBoolean(call, 'isConference'); }
                });

                // Remembered, so the next report of these calls -- which may say nothing of a conference -- keeps them one.
                rememberConference(conferenceMemory, conference);

                conference.callIds.forEach(function (callId) {
                    var call = activeCalls[callId];

                    if (!call) {
                        return;
                    }

                    call.state = 'Connected';
                    call.isOnHold = false;
                    // Joining the conference is the agent taking these calls off hold.
                    rememberAgentHold(agentHolds, callId, false);
                    call.metadata = call.metadata || {};
                    call.metadata.isConference = true;
                    call.metadata.participantCount = conference.callIds.length;
                    call.metadata.conferencePrimaryCallId = conference.primaryCallId;
                    call.metadata.conferenceName = conference.conferenceName;
                });

                // One microphone speaks into every call of the conference, so they are all muted or none is; a mute
                // performed here is remembered for each, so a report about any one of them cannot undo it.
                if (holdIsPerformedHere()) {
                    var muted = conferenceMuted(conference.callIds, agentMutes, talkingCallId);

                    conference.callIds.forEach(function (callId) {
                        rememberAgentMute(agentMutes, callId, muted);

                        if (activeCalls[callId]) {
                            activeCalls[callId].isMuted = muted;
                        }
                    });
                }

                // The agent hears the conference on these calls' legs: whichever was held here is taken off hold -- its
                // comfort tone stopped and the far end's audio unmuted -- on the leg that carries it.
                conference.callIds.forEach(function (callId) {
                    if (activeCalls[callId]) {
                        notifyBrowserAudio(activeCalls[callId]);
                    }
                });

                conferenceSelections = {};
                render();
            });
        }

        function pressKey(value) {
            var stateName = currentCall ? normalizeState(currentCall.state) : 'Idle';

            // While a call is being added the keypad enters the number to add, never digits for the call being held.
            if (stateName === 'Connected' && !addingCall && has(CAPABILITIES.SendDigits)) {
                invoke('SendDigits', { callId: currentCallId(), digits: value });
            } else if ((!isActive(stateName) || stateName === 'OnHold' || addingCall) && dom.number) {
                // If the field is currently showing a call/pending number (not something the user typed),
                // start a fresh entry so the keypad digit is not appended to -- or immediately overwritten by
                // a background render with -- the previous number. clearNumberInput also drops that state.
                if (numberIsCallDisplay) {
                    clearNumberInput();
                }

                dom.number.value = dom.number.value + value;

                // The number field is enhanced by intl-tel-input, which tracks the number/country from 'input'
                // events. Setting .value directly (a keypad press) bypasses that, leaving its internal state
                // stale so getNumber() returns a wrong E.164 -- the dialed number then differs from what is
                // visible. Fire an input event so intl-tel-input re-reads the current value.
                dom.number.dispatchEvent(new Event('input', { bubbles: true }));
            }
        }

        function togglePanel(open) {
            if (!dom.panel) {
                return;
            }

            var shouldOpen = typeof open === 'boolean' ? open : dom.panel.hidden;
            dom.panel.hidden = !shouldOpen;
            saveLayout({ open: shouldOpen });
            restorePosition();
            render();
        }

        // ---- Incoming call modal ----

        function isRingingInbound() {
            if (!currentCall) {
                return false;
            }

            var inbound = currentCall.direction === 1 || currentCall.direction === 'Inbound';

            return normalizeState(currentCall.state) === 'Ringing' && inbound;
        }

        function hasBlockingActiveCall() {
            return getActiveCalls().some(function (call) {
                var inbound = call.direction === 1 || call.direction === 'Inbound';
                var stateName = normalizeState(call.state);

                return isActive(stateName) && !(stateName === 'Ringing' && inbound);
            });
        }

        function getIncomingReservationId(context) {
            return context && context.properties
                ? context.properties.reservationId || null
                : null;
        }

        function isSameIncomingOffer(call, context) {
            if (!currentCall || !call) {
                return false;
            }

            var currentReservationId = getIncomingReservationId(incomingContext);
            var nextReservationId = getIncomingReservationId(context);

            return currentCall.callId === call.callId &&
                (!currentReservationId || !nextReservationId || currentReservationId === nextReservationId);
        }

        function renderIncoming() {
            var visible = isRingingInbound() && !incomingHandled;

            // A desktop host that confirmed its own notification for this call takes over the prompt (and, if it
            // rings, the ringtone). Only what is shown changes: the offer state and its expiry timer below still
            // follow the ringing call, so the modal can come back at any moment.
            hostDelegation.sync(
                visible && hostDelegation.isHostReady() ? buildHostIncomingMessage() : null,
                !!(dom.incoming && !dom.incoming.hidden));

            var presentation = hostDelegation.presentation(visible);

            show(dom.incoming, presentation.showModal);
            rootElement.classList.toggle('telephony-soft-phone--incoming', visible);

            // Ring while an inbound offer is pending answer (covers both Contact Center offers and direct
            // extension rings, since both surface as a ringing inbound call). start()/stop() are idempotent, so
            // calling them on every render is safe; the ring stops the moment the call is answered, declined,
            // ignored, times out, or the caller hangs up. Answering a Contact Center offer waits on the server
            // to accept it before the call connects, and the agent heard the ringtone carry on through that
            // round trip after clicking Answer, so a pending accept silences it too.
            if (shouldRingForOffer(visible, answerInProgress()) && presentation.ring) {
                ringtone.start();
            } else {
                ringtone.stop();
            }

            if (!visible) {
                clearIncomingExpiryTimer();

                if (!isRingingInbound()) {
                    incomingContext = null;
                }

                return;
            }

            if (dom.incomingCaller) {
                dom.incomingCaller.textContent = getPeerNumber(currentCall) || (strings.incomingCall || 'Incoming call');
            }

            var queueText = incomingContext && incomingContext.properties ? incomingContext.properties.queue : '';

            if (dom.incomingQueue) {
                dom.incomingQueue.textContent = queueText || '';
                dom.incomingQueue.hidden = !queueText;
            }

            // A call a colleague is handing over goes back to them when it is declined; it has no voicemail of its own.
            show(dom.incomingVoicemail, has(CAPABILITIES.Voicemail) && !(browserInboundRing && browserInboundRing.platform));

            // While a Contact Center offer is being accepted the accept is a server round-trip; disable the
            // offer controls so the agent gets instant feedback and cannot act on the offer again mid-flight.
            setIncomingControlsBusy(answerInProgress() || isOfferActionPending(offerAction, currentOfferKey()));

            renderIncomingCards();
            scheduleIncomingExpiry();
        }

        // The offer on screen, as the offer-action rules name it.
        function currentOfferKey() {
            var properties = incomingContext && incomingContext.properties;

            return { reservationId: properties && properties.reservationId ? String(properties.reservationId) : '' };
        }

        // Takes a click on an offer's button as the agent's, once: false for a repeat, or a click that landed on the next
        // offer a moment after acting on the last. Taken, the offer's buttons disable until the request fails.
        function beginOfferAction() {
            var offer = currentOfferKey();
            var now = Date.now();

            if (offerActionClick(offerAction, offer, now) === 'ignore') {
                return false;
            }

            offerAction = { reservationId: offer.reservationId, at: now };
            render();

            return true;
        }

        // The Contact Center answered a decline or a send-to-voicemail for `reservationId`. It closes that offer only:
        // the next offer may already be on screen, and must not be cleared -- or told it failed -- by the last one's
        // answer. A failure gives the buttons back so the agent can try again.
        function finishOfferAction(reservationId, callId, result) {
            var stillShown = currentOfferKey().reservationId === String(reservationId || '');

            if (!result || result.succeeded === false) {
                if (stillShown) {
                    showError(strings.offerUnavailable || 'This call is no longer available.');
                    offerAction = null;
                    render();
                }

                return;
            }

            if (stillShown) {
                clearIncomingOffer();

                return;
            }

            // Replaced meanwhile: only the declined offer's own ringing call goes.
            var declined = callId ? activeCalls[callId] : null;

            if (declined && normalizeState(declined.state) === 'Ringing' && (!currentCall || currentCall.callId !== callId)) {
                removeActiveCall(callId);
                render();
            }
        }

        // From the agent's first click on Answer, including the registration that click may be waiting on.
        function answerInProgress() {
            return isAnswerInProgress({ acceptPending: incomingAcceptPending, registeringForAnswer: answerRegistering });
        }

        // The ringing offer as the desktop host shows it: the same caller, queue, and matched records as the modal.
        function buildHostIncomingMessage() {
            var context = incomingContext || {};
            var cards = Array.isArray(context.cards) ? context.cards : [];

            return buildIncomingCallMessage({
                callId: currentCallId(),
                from: getPeerNumber(currentCall) || '',
                queue: context.properties ? context.properties.queue || '' : '',
                heading: cards.length ? context.heading || strings.matchedRecords || '' : '',
                canVoicemail: has(CAPABILITIES.Voicemail),
                cards: cards.map(function (card) {
                    var labels = incomingCardActionLabels(card, strings);

                    return {
                        id: card.id,
                        title: card.title,
                        subtitle: card.subtitle,
                        description: card.description,
                        badges: card.badges,
                        url: card.url,
                        links: card.links,
                        answerAndOpenText: labels.answerAndOpen,
                        openText: labels.open
                    };
                })
            }, window.location.href);
        }

        // The agent chose Answer, Decline, or Voicemail in the desktop host's notification. The action runs here,
        // through the same paths as the modal's buttons, because the page holds the call's audio and the offer.
        function onHostMessage(event) {
            var choice = hostDelegation.receive(event ? event.data : null);

            if (!choice) {
                return;
            }

            var handled = false;

            if (choice.matchesOffer && currentCallId() === choice.callId && isRingingInbound() && !incomingHandled) {
                if (choice.action === 'answer') {
                    handled = true;
                    answerIncoming(null);
                } else if (choice.action === 'decline') {
                    handled = true;
                    ignoreIncoming();
                } else if (has(CAPABILITIES.Voicemail)) {
                    handled = true;
                    voicemailIncoming();
                }
            } else if (choice.action === 'answer') {
                // The host rang for a call this page has not surfaced yet (the host's own connection saw it first).
                // Answer it the moment it arrives, exactly like /softphone?answerCallId=, without reloading the page.
                pendingAnswerCallId = choice.callId;
                pendingAnswerDeadline = Date.now() + ANSWER_ON_LOAD_WINDOW_MS;
            }

            postToHost({
                type: HOST_PAGE_MESSAGES.actionResult,
                callId: choice.callId,
                action: choice.action,
                handled: handled
            });
        }

        function setIncomingControlsBusy(busy) {
            [dom.incomingAnswer, dom.incomingVoicemail, dom.incomingIgnore].forEach(function (button) {
                if (button) {
                    button.disabled = busy;
                    button.classList.toggle('is-busy', busy);
                }
            });

            // The Answer button itself says the answer is under way: "Answering..." with a spinner. Its content is only
            // replaced when that changes, so a render never swaps the button's insides out from under a click.
            var answer = dom.incomingAnswer;

            if (answer && !!answer.__answeringShown !== busy) {
                if (busy) {
                    answer.__restingHtml = answer.innerHTML;
                }

                answer.innerHTML = busy ? answerButtonHtml(answerButtonView(true, '', strings)) : answer.__restingHtml;
                answer.__answeringShown = busy;
            }
        }

        function answerButtonHtml(view) {
            return '<span class="spinner-border spinner-border-sm me-1" role="status" aria-hidden="true"></span>' +
                escapeHtml(view.label);
        }

        function clearIncomingExpiryTimer() {
            if (incomingExpiryTimer) {
                window.clearTimeout(incomingExpiryTimer);
                incomingExpiryTimer = null;
            }
        }

        function scheduleIncomingExpiry() {
            clearIncomingExpiryTimer();

            // The server's revocation is what stops the ring; this is only the fallback for one that never arrives,
            // measured on the server's clock and never before its deadline (see soft-phone/offer-deadline.js).
            var remainingMs = offerRingStopDelayMs(incomingContext && incomingContext.properties, Date.now());

            if (remainingMs === null) {
                return;
            }

            if (remainingMs <= 0) {
                expireIncomingOffer();

                return;
            }

            incomingExpiryTimer = window.setTimeout(expireIncomingOffer, remainingMs);
        }

        // The server's deadline has passed without its revocation reaching this phone. Unless the agent's answer is
        // under way, the offer is over for this phone just as a revocation would have said: its leg is let go and its
        // call is not shown again.
        function expireIncomingOffer() {
            var reservationId = getIncomingReservationId(incomingContext);

            if (reservationId && !incomingAcceptPending && !incomingHandled) {
                settleOfferLeg(reservationId, false);
            }

            clearIncomingOffer();
        }

        function renderIncomingCards() {
            if (!dom.incomingCards) {
                return;
            }

            var cards = incomingContext && incomingContext.cards ? incomingContext.cards : [];

            if (!cards.length) {
                dom.incomingCards.innerHTML = '';
                dom.incomingCards.__renderedHtml = '';
                dom.incomingCards.hidden = true;

                return;
            }

            var html = '';
            var heading = (incomingContext && incomingContext.heading) || strings.matchedRecords;

            if (heading) {
                html += '<div class="telephony-incoming__cards-heading">' + escapeHtml(heading) + '</div>';
            }

            cards.forEach(function (card) {
                html += buildIncomingCard(card);
            });

            dom.incomingCards.hidden = false;

            // Rebuilt only when it changed: replacing the buttons on every render could swallow a click whose press
            // and release landed on two different copies of the same button.
            if (dom.incomingCards.__renderedHtml === html) {
                return;
            }

            dom.incomingCards.innerHTML = html;
            dom.incomingCards.__renderedHtml = html;

            Array.prototype.forEach.call(dom.incomingCards.querySelectorAll('[data-telephony-card-answer]'), function (button) {
                button.addEventListener('click', function () {
                    answerIncoming(button.getAttribute('data-url'));
                });
            });
        }

        function buildIncomingCard(card) {
            var icon = card.icon ? '<span class="telephony-incoming__card-icon"><i class="' + escapeHtml(card.icon) + '"></i></span>' : '';
            var body = '<div class="telephony-incoming__card-title">' + escapeHtml(card.title || '') + '</div>';

            if (card.subtitle) {
                body += '<div class="telephony-incoming__card-subtitle">' + escapeHtml(card.subtitle) + '</div>';
            }

            if (card.description) {
                body += '<div class="telephony-incoming__card-desc">' + escapeHtml(card.description) + '</div>';
            }

            if (card.badges && card.badges.length) {
                body += '<div class="telephony-incoming__card-badges">';

                card.badges.forEach(function (badge) {
                    body += '<span class="badge bg-secondary">' + escapeHtml(badge) + '</span>';
                });

                body += '</div>';
            }

            if (card.links && card.links.length) {
                body += '<div class="telephony-incoming__card-links">';

                card.links.forEach(function (link) {
                    if (link && link.url) {
                        var linkIcon = link.icon ? '<i class="' + escapeHtml(link.icon) + '"></i> ' : '';
                        var target = link.openInNewTab ? ' target="_blank" rel="noopener"' : '';
                        body += '<a href="' + escapeHtml(link.url) + '"' + target + '>' + linkIcon + escapeHtml(link.text || link.url) + '</a>';
                    }
                });

                body += '</div>';
            }

            var actions = '';

            if (card.url) {
                var openTarget = card.openInNewTab ? ' target="_blank" rel="noopener"' : '';
                var answering = answerInProgress();
                var answerBusy = answering ? ' disabled' : '';
                var actionLabels = incomingCardActionLabels(card, strings);
                var answerContent = answering
                    ? answerButtonHtml(answerButtonView(true, '', strings))
                    : '<i class="fa-solid fa-phone"></i> ' + escapeHtml(actionLabels.answerAndOpen);
                actions += '<button type="button" class="btn btn-sm btn-success" data-telephony-card-answer data-url="' + escapeHtml(card.url) + '"' + answerBusy + '>' + answerContent + '</button>';
                actions += '<a class="btn btn-sm btn-outline-secondary" href="' + escapeHtml(card.url) + '"' + openTarget + '><i class="fa-solid fa-up-right-from-square"></i> ' + escapeHtml(actionLabels.open) + '</a>';
            }

            return '<div class="telephony-incoming__card">' + icon +
                '<div class="telephony-incoming__card-body">' + body + '</div>' +
                (actions ? '<div class="telephony-incoming__card-actions">' + actions + '</div>' : '') +
                '</div>';
        }

        function postLifecycle(key) {
            if (!incomingContext || !incomingContext.properties) {
                return Promise.resolve(null);
            }

            var url = incomingContext.properties[key];

            if (!url) {
                return Promise.resolve(null);
            }

            var headers = { 'Content-Type': 'application/json' };

            if (config.antiForgeryToken) {
                headers['RequestVerificationToken'] = config.antiForgeryToken;
            }

            try {
                return pageSession().fetch(url, {
                    method: 'POST',
                    credentials: 'same-origin',
                    headers: headers,
                    body: JSON.stringify({ callId: currentCallId() })
                }).then(function (response) {
                    if (!response.ok) {
                        return { succeeded: false };
                    }

                    return response.json().catch(function () { return { succeeded: true }; });
                }).catch(function () {
                    return { succeeded: false };
                });
            } catch (e) {
                return Promise.resolve({ succeeded: false });
            }
        }

        function answerIncoming(openUrl) {
            var id = currentCallId();
            var action = answerClickAction({
                browserAudioEnabled: isBrowserAudioEnabled(),
                registered: !!browserAudioSession,
                acceptPending: incomingAcceptPending,
                registeringForAnswer: answerRegistering
            });

            // Accepting a Contact Center offer is a server round-trip, and it may first wait on a registration;
            // ignore repeat clicks while either is in flight so the reservation is never accepted twice. An offer being
            // declined or sent to voicemail is not answered either, nor is the next offer a moment after either.
            if (action === 'ignore' ||
                (incomingContext && incomingContext.properties && offerActionClick(offerAction, currentOfferKey(), Date.now()) === 'ignore')) {
                return;
            }

            // A direct browser-inbound (extension) call has no server-side offer; it is answered on the provider
            // SDK through the adapter controller, not via a server "Answer" command.
            if (isBrowserInboundRinging()) {
                answerBrowserInboundRing();

                return;
            }

            if (action === 'register') {
                answerAfterRegistering(openUrl);

                return;
            }

            if (openUrl) {
                window.open(openUrl, '_blank', 'noopener');
            }

            var hasOffer = incomingContext && incomingContext.properties && incomingContext.properties.acceptUrl;

            // A plain telephony call with no Contact Center offer: answer the device directly.
            if (!hasOffer) {
                if (id) {
                    togglePanel(true);
                    invokeWithBrowserAudio('Answer', { callId: id });
                }

                return;
            }

            // A Contact Center offer: the server-side accept must succeed (accept the reservation and
            // connect the media) before the device answers, so the same live call is never answered here
            // while it is being re-offered to another agent.
            //
            // The one exception is the leg the platform already rang for this offer, held since the offer appeared.
            // It is answered now, alongside the accept rather than after it: answering it proves only that this
            // browser picked up, and the platform joins it to the caller only once the accept has succeeded.
            var offerReservationId = incomingContext.properties.reservationId || '';

            if (offerReservationId && typeof rememberAcceptedOffer === 'function') {
                rememberAcceptedOffer(acceptedOfferIds, offerReservationId, Date.now());
            }

            // With no leg held for it, the platform rings this browser's leg for the offer now: that one leg is expected.
            if (!answerHeldOfferLeg(offerReservationId)) {
                armAutoAnswer(inboundAutoAnswer, autoAnswerOfferKey(offerReservationId), Date.now());
            }

            incomingAcceptPending = true;
            announceOfferHandled(true, offerReservationId);

            // Reflect the pending accept immediately so the offer controls disable while the accept round-trips,
            // instead of appearing clickable until the next server status update arrives.
            render();

            postLifecycle('acceptUrl').then(function (result) {
                if (!result || result.succeeded === false) {
                    if (typeof forgetAcceptedOffer === 'function') {
                        forgetAcceptedOffer(acceptedOfferIds, offerReservationId);
                    }

                    hangupAnsweredOfferLeg(offerReservationId);
                    disarmAutoAnswer(inboundAutoAnswer, autoAnswerOfferKey(offerReservationId));
                    showError(strings.offerUnavailable || 'This call is no longer available.');
                    incomingContext = null;
                    removeActiveCall(id);
                    render();

                    return;
                }

                incomingHandled = true;
                incomingContext = null;
                togglePanel(true);
                render();

                // Only answer on the device when the provider delivers media to the agent's device
                // (agent-device-native). For server-side ACD the provider bridges the call, so no device
                // answer is required.
                if (result.requiresDeviceAnswer !== false && id) {
                    invokeWithBrowserAudio('Answer', { callId: id });
                }
            }).finally(function () {
                incomingAcceptPending = false;
            });
        }

        // The agent answered before the phone was registered. The click shows at once -- buttons disabled, ringtone
        // silenced, "Connecting" -- and "Answer & open" opens the record now, inside the click, where the browser
        // still allows a new window. The accept follows the moment the registration completes, for the offer the
        // agent clicked only: one that was taken elsewhere or replaced meanwhile is left alone.
        function answerAfterRegistering(openUrl) {
            var clickedCallId = currentCallId();

            answerRegistering = true;

            if (openUrl) {
                window.open(openUrl, '_blank', 'noopener');
            }

            render();

            // A registration the provider never confirms must not leave the buttons disabled for good: past the limit
            // the answer is given up on (the registration itself carries on) and the agent answers again.
            withTimeout(ensureBrowserAudio(), ANSWER_REGISTRATION_TIMEOUT_MS).then(function () {
                answerRegistering = false;

                if (clickedCallId && currentCallId() === clickedCallId && isRingingInbound() && !incomingHandled) {
                    answerIncoming(null);
                } else {
                    render();
                }
            }).catch(function (error) {
                answerRegistering = false;
                showError(error && error.timedOut
                    ? (strings.answerTimedOut || 'Your phone could not connect in time. Try answering again.')
                    : (error && error.message ? error.message : String(error)));
                render();
            });
        }

        function voicemailIncoming() {
            var call = currentCallReference();
            var offer = incomingContext && incomingContext.properties ? incomingContext.properties : null;
            var decision = voicemailRoute({ browserInboundRinging: isBrowserInboundRinging(), offer: offer, hasCall: !!call });

            // A direct extension call: decline the local leg. The server's no-answer handling routes the caller to
            // the extension owner's voicemail from the destination-leg hangup, so there is nothing more to do here.
            if (decision.route === VOICEMAIL_ROUTES.browserLeg) {
                clearBrowserInboundRing({ decline: true });

                return;
            }

            // Sent once: a second click -- or one landing on the next offer -- never posts again.
            if (decision.route === VOICEMAIL_ROUTES.contactCenter && !beginOfferAction()) {
                return;
            }

            var declinedReservationId = offer ? offer.reservationId || '' : '';
            var declinedCallId = currentCallId();

            settleOfferLeg(declinedReservationId, false);
            announceOfferHandled(false, declinedReservationId);

            // A Contact Center offer is sent to voicemail by the Contact Center alone; asking the telephony hub as
            // well answered the caller twice and played the greeting twice.
            if (decision.route === VOICEMAIL_ROUTES.contactCenter) {
                postLifecycle(decision.lifecycleKey).then(function (result) {
                    finishOfferAction(declinedReservationId, declinedCallId, result);
                });

                return;
            }

            if (decision.route === VOICEMAIL_ROUTES.telephony) {
                invoke('Voicemail', call);
            }
        }

        function ignoreIncoming() {
            // A direct extension call has no server offer to decline; hang up the ringing leg on the SDK.
            if (isBrowserInboundRinging()) {
                clearBrowserInboundRing({ decline: true });

                return;
            }

            var call = currentCallReference();
            var hasOffer = incomingContext && incomingContext.properties && incomingContext.properties.declineUrl;

            if (hasOffer) {
                // Declined once: a second click -- or one landing on the next offer -- never posts another decline.
                if (!beginOfferAction()) {
                    return;
                }

                var ignoredReservationId = incomingContext.properties.reservationId || '';
                var ignoredCallId = currentCallId();

                settleOfferLeg(ignoredReservationId, false);
                announceOfferHandled(false, ignoredReservationId);
                postLifecycle('declineUrl').then(function (result) {
                    finishOfferAction(ignoredReservationId, ignoredCallId, result);
                });

                return;
            }

            if (call) {
                invoke('Reject', call);
            }
            else {
                clearIncomingOffer();
            }
        }

        function setIncomingOffer(call, context) {
            if (!call) {
                return;
            }

            if (hasBlockingActiveCall() && currentCallId() !== call.callId) {
                return;
            }

            if (incomingHandled && isSameIncomingOffer(call, context)) {
                return;
            }

            // A copy of an offer that is already over (revoked, expired, or its call ended) arrived late: never open it.
            var expiresUtc = context && context.properties ? Date.parse(context.properties.expiresUtc || '') : NaN;

            if ((typeof isOfferSettled === 'function' && isOfferSettled(settledOffers,
                { callId: call.callId, reservationId: getIncomingReservationId(context) }, Date.now())) ||
                (isFinite(expiresUtc) && expiresUtc <= Date.now())) {
                return;
            }

            // The offer is the work routing chose for this agent: a leg still ringing here gives way to it, declined
            // rather than hidden, so one call rings at a time (see soft-phone/ring-policy.js).
            if (offerDeclinesRing(browserInboundRing ? browserInboundRing.callId : '', call.callId)) {
                reportDiagnostic('info', 'inbound-leg-declined-for-offer',
                    'Declined a ringing incoming leg because a Contact Center offer arrived.', call.callId || '');
                clearBrowserInboundRing({ decline: true });
            }

            // The same offer delivered again (pushed, then restored) while the agent's answer is under way keeps that
            // answer going; only a different offer starts over.
            var sameOffer = isSameIncomingOffer(call, context);

            upsertActiveCall(call, true);
            incomingContext = context || null;
            incomingHandled = false;

            var offeredReservationId = getIncomingReservationId(context);

            if (offeredReservationId) {
                // Offered (again): reports about this call are this phone's once more, and an expectation left armed
                // for any other offer is for one that is over.
                offerCallIds[offeredReservationId] = call.callId;
                forgetUnacceptedOfferCall(unacceptedOfferCalls, call.callId);
                forgetAnsweredElsewhereCall(answeredElsewhereCalls, call.callId);
                disarmOtherOffers(inboundAutoAnswer, autoAnswerOfferKey(offeredReservationId));
            }

            if (!sameOffer) {
                incomingAcceptPending = false;
                answerRegistering = false;
            }

            setActiveTab('keypad');
            render();
            // An offer is ringing: be registered by the time the agent answers, not from the moment they click.
            registerIfUnregistered();
            maybeAutoAnswerRequestedOffer(call);
        }

        // Fires the extension's one-shot "answer from the OS notification" handoff: when the just-surfaced offer
        // is the exact call the agent already chose to answer (its call id matches the ?answerCallId the page was
        // opened with), answer it automatically through the same path the incoming modal's Answer button uses.
        // Consumed once regardless of outcome so a later, unrelated call is never auto-answered.
        function maybeAutoAnswerRequestedOffer(call) {
            if (!pendingAnswerCallId || !call || call.callId !== pendingAnswerCallId) {
                return;
            }

            // Match found: burn the one-shot now so nothing else can retrigger it.
            pendingAnswerCallId = '';

            // Too long has passed since the page was opened to still trust this as the same ring the agent
            // accepted; leave it ringing for the agent to answer manually instead of connecting on its own.
            if (pendingAnswerDeadline && Date.now() > pendingAnswerDeadline) {
                return;
            }

            answerIncoming(null);
        }

        function clearIncomingOffer(options) {
            options = options || {};
            clearIncomingExpiryTimer();
            incomingContext = null;
            incomingHandled = false;
 
            if (!options.preservePendingAccept) {
                incomingAcceptPending = false;
            }

            if (!options.preserveCurrentCall && currentCall && isRingingInbound()) {
                removeActiveCall(currentCall.callId);
            }

            render();
        }

        // ---- Connection status and authentication ----

        function refreshConnectionStatus() {
            if (!connection) {
                return Promise.resolve();
            }

            return connection.invoke('GetConnectionStatus').then(function (status) {
                if (status) {
                    isAvailable = !!status.isAvailable;
                    requiresAuthentication = !!status.requiresAuthentication;
                    isConnected = !!status.isConnected;
                    authenticationScheme = status.authenticationScheme || 'oauth2';
                    connectionStatusResolved = true;
                    render();
                }
            }).catch(function () {
                // Leave the default unavailable state when the hub call fails.
            });
        }

        function refreshCapabilities() {
            if (!connection) {
                return Promise.resolve();
            }

            return connection.invoke('GetCapabilities').then(function (value) {
                if (typeof value === 'number') {
                    capabilities = value;
                    render();
                }
            }).catch(function () {
                // Keep the capabilities provided in the configuration when the hub call fails.
            });
        }

        function showConnectError(message) {
            if (!dom.connectError) {
                return;
            }

            if (message) {
                dom.connectError.textContent = message;
                dom.connectError.hidden = false;
            } else {
                dom.connectError.textContent = '';
                dom.connectError.hidden = true;
            }
        }

        function startOAuth() {
            if (!config.connectUrl) {
                showConnectError(strings.connectUnavailable || 'The connection could not be started.');

                return;
            }

            showConnectError(null);

            var separator = config.connectUrl.indexOf('?') >= 0 ? '&' : '?';
            var url = config.connectUrl + separator + 'returnUrl=' + encodeURIComponent(window.location.pathname + window.location.search);
            var popup = window.open(url, 'telephony-oauth');

            if (popup) {
                popup.focus();

                return;
            }

            // The pop-up was blocked. Rather than silently failing, navigate the current window so the
            // user can still complete the authorization, and surface guidance to allow pop-ups.
            showConnectError(strings.connectPopupBlocked || 'Your browser blocked the connection window.');
            window.location.href = url;
        }

        function postToProviderUrl(url) {
            if (!url) {
                return Promise.resolve({ succeeded: false });
            }

            var headers = {};

            if (config.antiForgeryToken) {
                headers.RequestVerificationToken = config.antiForgeryToken;
            }

            try {
                return pageSession().fetch(url, {
                    method: 'POST',
                    credentials: 'same-origin',
                    headers: headers
                }).then(function (response) {
                    if (!response.ok) {
                        return { succeeded: false };
                    }

                    return response.json().catch(function () { return { succeeded: true }; });
                }).catch(function () {
                    return { succeeded: false };
                });
            } catch (e) {
                return Promise.resolve({ succeeded: false });
            }
        }

        function handleConnect() {
            var handlers = window.telephonySoftPhone && window.telephonySoftPhone.authHandlers;
            var handler = handlers && (handlers[authenticationScheme] || handlers.oauth2);

            var context = {
                scheme: authenticationScheme,
                connectUrl: config.connectUrl,
                startOAuth: startOAuth,
                refreshStatus: refreshConnectionStatus
            };

            if (typeof handler === 'function') {
                handler(context);
            } else {
                startOAuth();
            }
        }

        function handleDisconnect() {
            if (authActionPending) {
                return;
            }

            if (hasLiveMedia()) {
                showError(strings.disconnectActiveCalls || 'End active calls before disconnecting from the provider.');

                return;
            }

            // Asked inside the phone, never through the browser's confirm (see soft-phone/in-app-confirm.js).
            showInAppConfirm(dom.panel, {
                message: strings.disconnectConfirm || 'Disconnect your provider account from the soft phone?',
                confirmLabel: strings.disconnectProvider || 'Disconnect provider',
                cancelLabel: strings.cancel || 'Cancel',
                before: dom.body
            }).then(function (confirmed) {
                if (confirmed) {
                    disconnectProvider();
                }
            });
        }

        function disconnectProvider() {
            authActionPending = true;
            showError(null);
            showConnectError(null);
            render();

            postToProviderUrl(config.disconnectUrl).then(function (result) {
                if (!result || result.succeeded === false) {
                    showError(strings.disconnectFailed || 'The provider could not be disconnected. Please try again.');

                    return null;
                }

                releaseBrowserAudio();

                return refreshConnectionStatus().then(function () {
                    showConnectError(result.message || null);
                });
            }).catch(function () {
                showError(strings.disconnectFailed || 'The provider could not be disconnected. Please try again.');
            }).finally(function () {
                authActionPending = false;
                render();
            });
        }

        function onOAuthMessage(event) {
            if (event.origin !== window.location.origin || !event.data || event.data.type !== 'telephony-oauth') {
                return;
            }

            if (event.data.success) {
                showConnectError(null);
                refreshConnectionStatus();
            } else {
                showConnectError(event.data.error || strings.connectFailed || 'The connection could not be completed. Please try again.');
            }
        }

        // ---- History ----

        // Reloads whichever list tab is currently open so a just-ended call (a new recent call, or a new voicemail)
        // appears without a manual refresh.
        function reloadActiveListTab() {
            if (activeTab === 'history') {
                loadHistory();
            } else if (activeTab === 'voicemail') {
                loadVoicemails();
            }
        }

        function loadHistory() {
            if (!connection) {
                renderHistory([]);

                return;
            }

            connection.invoke('GetInteractions', config.recentCallsCount || 30).then(function (items) {
                renderHistory(items || []);
            }).catch(function () {
                renderHistory([]);
            });

            refreshVoicemailBadge();
        }

        function isInbound(interaction) {
            return interaction.direction === 1 || interaction.direction === 'Inbound';
        }

        function isMissed(interaction) {
            return interaction.outcome === 2 || interaction.outcome === 'Missed' ||
                interaction.outcome === 3 || interaction.outcome === 'Rejected';
        }

        function isVoicemail(interaction) {
            return interaction.isVoicemail === true;
        }

        function voicemailPlaybackEnabled() {
            return config.voicemailPlaybackEnabled === true && !!config.voicemailMediaUrlTemplate && !!dom.voicemailAudio;
        }

        function buildVoicemailUrl(interactionId) {
            if (!interactionId || !config.voicemailMediaUrlTemplate) {
                return null;
            }

            return config.voicemailMediaUrlTemplate.replace('__INTERACTION_ID__', encodeURIComponent(interactionId));
        }

        var playingVoicemailButton = null;
        var playingVoicemailId = null;

        function stopVoicemailPlayback() {
            if (dom.voicemailAudio) {
                try {
                    dom.voicemailAudio.pause();
                } catch (e) { /* ignore */ }

                // Detach the clip so a deleted or gone voicemail cannot stay loaded in the player.
                dom.voicemailAudio.removeAttribute('src');

                try {
                    dom.voicemailAudio.load();
                } catch (e) { /* ignore */ }
            }

            if (playingVoicemailButton) {
                playingVoicemailButton.classList.remove('is-playing');
                playingVoicemailButton = null;
            }

            playingVoicemailId = null;

            // The player bar only makes sense while a voicemail is loaded; remove it once playback is torn down.
            if (dom.voicemailPlayer) {
                dom.voicemailPlayer.hidden = true;
            }
        }

        function playVoicemail(interactionId, callId, button) {
            if (!voicemailPlaybackEnabled()) {
                return;
            }

            var url = buildVoicemailUrl(interactionId);

            if (!url) {
                return;
            }

            // Clicking the currently-playing voicemail toggles it off.
            if (playingVoicemailButton === button && dom.voicemailAudio && !dom.voicemailAudio.paused) {
                dom.voicemailAudio.pause();

                return;
            }

            stopVoicemailPlayback();
            showError(null);

            if (dom.voicemailPlayer) {
                dom.voicemailPlayer.hidden = false;
            }

            // Surface which voicemail is playing in the player bar, so the caller's number and time stay visible
            // while the native audio controls drive playback (the audio element itself shows neither).
            if (dom.voicemailPlayerInfo) {
                var row = button ? button.closest('.telephony-soft-phone__voicemail-item') : null;
                var numberText = row ? row.querySelector('.telephony-soft-phone__history-number') : null;
                var metaText = row ? row.querySelector('.telephony-soft-phone__history-meta') : null;

                dom.voicemailPlayerInfo.innerHTML =
                    '<span class="telephony-soft-phone__history-number">' +
                    escapeHtml(numberText ? numberText.textContent : (strings.voicemailLabel || 'Voicemail')) + '</span>' +
                    '<span class="telephony-soft-phone__history-meta">' +
                    escapeHtml(metaText ? metaText.textContent : '') + '</span>';
            }

            dom.voicemailAudio.src = url;
            playingVoicemailButton = button;
            playingVoicemailId = interactionId;

            if (button) {
                button.classList.add('is-playing');
            }

            // The native <audio controls> element drives playback (scrub/rewind). A load failure surfaces through
            // its 'error' event; play() may still reject on some browsers, which is handled the same way.
            Promise.resolve(dom.voicemailAudio.play()).catch(function () { });
        }

        function handleVoicemailAudioError() {
            var processing = dom.voicemailAudio &&
                dom.voicemailAudio.error &&
                dom.voicemailAudio.error.code === 4;

            stopVoicemailPlayback();

            showError(processing
                ? (strings.voicemailUnavailable || 'This voicemail is still processing. Try again in a moment.')
                : (strings.voicemailPlaybackFailed || 'The voicemail could not be played.'));
        }

        function loadVoicemails() {
            if (!connection || !dom.voicemailList) {
                renderVoicemails([]);

                return;
            }

            connection.invoke('GetInteractions', config.recentCallsCount || 30).then(function (items) {
                renderVoicemails((items || []).filter(isVoicemail));
            }).catch(function () {
                renderVoicemails([]);
            });
        }

        // Why each voicemail the last delete left behind was not deleted, by id; the list renders them selected.
        var voicemailDeleteFailures = {};

        // The phone's own error line sits in the keypad view, out of sight while the Voicemail tab is open, so the
        // tab reports its outcome in its own line when the page has one.
        function showVoicemailError(message) {
            if (!dom.voicemailError) {
                showError(message);

                return;
            }

            dom.voicemailError.textContent = message || '';
            dom.voicemailError.hidden = !message;
        }

        function voicemailDeleteEnabled() {
            return config.voicemailDeleteEnabled === true && !!config.voicemailDeleteUrlTemplate && !!dom.voicemailDelete;
        }

        function buildVoicemailDeleteUrl(interactionId) {
            if (!interactionId || !config.voicemailDeleteUrlTemplate) {
                return null;
            }

            return config.voicemailDeleteUrlTemplate.replace('__INTERACTION_ID__', encodeURIComponent(interactionId));
        }

        function selectedVoicemailIds() {
            if (!dom.voicemailList) {
                return [];
            }

            return Array.prototype.slice.call(dom.voicemailList.querySelectorAll('[data-telephony-voicemail-select]:checked'))
                .map(function (checkbox) { return checkbox.getAttribute('data-telephony-voicemail-id'); })
                .filter(function (id) { return !!id; });
        }

        function updateVoicemailDeleteButton() {
            var checkboxes = dom.voicemailList
                ? dom.voicemailList.querySelectorAll('[data-telephony-voicemail-select]')
                : [];
            var selectedCount = selectedVoicemailIds().length;

            if (dom.voicemailDelete) {
                dom.voicemailDelete.disabled = selectedCount === 0;
            }

            // Keep the header "select all" box in sync: checked when every row is selected, a dash (indeterminate)
            // when only some are.
            if (dom.voicemailSelectAll) {
                dom.voicemailSelectAll.checked = checkboxes.length > 0 && selectedCount === checkboxes.length;
                dom.voicemailSelectAll.indeterminate = selectedCount > 0 && selectedCount < checkboxes.length;
            }
        }

        function toggleSelectAllVoicemails() {
            if (!dom.voicemailList || !dom.voicemailSelectAll) {
                return;
            }

            var checked = dom.voicemailSelectAll.checked;

            Array.prototype.forEach.call(dom.voicemailList.querySelectorAll('[data-telephony-voicemail-select]'), function (checkbox) {
                checkbox.checked = checked;
            });

            updateVoicemailDeleteButton();
        }

        function renderVoicemails(items) {
            if (!dom.voicemailList) {
                return;
            }

            // If the voicemail currently loaded in the player is no longer in the list (deleted or otherwise
            // gone), tear the player down so it cannot strand an orphaned clip over an empty or changed list.
            if (playingVoicemailId && !items.some(function (interaction) {
                return interaction.interactionId === playingVoicemailId;
            })) {
                stopVoicemailPlayback();
            }

            var canDelete = voicemailDeleteEnabled();

            if (dom.voicemailToolbar) {
                dom.voicemailToolbar.hidden = !(canDelete && items.length);
            }

            updateVoicemailDeleteButton();

            if (!items.length) {
                dom.voicemailList.innerHTML = '<div class="telephony-soft-phone__history-empty">' +
                    escapeHtml(strings.noVoicemails || 'No voicemails.') + '</div>';

                return;
            }

            dom.voicemailList.innerHTML = items.map(function (interaction) {
                var number = interaction.from || '';
                var formattedNumber = formatPhoneNumber(number);
                var time = formatTime(interaction.startedUtc);
                var unread = !interaction.voicemailReadUtc;
                // A voicemail the last delete could not remove stays selected and says why.
                var deleteFailure = voicemailDeleteFailures[interaction.interactionId];
                var cls = 'telephony-soft-phone__voicemail-item' +
                    (unread ? ' telephony-soft-phone__voicemail-item--unread' : '') +
                    (deleteFailure ? ' telephony-soft-phone__voicemail-item--delete-failed' : '');

                var selectMarkup = canDelete
                    ? '<input type="checkbox" class="telephony-soft-phone__voicemail-select" data-telephony-voicemail-select ' +
                        (deleteFailure ? 'checked ' : '') +
                        'data-telephony-voicemail-id="' + escapeHtml(interaction.interactionId || '') + '" ' +
                        'aria-label="' + escapeHtml(strings.selectVoicemail || 'Select voicemail') + '">'
                    : '';

                return '<div class="' + cls + '">' +
                    selectMarkup +
                    '<button type="button" class="telephony-soft-phone__voicemail-play" data-telephony-voicemail-play ' +
                    'data-telephony-voicemail-id="' + escapeHtml(interaction.interactionId || '') + '" ' +
                    'data-telephony-voicemail-call="' + escapeHtml(interaction.callId || '') + '" ' +
                    'title="' + escapeHtml(strings.playVoicemail || 'Play voicemail') + '" ' +
                    'aria-label="' + escapeHtml(strings.playVoicemail || 'Play voicemail') + '"><i class="fa-solid fa-play"></i></button>' +
                    '<div class="telephony-soft-phone__voicemail-body" data-telephony-voicemail-body ' +
                    'data-telephony-voicemail-call="' + escapeHtml(interaction.callId || '') + '" ' +
                    'role="button" tabindex="0">' +
                    '<span class="telephony-soft-phone__history-number">' + escapeHtml(formattedNumber || number || (strings.voicemailLabel || 'Voicemail')) + '</span>' +
                    '<span class="telephony-soft-phone__history-meta">' + escapeHtml(time) + '</span>' +
                    (deleteFailure
                        ? '<span class="telephony-soft-phone__voicemail-error" role="alert">' +
                            escapeHtml(voicemailDeleteFailureText(deleteFailure, strings)) + '</span>'
                        : '') +
                    '</div>' +
                    '<button type="button" class="telephony-soft-phone__call-btn" data-telephony-history-number="' + escapeHtml(number) + '" ' +
                    'title="' + escapeHtml(strings.callBack || 'Call back') + '" aria-label="' + escapeHtml(strings.callBack || 'Call back') + '"><i class="fa-solid fa-phone"></i></button>' +
                    '</div>';
            }).join('');

            Array.prototype.forEach.call(dom.voicemailList.querySelectorAll('[data-telephony-voicemail-play]'), function (item) {
                item.addEventListener('click', function () {
                    playVoicemail(
                        item.getAttribute('data-telephony-voicemail-id'),
                        item.getAttribute('data-telephony-voicemail-call'),
                        item);
                });
            });

            Array.prototype.forEach.call(dom.voicemailList.querySelectorAll('[data-telephony-voicemail-select]'), function (checkbox) {
                checkbox.addEventListener('change', updateVoicemailDeleteButton);
            });

            updateVoicemailDeleteButton();

            // Clicking (or keyboard-activating) the voicemail body -- the caller/time area, distinct from the
            // play and call-back icons -- marks that voicemail as read.
            Array.prototype.forEach.call(dom.voicemailList.querySelectorAll('[data-telephony-voicemail-body]'), function (body) {
                function activate() {
                    markVoicemailRead(
                        body.getAttribute('data-telephony-voicemail-call'),
                        body.closest('.telephony-soft-phone__voicemail-item'));
                }

                body.addEventListener('click', activate);
                body.addEventListener('keydown', function (event) {
                    if (event.key === 'Enter' || event.key === ' ') {
                        event.preventDefault();
                        activate();
                    }
                });
            });

            Array.prototype.forEach.call(dom.voicemailList.querySelectorAll('[data-telephony-history-number]'), function (item) {
                item.addEventListener('click', function () {
                    var number = item.getAttribute('data-telephony-history-number');

                    if (number) {
                        dialNumber(number);
                    }
                });
            });
        }

        function deleteSelectedVoicemails() {
            if (!voicemailDeleteEnabled()) {
                return;
            }

            var ids = selectedVoicemailIds();

            if (!ids.length) {
                return;
            }

            if (dom.voicemailDelete) {
                dom.voicemailDelete.disabled = true;
            }

            // Stop any playback of a voicemail that is about to be deleted.
            stopVoicemailPlayback();

            var headers = {};

            if (config.antiForgeryToken) {
                headers['RequestVerificationToken'] = config.antiForgeryToken;
            }

            // One at a time, each answer read for what it is (a redirect is never a deletion), so a voicemail the
            // server would not delete is reported and left selected rather than silently left behind.
            headers['X-Requested-With'] = 'XMLHttpRequest';
            voicemailDeleteFailures = {};

            deleteVoicemailsInTurn(ids, function (id) {
                return pageSession().fetch(buildVoicemailDeleteUrl(id), { method: 'POST', headers: headers, redirect: 'manual' });
            }).then(function (outcome) {
                outcome.failed.forEach(function (failure) {
                    voicemailDeleteFailures[failure.id] = failure.reason;
                });

                showVoicemailError(describeVoicemailDeleteFailures(outcome, strings));
                loadVoicemails();
                refreshVoicemailBadge();
            });
        }

        function markVoicemailRead(callId, itemElement) {
            // Reflect the read state immediately so the row stops showing as unread even before the round trip.
            if (itemElement) {
                itemElement.classList.remove('telephony-soft-phone__voicemail-item--unread');
            }

            if (!connection || !callId) {
                return;
            }

            connection.invoke('MarkVoicemailRead', callId).then(function (remaining) {
                updateVoicemailBadge(remaining);
            }).catch(function () { });
        }

        function updateVoicemailBadge(count) {
            if (!dom.voicemailBadge) {
                return;
            }

            var value = typeof count === 'number' && count > 0 ? count : 0;

            if (value > 0) {
                dom.voicemailBadge.textContent = value > 99 ? '99+' : String(value);
                dom.voicemailBadge.hidden = false;
            } else {
                dom.voicemailBadge.textContent = '';
                dom.voicemailBadge.hidden = true;
            }
        }

        function refreshVoicemailBadge() {
            if (!connection || !dom.voicemailBadge) {
                return;
            }

            connection.invoke('GetUnreadVoicemailCount').then(function (count) {
                updateVoicemailBadge(count);
            }).catch(function () { });
        }

        function isInProgress(interaction) {
            return interaction.outcome === 0 || interaction.outcome === 'InProgress';
        }

        function restoreActiveCall() {
            if (!connection) {
                return Promise.resolve();
            }

            return refreshActiveCalls().catch(function () { });
        }

        function formatTime(value) {
            try {
                var date = new Date(value);
                return isNaN(date.getTime()) ? '' : date.toLocaleString();
            } catch (e) {
                return '';
            }
        }

        function renderHistory(items) {
            if (!dom.historyList) {
                return;
            }

            lastHistoryItems = items;

            if (!items.length) {
                dom.historyList.innerHTML = '<div class="telephony-soft-phone__history-empty">' +
                    escapeHtml(strings.noInteractions || 'No recent calls.') + '</div>';

                return;
            }

            // Voicemails live in their own tab; the Recent list is calls only.
            dom.historyList.innerHTML = items.filter(function (interaction) {
                return !isVoicemail(interaction);
            }).map(function (interaction) {
                var inbound = isInbound(interaction);
                var missed = isMissed(interaction);
                var inProgress = isInProgress(interaction);
                var isExtension = !!interaction.isExtension;
                var directionGlyph = inbound ? '\u2199' : '\u2197';
                var number = inbound ? (interaction.from || '') : (interaction.to || '');
                // An extension entry stores the target's display name in `to`; the dialable value is the stored
                // extension number, so the call-back button redials that (in extension mode) rather than the name.
                var dialTarget = isExtension ? (interaction.extensionNumber || '') : number;
                var label = missed ? (strings.missed || 'Missed') : (inbound ? (strings.incoming || 'Incoming') : (strings.outgoing || 'Outgoing'));
                var time = formatTime(interaction.startedUtc);
                var extensionTag = isExtension ? escapeHtml(strings.extensionLabel || 'Extension') + ' \u2022 ' : '';
                var meta = extensionTag + escapeHtml(label) + (time ? ' \u2022 ' + escapeHtml(time) : '');
                // The call's total length, once it has one. A call that never connected or is still going
                // shows none rather than a misleading zero.
                var duration = durationMeta(interaction.durationSeconds, inProgress);

                if (duration) {
                    meta += ' \u2022 ' + escapeHtml(duration);
                }
                // Extension targets are display names, not numbers, so they are shown verbatim; phone numbers are
                // run through the display formatter.
                // An extension call is named after the person the extension rings now ("Jane Doe · ext 2"), else the
                // name the entry was stored with.
                var displayNumber = escapeHtml(isExtension
                    ? (describeExtension(strings, extensionNameFor(dialTarget), dialTarget, number) || number || label)
                    : (formatPhoneNumber(number) || number || label));
                var cls = 'telephony-soft-phone__history-item' +
                    (missed ? ' telephony-soft-phone__history-item--missed' : '') +
                    (inProgress ? ' telephony-soft-phone__history-item--active' : '');

                // The row itself no longer dials; a dedicated Call button on the right places the call.
                return '<div class="' + cls + '">' +
                    '<span class="telephony-soft-phone__history-dir" aria-hidden="true">' + directionGlyph + '</span>' +
                    '<div class="telephony-soft-phone__history-body">' +
                    '<span class="telephony-soft-phone__history-number">' + displayNumber + '</span>' +
                    '<span class="telephony-soft-phone__history-meta">' + meta + '</span>' +
                    '</div>' +
                    (dialTarget
                        ? '<button type="button" class="telephony-soft-phone__call-btn" data-telephony-history-number="' + escapeHtml(dialTarget) + '"' +
                            (isExtension ? ' data-telephony-history-extension="true"' : '') + ' ' +
                            'title="' + escapeHtml(strings.call || 'Call') + '" aria-label="' + escapeHtml(strings.call || 'Call') + '"><i class="fa-solid fa-phone"></i></button>'
                        : '') +
                    '</div>';
            }).join('');

            Array.prototype.forEach.call(dom.historyList.querySelectorAll('[data-telephony-history-number]'), function (item) {
                item.addEventListener('click', function () {
                    var number = item.getAttribute('data-telephony-history-number');
                    var isExtension = item.getAttribute('data-telephony-history-extension') === 'true';

                    if (number) {
                        dialNumber(number, isExtension);
                    }
                });
            });
        }

        // ---- SignalR ----

        function registerClientCallbacks() {
            if (!connection) {
                return;
            }

            connection.on('CallStateChanged', function (call) {
                callStateRevision++;

                var isTerminal = !call ||
                    normalizeState(call.state) === 'Disconnected' ||
                    normalizeState(call.state) === 'Failed';

                if (isTerminal) {
                    // An offer for this call that is still on its way here must not open the modal once it lands.
                    if (call && call.callId && typeof rememberSettledOffer === 'function') {
                        rememberSettledOffer(settledOffers, { callId: call.callId }, Date.now());
                    }

                    if (call && call.callId) {
                        forgetUnacceptedOfferCall(unacceptedOfferCalls, call.callId);
                        forgetAnsweredElsewhereCall(answeredElsewhereCalls, call.callId);
                        delete heldBackOfferReports[call.callId];
                        forgetRemoteParty(remoteParties, call.callId);
                    }

                    // A terminal state from the server for a call THIS browser placed is bookkeeping, not the call
                    // ending: the platform never saw the call and cannot know when it ends -- the provider SDK
                    // reports that through the media adapter, which is the only authority for these calls. The
                    // one thing the server can say about a browser-originated call is that it stopped tracking
                    // its history entry, and acting on that as a hang-up is how a reconciliation sweep dropped
                    // every keypad call that outlived the next minute: the entry was removed, this ran, the call
                    // was taken out of the active list, and with nothing left in it the session was torn down
                    // under a live conversation.
                    var terminatedBrowserCall = call && call.callId ? activeCalls[call.callId] : null;

                    if (terminatedBrowserCall && terminatedBrowserCall.browserOriginated) {
                        reportDiagnostic('info', 'browser-call-server-terminal-ignored',
                            'The server reported a terminal state for a browser-originated call that is still live; ignored.',
                            call.callId);

                        return;
                    }

                    // What the phone showed before this report took the call off: an end hangs up a leg that carries no
                    // reported call only when the call that ended was on screen (see soft-phone/call-legs.js).
                    var shownBeforeTerminal = shownCallsSnapshot();

                    if (!call || !call.callId) {
                        // Keep browser-originated calls; this server signal is about server-tracked calls only.
                        var keptBrowserCalls = Object.keys(activeCalls)
                            .map(function (id) { return activeCalls[id]; })
                            .filter(function (existing) { return existing && existing.browserOriginated; });

                        activeCalls = {};
                        conferenceSelections = {};
                        conferenceMemory = createConferenceMemory();
                        callContexts = createCallContextMemory();

                        keptBrowserCalls.forEach(function (existing) {
                            activeCalls[existing.callId] = existing;
                        });

                        pruneAgentHolds(agentHolds, Object.keys(activeCalls));
                        pruneAgentMutes(agentMutes, Object.keys(activeCalls));
                        pruneRemoteParties(remoteParties, Object.keys(activeCalls));

                        currentCall = getActiveCalls()[0] || null;
                        incomingHandled = false;
                    } else {
                        var tracked = !!activeCalls[call.callId];
                        removeActiveCall(call.callId);

                        if (!currentCall) {
                            incomingHandled = false;
                        }

                        // The conference's last participant hung up: the agent's legs into it go too.
                        if (!activeCommand) {
                            endConferenceWithNobodyLeft();
                        }

                        if (!tracked) {
                            refreshActiveCalls().catch(function (error) {
                                showError(error && error.message ? error.message : String(error));
                            });
                        }
                    }

                    render();
                    notifyBrowserAudio(call, shownBeforeTerminal);

                    // A dead number otherwise ends with the call simply disappearing, which the agent cannot tell
                    // from a dropped line. Campaign calls in particular never reach the agent's ear at all.
                    if (call && call.metadata && call.metadata.hangupCause === 'NotInService') {
                        showError(strings.numberNotInService || 'The number you dialed is not in service.');
                    }

                    // A call that just ended updates the recent calls and may have been sent to voicemail, so refresh
                    // the unread badge and reload whichever list tab is open (Recent or Voicemail) so the new entry
                    // appears without a manual refresh. The projection that creates the entry can land a moment after
                    // this terminal signal, so reload once now and once shortly after to catch that case.
                    refreshVoicemailBadge();
                    reloadActiveListTab();
                    setTimeout(function () {
                        reloadActiveListTab();
                        refreshVoicemailBadge();
                    }, 2000);

                    // The provider registration outlives the call: releasing it here left an Available agent with
                    // nothing registered, so the next offer's leg was refused (SIP 480) and the agent's Answer had to
                    // register from scratch first.
                    // The list stays read while a call is shown, or while a leg the agent is on has no call on screen.
                    scheduleActiveCallsRefresh();

                    return;
                }

                // A live report of a ringing offer's call waits for somebody to accept the offer; one of a call whose
                // offer was withdrawn without an accept here is not this phone's (see soft-phone/offer-report.js).
                var plan = planServerCallReport(call);

                if (plan === 'keep-ringing') {
                    return;
                }

                if (plan === 'ignore') {
                    releaseShownCall(call.callId);

                    return;
                }

                upsertActiveCall(call, true);
                render();
                notifyBrowserAudio(call);
                scheduleActiveCallsRefresh();
            });

            // Where the other party of a call the platform connects stands: the number the agent dialed is ringing, has
            // answered, or went without answering. Drives the ringback (see soft-phone/ringback.js).
            connection.on('RemotePartyChanged', function (update) {
                var state = noteRemoteParty(remoteParties, update, Date.now());

                if (!state) {
                    return;
                }

                reportDiagnostic('info', 'remote-party-' + state, 'The other party of the call is ' + state + '.', update.callId);
                render();
            });

            connection.on('IncomingCall', function (call, context) {
                setIncomingOffer(call, context || null);
            });

            connection.on('IncomingCallAnswered', function (notification) {
                if (notification) {
                    handleOfferAnswered(notification.callId || '', notification.offerId || '');
                }
            });

            connection.on('ReceiveError', function (message) {
                showError(message);
            });

            connection.on('DialRequested', function (request) {
                // A call was started from outside the phone (for example, the "call" button next to a phone-number
                // field). Place it on this soft phone. dialNumber registers first when needed and holds an active
                // call, so presence is left untouched here.
                var number = request && request.number ? String(request.number).trim() : '';

                if (number) {
                    dialNumber(number);
                }
            });

            connection.on('CredentialsIssued', function () { });

            if (typeof connection.onreconnecting === 'function') {
                connection.onreconnecting(function () {
                    // SignalR is transparently retrying a dropped connection. Surface the degraded state (item 6
                    // layers a debounced degraded-state manager over this same status line) instead of leaving a
                    // stale "Ready" while calls cannot be placed or received.
                    setHubReconnecting(true);
                    pageSession().check();
                });
            }

            connection.onclose(function () {
                clearActiveCallsRefresh();
                stopBrowserAudioHeartbeat();
                // Do NOT release browser audio here: the provider media session (and any live call) is a
                // separate connection to the provider and must survive a transient hub outage -- tearing it down
                // would drop an in-progress call and de-register the agent for inbound. The manual restart loop
                // below brings the hub back and re-runs setup; browser audio is only released on sign-out/unload.
                setHubReconnecting(true);
                scheduleManualReconnect();
                pageSession().check();
            });

            if (typeof connection.onreconnected === 'function') {
                connection.onreconnected(function () {
                    manualReconnectAttempt = 0;

                    return afterConnected();
                });
            }
        }

        // Degraded-state setters (item 6). render() derives the "Reconnecting..." status from these; toggling
        // only on a real change keeps the status line from flapping.
        function setHubReconnecting(active) {
            if (hubReconnecting === !!active) {
                return;
            }

            hubReconnecting = !!active;

            // Whatever the server says about a ringing number while the hub is down is lost, its answer included: a
            // ringback left playing could carry on over the conversation, so it stops.
            if (hubReconnecting) {
                pruneRemoteParties(remoteParties, []);
            }

            render();
        }

        function setMediaReconnecting(active) {
            if (mediaReconnecting === !!active) {
                return;
            }

            mediaReconnecting = !!active;
            render();
        }

        // Re-runs the full post-connect setup after the hub connection is (re-)established, whether by the
        // initial connect, SignalR's automatic reconnect, or the manual restart loop. Each step is idempotent:
        // startBrowserAudioHeartbeat no-ops if already running, and registerBrowserAudioForInbound dedupes
        // through ensureBrowserAudio, so running it more than once cannot double-register or double-start.
        function afterConnected() {
            showError(null);
            // The hub is back: clear the reconnecting overlay (render() below restores the real status).
            setHubReconnecting(false);
            startBrowserAudioHeartbeat();

            // The registration outlived the connection that reported it; say it is this connection's now, or the server
            // goes on treating the phone's only credential as a closed window's.
            var keptCredentialId = credentialToReportOnReconnect({
                credentialId: browserAudioCredentialId(browserAudioSession),
                registering: !!browserAudioPromise || credentialTakenBack
            });

            if (keptCredentialId) {
                reportCredentialRegistered(keptCredentialId);
                reportClientCapabilities(keptCredentialId, browserAudioSession.clientCapabilities);
            }

            // Register with the provider now that the soft phone is connected, so the agent is reachable for
            // inbound calls while idle -- not only while placing a call.
            registerBrowserAudioForInbound();

            return Promise.all([refreshCapabilities(), refreshConnectionStatus()])
                .then(function () {
                    // Who each extension rings, for the names shown beside extensions; never holds the call list up.
                    loadExtensionDirectory(true);

                    return restoreActiveCall();
                })
                .then(function () {
                    // Whatever happened while the hub was away -- a call the SDK lost, a call that ended with no hub
                    // to tell, a page reloaded mid-call -- is settled now.
                    if (reconcileShownBrowserCalls()) {
                        render();
                    }

                    flushOwedBrowserCallEnds();
                })
                .then(function () {
                    if (activeTab === 'history') {
                        loadHistory();
                    } else if (activeTab === 'voicemail') {
                        loadVoicemails();
                    }

                    refreshVoicemailBadge();
                    render();
                })
                .catch(function (error) {
                    showError(error && error.message ? error.message : String(error));
                });
        }

        // Manual restart loop for when the hub connection closes for good. SignalR's automatic reconnect only
        // covers a connection that started successfully and then dropped, and it does not retry an initial start
        // that never succeeded. This loop guarantees the soft phone keeps trying to reconnect indefinitely (same
        // backoff as the automatic policy) so an agent is never stranded unable to receive calls until a reload.
        function scheduleManualReconnect() {
            if (manualReconnectTimer || pageUnloading || !connection || pageSession().isEnded()) {
                return;
            }

            var delay = reconnectDelayMs(manualReconnectAttempt);
            manualReconnectAttempt++;
            setHubReconnecting(true);

            manualReconnectTimer = window.setTimeout(function () {
                manualReconnectTimer = null;

                connection.start().then(function () {
                    manualReconnectAttempt = 0;

                    return afterConnected();
                }).catch(function () {
                    // Still down: keep trying. The status stays on "Reconnecting...".
                    scheduleManualReconnect();
                    pageSession().check();
                });
            }, delay);
        }

        function connect() {
            if (!signalRFactory || !config.hubUrl) {
                render();

                return Promise.resolve();
            }

            connection = new signalRFactory.HubConnectionBuilder()
                .withUrl(config.hubUrl)
                .withAutomaticReconnect({
                    // Never return null: retry with a backoff that caps at ~30s but never gives up, so a hub
                    // connection lost for longer than SignalR's default schedule still recovers on its own
                    // without a page reload. previousRetryCount is 0 on the first retry.
                    nextRetryDelayInMilliseconds: function (retryContext) {
                        return reconnectDelayMs(retryContext.previousRetryCount);
                    }
                })
                .build();

            registerClientCallbacks();

            return connection.start().then(function () {
                manualReconnectAttempt = 0;

                return afterConnected();
            }).catch(function (error) {
                showError(error && error.message ? error.message : String(error));
                // The initial start failed (for example the server was briefly unreachable at page load).
                // SignalR's automatic reconnect does not cover a start that never succeeded, so kick off the
                // manual restart loop to keep trying instead of leaving the soft phone permanently offline.
                scheduleManualReconnect();
                pageSession().check();
            });
        }

        // The hub connection ends with the person's session, and is not tried again until they signed in again. A call in
        // progress goes on: its audio runs between the browser and the provider. Without one, the phone also leaves the
        // provider, so nothing rings on a page that says it stopped. Once they signed in again it registers on a fresh
        // credential, at once or when that call is over, since the server took the old one back.
        function followSession() {
            var session = pageSession();
            var releaseTimer = null;

            var releaseWhenIdle = function () {
                releaseTimer = null;

                // The person may have signed in again while a registration or a call was waited for.
                if (!session.isEnded()) {
                    return;
                }

                // The provider is asked first: with the hub stopped, the phone's own list of calls no longer changes.
                var plan = planSessionEndRelease({
                    registering: !!browserAudioPromise,
                    session: browserAudioSession,
                    liveCall: hasLiveCall()
                });

                if (plan === 'after-registration') {
                    browserAudioPromise.then(releaseWhenIdle, releaseWhenIdle);
                } else if (plan === 'later') {
                    releaseTimer = window.setTimeout(releaseWhenIdle, 5000);
                } else if (plan === 'release') {
                    releaseBrowserAudio();
                }
            };

            session.onEnded(function () {
                credentialTakenBack = !!browserAudioSession || !!browserAudioPromise;

                if (manualReconnectTimer) {
                    window.clearTimeout(manualReconnectTimer);
                    manualReconnectTimer = null;
                }

                clearActiveCallsRefresh();
                stopBrowserAudioHeartbeat();

                if (registrationRetryTimer) {
                    window.clearTimeout(registrationRetryTimer);
                    registrationRetryTimer = null;
                }

                if (connection) {
                    connection.stop().catch(function () { });
                }

                releaseWhenIdle();
                setHubReconnecting(true);
                render();
            });

            session.onResumed(function () {
                if (releaseTimer) {
                    window.clearTimeout(releaseTimer);
                    releaseTimer = null;
                }

                manualReconnectAttempt = 0;
                scheduleManualReconnect();
                render();
            });

            // Much of the phone's work goes over the hub, which makes no request that would count as the agent's own.
            session.trackActivity(rootElement, ['pointerdown', 'keydown']);
        }

        function bindEvents() {
            document.addEventListener('visibilitychange', function () {
                // Background tabs throttle timers, so the heartbeat can be delayed while hidden. Re-check the
                // credential the moment the agent brings the soft phone back to the foreground.
                if (!document.hidden) {
                    renewBrowserAudioIfNeeded();
                }
            });

            if (dom.toggle) {
                dom.toggle.addEventListener('click', function () {
                    if (suppressToggleClick) {
                        suppressToggleClick = false;

                        return;
                    }

                    togglePanel();
                });
            }

            if (dom.close) {
                dom.close.addEventListener('click', function () { togglePanel(false); });
            }

            dom.tabs.forEach(function (tab) {
                tab.addEventListener('click', function () {
                    setActiveTab(tab.getAttribute('data-telephony-tab'));
                });
            });

            if (dom.voicemailDelete) {
                dom.voicemailDelete.addEventListener('click', deleteSelectedVoicemails);
            }

            if (dom.voicemailSelectAll) {
                dom.voicemailSelectAll.addEventListener('change', toggleSelectAllVoicemails);
            }

            if (dom.dial) {
                dom.dial.addEventListener('click', dial);
            }

            if (dom.micRetry) {
                dom.micRetry.addEventListener('click', retryMicrophone);
            }

            if (dom.settingsToggle) {
                dom.settingsToggle.addEventListener('click', toggleSettings);
            }

            if (dom.settingsBack) {
                dom.settingsBack.addEventListener('click', closeSettings);
            }

            if (dom.inputDevice) {
                dom.inputDevice.addEventListener('change', onInputDeviceChange);
            }

            if (dom.outputDevice) {
                dom.outputDevice.addEventListener('change', onOutputDeviceChange);
            }

            [dom.processingEc, dom.processingNs, dom.processingAgc].forEach(function (control) {
                if (control) {
                    control.addEventListener('change', onProcessingChange);
                }
            });

            if (dom.micBoost) {
                dom.micBoost.addEventListener('change', onBoostChange);
            }

            [dom.voiceIsolation, dom.voiceIsolationEngine, dom.voiceIsolationStrength, dom.voiceIsolationAutoLevel].forEach(function (control) {
                if (control) {
                    control.addEventListener('change', onVoiceIsolationChange);
                }
            });

            if (dom.playoutDelay) {
                dom.playoutDelay.addEventListener('change', onPlayoutDelayChange);
            }

            if (dom.signalingRegion) {
                dom.signalingRegion.addEventListener('change', onSignalingRegionChange);
            }

            if (dom.processingEc || dom.processingNs || dom.processingAgc || dom.micBoost || dom.playoutDelay ||
                dom.signalingRegion || dom.voiceIsolation) {
                syncProcessingControls();
            }

            if (navigator.mediaDevices && typeof navigator.mediaDevices.addEventListener === 'function') {
                // Re-enumerate when devices are plugged in or removed so the picker stays current (item 5).
                navigator.mediaDevices.addEventListener('devicechange', function () {
                    populateDevicePickers();
                });
            }

            if (dom.diagRun) {
                dom.diagRun.addEventListener('click', runEchoTest);
            }

            if (dom.diagDump) {
                dom.diagDump.addEventListener('click', dumpDiagnostics);
            }

            if (dom.dialModeToggle) {
                dom.dialModeToggle.addEventListener('click', toggleDialMode);
            }

            if (dom.number) {
                dom.number.addEventListener('input', function (event) {
                    numberIsCallDisplay = false;
                    // Clear a transient error (for example "Enter a phone number to call.") as soon as the
                    // user starts entering a number.
                    showError(null);

                    // intl-tel-input reports its own setNumber -- the phone showing a call's number -- as an input
                    // too; only what the agent enters is theirs.
                    if (event && event.detail && event.detail.isSetNumber) {
                        return;
                    }

                    // Render now, so the dial button appears on hold as soon as there is a number to add rather than
                    // whenever something else happens to render.
                    numberEnteredByAgent = true;
                    render();
                });
                // Reaching for the field over a held call's number is starting an entry: the number goes, and the field
                // is the agent's until they leave it empty (see soft-phone/dial-target.js).
                dom.number.addEventListener('focus', startNumberEntry);
                dom.number.addEventListener('blur', function () {
                    // A field Add call emptied stays empty: reaching for a keypad key must not bring the held call back.
                    if (!addingCall && planEntryEnd({ value: dom.number.value, agentEntered: numberEnteredByAgent }) === 'release') {
                        numberEnteredByAgent = false;
                        render();
                    }
                });
                // Typing over a call's label or number starts a fresh entry, as a keypad press does: the label is never
                // part of what is dialed.
                dom.number.addEventListener('beforeinput', function () {
                    if (numberIsCallDisplay) {
                        clearNumberInput();
                    }
                });
                dom.number.addEventListener('keydown', function (event) {
                    // Escape backs out of Add call to the held call.
                    if (event.key === 'Escape' && addingCall && !event.isComposing) {
                        event.preventDefault();
                        cancelAddCall();

                        return;
                    }

                    if (event.key !== 'Enter' || event.isComposing) {
                        return;
                    }

                    event.preventDefault();

                    if ((!currentCall || normalizeState(currentCall.state) === 'OnHold') && !activeCommand) {
                        dial();
                    }
                });
            }

            if (dom.keypadResults) {
                dom.keypadResults.addEventListener('click', function (event) {
                    var button = event.target && event.target.closest ? event.target.closest('[data-telephony-keypad-extension]') : null;

                    if (button) {
                        dialPickedExtension(button.getAttribute('data-telephony-keypad-extension'));
                    }
                });
            }

            if (dom.hangup) {
                dom.hangup.addEventListener('click', hangup);
            }

            if (dom.hangupAll) {
                dom.hangupAll.addEventListener('click', endAllCalls);
            }

            if (dom.keypadToggle) {
                dom.keypadToggle.addEventListener('click', function () {
                    keypadOpen = !keypadOpen;
                    render();
                });
            }

            if (dom.addCall) {
                dom.addCall.addEventListener('click', startAddCall);
            }

            if (dom.addCallCancel) {
                dom.addCallCancel.addEventListener('click', cancelAddCall);
            }

            // Escape anywhere in the keypad view backs out of Add call, as it does in the number field.
            if (dom.keypadView) {
                dom.keypadView.addEventListener('keydown', function (event) {
                    if (event.key === 'Escape' && addingCall && !event.defaultPrevented) {
                        event.preventDefault();
                        cancelAddCall();
                    }
                });
            }

            if (dom.hold) {
                dom.hold.addEventListener('click', hold);
            }

            if (dom.resume) {
                dom.resume.addEventListener('click', resume);
            }

            if (dom.mute) {
                dom.mute.addEventListener('click', mute);
            }

            if (dom.unmute) {
                dom.unmute.addEventListener('click', unmute);
            }

            if (dom.transfer) {
                dom.transfer.addEventListener('click', transfer);
            }

            if (dom.incomingAnswer) {
                dom.incomingAnswer.addEventListener('click', function () { answerIncoming(null); });
            }

            if (dom.incomingVoicemail) {
                dom.incomingVoicemail.addEventListener('click', voicemailIncoming);
            }

            if (dom.voicemailAudio) {
                dom.voicemailAudio.addEventListener('ended', stopVoicemailPlayback);
                dom.voicemailAudio.addEventListener('error', handleVoicemailAudioError);
            }

            if (dom.incomingIgnore) {
                dom.incomingIgnore.addEventListener('click', ignoreIncoming);
            }

            if (dom.connect) {
                dom.connect.addEventListener('click', handleConnect);
            }

            if (dom.disconnect) {
                dom.disconnect.addEventListener('click', handleDisconnect);
            }

            dom.keys.forEach(function (key) {
                key.addEventListener('click', function () {
                    pressKey(key.getAttribute('data-telephony-key'));
                });
            });

            attachDrag(dom.dragHandle, { ignoreButtons: true, suppressClick: false });
            attachDrag(dom.toggle, { ignoreButtons: false, suppressClick: true });

            window.addEventListener('message', onOAuthMessage);

            // Announce the page to a desktop host. Only a host that answers with 'host-ready' takes part in the
            // incoming-call handoff; any other page keeps its modal.
            if (hostChannel) {
                hostChannel.addEventListener('message', onHostMessage);
                postToHost({ type: HOST_PAGE_MESSAGES.ready, protocol: HOST_BRIDGE_PROTOCOL });
            }

            window.addEventListener('beforeunload', function (event) {
                // Seatbelt for navigating away mid-call: a full page load tears down the WebRTC media, so the
                // call cannot survive a reload. Warn the agent before they leave while a call is live (the
                // browser shows its own generic confirmation). This does NOT release audio -- if the agent
                // cancels the navigation the call keeps running; cleanup happens in pagehide only when the page
                // actually goes away. This is a safety net, not a fix for navigating while on a call.
                if (hasLiveMedia()) {
                    event.preventDefault();
                    event.returnValue = '';
                }
            });
            window.addEventListener('pagehide', function () {
                // The page is actually being unloaded (navigation confirmed or tab closing): stop the manual
                // reconnect loop from scheduling a doomed restart during teardown, silence the ringtone, and
                // release the provider media session.
                pageUnloading = true;
                ringtone.stop();
                stopRingback('page-unload');
                hostDelegation.reset();
                // Before the capture is released: the next page picks the agent's voice level up from here.
                rememberAutoLevelGain();
                releaseBrowserAudio();
            });
            window.addEventListener('resize', function () {
                restorePosition();
                syncViewHeight();
            });
        }

        bindEvents();
        followSession();
        restoreLayout();
        // Load the persisted device selection before the first registration so getUserMedia uses the saved
        // input device (item 5).
        loadDeviceSelection();
        // The stored processing flags are known only now; the checkboxes were wired (and defaulted) earlier.
        syncProcessingControls();
        render();

        // A restored Diagnostics tab is active without setActiveTab having run, so the meter that tab owns was
        // never started: the panel opens showing a bar that cannot move, which reads as a microphone that is not
        // being read at all.
        if (activeTab === 'diagnostics' && diagnosticsEnabled) {
            startMicMeter();
            updateDiagnosticsReadout();
        }

        rootElement.style.visibility = '';

        var startPromise = connect();

        return {
            element: rootElement,
            config: config,
            dial: dial,
            dialNumber: dialNumber,
            hangup: hangup,
            hangupAll: hangupAll,
            endAllCalls: endAllCalls,
            leaveConference: leaveConference,
            addCall: startAddCall,
            cancelAddCall: cancelAddCall,
            hold: hold,
            resume: resume,
            mute: mute,
            unmute: unmute,
            transfer: transfer,
            merge: merge,
            pressKey: pressKey,
            togglePanel: togglePanel,
            open: function () { togglePanel(true); },
            getCurrentCall: function () { return currentCall; },
            getActiveCalls: getActiveCalls,
            isIncomingAcceptPending: function () { return incomingAcceptPending; },
            // Lets the Contact Center layer declare that a routed leg is on its way to this browser, so the
            // media adapter answers it instead of ringing it as an unsolicited incoming call.
            armInboundAutoAnswer: armInboundAutoAnswer,
            // Lets the Contact Center layer stand the phone by for an over-dialing campaign, so the leg of a call the
            // agent is claimed for is answered at once (see soft-phone/predictive-standby.js).
            setPredictiveStandby: setPredictiveStandby,
            noteAcceptedDialHold: noteAcceptedDialHold,
            // A supervisor's engagement (the Contact Center supervision layer): expect the monitor leg carrying a token,
            // hear about it as it is answered, connects and ends, and let it go.
            armMonitorLeg: armMonitorLeg,
            disarmMonitorLeg: disarmMonitorLeg,
            hangupMonitorLeg: hangupMonitorLeg,
            promoteMonitorLeg: promoteMonitorLeg,
            setMonitorLegMode: setMonitorLegMode,
            onMonitorLeg: onMonitorLeg,
            // Answers (accepted) or hangs up (not) the leg held for an offer; returns whether a held leg was answered.
            settleOfferLeg: settleOfferLeg,
            setIncomingOffer: setIncomingOffer,
            clearIncomingOffer: clearIncomingOffer,
            // Records that an offer ({ reservationId, callId }) is over, so a copy of it still in flight never opens.
            markOfferSettled: function (offer) {
                rememberSettledOffer(settledOffers, offer, Date.now());
            },
            showError: showError,
            getConnection: function () { return connection; },
            registerMediaAdapter: function (name, adapter) {
                if (!name || typeof adapter !== 'function') {
                    return false;
                }

                mediaAdapters[name] = adapter;

                return true;
            },
            started: startPromise
        };
    }

    function initializeAll() {
        var elements = document.querySelectorAll('#telephony-soft-phone, .telephony-soft-phone');

        Array.prototype.forEach.call(elements, function (element) {
            if (!element.__telephonySoftPhone) {
                element.__telephonySoftPhone = createSoftPhone(element);
            }
        });
    }

    function getInstance() {
        var element = document.querySelector('#telephony-soft-phone, .telephony-soft-phone');

        return element ? element.__telephonySoftPhone : null;
    }

    window.telephonySoftPhone = {
        create: createSoftPhone,
        initializeAll: initializeAll,
        getInstance: getInstance,
        formatPhoneNumber: formatPhoneNumber,
        // Authentication handlers keyed by scheme. Providers using a different per-user authentication
        // scenario can register their own handler so the widget remains extensible.
        authHandlers: {
            oauth2: function (context) {
                context.startOAuth();
            }
        },
        dial: function (number) {
            var instance = getInstance();

            if (instance) {
                instance.dialNumber(number);
            }
        }
    };

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', initializeAll);
    } else {
        initializeAll();
    }
})();
