# 08. Self-hosted speech for AI phone calls

Status: plan, not started (2026-12-28). Nothing described under "Work" is built. Checked against `main` at 159a3d2b and the `CrestApps.Core` packages at 2.0.0-preview.430 that it references.

This delivers a second way to hear and speak on AI phone calls: open speech models on servers the operator runs, connected through the same deployments and the same call runner as today, with a hosted provider standing by. It is for operators with enough AI phone minutes to keep a server busy.

Maintainer's decision: agreed, to be implemented; "up to 80% lower cost" is an unproven target, and integrating open options instead of training our own is fine if they win. This plan therefore measures first, compares open options second, and builds only what passes a numbered gate.

## Contents

1. Outcome and limits
2. What exists today
3. Gaps
4. Definition of complete
5. Design and where the code goes
6. Work
7. Tests
8. Risks and the hardest part
9. What needs a person
10. Dependencies and shared work
11. Open questions
12. Assumptions and what was not verified

## 1. Outcome and limits

What it is:

- A correct cost and reply-delay meter for every AI phone minute, on every engine, and a published baseline.
- A test corpus of 8 kHz phone audio and a repeatable bench that plays the same scripted calls against any deployment.
- A dated decision record: which open models are good enough on phone audio, may be used commercially, and are cheaper at our real load.
- If the gate passes: a speech gateway (a container), a provider module that connects to it, health-aware routing, and failover to a hosted deployment before and during a call.
- Two small models tuned for phone audio, end of turn and answering machine, that run on CPU. These can ship even when the large models do not.

What it is not:

- Not a new speech-to-text or text-to-speech model trained from nothing, and no work on model kernels or accelerator code. Existing runtimes are used as they are.
- Not a self-hosted language model. The bench may include one as an optional column; hosting it is a separate decision.
- Not a self-hosted speech-to-speech model. The self-hosted path is the cascade the platform already has.
- Not a change to who may be called, when, or what must be disclosed. That is project 07. This project must not weaken it, and its answering-machine results feed it.
- Not AI voice on Asterisk (AI calls run on Telnyx only today), not live captions for human agents, and no voice cloning on the self-hosted path. The voice library's cloning with hosted providers stays as it is.

Two limits to state before any work starts:

- Self-hosting replaces only the speech part of a minute. The carrier leg, media streaming and language model stay. If speech is a share `s` of the all-in cost, no design can save more than `s`. An 80% cut of the whole minute is impossible unless speech is at least 80% of it. A speech-to-speech model has no separate speech part: the whole realtime model is replaced and a chat model's cost comes in, so there `s` is the realtime cost less that chat cost (5.8). P0 measures `s`.
- A server costs the same idle or busy. At low volume self-hosting is dearer than paying per minute. Section 5.8 has the formula, and gate 1 uses the operator's real load, not a full server.

## 2. What exists today

Verified by reading the files named. Statements marked (package) come from decompiling the referenced `CrestApps.Core` assemblies, because that repository was not available here; confirm them in its source before changing anything there.

### 2.1 Areas

| Area | What it does | Where |
| --- | --- | --- |
| Choosing the engine | On answer, the loop resolves a realtime deployment: the profile's conversation deployment, then its chat deployment if it is realtime-capable, then the site's realtime slot. With one, the realtime runner holds the call; if the session cannot open, the turn-based loop takes it | [`VoiceAgentConversationLoop.cs`](../../../src/Core/CrestApps.OrchardCore.Omnichannel.Voice.Core/Services/VoiceAgentConversationLoop.cs), [`VoiceAgentConversationLoop.Deployment.cs`](../../../src/Core/CrestApps.OrchardCore.Omnichannel.Voice.Core/Services/VoiceAgentConversationLoop.Deployment.cs) |
| Realtime runner | Full-duplex audio between the call and an `IRealtimeConversation`: echo guard, barge-in, voicemail, idle prompts, handoff, session replacement | [`RealtimeVoiceConversationRunner.Pumps.cs`](../../../src/Core/CrestApps.OrchardCore.Omnichannel.Voice.Core/Services/RealtimeVoiceConversationRunner.Pumps.cs) and its partials |
| Cascaded realtime | A deployment that names three others (speech-to-text, chat, text-to-speech) and behaves as one realtime session, so the same runner uses it unchanged | [Realtime voice documentation](../../../src/CrestApps.Docs/docs/ai/realtime-voice.md), [`AIDeploymentCascadedRealtimeDisplayDriver.cs`](../../../src/Modules/CrestApps.OrchardCore.AI/Drivers/AIDeploymentCascadedRealtimeDisplayDriver.cs), `CascadedRealtimeClient` and `CascadedRealtimeSession` (package) |
| Turn-based loop | The carrier transcribes and speaks; the platform only exchanges text and events. It does not listen while it speaks | [`IVoiceAgentMediaProvider.cs`](../../../src/Abstractions/CrestApps.OrchardCore.Telephony.Abstractions/Services/IVoiceAgentMediaProvider.cs), [`TelnyxVoiceAgentMediaProvider.cs`](../../../src/Core/CrestApps.OrchardCore.Telnyx.Core/Services/TelnyxVoiceAgentMediaProvider.cs) |
| Call audio | AI calls run on Telnyx, which dials back to a WebSocket. Asterisk's own media sessions use RTP. Both are G.711 mu-law, 8 kHz, 20 ms frames | [`TelnyxContactCenterVoiceMediaSession.cs`](../../../src/Core/CrestApps.OrchardCore.Telnyx.Core/Services/TelnyxContactCenterVoiceMediaSession.cs), [`AsteriskContactCenterVoiceMediaSession.cs`](../../../src/Modules/CrestApps.OrchardCore.Asterisk/Services/AsteriskContactCenterVoiceMediaSession.cs) |
| Speech providers | ElevenLabs and Cartesia modules are thin: a registration and a deployment editor. The clients are packages. Cartesia transcribes live over a WebSocket and decides the end of a turn itself; ElevenLabs speech-to-text takes whole recordings, so it can only be the speaking leg of a cascade (package) | [ElevenLabs `Startup.cs`](../../../src/Modules/CrestApps.OrchardCore.ElevenLabs/Startup.cs), [Cartesia `Startup.cs`](../../../src/Modules/CrestApps.OrchardCore.Cartesia/Startup.cs), [`CartesiaDeploymentDisplayDriver.cs`](../../../src/Modules/CrestApps.OrchardCore.Cartesia/Drivers/CartesiaDeploymentDisplayDriver.cs) |
| A provider written in this repository | `CustomLlmClientProvider` shows that an `IAIClientProvider` can live here rather than in `CrestApps.Core` | [`CustomLlmClientProvider.cs`](../../../src/Modules/CrestApps.OrchardCore.AI/Providers/CustomLlm/CustomLlmClientProvider.cs) |
| Voice activity | Level-based rules in the web process: echo guard at -38 dBFS, reply listener at -46 dBFS. No model runs in the web process, and no project references ONNX Runtime directly | [`CallerEchoGuard.cs`](../../../src/Core/CrestApps.OrchardCore.Omnichannel.Voice.Core/Services/CallerEchoGuard.cs), [`CallerReplyListener.cs`](../../../src/Core/CrestApps.OrchardCore.Omnichannel.Voice.Core/Services/CallerReplyListener.cs) |
| Answering machine | The carrier's detection (premium, standard or off) arrives as events; greeting phrases in the transcript are a second source; a later review can overturn a provider mark when the person went on to talk | [`TelnyxAnsweringMachineDetection.cs`](../../../src/Core/CrestApps.OrchardCore.Telnyx.Core/Models/TelnyxAnsweringMachineDetection.cs), [`TelnyxAiVoiceConversationHandler.cs`](../../../src/Modules/CrestApps.OrchardCore.Telnyx/Services/TelnyxAiVoiceConversationHandler.cs), [`IAnsweringMachineSignals.cs`](../../../src/Core/CrestApps.OrchardCore.Omnichannel.Voice.Core/Services/IAnsweringMachineSignals.cs), [`VoicemailGreeting.cs`](../../../src/Core/CrestApps.OrchardCore.Omnichannel.Voice.Core/Services/VoicemailGreeting.cs) |
| Another deployment in the same call | A live call can be handed to another AI profile. The runner opens a session on that profile's own deployment and voice, passes the conversation on, plays a transfer tone meanwhile, and goes back when the session cannot open | [`RealtimeVoiceConversationRunner.Handover.cs`](../../../src/Core/CrestApps.OrchardCore.Omnichannel.Voice.Core/Services/RealtimeVoiceConversationRunner.Handover.cs) |
| Lost session | A session lost mid-call is replaced up to twice, and the new one is told what was said. The replacement uses the same deployment | [`RealtimeVoiceConversationRunner.Recovery.cs`](../../../src/Core/CrestApps.OrchardCore.Omnichannel.Voice.Core/Services/RealtimeVoiceConversationRunner.Recovery.cs) |
| Speaking fallback | A profile can name a second text-to-speech deployment, used by a cascade when the first fails before any audio (package: `FallbackTextToSpeechClient`). The fallback speaks in its own default voice | `AIProfileSpeechSettings.FallbackTextToSpeechDeploymentName` (package) |
| Recording | Calls are recorded with each party on a channel of its own, under a consent, disclosure and retention policy | [`TelnyxAutomaticCallRecorder.cs`](../../../src/Core/CrestApps.OrchardCore.Telnyx.Core/Services/TelnyxAutomaticCallRecorder.cs), [`ContactCenterRecordingSettings.cs`](../../../src/Core/CrestApps.OrchardCore.ContactCenter.Core/Models/ContactCenterRecordingSettings.cs) |
| Usage and price | Every AI request is metered in tokens, characters and audio time; deployments carry prices; a site sets its carrier price per minute; each call has a summary with an estimated cost | [Usage analytics documentation](../../../src/CrestApps.Docs/docs/ai/usage-analytics.md), [`AIVoiceSessionSummaryWriter.cs`](../../../src/Core/CrestApps.OrchardCore.Omnichannel.Voice.Core/Services/AIVoiceSessionSummaryWriter.cs), [`AICallMetrics.cs`](../../../src/Core/CrestApps.OrchardCore.AI.Core/Conversations/AICallMetrics.cs), [`TelephonyCostSettings.cs`](../../../src/Abstractions/CrestApps.OrchardCore.Telephony.Abstractions/TelephonyCostSettings.cs) |
| Delay and quality | Per call: time to first audio, reply delay (p50, p90, p95, longest), model time, detector wait, barge-ins, idle prompts, echo held. As metrics: sessions, reconnects, errors, dropped frames, send stalls, machine detections, and the latency of each cascade leg | [`AIVoiceSessionMeter.cs`](../../../src/Core/CrestApps.OrchardCore.Omnichannel.Voice.Core/Services/AIVoiceSessionMeter.cs), [`VoiceTelemetry.cs`](../../../src/Core/CrestApps.OrchardCore.Omnichannel.Voice.Core/Telemetry/VoiceTelemetry.cs), `crestapps.core.realtime.cascaded.leg.latency` (package) |
| Conversation tests | Text-only simulated customers and test cases with mocked tools. No audio | [`AIConversationSimulator.cs`](../../../src/Core/CrestApps.OrchardCore.AI.Core/Conversations/AIConversationSimulator.cs), [`AITestRunner.cs`](../../../src/Core/CrestApps.OrchardCore.AI.Core/Conversations/AITestRunner.cs) |

So a meter exists already. The first work items correct and complete it; they do not start one.

### 2.2 How one AI phone minute is made, by engine

| Step | Realtime, speech-to-speech model | Realtime, cascade | Turn-based |
| --- | --- | --- | --- |
| Paid to the carrier | Call minutes; media streaming if billed; answering-machine detection; recording | Same | Same, plus the carrier's transcription and spoken text |
| Paid to AI providers | Audio and text tokens of the session; transcription of the caller | Speech-to-text audio time; chat tokens; text-to-speech characters | Chat tokens |
| Listening | Whole call, while either side speaks or not | Whole call | Only between the assistant's lines |
| Caller audio in | mu-law 8 kHz decoded and resampled to 24 kHz PCM ([`RealtimeAudioConverter.cs`](../../../src/Core/CrestApps.OrchardCore.Omnichannel.Voice.Core/Services/RealtimeAudioConverter.cs), [`StreamingResampler.cs`](../../../src/Core/CrestApps.OrchardCore.Omnichannel.Voice.Core/Services/StreamingResampler.cs)) | Same; the transcriber then receives 24 kHz audio that holds only telephone bandwidth | At the carrier |
| End of the caller's turn | The provider's detector. Semantic by default; a fixed 500 ms silence for the opening turn; 900 ms applies only where the tenant chose `server_vad` ([`RealtimeVoiceConversationRunner.Opening.cs`](../../../src/Core/CrestApps.OrchardCore.Omnichannel.Voice.Core/Services/RealtimeVoiceConversationRunner.Opening.cs)) | The transcriber decides. The chat request starts only after its final transcript (package) | The carrier's final transcript event |
| First sound of the reply | The model's first audio | First chat token, then a full sentence (a short one is joined to the next when more text has already arrived, up to at least 24 characters), then the first speech bytes. Fragments are spoken one after another (package) | The whole chat reply, a speak command, then the carrier's synthesis |
| Assistant audio out | 24 kHz PCM, levelled and mixed with room sound, resampled to 8 kHz mu-law in 20 ms packets ([`OutgoingCallAudio.cs`](../../../src/Core/CrestApps.OrchardCore.Omnichannel.Voice.Core/Services/OutgoingCallAudio.cs)) | Same | At the carrier |
| Interruption | Echo guard, then the provider's speech-started event; queued audio is cleared | A partial transcript cancels the reply, by default the first one; a profile's interruption sensitivity can ask for more words (package) | None |

The turn-based loop asks the carrier for a phone-audio transcription engine and falls back to another when refused; its default voice is a carrier-hosted neural voice (`TelnyxVoiceAgentMediaProvider`).

## 3. Gaps

- **G1. The per-call cost leaves out most of the AI part.** `AIVoiceSessionSummaryWriter` estimates the cost from the summary's token fields, which nothing sets (its own test asserts that the audio token fields are null). A deployment priced per token adds nothing; only prices per audio second or per request count, and the whole call counts as one request. The usage report does show each call's tokens, joined from the metered records by chat session, but does not price them there. The documentation says tokens are included.
- **G2. A cascade has no call cost.** The estimate uses the prices of the deployment that answered. For a cascade that is the wrapper, while the usage and the prices are on its three legs.
- **G3. Carrier speech is not metered.** On turn-based calls transcription and spoken text are bought from the carrier. They are not AI requests, and `TelephonyCostSettings` has one price, per call minute.
- **G4. Speech cut off by the caller may not be metered.** The text-to-speech usage wrapper records after the stream ends (package). A stream cancelled by barge-in leaves before that line. Confirm with a test first.
- **G5. Reply delay is not comparable between engines.** Realtime counts from the caller's voice stopping. Turn-based counts from the transcript arriving, so the carrier's end-of-turn wait and transcription are missing. Both are measured inside the platform; neither includes the carrier and network time the caller hears.
- **G6. No stage breakdown per call.** The cascade leg histogram has no deployment or call, so a slow reply cannot be blamed on one leg after the fact.
- **G7. No measured accuracy.** Nothing scores word errors, names and numbers, false cut-ins or wrong machine verdicts. Machine detections are counted, not checked.
- **G8. No test data.** There is no phone-audio corpus and no way to replay a call through the runner with real models.
- **G9. No self-hosted option for a live call.** The OpenAI client accepts another endpoint, but it needs a key, offers only the fixed OpenAI voice list, and a profile is not saved with a voice its deployment does not offer. It also mixes the usage with real OpenAI usage (package).
- **G10. No failover to another deployment.** A session that cannot open drops to the turn-based loop; one lost mid-call is reopened on the same deployment. The move to another deployment exists only for a profile change that someone asked for.
- **G11. No admission by capacity.** Nothing asks whether a deployment can take one more call. Hosted providers hide this; a fixed server cannot.
- **G12. No cost model for a server.** Prices are per unit used. A server costs per hour, so its price per minute depends on load.

## 4. Definition of complete

"Baseline" is the P0-8 (cost and delay) and P0-9 (quality) reports on the hosted deployments the operator uses. "Candidate" is the self-hosted path. Quality numbers are on the sealed set (S4), scored by someone who did not build the thing. Thresholds are this plan's proposals; the baseline may tighten them and may loosen one only with the maintainer's written agreement.

| Id | Must hold | Checked by |
| --- | --- | --- |
| A1 | For at least 50 calls on each engine in use, the platform's estimated AI cost is within 5% of the providers' own usage records at the same prices | P0-8 reconciliation |
| A2 | Reply delay measured from the recording agrees with the platform's figure plus a stated constant, within 50 ms at p50; the tool itself is within 20 ms on synthetic files with known gaps | P0-3 tests, P0-8 |
| A3 | Reply delay of the candidate, from the recording: p50 not above baseline, p95 at most 100 ms above baseline | P5-3 |
| A4 | Word error rate at most 1.0 point above baseline overall, and at most 3.0 points above it in every accent group with at least 30 minutes of speech | Sealed run |
| A5 | Names, numbers, dates, e-mail addresses and yes/no answers: exact-match accuracy at most 1.0 point below baseline, each kind reported | Sealed run |
| A6 | False cut-ins (the turn is taken before the labelled end) in at most 4% of turns and not above baseline; detector wait p50 at most 500 ms and p95 at most 1,200 ms | Sealed run, 2,000 turns or more |
| A7 | A person taken for a machine: at most 4 in 1,000 human greetings (one-sided 95% upper bound under 1.0%), and not more than the carrier's detection on the same calls. A machine taken for a person: at most 10%. Verdict within 2 s at p50 and 4 s at p95 | Sealed run |
| A8 | Voice: in a blind comparison over an 8 kHz line, the candidate voice is preferred or rated equal in at least 45% of pairs (lower 95% bound), and its mean opinion score is at most 0.2 below baseline | P5-3 listening test |
| A9 | Task completion on the same scripted calls at most 3 points below baseline: 900 pairs or more, one-sided 95% bound | P5-3 |
| A10 | Killing the speech gateway during 100 lab calls leaves no caller in silence for more than 5 s at p95, and 98% of the calls continue on the fallback or reach a person | P3-4 |
| A11 | With the gateway full, new calls go to the fallback before the greeting, and no call in progress gets slower than A3 allows | P3-3, P5-3 |
| A12 | Cost per minute, all in, is at least 30% below baseline at the measured load of a full month, including standby servers and idle time. The report states the saving reached against the 80% target | P5-4 |
| A13 | Every shipped model and voice has a licence entry approved for commercial use, a checksum, a source and a model card; the build fails without them | P1-1 test |
| A14 | The gateway writes no audio and no transcript text to disk or logs. A test searches its volumes and logs for a spoken marker phrase after a run | P2-7 |
| A15 | The recording notice and the AI disclosure are heard in full on the candidate path, also when the caller speaks over them and after a failover during the opening | P3-4, project 07's scenarios |

With speech at 35% of the minute, a 30% saving means cutting the speech cost by about 86%, so a small share makes A12 hard. A saving below 30% at the real load, or a failed quality row, ends the rollout, not the project: the meter, the bench, the small models and failover stay useful for hosted deployments.

## 5. Design and where the code goes

### 5.1 Shape

```
caller ── carrier ── media stream (8 kHz mu-law) ── Orchard node ── cascade ─┬─ speech-to-text ── speech gateway ── STT engine
                                                        │                    ├─ chat ─────────── as today
                                                        │                    └─ text-to-speech ─ speech gateway ── TTS engine
                                                        └─ answerer model (CPU, in process)
```

The runner, cascade, handoff, voicemail and transcript code do not change for a new provider. That is the main reason to build on the cascade.

### 5.2 Owners and reuse

| Need | Owner | Ladder step |
| --- | --- | --- |
| Live transcription and speech | `IAIClientProvider` (`GetRealtimeClientAsync` with a transcription session, `GetTextToSpeechClientAsync`, `GetSpeechVoicesAsync`) | 2, extend: a new provider |
| Connection, key, model name | `AIDeployment` with a deployment display driver, as Cartesia does | 2 |
| Prices and usage | `AIDeploymentPricing`, `IAICompletionUsageStore`, `AIVoiceSessionSummary`, `TelephonyCostSettings` | 1 and 3 |
| Reports | Reports: `AIUsageAnalyticsReport`, `AIVoiceUsageReportDataSet` | 2 |
| "May this deployment take a call now?" | New `IAIDeploymentAvailabilityProvider` in `AI.Core` | 3, missing extension point |
| Which deployment holds the call | New `IVoiceDeploymentRouter` in `Omnichannel.Voice.Core` | 3 |
| Reading caller audio beside the runner | New `ICallerAudioObserver` in `Omnichannel.Voice.Core` | 3 |
| Tiny models | New `SpeechModels` building block, used by the gateway and by the answerer detection module | 4, two consumers from the start |
| Recording, consent, retention | Contact Center recording settings | 1 |

### 5.3 New projects

| Project | Holds |
| --- | --- |
| `src/Abstractions/CrestApps.OrchardCore.SpeechModels.Abstractions` | `IVoiceActivityModel`, `IEndOfTurnModel`, `IAnswererModel`, `SpeechModelManifest` (id, version, licence, source, SHA-256, sample rate, model card) |
| `src/Core/CrestApps.OrchardCore.SpeechModels.Core` | ONNX Runtime (CPU) implementations, the loader that checks the hash, frame buffering. The only project that references ONNX Runtime |
| `src/Startup/CrestApps.OrchardCore.SpeechGateway.Web` | The gateway: an ASP.NET Core app, not packed, built into a container. Beside [`CrestApps.OrchardCore.Asterisk.Web`](../../../src/Startup/CrestApps.OrchardCore.Asterisk.Web/CrestApps.OrchardCore.Asterisk.Web.csproj), the other standalone app |
| `src/Core/CrestApps.OrchardCore.SelfHostedSpeech.Core` | Protocol client, `IAIClientProvider`, availability provider, capacity cache |
| `src/Modules/CrestApps.OrchardCore.SelfHostedSpeech` | Manifest, deployment editor, status page, recipe schema |
| `src/Modules/CrestApps.OrchardCore.AnswererDetection` | The optional in-process answerer model for AI calls. A module of its own, so only sites that enable it carry the native ONNX files |
| `tests/CrestApps.OrchardCore.VoiceBench` | Scripted phone calls, scoring, load runs. A library and a command line |
| `utilities/speech-training` | Python scripts to train and export the small models. No weights, no audio |

Decisions:

- **D1. The gateway is .NET, the engines are not.** Session handling, voice activity, end of turn, limits and authentication are written and tested once in C#. Each engine runs unmodified in its own container behind a small adapter. Rejected: a Python gateway (a second language to maintain and a second copy of the small-model code), and loading large models in the web process (one crash or memory spike would end every call on the node).
- **D2. End of turn runs in the gateway, the answerer model in the web process.** The end-of-turn model needs the audio next to the transcriber. The answerer verdict must also work when a hosted model holds the call, and the web process has that audio.
- **D3. A provider of our own, speaking a known protocol.** The wire format is the subset of OpenAI's realtime transcription and speech endpoints in 5.4, so other servers and clients can be tried. A separate client name is needed for voices, prices, availability and usage lines (G9). For the first bake-off the existing OpenAI client may be pointed at a server as a quick check.
- **D4. Failover replaces the session, not one leg.** The runner already replaces a lost session, and a profile handover already opens the next one on another deployment with the conversation passed on. Failover joins the two; mixing two providers in one cascade is not. The existing speaking fallback stays as a first step for a failed line.
- **D5. Weights are never in git.** Git holds `models.lock.json` with source, version, licence and SHA-256. Weights come from a store the operator controls (object storage or a mounted folder) and are refused when the hash differs. Builds and servers never download "latest".
- **D6. No cloning endpoint.** The gateway speaks only voices from installed voice packs. A pack's manifest names its licence or the signed consent it rests on.

### 5.4 Gateway protocol, version 1

Written in full in P2-2; event names follow OpenAI's realtime reference, to confirm against its current version.

| Endpoint | Use |
| --- | --- |
| `wss /v1/realtime?intent=transcription` | In: `session.update` (format `g711_ulaw` 8 kHz or `pcm16` at 8, 16 or 24 kHz; language; keywords; `turn_detection`), `input_audio_buffer.append`, `input_audio_buffer.commit`. Out: `session.created`, `input_audio_buffer.speech_started`, `input_audio_buffer.committed`, `conversation.item.input_audio_transcription.delta` and `.completed` (with audio seconds and stage times), `error` |
| `POST /v1/audio/speech` | Text, voice, format; answers with raw PCM as it is produced. Cancelling the request stops synthesis |
| `GET /v1/audio/voices` | Voice id, name, language, licence |
| `GET /v1/capacity` | Streams in use, safe limit, draining or not, engine versions |
| `/health/live`, `/health/ready` | Ready only after each engine answered a real short clip |

Every request carries a tenant key. The gateway maps it to a tenant id, a stream limit and allowed models. It keeps audio in memory only.

### 5.5 Routing and failover

- `IVoiceDeploymentRouter.SelectAsync` runs where the realtime deployment is resolved today. Default: return the profile's deployment, so nothing changes for existing sites.
- With routing settings, it asks `IAIDeploymentAvailabilityProvider` (cached for a few seconds, never blocking the answer for more than 200 ms), applies the tenant's call limit and canary share, and returns the chosen deployment, the fallback and the reason. The canary share is decided by a hash of the activity id, so a retry of the same event chooses the same way.
- If the chosen session cannot open, the fallback is tried before the turn-based loop.
- If a session is lost mid-call, the first replacement goes straight to the fallback when the gateway reports it is down or draining; otherwise the same deployment is tried once and then the fallback.
- The voice changes at a mid-call failover. The settings page says so and asks for the closest fallback voice; the bench measures how callers react.
- The chosen deployment, the reason and any failover are written to the call's summary and metrics.
- When no deployment is left, the call is handed to a person or ends with an apology, as today.

### 5.6 Answering machine

- `ICallerAudioObserver` receives the decoded caller frames in the runner's pump. It may not block or throw into the pump.
- The answerer model gives a probability of machine and says when a greeting ended, using speech timing and audio, for the first seconds after the answer.
- It starts in shadow: the verdict is stored next to the carrier's and changes nothing.
- When active, being unsure always means "treat as a person". A machine verdict needs either both sources, or one source and a greeting phrase. One source alone never ends a call.
- Verdicts reach the call through `IAnsweringMachineSignals`, so voicemail behaviour is unchanged.
- Truth labels in production come from the call itself: a "machine" that then held a conversation, or a "person" whose first turn was a greeting ([`VoicemailGreeting.cs`](../../../src/Core/CrestApps.OrchardCore.Omnichannel.Voice.Core/Services/VoicemailGreeting.cs)). They are a signal, not the score.
- A wrong "machine" on a person is a call where someone answered and got no conversation, and a slow verdict is silence after "hello". Project 07 owns what the law says about both. This project supplies the measured rates and never sets a legal threshold.

### 5.7 Candidate models, as read on 2026-12-28

A starting list, not a decision. Model hubs and arXiv could not be opened here, so most rows come from search results or project pages. P1-1 opens every licence file and records it.

Speech-to-text:

| Candidate | Licence reported | Why it is here | To confirm |
| --- | --- | --- | --- |
| [Nemotron Speech Streaming 0.6B](https://huggingface.co/nvidia/nemotron-speech-streaming-en-0.6b) (English) and [Nemotron 3.5 ASR Streaming](https://huggingface.co/nvidia/nemotron-3.5-asr-streaming-0.6b) (40 locales) | NVIDIA Open Model License for the English model; for the 40-locale one, copies of the card name OpenMDW 1.1 or the NVIDIA licence | Built for streaming, in chunks from 80 ms up | Which licence applies; the chunk sizes (1.12 s is reported as the largest); 8 kHz results; streams per GPU. NVIDIA's NIM container is licensed separately from the weights and needs an enterprise licence in production |
| [Voxtral Realtime 4B](https://arxiv.org/abs/2602.11298) | Apache 2.0 | [vLLM serves it](https://docs.vllm.ai/en/v0.35.0/examples/speech_to_text/realtime/) over a realtime WebSocket | GPU need (its card says 16 GB or more); vLLM's example relies on the client for turn ends and uses other event names, so it needs an adapter |
| [Kyutai STT 1B](https://github.com/kyutai-labs/delayed-streams-modeling) (English, French) | Weights CC BY 4.0, server Apache/MIT | 0.5 s delay, built-in semantic voice activity; its page claims 400 streams on one H100 | Phone audio; attribution duty |
| [Parakeet and Canary](https://docs.nvidia.com/nemo/speech/nightly/asr/featured_models.html) | CC BY 4.0 reported for Parakeet TDT v3 | Accuracy reference | Streaming quality |
| [Moonshine](https://github.com/moonshine-ai/moonshine) | MIT; some older non-English models are non-commercial | CPU streaming | Accuracy on phone audio |
| [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx) with streaming Zipformer | Apache 2.0; each model has its own licence | CPU, C# support, WebSocket server | Accuracy on phone audio |
| Whisper large v3 with faster-whisper | MIT | Well-known reference; not a streaming model | Use for offline comparison only |

Text-to-speech:

| Candidate | Licence reported | Note |
| --- | --- | --- |
| [Kokoro 82M](https://huggingface.co/hexgrad/Kokoro-82M) | Apache 2.0 | Small and fast. The usual text front end installs espeak-ng, which is GPL; pages disagree on the origin of the training audio, and one says part of it was made by closed commercial speech models |
| [Qwen3-TTS](https://github.com/QwenLM/Qwen3-TTS) 0.6B and 1.7B | Apache 2.0 | Streaming; [served by vLLM-Omni](https://docs.vllm.ai/projects/vllm-omni/en/latest/serving/speech_api/). Can clone voices, which stays off |
| [Kyutai Pocket TTS](https://github.com/kyutai-labs/pocket-tts) | MIT or CC BY 4.0, sources differ | Runs on CPU, about 200 ms to first sound by its own page |
| [CosyVoice 3](https://github.com/FunAudioLLM/CosyVoice) | Apache 2.0, but a disclaimer on the page says its content is "for academic purposes only" | The sentence may cover only the page's samples. Excluded until a lawyer clears it |
| [Orpheus](https://github.com/canopyai/Orpheus-TTS) | Repository Apache 2.0; built on a Llama 3B model | The Llama licence may apply to the weights |
| [Chatterbox](https://github.com/resemble-ai/chatterbox) | MIT | Its page says it is retired and no longer maintained as of August 2026. Reference only |
| [Piper](https://github.com/OHF-Voice/piper1-gpl) | GPL-3.0 or later; the older MIT repository is archived; voices have their own terms | Only as a separate process, and only after legal advice. Never linked into our code |

Voice activity and end of turn:

| Candidate | Licence reported | Note |
| --- | --- | --- |
| [Silero VAD](https://github.com/snakers4/silero-vad) | MIT | Supports 8 kHz directly; ONNX; under 1 ms a chunk by its page. Default choice |
| [Smart Turn v3.2](https://github.com/pipecat-ai/smart-turn) | BSD 2-Clause | 8 MB ONNX, about 65 ms on a small cloud CPU by its page, 16 kHz input, 23 languages, open training scripts. Default end-of-turn candidate; the licence of its data sets is not stated there |
| Turn events of the transcriber | As the model | Compare before adding a second model |
| [LiveKit turn detector](https://huggingface.co/livekit/turn-detector) | LiveKit Model License: only with the LiveKit Agents framework | Excluded: we do not run that framework |
| [TEN VAD](https://github.com/TEN-framework/ten-vad/blob/main/LICENSE) | Apache 2.0 with added conditions: no deployment that competes with Agora, and only for the deployer's own application and its direct users | Excluded |

Public data and benchmarks:

| Set | Use | Licence and limits |
| --- | --- | --- |
| [AppTek Call-Center Dialogues](https://arxiv.org/pdf/2604.27543) | English word errors over 14 accent groups, 128.6 hours, role-played calls | CC BY-SA 4.0 reported, not confirmed; its card says for evaluation, not training. Sample rate not confirmed |
| [Switchboard](https://catalog.ldc.upenn.edu/LDC97S62), [Fisher](https://catalog.ldc.upenn.edu/LDC2004S13), [CALLHOME](https://catalog.ldc.upenn.edu/LDC2026S08) | Real telephone speech | Linguistic Data Consortium agreements; commercial use depends on membership type. Ask before buying |
| [CallCenterEN](https://web3.arxiv.org/abs/2507.02958) | None | CC BY-NC 4.0: not for commercial work |
| [TurnBench](https://turnbench.sesame.com/) | End of turn and interruption | Licence not found. [A later paper](https://arxiv.org/pdf/2612.05869) says version 1 can be scored well by reacting to voice alone; use version 2 |
| Smart Turn test set | End of turn | Licence not stated on the project page |
| [OpenAMD](https://arxiv.org/pdf/2610.26100) | Answering machines, more than 500 recordings, 7 languages | Machine side is synthetic. Licence not found |
| [Pipecat STT benchmark](https://github.com/pipecat-ai/stt-benchmark) | A method for scoring meaning, and delay | No phone audio; reference transcripts made by a model |

Two findings shape the plan. A December 2026 paper reports that [end-of-turn gains on a benchmark only partly carry over](https://arxiv.org/pdf/2612.17185) to calls recorded elsewhere, so public scores only shorten the list and fresh recordings decide. And no open 8 kHz set with checked names and numbers was found, so we must record one. One vendor-authored paper reports [voicemail detection from speech timing alone](https://arxiv.org/abs/2604.09675) with a very low false rate on CPU, in the author's own validation and not reviewed; that is a reason to try simple features first, not a number to rely on.

### 5.8 Cost per minute

All inputs are measured; none is assumed in this document.

- `C = carrier + media streaming + detection per call / minutes per call + language model + speech`
- Hosted cascade: `speech = p_stt × listening minutes + p_tts × characters`, per call minute.
- Speech-to-speech baseline: the hosted speech figure is `realtime model cost − chat cost of the same calls on a cascade`, per call minute. The second term is measured on a hosted cascade, which needs no server.
- Self-hosted: `speech = (Σ servers: hourly price × hours on) ÷ call minutes served`, plus storage, traffic and the fallback's own minutes.
- `utilisation = call minutes served ÷ (hours on × 60 × safe streams per server × servers)`. "Safe streams" is the most that still meets A3, not the most that runs.
- Break-even: `minutes per month = monthly cost of the smallest redundant setup ÷ (hosted speech − self-hosted cost that grows with minutes)`, both per call minute. The second term is traffic, storage and the fallback's share.
- Break-even is no saving at all. For the 30% of A12 the volume must be `monthly cost of the setup ÷ (hosted speech − growing cost − 0.30 × C)`, which has no answer when speech is 30% of `C` or less. Example without prices: with speech at 35% of `C` and no growing cost, the 30% saving needs 7 times the break-even minutes; at 50%, 2.5 times. Both hold only while the busiest moment fits the safe streams.

Worked example of why load matters, without prices: two servers that can each hold 100 streams, on all month (730 hours), offer 8.76 million stream-minutes. An operator with 20,000 AI minutes uses 0.23% of that, so each minute carries about 440 times the cost it would on full servers. Such an operator should stay hosted, choose a CPU-only path, or rent open models by the minute from a host. The report must show the result at the measured load, at its busiest hour, and at 10%, 25% and 50% utilisation, next to each other.

### 5.9 Privacy and legal design

This is not legal advice; items marked "lawyer" are in section 9.

- No voiceprints. No speaker identification, no speaker embeddings stored, no diarisation. Callers are told apart by channel. Illinois class actions already [target AI voice and meeting tools over voiceprints](https://www.fisherphillips.com/en/news-insights/ai-meeting-tools-are-the-latest-target-of-illinois-bipa-class-actions.html), and [Texas law](https://statutes.capitol.texas.gov/Docs/BC/htm/BC.503.htm) lists a voiceprint as a biometric identifier that needs notice and consent. Whether the inside of a speech model counts is a question for a lawyer.
- Production calls are never training data by default. A recording enters the corpus only with a consent that names training and testing, separate from consent to be recorded.
- Each corpus file carries a participant id, so a withdrawal removes the files and lists the models trained on them. The retention period is set before the first recording.
- A voice is used only with a licence that allows it, or a signed agreement with the person. [New York](https://publications.lawschool.cornell.edu/jlpp/2025/02/11/the-digital-replica-contracts-act-an-evaluation-of-new-yorks-new-protections-for-performing-artists) and California (AB 2602, to confirm against the statute) set terms for contracts about digital replicas of a voice.
- AI voices on outbound calls are "artificial" under US telephone rules since [the FCC's 2024 ruling](https://www.fcc.gov/document/fcc-makes-ai-generated-voices-robocalls-illegal), whoever hosts the model. Project 07 owns consent and disclosure.
- In the EU, telling people they are talking to an AI applies since 2 August 2026. Machine-readable marking of generated audio applies from the same day, with a later date, 2 December 2026 in most sources, [only for systems that were on the market before](https://www.ropesgray.com/en/insights/viewpoints/102nfqm/you-talkin-to-me-operationalising-the-eu-ai-acts-transparency-obligations). Both dates have passed, so a new self-hosted system has no grace period. A self-hoster may take on the marking duty that a hosted provider carries today. Telephone audio may not preserve a watermark; the lawyer decides what is required.

### 5.10 Changes in CrestApps.Core

These live in the maintainer's other repository and need a package release. The first is item 08-P0-10; the others are 08-P2-9. None blocks P0 or P1: until the first is released, the baseline adds the characters of cancelled lines from the transcripts and says so.

- Meter speech that was cancelled (G4).
- Start synthesising the next fragment while the previous one plays, and allow a shorter first fragment.
- Add the deployment name to the cascade leg histogram (G6).
- Let a session ask for 8 or 16 kHz input, so the call audio is resampled once.

## 6. Work

Sizes: S up to about 500 changed lines, M about 1,500, L about 3,000, tests included. New runner code goes in new partial files: `RealtimeVoiceConversationRunner.Pumps.cs` is at 787 lines and [`FileSizeRatchetTests`](../../../tests/CrestApps.OrchardCore.Tests/Architecture/FileSizeRatchetTests.cs) allows 800.

### P0. Baseline: what a minute costs, how long callers wait, how good it is

Goal: true numbers for today's engines, and the bench to repeat them. Entry: none; P0-1 to P0-7 and P0-10 need no account or budget. The cost half (P0-8) comes first and decides gate 0 on its own, because it needs test calls but no corpus.

- [ ] **08-P0-1 Correct cost of each AI call** (size M; needs nothing)
  - Build: an `IAIVoiceCallCostCalculator` in `AI.Core` that adds the metered usage records of the call's AI session, each priced by its own deployment through `AIUsageCostEstimator` (both in the package), plus carrier minutes. The records are found by session id: `IAICompletionUsageStore` reads by date only, but `AICompletionUsageIndex` has the column, so a small query beside it does, with a database index on it. The report joins them in memory today and moves to the same calculator. Split into listening, language model, speaking, realtime audio, review after the call, and carrier. Store the split on `AIVoiceSessionSummary`. Records that arrive after the summary (the review runs later) are added by a follow-up recalculation. Two currencies are kept apart, never added.
  - Checks: a realtime call with token prices, a cascade with three priced legs, a turn-based call and an unpriced deployment each give a hand-computed amount; a call handed to a second profile prices each deployment's part; a record of each cascade leg carries the call's session id; a late record changes the total once; the documentation page matches. First write the failing tests for G1 and G2. A data upgrade is not needed: older summaries keep their stored estimate and are marked as such in the report.
- [ ] **08-P0-2 Meter carrier speech and other per-call charges** (size M; needs 08-P0-1)
  - Build: `TelephonyCostSettings` gains optional prices for transcription per minute, spoken text per character, media streaming per minute and machine detection per call. The turn-based loop meters characters it speaks and the time transcription is on. Settings editor, recipe schema (`TelephonyCostSettingsSchema`); the new prices start empty, so no migration. Journey `Telephony/CallCosts`.
  - Checks: a scripted turn-based call with known text and listening spans gives the exact characters and seconds; a failed start of transcription counts nothing; a provider call with no detection is not charged for it; a repeated webhook does not count twice.
- [ ] **08-P0-3 Reply delay measured from the recording** (size M; needs nothing)
  - Build: in `VoiceBench`, a reader for two-channel call audio that finds speech spans per channel and reports reply delay, overlap, cut-ins and dead air. It uses no platform timestamps, so it judges every engine alike.
  - Checks: synthetic files with known gaps from 200 ms to 3 s, with noise at 10, 20 and 30 dB, are measured within 20 ms; swapped channels are detected; a mono file is refused.
- [ ] **08-P0-4 Stage times per reply** (size M; needs nothing)
  - Build: a `VoiceTurnTiming` per reply: voice stopped, turn taken, first model text, first speech bytes, first packet written, session deployment. Percentiles per stage on the summary; new stage tag on the metrics. For turn-based calls, use the event's own time and say which stages cannot be seen (G5). Both report data sets and the usage page show it.
  - Checks: with a fake clock and scripted events, the stages add up to the reply delay to the millisecond; an interrupted reply is not counted; a missing stage is empty, not zero.
- [ ] **08-P0-5 Play a recorded caller through the real runner** (size L; needs 08-P0-3)
  - Build: `VoiceBench` hosts a site with `OrchardTestHost` and registers a media provider named `VoiceBench` that feeds 8 kHz mu-law frames at real speed and captures the answer. The media is `IContactCenterVoiceMediaSession`, as on a live call. A caller script is a small state machine: play a clip, wait for the assistant to stop, branch on what it said, interrupt at a moment, stay silent, answer as a voicemail. Network delay, jitter and loss are options. Tools are mocked as `AIConversationSimulator` does. Uses the seeded scheduler of S2 if it exists; otherwise a seed parameter with the same shape.
  - Checks: with fake deployments, the same seed gives the same event order twice; barge-in, voicemail, handoff and hangup scripts reach the expected outcome; 20 calls in parallel keep frame timing within 5 ms at p95 on the build machine, else the run is marked invalid.
- [ ] **08-P0-6 Corpus rules, consent text and recording kit** (size M; needs nothing)
  - Build: a data statement (what, who, accents, noise, languages), draft consent for the lawyer, a manifest schema (participant, consent version, expiry, licence, device, network, labels), a recording script with prompts for names, numbers, dates, e-mail addresses, hesitations, short answers, interruptions and phone greetings, and a checker. Files live in private storage; the repository holds only the schema, the scripts and invented sample files.
  - Checks: the checker rejects a file without consent, past expiry, not 8 kHz mono per channel, or with a participant in both the development and the sealed part.
  - Target size: development part, 60 people, 10 hours, 3,000 caller turns. Sealed part, 40 other people, 2,000 turns, 1,000 human greetings and 600 machine greetings. At least 30 minutes per accent group reported.
- [ ] **08-P0-7 Scoring library** (size M; needs nothing)
  - Build: word error rate with a written normaliser, exact match for names, numbers, dates, e-mail addresses and yes/no, cut-in and wait for end of turn, confusion counts for answerers, task result from the mocked tools' calls. All with 95% intervals resampled by call, not by word, and by accent group.
  - Checks: hand-scored examples for every measure ("two five" and "25" are the same number, "fifteen" and "fifty" are not); a fixed seed gives fixed intervals; an empty group is reported as not measured.
- [ ] **08-P0-10 Meter speech that was cancelled (`CrestApps.Core`)** (size S; needs nothing; other repository)
  - Build: the text-to-speech usage wrapper records the characters sent and the audio received also when the stream is stopped early or fails (G4); then the version update here.
  - Checks: a stream stopped after the first bytes leaves one record with the full character count; a finished one still leaves one; a refused request leaves none.
- [ ] **08-P0-8 Cost and delay baseline, and gate 0** (size S; needs 08-P0-1, 08-P0-2, 08-P0-3, 08-P0-4)
  - Build: at least 50 live test calls on each engine in use, held by people who agreed in writing to be recorded for this; where the engine in use is speech-to-speech, run the same calls on a hosted cascade too, for the chat cost of 5.8; reconcile the cost with the providers' usage records (A1); measure the delay from the recordings (A2); write the report to `docs/engineering/telephony/` with inputs, not with commercial terms. It states speech's share `s`, the operator's monthly minutes and busiest hour, and both volumes of section 5.8.
  - Checks: another person repeats the calculation from the exports and gets the same result; A1 and A2 pass, or the report names the part that does not reconcile and by how much.
- [ ] **08-P0-9 Quality baseline** (size S; needs 08-P0-5, 08-P0-6, 08-P0-7, 08-P0-8)
  - Build: run the recorded development set through each engine in use on the bench; fill in the baseline column of section 4 for A4 to A9. The voice row waits for 08-P1-3.
  - Checks: another person repeats one run and gets the same conclusions; every row has its interval and its number of calls.

**Gate 0.** Continue to P1's large-model work only if speech is at least 35% of the all-in minute and the operator's monthly minutes, now or in a plan the maintainer accepts, are above the volume that saves 30% with the smallest redundant setup (section 5.8), at a quoted price per server. Safe streams and the cost that grows with minutes are not measured yet (08-P1-5 does that): take the growing cost as zero and two servers of the quoted GPU class. That favours self-hosting, so a pass is provisional until gate 1. Otherwise: 08-P1-4, 08-P2-1, 08-P3-1, 08-P3-2 and P4 go on, and the rest waits. If carrier or model cost dominates, the report says so, since that is where the money is.

Exit: both baselines published, gate 0 decided in writing. Gate 0 does not wait for 08-P0-9.

### P1. Compare open options

Goal: a decision with numbers. Entry: gate 0, GPU access, development corpus. 08-P1-4 needs only the corpus and a CPU, and goes on whatever gate 0 says.

- [ ] **08-P1-1 Licence ledger and engine runner** (size M; needs 08-P0-3, 08-P0-7)
  - Build: `models.lock.json` and a licence ledger (licence text hash, commercial use, attribution, training-data notes, reviewer, date), a test that fails for a model without an approved entry, and `VoiceBench` adapters to start each engine from a pinned image and stream audio at real speed.
  - Checks: an unapproved or changed file is refused; LiveKit's detector and TEN VAD are recorded as excluded with the reason.
- [ ] **08-P1-2 Speech-to-text comparison** (size M; needs 08-P1-1, 08-P0-9)
  - Build: run the 5.7 list on the development set and the allowed public sets, at 8 kHz input, with each chunk size. Include the hosted baseline and one open model served by a third-party host.
  - Checks: A4, A5, delay to partial and to final text, behaviour on silence and noise (invented words per minute of non-speech, target 0), all with intervals. Keyword boosting is tested where a model offers it. At most three go on.
- [ ] **08-P1-3 Text-to-speech comparison** (size M; needs 08-P1-1)
  - Build: 200 sentences of real call kinds (greetings, disclosures, prices, dates, addresses, spelled names), synthesised, passed through the outgoing 8 kHz path, and played blind.
  - Checks: first-byte time, sentences misread (transcribed back and checked by a person), preference and opinion score by at least 24 listeners. The number of listeners is to be confirmed against ITU-T P.808. Every voice has a licence. At most two go on.
- [ ] **08-P1-4 Voice activity, end of turn and answerer comparison** (size M; needs 08-P0-9)
  - Build: Silero, Smart Turn v3.2, fixed silences of 500, 700 and 900 ms, the transcriber's own turn events and the hosted detectors on the same turns; the carrier's detection, a timing-only classifier and an embedding classifier on the same greetings. Runs on CPU.
  - Checks: A6 and A7 curves (cut-ins against wait; false machine against time), by language and by device. The result says whether training in P4 is needed at all.
- [ ] **08-P1-5 Load and cost model** (size M; needs 08-P1-2, 08-P1-3)
  - Build: raise the number of parallel streams until A3 breaks, on two GPU classes and on CPU; record safe streams, memory and start-up time. A calculator turns measured load, safe streams, redundancy and hours on into cost per minute as in 5.8. Prices are typed in by the operator and are not stored in the repository.
  - Checks: the calculator reproduces the worked example; a one-hour run at the safe limit shows no drift in delay or memory; results name the exact image, driver and model hash.
- [ ] **08-P1-6 Decision record and gate 1** (size S; needs 08-P1-2, 08-P1-3, 08-P1-4, 08-P1-5)
  - Build: one page: winner, runner-up, rejected and why, cost at the real load, what would change the decision, date to look again.
  - Checks: someone who ran none of the tests recomputes the table from the raw files.

**Gate 1.** Build P2 only if one pair passes A4, A5 and A8 on the development set, both licences are approved, and the modelled all-in saving at the measured load is at least 30%. If the pair passes on quality but not on cost, choose the open models on a third-party host (no servers; this still needs 08-P2-5 and 08-P2-6, and a host that speaks the 5.4 subset or an adapter for it) or stop. If nothing passes, stop P2, look again after six months, and keep 08-P3-1, 08-P3-2 and P4.

Exit: gate 1 decided in writing.

### P2. Gateway and provider

Goal: a self-hosted deployment that a cascade can name like any other. Entry: gate 1. P2-1 can start earlier, for P4.

- [ ] **08-P2-1 Small-model building block** (size M; needs 08-P1-4)
  - Build: `SpeechModels.Abstractions` and `SpeechModels.Core` with Silero and the chosen end-of-turn model on ONNX Runtime CPU, hash check, one session shared by calls, bounded threads. Catalogue entry in `building-blocks.md`.
  - Checks: outputs match the reference Python run within 1e-3 on 100 clips; 200 parallel streams stay under 10 ms a frame at p95 for voice activity on 4 cores; a wrong hash stops the load with a clear error; memory is flat over a million frames; a layering test forbids ONNX Runtime anywhere else.
- [ ] **08-P2-2 Protocol and gateway with a fake engine** (size L; needs 08-P2-1)
  - Build: the written protocol, the gateway app with keys, tenant limits, capacity, health, metrics, graceful drain, and a fake engine that answers from a script.
  - Checks: contract tests for every event; a slow reader does not block other streams; an oversize or malformed frame closes only its own stream; a wrong key is refused before any audio is read; a tenant at its limit gets a clear "full" answer; drain refuses new streams and lets old ones finish.
- [ ] **08-P2-3 Speech-to-text adapter with turn detection** (size M; needs 08-P2-2)
  - Build: the winning engine behind `ITranscriptionEngine`; resampling once from 8 kHz; end of turn from the model with a longest-wait limit; `speech_started` early enough for barge-in; stage times in the final event.
  - Checks: the P1-2 score is reproduced through the gateway within 0.3 points; an engine crash ends its streams with an error within 1 s; a turn never stays open longer than the limit; silence gives no text.
- [ ] **08-P2-4 Text-to-speech adapter and voice packs** (size M; needs 08-P2-2)
  - Build: the winning engine behind `ISynthesisEngine`, cancellation that frees the GPU, voice packs with manifest and licence, a cache only for lines marked as fixed text.
  - Checks: first byte at p95 within the P1-5 figure at the safe load; cancelled speech stops within 100 ms and is metered up to that point; a pack without licence or consent reference is refused; numbers, dates and money are read as in the P1-3 list.
- [ ] **08-P2-5 Provider client** (size M; needs 08-P2-2)
  - Build: `SelfHostedSpeech.Core` with an `IAIClientProvider` for client name `SelfHostedSpeech`: transcription session, streaming speech, voices, usage in audio seconds and characters, availability provider.
  - Checks: the provider passes the same behaviour tests as a cascade leg with a fake server: partial text interrupts, final text answers, a dropped socket gives an error event, a refused key gives a readable message. `VoiceBench` completes 20 scripted calls through a cascade using it.
- [ ] **08-P2-6 Module, deployment editor and status page** (size M; needs 08-P2-5)
  - Build: the `SelfHostedSpeech` module: address, key (`StoredSecret`, cleared when the address moves to another server, as the Cartesia editor does), model, a "Test connection" action that sends a short clip and shows heard text, delay and voices, and a status page with streams, limit, versions and last failure. Recipe schema, README, docs page, user manual. Journey `SelfHostedSpeech/AddDeployment`.
  - Checks: a tenant can set it up with only a recipe and a secret; the status page works when the server is down; permission tests for every action.
- [ ] **08-P2-7 Images, compose file and sizing guide** (size M; needs 08-P2-3, 08-P2-4)
  - Build: container builds for the gateway and pinned engine images, a compose file for one server, a resource in the [Aspire host](../../../src/Startup/CrestApps.Aspire.AppHost/Program.cs), settings for weights by mount or object store, encrypted traffic between services, a CPU-only profile, and a guide with the measured table from P1-5.
  - Checks: a clean machine reaches "ready" from the guide alone; A14; the containers run without root and without internet once weights are present; an image scan has no known critical finding on the build date.
- [ ] **08-P2-8 Cost of a server on the report** (size M; needs 08-P0-1, 08-P2-5)
  - Build: hourly price and number of servers per self-hosted deployment, hours on and stream time from the gateway, and a monthly line on the usage report: cost, minutes, utilisation, cost per minute, and the break-even against the fallback deployment's prices.
  - Checks: a month with known hours and minutes gives the hand-computed figure; an idle month shows the full cost, not zero; the part of the month before the server existed is not charged; a deployment is priced one way only, per unit or per server.
- [ ] **08-P2-9 Framework changes** (size M; needs 08-P0-8; other repository)
  - Build: the last three changes of 5.10 in `CrestApps.Core`, then the version update here.
  - Checks: the gap between two fragments of one reply is under 50 ms at p95 with a fake engine; existing cascade tests pass unchanged.

Exit: 100 scripted calls through the self-hosted path with no platform error; A13 and A14 pass.

### P3. Routing, limits and failover

Goal: no caller notices a server problem beyond one short apology. Entry: P3-1 and P3-2 need only P0, and also help hosted deployments.

- [ ] **08-P3-1 Choose the deployment before the call** (size M; needs 08-P0-4)
  - Build: `IVoiceDeploymentRouter`, `IAIDeploymentAvailabilityProvider`, `AIVoiceRoutingSettings` (fallback deployment, canary deployment and share, most calls at once), settings editor with permission and recipe schema, reason on the summary. If the first session cannot open, the fallback is tried before the turn-based loop. Journey `Omnichannel/VoiceRouting`.
  - Checks: no settings means the same deployment as today in every existing test; an unavailable first choice adds at most 200 ms before the fallback opens; the canary share over 10,000 activity ids is within 1 point; the greeting is asked for once.
- [ ] **08-P3-2 Continue a call on the fallback** (size M; needs 08-P3-1)
  - Build: the recovery path accepts another deployment, as in 5.5, with that deployment's voice and turn detection. It shares one method with the profile handover, which already opens a session elsewhere and goes back on failure; the summary lists each deployment with its minutes so the cost is right.
  - Checks: loss while the caller speaks, while the assistant speaks, during a tool call, during the opening notice, during a voicemail message and during a handoff each end as written in a table in the test; a tool that already ran is not run again; two losses do not loop.
- [ ] **08-P3-3 Limits by tenant and by server** (size M; needs 08-P2-5, 08-P3-1)
  - Build: the gateway's per-key limit decides; the tenant setting is an extra, lower limit. A reservation is made at selection and freed at the end, or after a short time if the call never starts. Alerts for "full" and for the share of calls sent to the fallback.
  - Checks: 200 calls starting together on two web nodes never exceed the limit; a crashed web node's reservations are freed; one tenant at its limit does not affect another.
- [ ] **08-P3-4 Break it on purpose** (size M; needs 08-P3-2, 08-P2-7)
  - Build: `VoiceBench` faults: kill the gateway, kill an engine, freeze an engine, add 2 s of delay, fill the server, expire the key, cut the network, restart during deployment.
  - Checks: A10 and A15; a frozen engine is found within 2 s, not at a socket timeout; every case leaves a summary with the true outcome.
- [ ] **08-P3-5 Scale and update without dropping calls** (size S; needs 08-P3-3, 08-P2-7)
  - Build: scale on streams in use, keep one spare server during calling hours, drain before stopping, warm up before "ready". Documented for compose and for a container platform.
  - Checks: a rolling update under 50 calls drops none; going from one to two servers keeps A3; if warm-up takes longer than load takes to rise, the guide says to schedule capacity instead.

Exit: A10, A11 and A15 pass in the lab.

### P4. Small models tuned for phone audio

Goal: fewer cut-ins, shorter waits and fewer people taken for machines, whatever provider speaks. Entry: 08-P1-4. Does not depend on gate 0 or gate 1.

- [ ] **08-P4-1 Listen beside the call, in shadow** (size M; needs 08-P2-1)
  - Build: `ICallerAudioObserver`, the `AnswererDetection` module in shadow mode, verdict and time stored next to the carrier's, and a report that compares them. Audio is not kept.
  - Checks: an observer that throws or is slow changes no frame timing; the module off means no ONNX file is loaded; the verdict is stored once per call; the report counts the calls where the two disagree.
- [ ] **08-P4-2 Train end of turn on phone audio** (size M; needs 08-P1-4)
  - Build: scripts that prepare consented 8 kHz turns, fine-tune the chosen model, export ONNX, and write a model card (data, licences, languages, results by group, limits, hash). Data that may not be used for training is refused by its manifest. A model trained on public data alone is always the comparison.
  - Checks: A6 on the development set by people not used in training; a second recording source confirms the gain (5.7); a re-run with the same seed is within 0.5 points; ONNX and training outputs match.
- [ ] **08-P4-3 Train the answerer model** (size M; needs 08-P1-4, 08-P0-6)
  - Build: timing features first, then embeddings if they add something; call screening by phone assistants, phone menus, silence, fax tones and music as classes of their own; model card.
  - Checks: A7 on the development set; results by accent, by device and for short answers such as "yes?" and a cough; unsure is a possible answer and is counted.
- [ ] **08-P4-4 Use the verdict** (size M; needs 08-P4-1, 08-P4-3)
  - Build: the rule of 5.6, a site setting (off, shadow, active), and an alert when machine verdicts are later contradicted more often than a set share.
  - Checks: a table of every combination of carrier, local and phrase verdict with its result; one source alone never ends the call; project 07's scenarios run with this on; at least 1,000 shadow calls were reviewed before "active" can be chosen on the reference site.

Exit: A6 and A7 pass on the sealed set.

### P5. Shadow, canary and rollout

Goal: proof on real calls, with a way back. Entry: gate 2.

**Gate 2.** Exits of P2 and P3 met, legal answers for section 9 received, rollback rehearsed.

- [ ] **08-P5-1 Shadow transcription** (size M; needs 08-P2-5, 08-P4-1)
  - Build: for a share of calls, the caller's audio also goes to the self-hosted transcriber. Its text is compared in memory with the live transcript and dropped; only counts, delays and lengths are kept. Allowed only where the site's recording and AI notice covers it.
  - Checks: shadow cannot delay or end a call, with the shadow server frozen, slow or down; no text is written; the share is respected.
- [ ] **08-P5-2 Canary with automatic return** (size M; needs 08-P3-1, 08-P2-8)
  - Build: watch calls on the canary against calls on the main deployment at the same time: lost sessions, reply delay p95, callers hanging up in the first 20 seconds, asks to repeat, handoffs, voicemail share, opt-outs. Past a limit the canary share goes to zero and the owner is told.
  - Checks: replayed days with a planted fault are stopped; replayed normal days are not stopped more than once in 30; every automatic stop names the measure.
- [ ] **08-P5-3 Sealed acceptance run** (size S; needs 08-P3-4, 08-P4-4, 08-P5-2)
  - Build: nothing new: the sealed-check runner (S4) scores A3 to A9 and A11 and returns numbers only.
  - Checks: the people who run it did not build the path; a failed row gets a fix and a new sealed sample, not a second try on the same one.
- [ ] **08-P5-4 One month and gate 3** (size S; needs 08-P5-1, 08-P5-3)
  - Build: 1%, 10%, 50% of eligible calls, each step held for at least 500 answered calls and 7 days, then a full month at the final share. A report with cost, utilisation, quality and incidents.
  - Checks: A12 from invoices, not from the estimate.

**Gate 3.** Recommend the self-hosted path in the documentation only if A3 to A12 hold for the month. Otherwise it stays available, marked as not recommended below the measured break-even.

## 7. Tests

Builders write, for every item: unit tests with fakes and a fake clock, contract tests between client and gateway against one shared set of messages, and the named checks. Every screen ships its Playwright journey at desktop and phone width, its UX checklist, screenshots and docs, as `AGENTS.md` asks. Tests with real models or audio do not run on pull requests: they run on a labelled machine with a GPU, weekly and before a gate, and publish numbers with the exact versions.

Builders do not see:

- The sealed corpus part: other people, other devices, recorded after the design is fixed, held under S4.
- Sealed call scripts for task completion, with traps: a caller who corrects a number, says "fifteen" on a bad line, pauses for four seconds inside an address, or answers "yes?" and waits.
- Planted faults in the gateway and in the cost calculator, to see whether the checks notice.
- A second look at 5% of all human labels, by a person who does not know the first label. Agreement is published; where two people disagree on more than 5% of end-of-turn labels, A6 is reported on the agreed ones as well.

Model-written transcripts are never the truth for a score. They may help a person work faster.

## 8. Risks and the hardest part

The hardest part is honest data: enough freshly recorded phone calls, with the right consent, from people who sound like the operator's callers. Every quality claim rests on it.

| Risk | What we do |
| --- | --- |
| Volume too low, so servers cost more | Gate 0 and gate 1 use the real load; the monthly report keeps asking |
| Speech is a small share of the cost | P0-8 says so first; small models and failover still pay |
| Wins on benchmarks, loses on phones | Public scores only shorten the list; two recording sources |
| A licence turns out to forbid our use | Ledger with an approval per file; a runner-up ready for each model |
| A model is abandoned (one candidate already is) | Pinned images and weights we hold; adapters behind two small interfaces |
| The cascade is slower than a speech-to-speech model | A3 compares with the engine in use now; if the operator uses speech-to-speech and A3 fails, the self-hosted path is offered only against hosted cascades |
| A person treated as a machine | Unsure means person; two sources; shadow first; rates given to project 07 |
| One server failure ends many calls | Limits, drain, failover, faults rehearsed |
| The voice changes in the middle of a call | Closest fallback voice chosen in advance; caller reaction measured |
| Accent groups served worse | Results by group are part of A4 and block the gate |
| Running GPU servers is new work for a small team | Third-party hosting of the same open models is an accepted result |

## 9. What needs a person

| Need | Who | Blocks | What can go on without it |
| --- | --- | --- | --- |
| Provider and carrier usage exports for the test period, and prices typed into the site | Maintainer | 08-P0-8 | All other P0 building |
| Test phone numbers, a carrier account for tests and people to take calls | Maintainer | Live half of 08-P0-8, 08-P5-4 | Bench runs |
| Consent text, retention and withdrawal rules reviewed | Lawyer (US states in use, and the EU if served) | Any corpus recording | 08-P0-1 to 08-P0-8 (the test calls of 08-P0-8 are between people who agreed in writing), 08-P0-6 drafting, checker, invented files |
| About 100 paid speakers over the accents served, and two people to label | Maintainer, or a data company with a licence for training and testing | 08-P0-9, 08-P1-2, 08-P1-4, 08-P4-2, 08-P4-3 | Gate 0; public sets for a first ranking |
| GPU budget and a cloud account with GPU quota | Maintainer | 08-P1-2, 08-P1-3, 08-P1-5, P2 tests | 08-P1-4, P3-1, P3-2 and P4 run on CPU |
| Answers on GPL parts, NVIDIA terms, the Llama licence and attribution | Lawyer | Approval in 08-P1-1 for those models | Permissively licensed candidates |
| Biometric, call-monitoring and EU marking questions of 5.9 | Lawyer | Gate 2, 08-P5-1 | All lab work |
| Voice agreement, only if a voice of our own is wanted | Lawyer and the speaker | That voice | Licensed stock voices |
| Linguistic Data Consortium membership, only if wanted | Maintainer | Use of those sets | Everything else |
| 24 or more listeners | Maintainer or a listening panel | 08-P1-3, 08-P5-3 | Automatic checks |
| A private place for audio and weights | Maintainer, with S4 | Storing the corpus, 08-P0-9, 08-P2-7 | Code |
| A release of `CrestApps.Core` | Maintainer | 08-P0-10, 08-P2-9 | Everything else |
| Written decisions at gates 0 to 3 | Maintainer | The next phase | Items the gate does not cover |

## 10. Dependencies and shared work

- **S4 (project 02)** holds the sealed corpus and call scripts. Until it exists, no result may be called accepted.
- **S2 (project 09)** gives the seeded clock and faults. The bench runs in real time with real models, so it takes from S2 the seed and fault names, not the virtual clock.
- **Project 07** simulates carriers and rules. It should reuse the caller scripts and the `VoiceBench` media provider for calls that need sound, and gets measured machine-detection rates and delays. This project runs 07's disclosure and abandonment scenarios before gate 2.
- **Project 04** scores office tasks done by an AI. The mocked-tool task scripts and the statistics in 08-P0-7 should be one library: 04 needs pairs and intervals too (04-P0-9). Whoever starts first owns it.
- **PR #1319** changes the voice core, mainly secure keypad capture. Merge it before P3 and P4 touch the same files. While a caller types card digits, the keypad capture rules of that PR also apply to `ICallerAudioObserver` and to shadow audio: nothing is observed or forwarded.
- **[AI-to-agent handoff plan](../omnichannel/ai-agent-handoff-project-plan.md)** and **[soft phone audio quality](../telephony/soft-phone-audio-quality.md)** stay as they are. The second one's rule is kept here: a value that was not measured is shown as missing, never as zero.
- New building blocks go in [`building-blocks.md`](../building-blocks.md): SpeechModels, the availability provider and the voice deployment router.

## 11. Open questions

| Question | Recommendation | Default if nobody answers |
| --- | --- | --- |
| Is a 30% saving at the real load enough to run servers? | Yes as the minimum; report against 80% | 30% |
| Which languages first? | English only for the gates, then the operator's second language | English |
| Provider client here or in `CrestApps.Core`, beside Cartesia? | Here first; move it once the protocol has been stable for two releases | Here |
| May open models on a third-party host count as success? | Yes: same contract, no servers | Yes |
| May real calls be used for training, with a separate consent? | Not in this plan; paid speakers only | No |
| Keep the EU out of the first canary? | Yes, until the marking question is answered | EU calls stay on the hosted deployment |
| Should the answerer model also screen dialer calls for human agents? | Later: those calls have no audio stream in the platform before an agent is connected, and a stream adds delay and cost | Not included |

## 12. Assumptions and what was not verified

- `CrestApps.Core` was read as decompiled code at 2.0.0-preview.430, not as source. G4, the fragment order, the client limits in G9 and the leg metric must be confirmed there.
- The solution was not built or run for this plan, and no call was placed. G1 and G2 follow from reading the writer, the calculator and their tests; the first test of 08-P0-1 proves them.
- Huggingface.co, arxiv.org, docs.nvidia.com, developers.telnyx.com and docs.livekit.io could not be opened. What is said about them comes from search results. Pages on github.com for Smart Turn, Silero VAD, TEN VAD, sherpa-onnx, Kyutai, Moonshine, Qwen3-TTS, CosyVoice, Orpheus and Chatterbox were read through a summarising fetch tool. All speed and accuracy figures from vendors are claims.
- Carrier charges for transcription, speech, streaming and detection are assumed to be billed separately; confirm on an invoice in 08-P0-8.
- Chunk sizes and licences of the Nemotron models and the licence of the AppTek set were not confirmed: search results disagree or are silent. The LDC terms for commercial training, the licences of TurnBench, OpenAMD and the Smart Turn data, and the sample rate of the AppTek set were not found.
- The EU dates come from law-firm pages that do not fully agree on the marking deadline. US state law on voice replicas and biometrics changes often. Nothing here is legal advice.
- The thresholds in section 4 are engineering judgement. For A9, if 10% of pairs disagree, 500 pairs give a one-sided 95% half-width of about 2.3 points, so a path that is truly equal passes only about 7 times in 10; 900 pairs give 1.7 points and about 9 in 10. With more disagreement, more calls are needed. For A7, 4 errors in 1,000 give an upper bound of about 0.9%.
- Sizes are estimates of changed lines, not of time.
