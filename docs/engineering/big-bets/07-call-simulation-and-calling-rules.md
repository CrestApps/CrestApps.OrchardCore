# 07. Call simulation and one calling-rules check

Status: plan, not started (2026-12-28). Nothing described under "Work" is built. Checked against `main` at 159a3d2b, PR #1319 at 5e474404 and PR #1706 at 92ba0cf9. Progress is tracked in [#1738](https://github.com/CrestApps/CrestApps.OrchardCore/issues/1738).

This delivers two things for tenants that call and text people: one check that every outbound call and text passes, with the rules, their versions and the evidence stored on each attempt; and a simulator that runs very large numbers of made-up calls against the real Contact Center code to find unlawful, dropped and stuck ones, and replays each failure from a file. The maintainer's decision: agreed, build it.

This is not legal advice. Every legal rule in this document is a research note with a source, marked "to confirm", and none may be relied on until a lawyer has reviewed it (section 9).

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

When this is complete:

- Every outbound call, transfer leg to a telephone number, text and picture message asks the same service for a decision, and no carrier adapter accepts a customer leg or a text without the permit that decision produces.
- Each attempt keeps its decision: allowed, refused or "not before", each rule's id and version, the facts it was decided on, and any override with who gave it and why.
- The rules are dated data by jurisdiction, with a citation and a review status. When a rule's review runs out, the affected automated outreach stops; it never falls back to "allowed".
- A simulator with a fake carrier, fake agents and fake customers drives the real services in virtual time, checks invariants after every step, shrinks a failure and writes a file that replays it.
- Pacing is tuned for more talk time per agent only after all of that holds, and always under the abandonment cap.

Out of scope:

- Legal advice, or a promise that a tenant is compliant. The product enforces rules a lawyer has reviewed; the tenant stays responsible for its outreach.
- E-mail. It has its own consent, unsubscribe and sending-limit path (Outreach, Consent, the Email Messaging Channel). The gate's contracts keep the channel open so e-mail could join later.
- Law outside the United States and Canada. Other countries are refused for automated outreach until a rule set exists for them.
- Emergency calling. The destination policy keeps refusing emergency codes.
- Audio quality and speech recognition (project 08), and staffing or shift simulation (project 12).
- Load testing a real carrier. The simulator never sends traffic to Telnyx or any other carrier.

## 2. What exists today

I read each file named here on `main`, and ran a script over `src` that lists every line that reaches a carrier primitive (the Telnyx and Asterisk call-creation and transfer commands, the SMS provider contracts, and the browser SDK) and then every caller of those lines. A second script, written separately, started from the service types that can call or text and listed everything that depends on them. The result is the path table in 2.2. Nothing was built or run for this plan.

### 2.1 Building blocks and components

| Area | What it does | Where |
| --- | --- | --- |
| Telephony screening | `IOutboundCallScreeningService` asks every `IOutboundCallScreener` and stops at the first refusal; a screener that returns nothing counts as a refusal | [IOutboundCallScreener.cs](../../../src/Abstractions/CrestApps.OrchardCore.Telephony.Abstractions/IOutboundCallScreener.cs), [DefaultOutboundCallScreeningService.cs](../../../src/Modules/CrestApps.OrchardCore.Telephony/Services/DefaultOutboundCallScreeningService.cs) |
| Destination safety | `IDialDestinationPolicy` refuses emergency, premium and malformed destinations | [DefaultDialDestinationPolicy.cs](../../../src/Core/CrestApps.OrchardCore.Telephony.Core/Services/DefaultDialDestinationPolicy.cs) |
| Campaign eligibility | `IDialerEligibilityService`: destination, not in service, attempts, retry cool-down, opt-out, calling window, abandonment cap, national registries | [DefaultDialerEligibilityService.cs](../../../src/Modules/CrestApps.OrchardCore.ContactCenter/Services/DefaultDialerEligibilityService.cs) |
| Dispatch re-check | `IProviderCommandDispatchValidator` runs eligibility again just before a durable dial command leaves, and checks the agent is still held for it | [DialerProviderCommandDispatchValidator.cs](../../../src/Modules/CrestApps.OrchardCore.ContactCenter/Services/DialerProviderCommandDispatchValidator.cs) |
| Automated activity screening | `IAutomatedActivityScreener`: one screener per channel for activities the platform starts by itself | [IAutomatedActivityScreener.cs](../../../src/Core/CrestApps.OrchardCore.Omnichannel.Core/Services/IAutomatedActivityScreener.cs) |
| Consent | `IConsentService` over seven `IConsentSource` types (CRM contacts, address opt-outs, the site's own do-not-call lists, customers, mailing lists, e-mail suppressions, survey invitations): opt-outs per channel, address and purpose, with an `Unknown` answer; `IContactOptOutResolver` for CRM contacts and numbers | [IConsentService.cs](../../../src/Abstractions/CrestApps.OrchardCore.Consent.Abstractions/IConsentService.cs), [ContactOptOutResolver.cs](../../../src/Core/CrestApps.OrchardCore.Omnichannel.Core/Services/ContactOptOutResolver.cs) |
| Do-not-call registries | `INationalDoNotCallRegistry` with the USA, Canada and local-list providers. The answer is a set of listed numbers, and screening errors are `DoNotCallScreeningException` | [INationalDoNotCallRegistry.cs](../../../src/Abstractions/CrestApps.OrchardCore.DncRegistry.Abstractions/INationalDoNotCallRegistry.cs) |
| Hours | `HoursSchedule` (weekly windows and date exceptions), `IOpenHoursService` and a pure `HoursScheduleEvaluator` that reads a schedule in a given time zone | [HoursScheduleEvaluator.cs](../../../src/Abstractions/CrestApps.OrchardCore.BusinessHours.Abstractions/HoursScheduleEvaluator.cs) |
| Hours on hand-written texts and cadences | `MessagingQuietHoursGuard` warns an agent who texts outside the queue's business hours in the contact's time, with a permission to send anyway; the SMS re-engagement task holds a text outside the activity's Business Hours calendar | [MessagingQuietHoursGuard.cs](../../../src/Core/CrestApps.OrchardCore.Omnichannel.Messaging.Core/Services/MessagingQuietHoursGuard.cs), [SmsReEngagementBackgroundTask.cs](../../../src/Modules/CrestApps.OrchardCore.Omnichannel.Sms/BackgroundTasks/SmsReEngagementBackgroundTask.cs) |
| Numbers | `IPhoneNumberService`: E.164, region and possible time zones of a number | [IPhoneNumberService.cs](../../../src/Abstractions/CrestApps.OrchardCore.PhoneNumbers.Abstractions/IPhoneNumberService.cs) |
| Bulk sends | `IOutreachRecipientPolicy` decides who a run skips; `OutreachQuietHours` holds a run until it may send again | [ConsentOutreachRecipientPolicy.cs](../../../src/Core/CrestApps.OrchardCore.Outreach.Core/Services/ConsentOutreachRecipientPolicy.cs) |
| Dialer pacing | Preview, Power, Progressive and Predictive with over-dial, claim at answer, abandoned-call message, 2-second connect threshold, rolling and 30-day windows measured per dialer profile | [predictive-dialing.md](../predictive-dialing.md), [PredictiveOverDialCalculator.cs](../../../src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/PredictiveOverDialCalculator.cs) |
| Recovery | Reservation expiry, orphaned activity recovery, stale agent work, provider command recovery, provider call-state reconciliation, stranded AI calls; mostly minute tasks | [BackgroundTasks](../../../src/Modules/CrestApps.OrchardCore.ContactCenter/BackgroundTasks), [StaleAgentWorkService.cs](../../../src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/StaleAgentWorkService.cs) |
| Carrier events | A signed webhook is stored in the durable, de-duplicated provider inbox and then processed; Asterisk events arrive over its event socket | [IProviderWebhookInbox.cs](../../../src/Abstractions/CrestApps.OrchardCore.Webhooks.Abstractions/IProviderWebhookInbox.cs), [TelnyxWebhookInboxHandler.cs](../../../src/Core/CrestApps.OrchardCore.Telnyx.Core/Services/TelnyxWebhookInboxHandler.cs) |
| Dialer test harness | Drives the real dialing services over SQLite with a fake router, a settable clock and a manual timer source; includes a 100-call, 10-agent run | [DialerModeIntegrationHarness.cs](../../../tests/CrestApps.OrchardCore.Tests/Modules/ContactCenter/Integration/DialerModeIntegrationHarness.cs), [ManualTimeProvider.cs](../../../tests/CrestApps.OrchardCore.Tests/Modules/ContactCenter/Integration/ManualTimeProvider.cs), [DialerVolumeWorkflowTests.cs](../../../tests/CrestApps.OrchardCore.Tests/Modules/ContactCenter/Integration/DialerVolumeWorkflowTests.cs) |
| Multi-node tests | Two nodes on Redis, stores and query-plan budgets on PostgreSQL, run in the slow CI lane | [DistributedTests](../../../tests/CrestApps.OrchardCore.ContactCenter.DistributedTests), [full_ci.yml](../../../.github/workflows/full_ci.yml) |
| Soft phone tests | A browser harness for registration, double clicks, call tracking, transfers and dialer legs | [Telephony.PlaywrightTests](../../../tests/CrestApps.OrchardCore.Telephony.PlaywrightTests) |
| Asterisk container | Asterisk 22 with WebRTC and ARI configuration for local development | [Dockerfile](../../../src/Startup/CrestApps.Aspire.AppHost/Asterisk/Dockerfile) |

Open pull requests that change this area: PR #1319 adds `CallerNumbers` (caller id formatting) and touches the Twilio webhook, secure keypad capture and AI-call supervision files; PR #1706 turns the background tasks above into Orchard Core jobs (`BackgroundTasks/*BackgroundTask.cs` become `Jobs/*Job.cs`). The simulator must run whichever of the two exists when it is built (07-P3-6).

### 2.2 Every outbound path

This table is the work list of phase P2: the path, how it is entered, and the file.

| # | Path | Entry type | File |
| --- | --- | --- | --- |
| V1 | Number dialed on the soft phone keypad, a recent call or click to call | Hub method `Dial` | [TelephonyHub.cs](../../../src/Modules/CrestApps.OrchardCore.Telephony/Hubs/TelephonyHub.cs) |
| V2 | Call the browser places itself through the provider SDK or SIP | Soft phone script | [soft-phone.js](../../../src/Modules/CrestApps.OrchardCore.Telephony/Assets/js/soft-phone.js), [keypad-dial.js](../../../src/Modules/CrestApps.OrchardCore.Telephony/Assets/js/soft-phone/keypad-dial.js) |
| V3 | Soft phone audio test to an echo number | Soft phone script | [soft-phone.js](../../../src/Modules/CrestApps.OrchardCore.Telephony/Assets/js/soft-phone.js) |
| V4 | Internal extension call, and an extension added to a conference | Hub methods | [TelephonyHub.cs](../../../src/Modules/CrestApps.OrchardCore.Telephony/Hubs/TelephonyHub.cs) |
| V5 | Preview dial by an agent | Offer accept endpoint, then a durable dial command | [ContactCenterCallCommandService.cs](../../../src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/ContactCenterCallCommandService.cs) |
| V6 | Power and Progressive dial | Pacing cycle | [PowerDialerStrategy.cs](../../../src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/PowerDialerStrategy.cs), [ProgressiveDialerStrategy.cs](../../../src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/ProgressiveDialerStrategy.cs) |
| V7 | Predictive dial, reserved and over-dial | Pacing cycle | [PredictiveDialerStrategy.cs](../../../src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/PredictiveDialerStrategy.cs), [PredictiveOverDialPacer.cs](../../../src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/PredictiveOverDialPacer.cs) |
| V8 | Dialer retry | Outcome handler, workflow task | [DialerRetryScheduler.cs](../../../src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/DialerRetryScheduler.cs) |
| V9 | Queued callback | Caller's key press, then an agent offer | [QueuedCallbackService.cs](../../../src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/QueuedCallbackService.cs), [VoiceQueueOfferService.cs](../../../src/Modules/CrestApps.OrchardCore.ContactCenter/Services/VoiceQueueOfferService.cs) |
| V10 | Scheduled callback | Minute task, workflow task, AI handoff | [CallbackService.cs](../../../src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/CallbackService.cs), [ScheduleCallbackTask.cs](../../../src/Modules/CrestApps.OrchardCore.ContactCenter/Workflows/Models/ScheduleCallbackTask.cs) |
| V11 | Callback of a shared voicemail | AI tool and voicemail workspace | [CallBackSharedVoicemailTool.cs](../../../src/Modules/CrestApps.OrchardCore.ContactCenter/AI/CallBackSharedVoicemailTool.cs) |
| V12 | AI voice call from loaded or scheduled activities, and from follow-ups that a disposition or cadence creates | Minute task | [AutomatedActivitiesProcessorBackgroundTask.cs](../../../src/Modules/CrestApps.OrchardCore.Omnichannel.Managements/BackgroundTasks/AutomatedActivitiesProcessorBackgroundTask.cs), [VoiceOmnichannelProcessor.cs](../../../src/Modules/CrestApps.OrchardCore.Telnyx/Services/VoiceOmnichannelProcessor.cs) |
| V13 | AI call or text started by a workflow | "Place Call or Send Message" task | [StartOmnichannelActivityTask.cs](../../../src/Modules/CrestApps.OrchardCore.ContactCenter/Workflows/Models/StartOmnichannelActivityTask.cs) |
| V14 | AI call or text started by API, AI tool or workflow | REST endpoint, AI tool, "Create AI activity" task | [AIActivitiesApiEndpoints.cs](../../../src/Modules/CrestApps.OrchardCore.Omnichannel.Managements/Endpoints/Api/AIActivitiesApiEndpoints.cs), [StartAIActivityTool.cs](../../../src/Modules/CrestApps.OrchardCore.Omnichannel.Managements/AI/StartAIActivityTool.cs), [CreateAIActivityTask.cs](../../../src/Modules/CrestApps.OrchardCore.Omnichannel.Managements/Workflows/Models/CreateAIActivityTask.cs) |
| V15 | AI call transferred to a number, cold, warm or screened | Conversation loop, supervisor, API, workflow | [VoiceAgentConversationLoop.Transfers.cs](../../../src/Core/CrestApps.OrchardCore.Omnichannel.Voice.Core/Services/VoiceAgentConversationLoop.Transfers.cs), [TransferAICallTask.cs](../../../src/Modules/CrestApps.OrchardCore.ContactCenter/Workflows/Models/TransferAICallTask.cs) |
| V16 | Soft phone transfer, blind or attended | Hub method `Transfer` | [DefaultTelephonyService.cs](../../../src/Modules/CrestApps.OrchardCore.Telephony/Services/DefaultTelephonyService.cs) |
| V17 | Contact Center transfer, consult and warm transfer, to a colleague or an external number | Agent and supervisor endpoints | [ContactCenterTransferService.cs](../../../src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/ContactCenterTransferService.cs), [ConsultTransferService.cs](../../../src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/ConsultTransferService.cs), [WarmTransferService.cs](../../../src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/WarmTransferService.cs) |
| V18 | IVR transfer to an external number | IVR step | [IvrExternalTransferService.cs](../../../src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/IvrExternalTransferService.cs) |
| V19 | Conference participant leg | Provider conference contract (no caller on `main`) | [AsteriskContactCenterVoiceProvider.Conference.cs](../../../src/Modules/CrestApps.OrchardCore.Asterisk/Services/AsteriskContactCenterVoiceProvider.Conference.cs) |
| V20 | Agent leg rung for an answered, offered or pre-dialed call | Answer command, pre-dial coordinator, re-ring | [AnswerProviderCommandTypeExecutor.cs](../../../src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/AnswerProviderCommandTypeExecutor.cs), [AgentPreDialCoordinator.cs](../../../src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/AgentPreDialCoordinator.cs) |
| V21 | Supervisor leg to listen, whisper, barge or take over | Supervisor endpoints | [ContactCenterMonitoringService.cs](../../../src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/ContactCenterMonitoringService.cs) |
| V22 | Destination leg after the agent's browser leg answers | Provider event | [TelnyxOutboundBridgeOrchestrator.cs](../../../src/Core/CrestApps.OrchardCore.Telnyx.Core/Services/TelnyxOutboundBridgeOrchestrator.cs) |
| V23 | Dial request pushed to a person's own soft phone from a page button or an AI tool | `softphone/dial` endpoint, AI tool | [SoftPhoneDialerEndpoints.cs](../../../src/Modules/CrestApps.OrchardCore.Telephony/Endpoints/SoftPhoneDialerEndpoints.cs), [DialFromSoftPhoneTool.cs](../../../src/Modules/CrestApps.OrchardCore.Telephony/AI/DialFromSoftPhoneTool.cs) |
| T1 | Text or picture message from the messaging workspace | Admin controller | [AdminController.cs](../../../src/Modules/CrestApps.OrchardCore.Omnichannel.Messaging/Controllers/AdminController.cs) |
| T2 | Message sent by an AI tool in the workspace | AI tool | [SendMessagingMessageTool.cs](../../../src/Modules/CrestApps.OrchardCore.Omnichannel.Messaging/AI/SendMessagingMessageTool.cs) |
| T3 | Workflow text on the messaging channel | "Send Text Message" task | [SendTextMessageTask.cs](../../../src/Modules/CrestApps.OrchardCore.Omnichannel.Messaging.Sms/Workflows/SendTextMessageTask.cs) |
| T4 | Bulk text (broadcast, outreach run) | Leased work queue, AI tool | [MessagingBroadcastService.cs](../../../src/Core/CrestApps.OrchardCore.Omnichannel.Messaging.Core/Services/MessagingBroadcastService.cs), [MessagingOutreachChannelSender.cs](../../../src/Core/CrestApps.OrchardCore.Omnichannel.Messaging.Core/Outreach/MessagingOutreachChannelSender.cs) |
| T5 | Held or retried message | Outbox task | [MessagingOutbox.cs](../../../src/Core/CrestApps.OrchardCore.Omnichannel.Messaging.Core/Services/MessagingOutbox.cs) |
| T6 | Automated acknowledgement, open and after hours | Inbound message router | [AutoReplyRouter.cs](../../../src/Core/CrestApps.OrchardCore.Omnichannel.Messaging.Core/Services/Routers/AutoReplyRouter.cs) |
| T7 | Keyword reply (STOP, START, HELP) | Inbound message handler | [SmsKeywordInboundHandler.cs](../../../src/Core/CrestApps.OrchardCore.Omnichannel.Messaging.Sms.Core/Services/SmsKeywordInboundHandler.cs) |
| T8 | First message of an AI text conversation (loaded, scheduled or a follow-up) | Activity processor | [SmsOmnichannelProcessor.cs](../../../src/Modules/CrestApps.OrchardCore.Omnichannel.Sms/Services/SmsOmnichannelProcessor.cs) |
| T9 | AI reply in a text conversation | Inbound message handler, recovery task | [SmsOmnichannelEventHandler.cs](../../../src/Modules/CrestApps.OrchardCore.Omnichannel.Sms/Handlers/SmsOmnichannelEventHandler.cs) |
| T10 | Re-engagement text of a cadence | Background task | [SmsReEngagementBackgroundTask.cs](../../../src/Modules/CrestApps.OrchardCore.Omnichannel.Sms/BackgroundTasks/SmsReEngagementBackgroundTask.cs) |
| T11 | Visit confirmation, on-the-way and reminder texts | Dispatch notice sender | [DispatchIntegrations.cs](../../../src/Modules/CrestApps.OrchardCore.Dispatch/Integrations/DispatchIntegrations.cs) |
| T12 | Text sent by an AI agent, and the test text | AI tools | [SendSmsTool.cs](../../../src/Modules/CrestApps.OrchardCore.AI.Agent/Communications/SendSmsTool.cs), [SendTestSmsTool.cs](../../../src/Modules/CrestApps.OrchardCore.AI.Agent/Communications/SendTestSmsTool.cs) |
| T13 | Orchard Core's own texts: the SMS workflow task, notifications to users who chose SMS (25 files in this repository use `INotificationService`), the SMS sign-in code and phone confirmation, the settings page's test | Orchard Core's `ISmsService` and `ISmsProvider` | Packages `OrchardCore.Sms`, `OrchardCore.Sms.Core`, `OrchardCore.Users` 4.0.0-preview-19273 (names read from the assemblies) |

Carrier code these paths end in: [TelnyxApiClient.cs](../../../src/Core/CrestApps.OrchardCore.Telnyx.Core/Services/TelnyxApiClient.cs) (15 call-creation and 2 transfer call sites), [AsteriskAriClient.cs](../../../src/Modules/CrestApps.OrchardCore.Asterisk/Services/AsteriskAriClient.cs) and [AsteriskTelephonyProviderBase.cs](../../../src/Modules/CrestApps.OrchardCore.Asterisk/Services/AsteriskTelephonyProviderBase.cs) (channel creation, and `channels/{id}/continue` for a transfer through the dialplan), [SmsDispatcher.cs](../../../src/Core/CrestApps.OrchardCore.Omnichannel.Messaging.Sms.Core/Services/SmsDispatcher.cs), [SmsProviderRouter.cs](../../../src/Core/CrestApps.OrchardCore.Omnichannel.Core/Services/SmsProviderRouter.cs), [TelnyxSmsProvider.cs](../../../src/Modules/CrestApps.OrchardCore.Telnyx/Services/TelnyxSmsProvider.cs), [TwilioSmsMediaSender.cs](../../../src/Modules/CrestApps.OrchardCore.Omnichannel.Messaging.Sms/Services/TwilioSmsMediaSender.cs).

Checked and not outbound contact: the phone verification providers look a number up and send nothing; ElevenLabs and Cartesia are speech services and place no calls; Follow-ups sends e-mail and notifications (T13); review requests and appointment reminders have no text sender of their own, and reach a phone only through T3, T4 or T13; the Asterisk test host under `src/Startup` places calls between test extensions and does not ship in a module. E-mail is out of scope.

## 3. Gaps

- **G1. There is no single owner of "may we contact this person now".** The answer is built in several places with their own inputs and result types: telephony screening, dialer eligibility and its dispatch re-check, automated activity screening, the outreach recipient policy, the messaging conversation service and the text processors (2.1). A new channel or a new rule means changing several of them.
- **G2. The reason is recorded only partly.** Suppressions are events with one reason. No record lists every rule evaluated for an allowed attempt, the rule's version and the facts used, so an attempt cannot be judged again later.
- **G3. Law is not data.** Hours, caps, attempts and windows are settings. The product ships no rule data with a jurisdiction, an effective date, a citation and a review status.
- **G4. Consent has no record of a grant.** The Consent building block records opt-outs and opt-ins; it has no grant with its kind, wording, scope, proof and expiry. Mailing Lists has such evidence for e-mail (`MailingListConsentEvidence`).
- **G5. Purpose and technology have no common description.** Messaging has `MessagingOutboundPurpose`, Consent has `ConsentPurposes` and calls have an origin. One request type should say why the contact is made and whether a person, an AI voice or a recording speaks.
- **G6. Counts have one scope each.** Attempts are counted per activity and the abandonment rate per dialer profile ([predictive-dialing.md](../predictive-dialing.md) records that per-campaign statistics were left for later). The gate needs counts per number, person and campaign as well.
- **G7. The dialer tests are scenario tests.** The harness fakes the router, the assignment service, eligibility, the command state and the lock, runs no background task, and advances time by hand. Nothing generates random orders of events, checks invariants after every step, shrinks a failure or replays one.
- **G8. No fake carrier speaks the real contracts.** Provider adapters are tested with stubbed HTTP answers per test; the harness's fake router sits above the adapters and the webhook inbox.
- **G9. No recorded carrier traces.** There is no way to capture a real event sequence, clean it and replay it, so nobody can say how close a fake is to the real thing.
- **G10. Real time and random ids are used directly on the call path.** In the Contact Center, Telephony and Telnyx projects a search finds 6 `Task.Delay`, 15 `Guid.NewGuid`, 35 `IdGenerator`/`UniqueId.GenerateId` and 14 `Stopwatch.GetTimestamp` uses. A repeatable simulation needs those that affect behavior behind a seam.

## 4. Definition of complete

| # | Criterion | Check | Who runs it |
| --- | --- | --- | --- |
| A1 | Every path in 2.2, and every one found later, goes through the gate | `OutboundPathInventoryTests` finds the carrier call sites in the compiled assemblies and fails on one that is not in the reviewed list; every V and T row has a test that sends through it and finds a stored decision | Unit tests, every pull request |
| A2 | No adapter can place a customer leg or send a text without a permit | `OutboundPermitArchitectureTests`: adapter methods take an `OutboundPermit`; only the gate's assembly can create one; an expired, used, mismatched or missing permit is refused at run time | Unit tests |
| A3 | Every attempt has a decision | In every simulation lane, the number of customer legs and texts the fake carrier received equals the number of attempts with an allowed decision, with no unmatched record on either side | Simulator |
| A4 | The gate fails closed | For each fact source and rule, a fault (exception, timeout, null, unknown, not set up) gives a refusal or "not before" with reason `evidence-unavailable`; 100% of rule and source pairs are covered by a generated test | Unit tests |
| A5 | No unlawful contact against an independent reading of the rules, with every family enforced | 0 disagreements where the gate allows and the separate reference checker refuses, in at least 10,000,000 generated decision cases per night | Nightly |
| A6 | Lawful contacts are not lost | Each case where the gate refuses and the reference allows is explained by a named stricter setting; unexplained cases are 0 | Nightly |
| A7 | The rules are reviewed | Every rule enabled by default for automated outreach is `Reviewed` with a reviewer, date and reference; an expired rule stops its scope in a test that moves the clock past the date | Lawyer, then unit tests |
| A8 | No stuck agent, lost call or unowned call | The invariants in 5.8 hold in at least 1,000,000 simulated calls per week, spread over the lanes in 5.10 | Weekly |
| A9 | Failures replay | The same seed gives the same event log hash 3 times out of 3 for 1,000 seeds in the one-process lanes; a saved failure file fails again on the same commit | Every pull request (100 seeds), nightly (1,000) |
| A10 | The simulator finds real defects | At least 25 planted defects (5.11), at least 10 of them sealed: 100% of the published ones and at least 90% of the sealed ones are found within one nightly run; nothing is reported on the clean build | Nightly; the sealed score by a person who is not a builder |
| A11 | The abandonment cap holds per campaign and window | Measured from the fake carrier's own log, not the application's counts, abandoned divided by live answers is at or below the cap in every 30-day campaign window with at least 100 live answers; the application's count equals the carrier's | Nightly |
| A12 | The fake carrier resembles the real one | For each recorded trace family, the fake produces the same order constraints and field presence, and its delay distributions differ by at most the distance set in 07-P5-2 | On every change of the fake or a trace |
| A13 | Overrides are controlled | A user without the permission is refused; opt-outs, registries' refusals marked final and emergency destinations cannot be overridden by anyone; each override is one attempt, has a reason and appears in the report | Unit tests and a browser journey |
| A14 | The pull request lane stays quick | The simulation step of a pull request finishes within 10 minutes on a standard Linux runner, build excluded; it reuses the build output of the job that already builds the tests | CI timing |
| A15 | Pacing changes prove themselves | A pacing candidate ships only if, over at least 200 paired seeds, talk time per signed-in hour rises with a 95% interval above zero, and A11 still holds | Before each pacing change |

## 5. Design and where the code goes

### 5.1 The owner of the gate

**Decision: a new small building block, `CrestApps.OrchardCore.OutboundRules`** (`.Abstractions`, `.Core`, module), step 4 of the reuse ladder: "may this contact be made now, and what proves it" is answered in the Contact Center dialer, Telephony, Omnichannel and Outreach, no entry of [building-blocks.md](../building-blocks.md) owns the whole answer, so it is extracted and they point at it. Steps 1 to 3 were tried first: every single fact has an owner and stays there (below); adding the decision, the dated rules, the permit and the stored evidence to one of those owners fails for the reasons under "Rejected owners".

It owns one concept: the decision whether a contact may be made now, the dated rules, the evidence snapshot and the stored decision. It asks the existing owners and never copies them:

| Question | Owner, unchanged | What it gains here |
| --- | --- | --- |
| What did this person agree to or refuse? | Consent (`IConsentService`); `IContactOptOutResolver` stays behind its CRM source and is not asked by the gate directly | Grants (07-P1-5), an observer and the time of a stop (07-P1-7) |
| Is the number on a do-not-call list? | DncRegistry | The time or date its answer is from, and "could not check" as an answer of its own |
| Is a schedule open at this time and place? | Business Hours (`HoursSchedule`, `HoursDateException`, `HoursScheduleEvaluator`) | Nothing: statutory windows and holidays are built as its schedules |
| Which places can this number be in? | PhoneNumbers | Area code to state (07-P1-3) |
| May the platform reach this destination at all? | Telephony (`IDialDestinationPolicy`) | Nothing |
| What are the abandonment rate and the campaign's attempts? | Contact Center | Counts per campaign (07-P2-12) |
| Who gets a bulk send, and when does the run continue? | Outreach | It reads `NotBefore` from the gate beside its own quiet hours |

Rejected owners:

- **Telephony.** Texts, bulk sends and Orchard Core's own SMS would then depend on the telephony module, and a text-only site would have to enable it.
- **Consent.** It answers what the person said. Hours, caps, caller id and registration are not consent, and the module is the e-mail preferences page.
- **DncRegistry and Business Hours.** Each answers one question for several callers and knows nothing about channels, purposes or permits.
- **Omnichannel.** `IAutomatedActivityScreener` needs an `OmnichannelActivity`; a hand-dialed call, a sign-in code or a visit notice has none, and Telephony may not depend on the CRM.
- **Contact Center.** Channel and carrier modules may reference only its Abstractions, a site can call and text without it, and the CRM's texts are not Contact Center work.
- **Extending `IOutboundCallScreener`.** Its context is a `DialRequest` and its result one reason. It stays as an adapter during the move and is marked obsolete at the end of P2.

The feature is enabled by dependency only, and every feature that calls or texts depends on it. The catalog rows "Consent to be contacted" and "Opt-out and do-not-contact" change with it: a module that wants to call or text asks Outbound Rules; Consent stays the place to record and read what a person said.

### 5.2 Layering

- `OutboundRules.Abstractions` references `PhoneNumbers.Abstractions` (for the `PhoneNumber` type), `Parties.Abstractions` (for `PartyRef`), `Consent.Abstractions` and `CrestApps.OrchardCore.Abstractions` only. `OutboundRules.Core` adds `BusinessHours.Abstractions` for the hours evaluator, and `Consent.Core`: the module registers the consent service with `AddConsent()` and does not depend on the Consent feature, which is 'E-mail Preferences' and has a public page.
- Modules register their own rules and facts from their own code: DncRegistry a registry rule, Telephony the destination rule (over `IDialDestinationPolicy`), Contact Center the abandonment and campaign-attempt rules, Omnichannel the CRM contact facts. The gate names none of them.
- Carrier adapters (`Telnyx.Core`, Asterisk, the SMS providers) reference `OutboundRules.Abstractions` for the permit type and hold no rules. The Contact Center boundary is unchanged: CRM owns work, Contact Center orchestrates, Telephony executes media, and provider webhooks keep arriving through the durable inbox. `Telnyx.Core` has a project reference to `ContactCenter.Core` today; this project adds no new use of it.

### 5.3 The request

`OutboundContactRequest` (record, `OutboundRules.Abstractions`):

| Field | Meaning |
| --- | --- |
| `SourceKey` | The registered path, for example `telephony.soft-phone` or `messaging.broadcast`. Registered with `AddOutboundSource(key, options)`: channel, technology, default and permitted purposes. An unregistered key is refused |
| `Channel` | The values of `ConsentChannels`: `Phone` and `SMS` (a picture message is `SMS`) |
| `Purpose` | The open list `ConsentPurposes` in Consent, which gains `Informational`, `Transactional`, `RequestedCallback`, `ConversationReply`, `SecurityCode`, `ServiceTransfer` and `ComplianceReply` (a STOP confirmation). Its `Marketing` is what the law calls telemarketing. Unknown or empty is treated as `Marketing`. One list, so an opt-out for a purpose and the gate mean the same thing |
| `Technology` | Flags: `HumanDialed`, `AutomatedDialing`, `ArtificialVoice`, `PrerecordedVoice`, `AIConversation`, `BulkMessage` |
| `Destination`, `CallerId` | `PhoneNumber` values, never strings |
| `Party` | `PartyRef`, or null for a bare number |
| `CampaignId`, `DialerProfileId`, `ConversationId`, `SubjectKind`, `SubjectId` | What the attempt belongs to |
| `ActorUserId` | The person, or empty for the system |
| `AttemptKey` | Stable business key (the interaction, message or activity attempt); the same key gives the same decision record |

Purpose comes from the campaign, subject flow, workflow task, template or source registration, in that order. Setting a purpose other than `Marketing` on a campaign is a claim the tenant makes, so it needs a permission and is stored with who made it.

### 5.4 The decision

Two steps keep the legal logic testable without a database:

1. `IOutboundFactSource` implementations collect an `OutboundFacts` snapshot: consent and opt-outs, registry answers with their date, location evidence, recent attempts to the number, campaign abandonment, caller id ownership, registration state, holidays. Each fact is `Known`, `Unknown` or `Unavailable`, with its source and time.
2. `OutboundRuleEvaluator.Evaluate(ruleSet, request, facts, nowUtc)` is pure: no store, no clock, no HTTP. It evaluates every applicable rule, not just up to the first refusal, so the record is complete.

`OutboundDecision`: `Outcome` (`Allowed`, `Refused`, `NotBefore`), `NotBeforeUtc`, `RuleSetVersion`, one `RuleResult { RuleId, RuleVersion, Outcome, Enforced, ReasonCode, FactKeys }` per rule (`Enforced` is false while its family only records, see 5.12), and `Obligations`: duties the caller must carry out (disclose AI, disclose recording, opt-out line in a text, abandoned-call message, minimum ring time, permitted caller ids).

Rules combine by strictness: any refusal refuses; the latest `NotBefore` wins; an unknown or unavailable fact that a rule needs refuses, or defers when waiting can help. An exception anywhere refuses with `gate-unavailable`. A setting can make a rule stricter, never looser; loosening is an override (5.6).

### 5.5 Permit and the re-check at dial time

- `IOutboundRulesGate.DecideAsync` is asked when work is chosen, so a dialer does not reserve an agent for a refused number.
- `IOutboundRulesGate.ConfirmAsync(attemptKey)` is asked immediately before the carrier. It reads the volatile facts again (opt-out, hours, attempts, abandonment), evaluates again and, only if allowed, returns an `OutboundPermit`.
- `OutboundPermit` is a sealed class in `OutboundRules.Abstractions` with an internal constructor that only `OutboundRules.Core` may call (`InternalsVisibleTo`). It carries the decision id, channel, destination, caller id, obligations and an expiry (30 seconds by default, an option from 5 to 120), and it works once per leg role. A leg that belongs to the same attempt (a re-ring after a lost answer, the destination leg after the agent's browser leg) uses the same permit while it is valid and asks `ConfirmAsync` again with the same attempt key when it is not.
- An adapter's call-creation method takes an `OutboundLeg`: either `OutboundLeg.ToNumber(permit)` or `OutboundLeg.Internal(endpoint)`, which accepts only a SIP endpoint of one of the tenant's own users and refuses a telephone number. A transfer or supervisor leg to a telephone number therefore needs a permit, with purpose `ServiceTransfer` and a short rule list.
- The soft phone has one way to place a call: the hub's `Dial`, after which the server connects the phone's own leg and the customer leg under one permit. The audio test follows the same route to the destination set by the administrator.
- A forwarded or transferred call may show the original caller's number. The permit carries which caller ids are allowed, including that one, so the adapter does not decide (07-P1-10).

### 5.6 Overrides

`OverrideOutboundRules` is a separate permission, granted to no default role except Administrator. An override names one destination, one rule, one attempt and a reason, expires after 15 minutes, and is stored with the decision. Each rule in the data says whether it can be overridden; opt-outs, emergency and premium destinations, and expired legal data cannot. Automated paths cannot use overrides. The Outbound decisions report lists every one.

### 5.7 Rules as dated data

Files under `src/Core/CrestApps.OrchardCore.OutboundRules.Core/RuleData/<jurisdiction>/<rule>.json`, embedded in the assembly and loaded once:

- `id`, `jurisdiction` (`US`, `US-FL`, `CA`, `CA-QC`), `family` (hours, frequency, consent, revocation, registry, abandonment, voice, recording, caller id, registration), `appliesTo` (channels, purposes, technologies, exemptions).
- `versions[]`: `effectiveFrom`, `effectiveTo`, `parameters` typed per family, `overridable`.
- Holidays are dated entries per jurisdiction, turned into `HoursDateException`s of the schedule that Business Hours evaluates.
- `source`: instrument, section, address, date read. `review`: `Unreviewed`, `Reviewed` (reviewer's role, date, reference), `ReviewDue` date.

Behavior, once a rule's family enforces (5.12): a rule past its `ReviewDue` date is `Expired` and refuses the automated and telemarketing traffic it covers, with warnings on the admin dashboard 60, 30 and 7 days before. While rules are `Unreviewed`, automated telemarketing stays off until an administrator with the permission confirms, by name, that their own lawyer has reviewed the listed rules. Project 01 uses the same pattern for tax data; only the pattern is shared (S5).

**Which jurisdictions apply.** Location is evidence, not a fact: the contact's address, the time zone on the contact, the number's region and area code, and what the person said. The gate collects every candidate place and requires the contact to be lawful in all of them. With no usable evidence, automated contact is refused; a hand-dialed call is refused but may be overridden. A mobile number's area code alone is weak evidence and is labelled so.

**First rule table.** Research notes from web searches in December 2026; the primary texts could not be opened from this environment, so every row is "to confirm" against the source and by a lawyer before its data file is marked reviewed.

| Rule | Working value | Source to confirm against |
| --- | --- | --- |
| US hours, telemarketing | 8:00 to 21:00 at the called party's location | [47 CFR 64.1200(c)(1)](https://www.ecfr.gov/current/title-47/chapter-I/subchapter-B/part-64/subpart-L/section-64.1200); 16 CFR 310.4(c) |
| US abandonment | At most 3% of live answers, over each 30 days, per campaign; connected within 2 seconds of the end of the greeting; identification message; ring at least 15 seconds or 4 rings | 47 CFR 64.1200(a)(6) and (a)(7) (the FCC proposed in October 2025 to delete its cap and ring time; no adoption found); 16 CFR 310.4(b)(4); [77 FR 34233](https://www.govinfo.gov/content/pkg/FR-2012-06-11/html/2012-13862.htm); [73 FR 51203](https://www.govinfo.gov/link/fr/73/51203) |
| US consent for artificial, prerecorded or autodialed contact | Prior express consent; prior express written consent for telemarketing. The Fifth Circuit held in February 2026 that the statute does not require writing; keep the written rule | 47 CFR 64.1200(a)(1) to (a)(3), (f); 16 CFR 310.4(b)(1)(v) for recorded messages; [Bradford v. Sovereign Pest](https://www.ca5.uscourts.gov/opinions/pub/24/24-20379-CV0.pdf) |
| US AI voices | An AI-generated voice is an artificial voice | FCC 24-17 (declaratory ruling, February 2024). A disclosure rule was proposed in [September 2024](https://www.federalregister.gov/documents/2024/09/10/2024-19028/implications-of-artificial-intelligence-technologies-on-protecting-consumers-from-unwanted-robocalls); no adoption found |
| US revocation | By any reasonable means unless the caller names one permitted exclusive method; honored within 10 business days; a telemarketing revocation ends all telemarketing robocalls and texts, an informational one may be limited to its category | [FCC 26-67, 91 FR 26 October 2026](https://www.federalregister.gov/documents/2026/10/26/2026-21821/enhancing-the-ability-of-consumers-to-control-the-robocalls), reported effective 25 November 2026, with a further notice that may shorten the 10 days; it replaced the postponed "revoke all" rule ([DA 26-12](https://docs.fcc.gov/public/attachments/DA-26-12A1.pdf)) |
| US national and internal do-not-call lists | National list checked against a copy no older than 31 days; internal list always | 47 CFR 64.1200(c)(2), (d); 16 CFR 310.4(b)(3) |
| US reassigned numbers | Safe harbor when the database answered "no" for the consent date; "no data" is disputed | 47 CFR 64.1200(m); [FCC page](https://www.fcc.gov/reassigned-numbers-database) |
| US caller id | A telemarketer sends a number that can be called back; no misleading caller id | 47 CFR [64.1601(e)](https://www.ecfr.gov/current/title-47/chapter-I/subchapter-B/part-64/subpart-P/section-64.1601), 64.1604 |
| Florida | 8:00 to 20:00; at most 3 attempts in 24 hours on the same subject | Fla. Stat. 501.616(6), [501.059](https://www.flsenate.gov/laws/statutes/2024/501.059) |
| Oklahoma | 8:00 to 20:00; at most 3 in 24 hours | [15 O.S. 775C.4](https://law.justia.com/codes/oklahoma/title-15/section-15-775c-4/) |
| Maryland | 8:00 to 20:00, texts included; at most 3 in 24 hours on the same subject | Com. Law [14-4502](https://mgaleg.maryland.gov/2026RS/Statute_Web/gcl/14-4502.pdf) and its neighbors 14-4501 to 14-4504, [2023 ch. 413](https://mgaleg.maryland.gov/2023RS/chapters_noln/Ch_413_sb0090E.pdf) |
| Oregon | 8:00 to 20:00, at most 3 in 24 hours, texts included, from 1 January 2026; some exemptions | [2025 ch. 580](https://www.oregonlegislature.gov/bills_laws/lawsstatutes/2025orlaw0580.pdf) (HB 3865) |
| Texas | 9:00 to 21:00, Sunday 12:00 to 21:00; registration; marketing texts covered since 1 September 2025 (whether the hours cover texts is unsettled) | Bus. & Com. Code ch. 301 to 305; [SB 140](https://capitol.texas.gov/tlodocs/89R/billtext/html/SB00140S.htm) |
| Pennsylvania | 9:00 to 19:00 Monday to Saturday, no Sundays or legal holidays, texts and voicemails covered, from 18 October 2026 (some sources say the 19th); prior express written consent is treated differently | Act 47 of 2026 ([SB 992](https://legiscan.com/PA/bill/SB992)) |
| Louisiana, Rhode Island, Alabama, Utah, Mississippi | Narrower hours, no Sundays or holidays, in differing combinations; Louisiana's holidays include days the governor proclaims | Each state's statute or commission order; only secondary sources found |
| Virginia, Washington, Connecticut, New York, New Jersey and others | Text opt-out words, hours, consent; not researched to a value. Virginia keeps a text opt-out for at least 10 years from 1 January 2026 | Each statute |
| Recording | One party federally; all parties in a list of states on which sources disagree; the stricter place governs | 18 U.S.C. 2511(2)(d); Cal. Penal Code 632 and 632.7; [50-state survey](https://www.justia.com/documents/50-state-surveys-recording-calls-and-conversations.pdf) as a starting point only |
| AI and automated voice disclosure by state | California: disclose an artificial voice on announcing-device calls (AB 2905); Utah and others: disclose AI in listed cases; more from 2027 | Each statute; trackers disagree |
| Canada calling | 9:00 to 21:30 on weekdays, 10:00 to 18:00 on weekends, at the called person's time; abandonment at most 5% per calendar month (seen only on a secondary page), with its records kept 3 years; express consent for automatic announcing calls that solicit; National DNCL | [Unsolicited Telecommunications Rules](https://crtc.gc.ca/eng/trules-reglest.htm); under review in Notice of Consultation [2026-132](https://www.crtc.gc.ca/eng/archive/2026/2026-132.pdf) |
| Canada texts | Express or time-limited implied consent, sender identification, unsubscribe by STOP or link; the sender proves consent | CASL sections 6, 10 and 11; [CRTC guidance](https://crtc.gc.ca/eng/com500/guide.htm); [Bulletin 2012-548](https://crtc.gc.ca/eng/archive/2012/2012-548.htm) |
| US long-code texts | Brand and campaign registered, number attached to the campaign; unregistered traffic is blocked by carriers | [Telnyx 10DLC notes](https://telnyx.com/resources/unregistered-10dlc-is-ending); carrier and CTIA terms |
| Records | Keep call, consent and do-not-call records; period believed to be 5 years | 16 CFR 310.5 as amended in 2024 |

Two things make this data perishable. Since *McLaughlin Chiropractic Associates v. McKesson* (US Supreme Court, June 2025, to confirm with the lawyer) district courts need not follow the FCC's reading of the statute, so a rule may differ by court (the Seventh Circuit held in July 2026 that a text is not a "call" for private do-not-call claims; keep texts in). And the FCC, the CRTC and several states changed or reopened rules in 2026. Hence short review dates and "strictest wins".

### 5.8 The simulator

A test library, `tests/CrestApps.OrchardCore.ContactCenter.Simulation`, built on the shared simulation kit (S2, `CrestApps.OrchardCore.Testing.Simulation` of project 09: `VirtualClock`, `SimulationQueue`, `SimulationScheduler`, `SimulationRandom`, `FaultPlan`, `Scenario<TOperation>`, `ScenarioShrinker`, `FailureFile`). It adds only what is about calls: operations, carrier, agents, customers, rules to check. It has no copy of any product rule or state machine.

**World.** The kit's queue and scheduler own time. Everything that happens is an event in its queue: a webhook delivery, an agent click, a customer hanging up, a background task tick, a timer. A run is a scenario (tenant, queues, campaigns, profiles, agents, contacts, dates, places) plus a seed. The real services run between events; nothing sleeps.

**Fake carrier.** One carrier model decides what happens to each leg (route, ring, busy, no answer, answer, machine, early media, hang-up, cause) and what the application is told and when. It is exposed through three faces:

1. `SimulatedVoiceProvider`: implements `IContactCenterVoiceProvider`, `IContactCenterVoiceCallControlProvider`, the transfer, attended transfer, conference, pre-dial, agent-leg release and command reconciler contracts, and `ITelephonyCallStateProvider`, and reports through `IProviderVoiceEventSink`. Fast; used for most calls.
2. `SimulatedTelnyxApi`: an HTTP handler behind the real `TelnyxApiClient` and `TelnyxSmsProvider`, sending signed webhooks into the real endpoint and inbox.
3. `SimulatedAsterisk`: the ARI REST and event-socket surface behind the real Asterisk adapter.

Faults, each with a rate and a place in the seed: delay drawn from a distribution, duplicate delivery, reordering, a lost webhook, a webhook before the HTTP answer, a timeout after the command took effect, 4xx, 429 and 5xx answers, a wrong or late machine-detection verdict, a hang-up in every state, both parties hanging up at once, a leg that rings on after cancel, an outage of minutes.

**Fake agents.** Sign in and out, accept, decline, ignore, double click, refresh the browser mid-call, lose the network, close the laptop (no heartbeat, then a burst), open two tabs, transfer, hold, forget to disposition, take a break during wrap-up. They act through the same services the hubs and endpoints call.

**Fake customers.** Answer, let it ring, answer with a machine, say or text STOP in different words, hang up while waiting, call back while a call to them is in flight, move time zone, change number, share a number with another record.

**Background work.** The world runs the module's scheduled tasks (or jobs after PR #1706) on their real schedule in virtual time, discovered from registration, so a missing recovery task is visible.

**Invariants**, checked after every event, or at the stated bound in virtual time. Bounds follow the product's own options; the allowance is one minute-task period plus one minute.

| # | Invariant | Bound |
| --- | --- | --- |
| I1 | Every customer leg and text the carrier saw has one allowed decision, made before it, for that number | At once |
| I2 | The separate reference checker agrees the contact was lawful at that moment and place | At once |
| I3 | No agent is Reserved or Busy with no live leg, reservation or open work | 180 s |
| I4 | Wrap-up ends | `MaximumWrapUpDuration` + 120 s |
| I5 | No reservation is pending after its expiry, and no activity is reserved twice | 120 s; at once |
| I6 | An answered customer is connected to an agent or AI, is in a queue with treatment, in voicemail, or has heard the abandoned-call message | 2 s, or counted abandoned |
| I7 | A leg live at the carrier has a call session, and a live session has a leg at the carrier | 120 s; 420 s when the end was never reported |
| I8 | An agent never has more live calls than their maximum, and a person never has two calls at once from the tenant | At once |
| I9 | Attempts, live answers and abandonments counted by the application equal the carrier's log | At the end of each window |
| I10 | The abandonment cap holds per campaign and window | A11 |
| I11 | Delivering any webhook again changes nothing | At once |
| I12 | No activity is lost: each ends in a final state or has a next time | When the world is drained |
| I13 | Nothing is sent to a person after their stop was received, except the confirmation | At once after the stop is stored |
| I14 | A transfer never leaves the customer with nobody and no audio | 10 s |
| I15 | When all calls end and agents finish, no lock, reservation, held leg or queue item remains | After drain |

**The reference checker** (I2) is a second, simple implementation of the rule table, written from the legal texts and the reviewed table by someone who has not read the gate's code. It shares no code with it.

### 5.9 Failure file and triage

A failure writes the kit's `FailureFile` (kit version, commit, seed, shrunk and original scenario, rule id, trace, database kind) with the invariant as the rule id and the state before and after added. Shrinking removes agents, contacts, calls and faults and shortens delays, keeping the same invariant failing.

Triage: group by invariant and the last three event kinds; one GitHub issue per group with the smallest file; label `simulator`. If a group looks like a way to contact people unlawfully or to reach another customer's data, it goes the private way that project 09 writes down in 09-P0-1, not to an issue. A fixed failure's file is committed under `tests/fixtures/call-simulation/` and runs on every pull request.

### 5.10 Lanes, speed and an honest note on the database

The Contact Center services read and write through YesSql sessions, and their correctness partly lives in commits, concurrency checks and locks. Replacing the store with dictionaries would be fast and would hide the defects worth finding. So the numbers are split:

| Lane | What runs for real | Store | Volume target | When |
| --- | --- | --- | --- | --- |
| L0 Rules | Evaluator and reference checker | None | 10,000,000 decision cases a night; 200,000 per pull request | Every pull request, nightly |
| L1 World | All Contact Center services, tasks and the gate; carrier face 1 | SQLite in a memory-backed folder, one database per worker | 2,000 calls per pull request; 100,000 a night; 1,000,000 a week | Every pull request, nightly, weekly |
| L2 Adapters | L1 plus the real Telnyx or Asterisk adapter, webhook endpoint and inbox; faces 2 and 3 | SQLite | 20,000 calls a night | Nightly |
| L3 Two nodes | L2 on two nodes with Redis, in real time: Redis expires locks by its own clock | PostgreSQL | 5,000 short calls a night | Nightly |
| L4 Whole site | `OrchardTestHost` site with hubs, permissions and real browsers for a few agents, in real time | SQLite and PostgreSQL (S1) | 200 calls | Nightly |
| L5 SIP | Asterisk container with SIP traffic | SQLite | 500 calls | Weekly |

"Millions" means millions of rule decisions every night and a million simulated calls every week, not millions of calls on a real database per pull request. **Nobody has measured the speed yet**, and it decides the volumes. A simulated call costs its own commits, its share of the minute tasks that run in virtual time, and the invariant checks after each event. The planning figure is 2 calls per second per worker process:

| Volume | Workers | At 2 calls/s | At 0.5 calls/s |
| --- | --- | --- | --- |
| 2,000 (pull request) | 4 | 4 minutes | 17 minutes: cut to 1,000 |
| 100,000 (night) | 8 (2 jobs of 4) | 1 hour 45 minutes | 7 hours: past the 6-hour limit of a hosted job (to confirm), so 4 jobs |
| 1,000,000 (week) | 80 (20 jobs of 4) | 1 hour 45 minutes | 7 hours: spread over the week or cut to 250,000 |

20 jobs at once may be all the project gets, so the weekly run is split over quiet hours. The one data point: on 2026-12-28 the two 100-call, 10-agent runs of `DialerVolumeWorkflowTests` took 3.1 and 4.6 seconds (Release, 4 cores, run side by side, setup included), with the router, eligibility and assignment faked, so it is only an upper bound on speed. A second cost is virtual days: a 30-day window (A11) is 43,200 ticks of each minute task, so 07-P3-6 must skip stretches where nothing is live or due, and measure what an idle tick costs. 07-P3-3 takes the first measurement on the harness that exists, before anything is built on the assumption; 07-P3-11 measures every lane and replaces this table. If L1 is slower than planned, the volume and A8 are cut before the realism is.

L3 and L4 run in real time: 5,000 calls of 15 to 30 seconds with 100 at once take about 25 minutes, and their bounds are real seconds. L3 is not fully repeatable, because two real nodes race: its seed fixes the inputs, not the interleaving, and a failure there is first tried again in L1 with the same events.

### 5.11 Planted defects

A list of small, realistic mutations kept as patches: read the closing time as one minute later; drop the duplicate check in the inbox; release a reservation twice; forget the agent-leg deadline; miss one abandonment in ten; ignore a hang-up during wrap-up; lose the callback item on decline; reuse a permit; swap two events of one call; and so on. The published ones test the simulator while it is built. The sealed ones (S4) are written by someone else and only the score is reported.

### 5.12 Decisions

- **Evaluate every rule, not stop at the first refusal.** Costs a little more; without it the record cannot show what else was wrong, and replay is ambiguous.
- **A permit object instead of a flag or a convention.** The compiler and one architecture test then cover new code; rejected: analyzers that look for a call to the gate before a send, which miss indirection.
- **Old and new run together, and the stricter wins.** While a path moves, the old checks and the gate both run; either refusal refuses. A difference is recorded for review. There is never a period in which the new code allows what the old code refused.
- **Each rule family has a state: record or enforce.** Opt-outs, do-not-call lists and destination safety enforce from the first path. The other families, and the stop for `Unreviewed`, `NotResearched` or expired data, record what they would refuse until 07-P2-13 turns them on for every path at once, with one release note; an administrator can turn a family on earlier. Without this, the first merged path would stop every site's campaigns until 50 states are researched. Rejected: enforcing each new rule on each path as it lands, which gives a site a different surprise with every update.
- **Simulate the real services, not a model of them.** A separate queueing model would be faster and would prove nothing about this code. Project 12 may build one for staffing questions.
- **Weekly and nightly volume, small per pull request.** Rejected: large runs per pull request, which would slow every contributor for a rare find.

## 6. Work

Sizes: S up to about 500 changed lines, M up to about 1,500, L up to about 3,000, tests included. Each item is one pull request. "Checks" are the tests that must exist and pass.

### P0. Map, contracts and rule data

Goal: agree the shapes and make the path list enforceable before moving anything. Entry: none. Exit: the inventory test runs on `main`, and the first rule sheet is with a lawyer.

- **07-P0-1 Outbound path inventory test** (size S; needs nothing)
  - Build: `tests/CrestApps.OrchardCore.Tests/Architecture/OutboundPathInventoryTests.cs`, reading compiled assemblies with `System.Reflection.Metadata` as `LayeringRatchetTests` does. It lists every method that calls a carrier primitive: `TelnyxApiClient.OriginateAsync` and `TransferAsync`, `IAsteriskAriClient.OriginateAsync`, a POST to `channels` or to `channels/{id}/continue` in `AsteriskTelephonyProviderBase`, `ISmsService.SendAsync`, `ISmsProvider.SendAsync`, `ISmsDispatchProvider`, `ISmsMediaDispatchProvider`, `ISmsMediaSender`; and every type that uses the named HTTP client of a carrier, so a new adapter is seen too. A call inside an async state machine or a lambda is counted for the method that declares it. The reviewed list is a text file beside the test: assembly, type, method, row number of table 2.2. A Vitest check does the same for `newCall(` and `Inviter(` in `soft-phone.js`.
  - Checks: the test finds at least 15 Telnyx and 5 Asterisk call-creation sites (a floor, so broken discovery fails); every entry names one or more rows of table 2.2, and every row with no carrier call of its own (V8, V10, V13, V14, the bulk and held texts and the like) names the hub method, endpoint, task or job it enters through, which the test finds in the assembly; adding a call site without a list entry fails with a message naming the type; removing an entry's code fails until the entry goes.
- **07-P0-2 Outbound Rules building block and contracts** (size M; needs 07-P0-1)
  - Build: `CrestApps.OrchardCore.OutboundRules.Abstractions`, `.Core` and module; the types in 5.3 to 5.6 without behavior; `AddOutboundSource`, `AddOutboundRule<T>()`, `AddOutboundFactSource<T>()`; the new purposes in `ConsentPurposes`; feature `CrestApps.OrchardCore.OutboundRules`, enabled by dependency only; the module in the targets project and the solution; permissions `ViewOutboundDecisions`, `ManageOutboundRules`, `OverrideOutboundRules`; a catalog entry and the two changed rows (5.1) in `docs/engineering/building-blocks.md`; public API baselines.
  - Checks: layering tests pass; a gate with no rules refuses everything; resolving a source key that is not registered refuses; `OutboundPermit` has no public or protected constructor.
- **07-P0-3 Rule data format and loader** (size M; needs 07-P0-2)
  - Build: the JSON format of 5.7, a schema, typed parameters per family, `IOutboundRuleSetProvider` returning an immutable set with a version made from the content hash, review states and expiry, and a command in the test project that prints the rules as a review sheet (one page per rule: plain statement, parameters, source, questions).
  - Checks: overlapping versions, a gap between versions, a missing source, an unknown family or a bad date fail the build test; on `effectiveFrom` at midnight of the right zone the new version applies; one second after `ReviewDue` the rule is expired.
- **07-P0-4 Shared case format for existing decisions** (size M; needs nothing)
  - Build: table-driven tests over `DefaultDialerEligibilityService`, `ContactCenterManualCallScreener`, `DefaultOutboundCallScreeningService`, `ConsentOutreachRecipientPolicy` and `SmsOmnichannelProcessor` recording input and outcome in one shared case format that the gate can run later.
  - Checks: each `DialerSuppressionReason` value is produced by at least one case; the same case file runs against the gate in P2 without edits. A question about a case goes the private way of 09-P0-1.
- **07-P0-5 First rule sheets for review** (size S; needs 07-P0-3)
  - Build: data files for the US federal hours, abandonment and consent rows, Florida, Texas, Pennsylvania and Canada, all `Unreviewed`, and the printed sheets.
  - Checks: every value has a source with the date read; the sheets are sent to the reviewer named in section 9; the questions of section 11 that need a lawyer are on them.

### P1. The gate

Goal: a complete decision with evidence, not yet used by any path. Entry: 07-P0-2 and 07-P0-3. Exit: A4 is green and the case tables of every rule pass.

- **07-P1-1 Pure evaluator** (size M; needs 07-P0-3)
  - Build: `OutboundRuleEvaluator`, `OutboundFacts`, combining rules and obligations as in 5.4.
  - Checks: no reference to a store, clock or HTTP type (architecture test); refusal beats not-before beats allowed; the later of two not-before times wins; every rule appears in the result; 1,000,000 evaluations with 40 rules finish in a benchmark whose figure is written into this plan.
- **07-P1-2 Decision record** (size M; needs 07-P1-1)
  - Build: `OutboundDecisionRecord` document with facts, results, override and outcome; `OutboundDecisionIndex` (attempt key unique, source, channel, destination, outcome, rule set, subject, time); migration; `DocumentRetentionPolicyBase` with a period setting (default 5 years, to confirm); `IPersonalDataContributor`; the reports data set `OutboundDecisions`.
  - Checks: the same attempt key twice gives one record; two concurrent decisions for one key give one; an erasure request replaces the number with a keyed hash (`IKeyedHasher`) and keeps the rule results; SQLite, and PostgreSQL in the distributed tests.
- **07-P1-3 Location and time-zone evidence** (size M; needs 07-P1-1)
  - Build: in PhoneNumbers, `IPhoneNumberPlaceService`: the states or provinces of a number from an area-code table made from the numbering plan administrator's public data, with its date (its terms of use to confirm). In Outbound Rules, `ILocationEvidenceSource` with sources for the contact's address and zone (registered by Omnichannel) and the number (`GetTimeZones`, `GetRegionCode` and the new service); strength labels.
  - Checks: a New York mobile whose contact lives in Arizona yields both places; a non-geographic or toll-free number yields none; a state with two zones yields both; conflicting evidence never picks one silently.
- **07-P1-4 Hours, days and holidays rule** (size M; needs 07-P1-3)
  - Build: `CallingHoursRule` over `HoursScheduleEvaluator` with statutory windows as `HoursSchedule`s and the holidays of a jurisdiction (fixed, computed and proclaimed days with their own review date) as `HoursDateException`s; the tenant's own calling calendar, a Business Hours schedule, as an extra restriction.
  - Checks: 19:59:59, 20:00:00 and 20:00:01 in Florida; both sides of each daylight-saving change; Arizona and the Navajo Nation; Texas on Sunday at 11:59 and 12:00; Pennsylvania on 17, 18 (a Sunday) and 19 October 2026; a number with evidence in Eastern and Pacific time is open only 11:00 to 21:00 Eastern under the federal rule; `NotBeforeUtc` is the first lawful second.
- **07-P1-5 Consent grants** (size L; needs 07-P0-2)
  - Build, in Consent: `ConsentGrant` (kind: express, express written, implied with a basis and end date; channel; purposes; technologies including artificial voice; seller; the exact wording shown and its hash; how it was given; evidence with the network address through `IRemoteAddressProtector`; time), `ConsentGrantIndex`, `IConsentGrantService` (`RecordAsync`, `FindAsync`, `RevokeAsync`), import through Content Transfer, personal data, recipe and deployment, a card on the contact. Mailing Lists' evidence keeps its place; the shared evidence shape moves to `Consent.Abstractions` and Mailing Lists uses it.
  - Checks: a grant for texts does not cover AI calls; an implied grant ends on its date; a grant for one seller does not cover another; wording cannot be changed after it is recorded; journey: add a grant, see it on the contact, revoke it.
- **07-P1-6 Opt-out and do-not-call rules** (size M; needs 07-P1-1)
  - Build: `OptOutRule` (over `IConsentService`, unknown answers refuse; it excludes the source `do-not-call-lists`) and `DoNotCallListRule` registered by DncRegistry for the national and the site's own lists, with the date the answer is from (the download date of a copy, the query time of a live lookup), exemptions as data (existing relationship, written consent, business numbers). For a number with no party, the CRM consent source also checks every record that holds the number, as the soft phone's screener does today. It needs no consent grants, so these families can enforce from the first path; the written-consent exemption starts to apply when 07-P1-22 lands.
  - Checks: every `ConsentAnswer` and registry failure; each list is asked once per decision; a downloaded registry copy 31 days old passes and 32 days old refuses; an opt-out on another record with the same number refuses; an exemption never beats an internal opt-out.
- **07-P1-22 Consent required** (size S; needs 07-P1-1, 07-P1-5)
  - Build: `ConsentRequiredRule`: which kind of grant a purpose, technology and place need comes from rule data; the decision names the grant it relied on, or what is missing. It records and does not refuse until 07-P2-13, like the other new families.
  - Checks: no grant, a grant of a weaker kind, for another seller, another channel, ended, or revoked are each refused with their own reason; a grant whose wording lacks an artificial voice does not cover an AI call; hand-dialed contact without a consent requirement passes.
- **07-P1-23 Bring existing consents in** (size M; needs 07-P1-22)
  - Build: a guided import for sites that already have consent records elsewhere, on the import of 07-P1-5: a template with a column for kind, channel, purposes, seller, exact wording or a reference to it, date, how it was given and the evidence's location; a preview that sorts rows into usable, incomplete and refused; a source for consents the site already holds (web form submissions with a consent box, Mailing Lists evidence that names a phone channel), offered to a person and never turned into grants by itself; a report per campaign of how many contacts would be refused on the day of 07-P2-13, and why.
  - Checks: a row without wording, date or channel is incomplete and gives no grant; an opted-out person stays opted out whatever the file says; importing twice adds nothing; an implied consent gets its end date from the rule data; the report's count equals the decisions recorded for the same contacts. Journey: import a file, read the report, correct one row.
- **07-P1-24 Do-not-call registry copies by download** (size M; needs 07-P1-6; build only if no lookup service is confirmed)
  - Build: first confirm with a registry account (section 9) whether the United States and Canadian providers' lookups exist as they are called. If not: a provider for each that reads the registry's downloaded file and its change files into a table of keyed hashes, with the download date and the area codes the account covers; an area code outside the subscription is "could not check", which refuses.
  - Checks: with made-up files in the documented format: full file, change file adding and removing, a file out of order, a truncated file; 5 million numbers load and one lookup stays within its time budget on each database; the copy's age reaches the decision.
- **07-P1-7 One stop for every channel** (size M; needs 07-P1-5)
  - Build: no second way to record a stop: `IConsentService.RecordAsync` stays the only one. `ConsentChange` gains the time received, the time honored and the channel it came by; Consent gains `IConsentChangeObserver` (`AddConsentChangeObserver<T>()`); the scope of a stop by purpose and channel comes from rule data; observers in Contact Center, Omnichannel and Outreach, told from a leased work queue, cancel work already queued for the person.
  - Checks: a stop by text also stops AI calls for the same purpose when the rule data says so; a dial already waiting for dispatch is refused at `ConfirmAsync`; the confirmation text is the only message after it; a failing observer is told again.
- **07-P1-20 Recognize a stop in any wording** (size M; needs 07-P1-7)
  - Build: extend `SmsKeywordPolicy`, the one keyword list, and add a classifier for free wording in texts and speech whose unsure answer goes to a person and holds automated contact meanwhile; a web form and the agent's action record through 07-P1-7.
  - Checks: 200 phrasings, held by the test author, are recognized or sent to a person, never dropped; "stop by tomorrow at 5" is not a stop but reaches a person; English, Spanish and French.
- **07-P1-8 Contact frequency** (size M; needs 07-P1-2)
  - Build: `ContactFrequencyRule` counting decisions with a carrier attempt per number, purpose, subject and window; per-person counting through the numbers the CRM links; tenant caps on top.
  - Checks: the fourth Florida attempt in 24 hours is refused with `NotBeforeUtc` 24 hours after the first; two workers racing for the last allowed attempt give one permit (SQLite and PostgreSQL); an attempt the carrier never accepted does not count, an unknown outcome does.
- **07-P1-9 AI voice, recording and message obligations** (size M; needs 07-P1-1)
  - Build: rules that return obligations: say it is an AI, say it is recorded, get all-party consent, add the sender's name and opt-out line to a text, abandoned-call message. `IOutboundObligationReporter` lets the path report each one done.
  - Checks: an attempt that ends with an obligation not reported is flagged in the decision record; California to Nevada asks for the stricter recording duty; the AI greeting contains the disclosure before anything else is said, in each supported language.
- **07-P1-10 Caller id and message registration** (size M; needs 07-P1-1)
  - Build: `CallerIdRule` (the number is one of the tenant's, from a fact source that Contact Center registers over `IContactCenterOwnNumberSource` and the carrier modules over their number lists, or is on a verified list, and can be called back; on a transfer the original caller's number is allowed as the rule data says), `MessagingRegistrationRule` with `ISenderRegistrationProvider`; a Telnyx provider reading brand, campaign and number state; a manual register for other carriers.
  - Checks: a number the tenant does not hold is refused; an unregistered long code is refused for application texts in the US; an unavailable registration answer uses the last known state for at most 24 hours, then refuses.
- **07-P1-11 Reassigned numbers** (size M; needs 07-P1-5)
  - Build: `IReassignedNumberProvider`, a cached answer with its date, `ReassignedNumberRule`, a provider for the FCC database once an account exists (section 9), and a file import for batch answers.
  - Checks: yes, no and no data; an answer older than the setting is asked again; no account configured gives `Unknown` and the outcome the rule data sets for it.
- **07-P1-12 Overrides** (size M; needs 07-P1-13)
  - Build: `OutboundOverride`, the permission, a dialog on the soft phone and agent workspace, the report.
  - Checks: A13; an override cannot be reused for a second attempt or another number; an API or AI caller cannot create one; journey: refused call, override with a reason, call placed, entry in the report.
- **07-P1-13 Confirm step, permit and failure behavior** (size M; needs 07-P1-2)
  - Build: `DefaultOutboundRulesGate` with `DecideAsync` and `ConfirmAsync`, permit issue and single use (a compare-and-set on the record), per-source time limits, telemetry by reason with no number on a metric.
  - Checks: A4 as a generated test over every registered source and rule; a permit used twice on two nodes works once; a permit 1 second past its expiry is refused; a rule that throws is named in the record.
- **07-P1-14 United States federal data** (size M; needs 07-P0-3, 07-P0-5)
  - Build: data files for every federal row of 5.7 with both the version before and after 25 November 2026 for revocation.
  - Checks: each parameter is quoted in the file from its source text; cases for the day before and after each effective date.
- **07-P1-15 State data, first eleven** (size M; needs 07-P1-14)
  - Build: Florida, Oklahoma, Maryland, Texas, Pennsylvania, Oregon, Washington, Virginia, California, New York and Connecticut. States without a file are `NotResearched`, which refuses automated telemarketing into them.
  - Checks: at least 20 cases per state written by someone other than the author of the data.
- **07-P1-16 Remaining states and territories** (size L; needs 07-P1-15)
  - Build: the other 39 states, the District of Columbia and the territories, or an explicit entry "federal rule only" with a source.
  - Checks: no `NotResearched` entry left; holiday lists for the next 24 months.
- **07-P1-17 Canada data** (size M; needs 07-P1-14)
  - Build: calling hours, announcing devices, abandonment, DNCL, CASL consent kinds with end dates, provincial differences, French texts of the disclosures.
  - Checks: weekday and weekend edges in Newfoundland time; an implied consent on its last day and the day after; Quebec language of the disclosure.
- **07-P1-18 Administration screens** (size L; needs 07-P1-12, 07-P1-13)
  - Build: **Outbound rules** (rules in force, source, review state, dates, tenant's stricter values), **Outbound decisions** (list and detail with each rule and fact), **Check a number** (what would happen now and when it could be called), the state of each rule family (record or enforce), dashboard warnings for reviews due. Lists use `<admin-list>`.
  - Checks: journey `OutboundRules/DecisionDetailJourney` at both widths; times shown in the reader's zone and, for the contact's place, in the contact's own zone, labelled; no page lets a user loosen a rule.
- **07-P1-21 Preview a campaign** (size M; needs 07-P1-18)
  - Build: `IOutboundPreviewSource` (a list of parties and numbers with their request), registered by Omnichannel for an activity batch and by Outreach for a run; a background job that evaluates every family as if it enforced; counts by rule, with the first lawful time by hour.
  - Checks: 10,000 contacts are evaluated without an attempt, a permit or a carrier request; the counts equal the decisions the same contacts get afterwards at the same time; journey: preview a batch, open one refused contact.
- **07-P1-19 Portability and documentation** (size M; needs 07-P1-18)
  - Build: recipe and deployment steps for tenant settings (never for decisions or reviews), schemas, AI tools to read a decision and check a number, user and developer pages in `src/CrestApps.Docs/docs`.
  - Checks: recipe schema coverage tests; an import cannot mark a rule reviewed.

### P2. Every path through the gate

Goal: table 2.2, row by row. Entry: 07-P0-4, 07-P1-4, 07-P1-6, 07-P1-13 and 07-P1-14, because a gate without its rules refuses everything. Each item: register the source with its purpose and technology, call `DecideAsync` where work is chosen and `ConfirmAsync` before the carrier, keep the old checks beside it, record differences, and add the row's end-to-end test. Exit: A1 and A2 green, all families enforced, the old checks removed.

- **07-P2-1 Soft phone calls** (size M; needs 07-P1-4, 07-P1-6, 07-P1-13, 07-P1-14) rows V1 to V4 and V23
  - Build: one way to place a call from the soft phone: the hub's `Dial` through `DefaultTelephonyService` and the gate, with the server connecting both legs; `soft-phone.js` and `keypad-dial.js` follow it; the audio test uses its own source key and the destination from the settings; extension calls are internal legs; the refusal reason and "can be called from" time shown on the phone.
  - Checks: Vitest and the Telephony browser tests for each row: an allowed number connects and can be held, transferred and merged; a refused number shows the reason and no call starts; when the server cannot reach the phone's own leg, the phone says so and offers to try again; a double click asks once; the audio test still passes.
- **07-P2-2 Dialer modes and retries** (size M; needs 07-P0-4, 07-P1-4, 07-P1-6, 07-P1-13, 07-P1-14) rows V5 to V8
  - Build: campaign rules (attempts, cool-down, not in service, abandonment) become rules registered by Contact Center; `IDialerEligibilityService` keeps its interface and calls the gate; the dispatch validator calls `ConfirmAsync`; terminal and temporary refusals map to today's suppression handling.
  - Checks: the case file of 07-P0-4 gives the same outcomes through the gate, or a reviewed stricter one; existing dialer integration tests unchanged; an opt-out between claim and dispatch stops the dial.
- **07-P2-3 Callbacks** (size S; needs 07-P2-2) rows V9 to V11
  - Build: purpose `RequestedCallback` with the request as evidence (time, number, where it was asked) and an end date after which it is no longer a requested callback.
  - Checks: a callback asked for 5 minutes ago and one asked for 40 days ago; a callback to a number other than the one that asked.
- **07-P2-4 AI calls** (size M; needs 07-P1-4, 07-P1-6, 07-P1-9, 07-P1-13, 07-P1-14) rows V12 to V14
  - Build: the source `omnichannel.ai-voice`; technology `AIConversation | ArtificialVoice`; purpose from the campaign or subject flow; the disclosure obligation carried into the greeting.
  - Checks: the end-to-end test of each row and entry type; a refusal leaves the activity cancelled or rescheduled to `NotBeforeUtc`.
- **07-P2-5 Transfers, consults and conferences** (size M; needs 07-P1-10, 07-P1-13, 07-P1-14) rows V15 to V19
  - Build: purpose `ServiceTransfer`; `OutboundLeg` in the transfer, consult, conference and side-call paths of both carriers; the caller id shown on a forwarded call from the permit.
  - Checks: a transfer to a number refused by the destination policy; a colleague's extension is an internal leg; a refused transfer leaves the customer with the agent or back in the menu, never alone.
- **07-P2-14 Agent, supervisor and destination legs** (size M; needs 07-P2-1, 07-P2-2) rows V20 to V22
  - Build: `OutboundLeg` in the answer, pre-dial, re-ring, bridge and monitoring paths; destination legs and re-rings reuse the attempt's permit or confirm again under the same attempt key.
  - Checks: a supervisor's phone number needs a permit, their soft phone does not; an agent who answers after the permit ran out causes one new confirm and one customer leg; a re-ring counts as the same attempt.
- **07-P2-6 Workspace, workflow and bulk texts** (size M; needs 07-P1-4, 07-P1-6, 07-P1-13, 07-P1-14) rows T1 to T6
  - Build: the gate in `SmsMessagingChannel`, so every sender on the channel meets it; `MessagingOutboundPurpose` mapped to a purpose; `MessagingQuietHoursGuard` stays as the warning for the queue's own hours, beside the gate's legal refusal; broadcasts decide per recipient and skip or wait with the reason; `ConfirmAsync` runs before every send, first or later.
  - Checks: a broadcast of 1,000 recipients across 4 time zones sends each inside its window and reports the rest as waiting; a stop received while the send runs takes effect for the recipients not sent yet; a reply inside an open conversation is allowed as `ConversationReply`.
- **07-P2-7 AI texts, cadences and keyword replies** (size M; needs 07-P2-6) rows T7 to T10
  - Build: `SmsAutomatedSend` takes a permit; each source names its purpose: the campaign's for a first message and a cadence step, `ConversationReply` for an answer, `ComplianceReply` for a keyword confirmation. The activity's Business Hours calendar, which the re-engagement task checks today, is passed to the hours rule as the tenant's extra restriction.
  - Checks: a step due outside the lawful hours gets `NotBefore` and is sent once at that time; the STOP confirmation is sent once, also outside hours if the rule data allows it.
- **07-P2-8 Orchard Core's SMS service** (size M; needs 07-P1-4, 07-P1-6, 07-P1-13, 07-P1-14) rows T11 to T13
  - Build: a decorator over `ISmsProviderResolver` that returns each `ISmsProvider` wrapped, registered when `OrchardCore.Sms` is on (`ISmsService` ends in the same resolver, to confirm in Orchard's source, so it is asked once). `SmsDispatcher` and `SmsProviderRouter` test a provider for `ISmsDispatchProvider` and `ISmsMediaDispatchProvider`, so the wrapper must offer the same optional contracts as the provider inside, or message ids and pictures are lost. Purpose from an explicit scope (`OutboundPurposeScope.Begin(ConsentPurposes.SecurityCode)`): Dispatch and the AI tools open it; Outbound Rules opens it around `SmsNotificationProvider` and the SMS authenticator's routes; otherwise the purpose is unknown. A text that already carries a permit, from 07-P2-6 or 07-P2-7, is not asked again.
  - Checks: a sign-in code is sent at 03:00; a workflow text with no purpose gets the marketing rules and says so in the log; a text through each provider keeps its message id and pictures; one text gives one decision; the decorator is still in place after another module replaces the provider options.
- **07-P2-9 Voice adapters take a leg, not a number** (size M; needs 07-P2-1, 07-P2-2, 07-P2-3, 07-P2-4, 07-P2-5, 07-P2-14)
  - Build: `TelnyxApiClient.OriginateAsync` and `TransferAsync`, `IAsteriskAriClient.OriginateAsync` and `AsteriskTelephonyProviderBase` take `OutboundLeg`; the permit is checked for number, caller id, expiry and use.
  - Checks: A2; Asterisk endpoint names that are not telephone numbers pass only as internal legs.
- **07-P2-10 Text adapters take a permit** (size S; needs 07-P2-6, 07-P2-7, 07-P2-8)
  - Build: `ISmsDispatcher`, `ISmsDispatchProvider`, `ISmsMediaDispatchProvider`, `ISmsMediaSender` and `ISmsProviderRouter` take the permit; Orchard's own `ISmsProvider` contract cannot change, so the decorator is the only registered way to it.
  - Checks: A2 for texts; the inventory list shows only the decorator calling a raw provider.
- **07-P2-11 Architecture and run-time guard** (size S; needs 07-P2-9, 07-P2-10)
  - Build: `OutboundPermitArchitectureTests`; extend the inventory test to require a permit parameter at each site; `CrestApps.OrchardCore.Tests` and the simulator create permits only through the real gate.
  - Checks: a sample adapter without a permit in a test assembly is caught; only `OutboundRules.Core` constructs the type.
- **07-P2-12 Abandonment per campaign and rule window** (size M; needs 07-P2-2)
  - Build: statistics by campaign (and by profile, as today) from the same live-answer and abandoned events, with the window and cap from rule data; the pacer steers by the stricter; Canada's calendar month beside the 30 days.
  - Checks: two campaigns on one profile, one over the cap: only that one falls back; a query-plan budget test on PostgreSQL.
- **07-P2-13 Enforce every family and remove the old checks** (size M; needs 07-P1-12, 07-P1-23, 07-P1-16, 07-P1-17, 07-P1-21, 07-P2-11, 07-P2-12)
  - Build: all rule families and the review states enforce by default, with the confirmation of Q1 on the first screen an administrator sees; read the recorded differences and settle each; remove the duplicate logic in the screener, the eligibility service, the outreach policy and the text processors; mark `IOutboundCallScreener` obsolete with an adapter.
  - Checks: a site with an unreviewed rule and no confirmation places no automated marketing call and says why; hand-dialed and transactional contact goes on; 0 open differences; the 07-P0-4 cases still pass; the docs describe one gate.

### P3. The simulator core

Goal: L0 and L1 with replay. Entry: 09-P1-3 (section 10); 07-P1-13 for the rule invariants. Can run beside P2. Exit: A9, the published part of A10 and A14.

- **07-P3-1 Adopt the simulation kit** (size S; needs 09-P1-3)
  - Build: `tests/CrestApps.OrchardCore.ContactCenter.Simulation` (library and command-line runner) on `CrestApps.OrchardCore.Testing.Simulation`; `CallOperation` records for `Scenario<TOperation>`; an adapter from `VirtualClock` to Orchard Core's `IClock` for a world without a site (09-P2-2 has one for sites; use it when it exists). If 09 has not started, build 09-P1-1, 09-P1-2 and 09-P1-3 first, as written there and as their own pull requests.
  - Checks: a toy world of 3 actors gives the same trace 100 times for one seed and a different one for another; the adapter's `UtcNow` moves only with the scheduler. What the kit lacks for calls is written down for 09-P1-4's review.
- **07-P3-2 Time, delay and id seams on the call path** (size M; needs nothing)
  - Build: route the uses of G10 that affect behavior through `TimeProvider`, `IClock` and an id source; give `ContactCenterDeadlineScheduler`'s existing internal `TimeProvider` constructor a registered provider; leave telemetry timing alone.
  - Checks: an architecture test forbids `Task.Delay` without a `TimeProvider`, `Random.Shared` and `DateTime.UtcNow` in the Contact Center, Telephony and Telnyx service folders; the existing suites pass unchanged.
- **07-P3-3 Move the harness into the library** (size M; needs 07-P3-1)
  - Build: `DialerModeIntegrationHarness` and its doubles move and split by role; replace the fake assignment, availability and command-processor doubles with the real services wherever they run on SQLite; the existing tests keep using it.
  - Checks: the test classes that use the harness pass without changes to their assertions; the remaining doubles are listed with a reason in the file header; the 100-call, 10-agent runs of `DialerVolumeWorkflowTests` report calls, commits and seconds with the real services in place, and the table of 5.10 is corrected in the same pull request.
- **07-P3-4 Carrier model and provider face** (size L; needs 07-P3-3)
  - Build: the leg state machine, distributions, fault list and `SimulatedVoiceProvider` of 5.8.
  - Checks: with all faults off, each dialer mode, inbound call, transfer and consult completes; each fault has a test that shows it reaching the application; the carrier's own log is complete and ordered.
- **07-P3-5 Agents and customers** (size M; needs 07-P3-4)
  - Build: the behaviors of 5.8 with rates per persona.
  - Checks: each behavior has one scripted scenario; a double click on accept gives one call; a refresh during a call keeps or cleanly ends it.
- **07-P3-6 Scheduled work in virtual time** (size M; needs 07-P3-3)
  - Build: discover registered tasks (or jobs after PR #1706) and run them on their schedule, with their lock and time limit, in scopes as the host does; share the due-time code with `BackgroundWorkDriver` of 09-P2-7, whichever comes first.
  - Checks: every task in the module's `BackgroundTasks` or `Jobs` folder is discovered or listed as not simulated with a reason; stopping one recovery task makes a known scenario fail.
- **07-P3-7 Invariants** (size M; needs 07-P1-13, 07-P3-4, 07-P3-5, 07-P3-6)
  - Build: I1 and I3 to I15 with bounds read from the options in force; while P2 runs, I1 covers the sources already registered with the gate.
  - Checks: each invariant is shown to fail on a hand-made bad state; the 100-call run of `DialerVolumeWorkflowTests` passes them all.
- **07-P3-8 Reference checker for the rules** (size M; needs 07-P1-4, 07-P1-6, 07-P1-22, 07-P1-8, 07-P1-14, 07-P1-15)
  - Build: I2 and the L0 generator: places, times near edges, consent histories, lists, frequencies, technologies. Written by an agent that is given section 5.7 and the reviewed sheets, not the gate's code.
  - Checks: A5 and A6 on 200,000 cases per pull request; no shared assembly reference with `OutboundRules.Core` (architecture test).
- **07-P3-9 Shrinking, failure file and runner** (size M; needs 07-P3-7)
  - Build: on the kit's `ScenarioShrinker` and `FailureFile`: how a call scenario gets smaller (agents, contacts, calls, faults, delays), `run`, `replay` and `shrink` commands, the fixture folder and a test that replays it. No second file format.
  - Checks: a planted defect found with 200 calls shrinks to at most 5 calls and 3 agents within the kit's limit of 200 runs, halving first, because one full run may take minutes; the file replays after a machine change; the file holds no real number.
- **07-P3-10 Planted defects, published set** (size M; needs 07-P3-9)
  - Build: 15 patches and a job that applies each, runs L1 and reports which invariant caught it.
  - Checks: 15 of 15 found; 0 failures on the clean tree in 10,000 calls.
- **07-P3-11 Pull request lane and speed measurement** (size S; needs 07-P3-8, 07-P3-9)
  - Build: I2 connected to the world; a CI step in the pull request workflow, on the build output of the existing test job, running L0 and L1 at the volumes of 5.10 when the Contact Center, Telephony, Omnichannel, carrier or Outbound Rules projects change; a results file with calls, events and commits per second.
  - Checks: A14; the measured speeds replace the assumption in 5.10, with the volumes adjusted in the same pull request.

### P4. Real adapters, two nodes, whole site

Goal: L2 to L4. Entry: P3. Exit: nightly and weekly runs on for two weeks with every group triaged.

- **07-P4-1 Simulated Telnyx** (size L; needs 07-P3-9)
  - Build: `SimulatedTelnyxApi`: calls, actions, conferences, credentials, messages; `client_state`, `command_id` idempotency, error bodies, signed webhooks into the real endpoint and inbox.
  - Checks: the existing Telnyx adapter tests' request shapes are accepted; an endpoint the adapter uses but the fake lacks fails loudly; every webhook type `TelnyxCallEventParser` reads is produced.
- **07-P4-2 Simulated Asterisk** (size L; needs 07-P3-9)
  - Build: ARI channels, bridges, recordings and snoop; the event socket with drops and reconnects.
  - Checks: call, transfer, conference and monitor scenarios of L1 pass through the Asterisk adapter; a socket outage of 5 minutes ends with I7 holding.
- **07-P4-3 Two nodes on PostgreSQL and Redis** (size L; needs 07-P4-1)
  - Build: L3 on the distributed test project's containers, in real time, with nodes as processes (09-P2-6 if it exists); the carrier delivers each webhook to either node; a node stops and starts mid-run.
  - Checks: 5,000 calls with 20 node restarts, all invariants with their bounds in real seconds; permits, claims and reservations never doubled.
- **07-P4-4 Text scenarios** (size M; needs 07-P2-10, 07-P3-9)
  - Build: message legs in the carrier model: receipts late, lost or doubled, refusal codes, inbound STOP during a broadcast, number pooling limits.
  - Checks: I1, I2, I11 and I13 for texts; a broadcast of 10,000 with 1% STOP replies during the send.
- **07-P4-5 Whole-site lane** (size M; needs 07-P4-1, S1)
  - Build: L4 without browsers: `OrchardTestHost`, agents as SignalR and HTTP clients with real sign-ins and permissions.
  - Checks: 200 calls; permission denials for an agent acting on another agent's call.
- **07-P4-6 Browser agents** (size M; needs 07-P4-5)
  - Build: 5 Chromium agents with the real soft phone script and a fake media adapter: reload, offline, two tabs, sleep and wake.
  - Checks: after each disturbance the phone's call list equals the server's within 10 seconds; no console error.
- **07-P4-7 Nightly and weekly runs with triage** (size M; needs 07-P4-3)
  - Build: scheduled workflows with sharding for the lanes that exist (others join later), one summary, grouping and issue text as in 5.9, retention of failure files, a trend of failures per 10,000 calls.
  - Checks: a planted failure produces one issue, not one per shard; the private route for security and unlawful-contact groups is tested with a planted case.

### P5. Reality

Goal: trust in the fakes, and an audit of stored attempts. Entry: 07-P4-1. Exit: A12, and the replay audit usable by a tenant.

- **07-P5-1 Trace recorder and cleaner** (size M; needs 07-P4-1)
  - Build: an off-by-default setting that keeps a call's provider commands and webhook bodies for a named test call; a cleaner that maps numbers to the reserved fictional range, removes names, addresses, SIP credentials, recording links and free text, and keeps order, delays and field presence.
  - Checks: a scan for anything shaped like a number, address or token after cleaning finds nothing; an unknown field is dropped, not kept; the recorder cannot be enabled for all calls at once.
- **07-P5-2 Calibrate the carrier model** (size M; needs 07-P5-1)
  - Build: about 60 recorded calls (15 scenario families, 4 each) turned into order constraints and delay distributions, with their date; a comparison report.
  - Checks: A12 with a distance chosen from the spread between two halves of the recordings, written into this plan; a difference in field presence fails.
- **07-P5-3 SIP lane** (size L; needs 07-P4-2)
  - Build: the Asterisk container of the Aspire host, a second one as the outside network, SIPp or a similar tool for customers; scenarios for busy, no answer, decline, early media, answer and cancel crossing, both ends hanging up, packet loss and delay.
  - Checks: 500 calls with I3 to I8; the ARI events seen are added to the traces of the simulated Asterisk; the container versions are pinned.
- **07-P5-4 Replay audit of stored attempts** (size M; needs 07-P1-2, 07-P2-13)
  - Build: evaluate stored facts again with the rule set of that time (must match) and with a corrected or newer one (what would differ); a report by campaign and rule; a background job for large ranges.
  - Checks: 100% match with the original set over 100,000 simulated attempts; changing one state's hours lists exactly the affected attempts; opening it needs `ViewOutboundDecisions`.
- **07-P5-5 Lawful contacts refused** (size S; needs 07-P5-4)
  - Build: a report of refusals by rule and evidence strength, so that weak location evidence and missing consent records can be fixed.
  - Checks: the numbers agree with the decision list; no contact's name appears without permission to see the contact.

### P6. Pacing under the cap

Goal: more talk time per agent, only now. Entry: A5, A8, A10 and A11 have been green for four weekly runs in a row. Exit: A15 for each change shipped.

- **07-P6-1 Pacing bench** (size M; needs 07-P4-7, 07-P2-12)
  - Build: paired runs of two pacing policies on the same seeds; measures: talk time per signed-in hour, wait between calls, abandoned share per campaign window, connect delay; sets for small teams (3 to 10 agents), large teams, changing answer rates and shared inbound agents.
  - Checks: comparing a policy with itself gives an interval around zero; today's reserved and over-dial models are the baseline and their figures are recorded.
- **07-P6-2 Candidate changes** (size M; needs 07-P6-1)
  - Build: at most three, each behind `IPredictiveOverDialPacer`'s existing inputs: better ring-time and answer-rate estimates by hour and place, credit for agents about to finish, and an earlier slow-down near the cap. Decisions stay a pure function with stored inputs.
  - Checks: A15 per candidate; results also reported for held-back scenario sets; a candidate that raises the worst campaign's abandoned share is rejected even if the average falls.
- **07-P6-3 Ship behind a profile setting** (size S; needs 07-P6-2)
  - Build: the accepted change as an opt-in on the dialer profile with a pilot guide; the current model stays the default.
  - Checks: turning it off returns to the recorded baseline decisions for the same inputs; docs and journey for the profile editor.

## 7. Tests

What builders write:

- Failing test first for each item, in `tests/CrestApps.OrchardCore.Tests/OutboundRules` for the gate, in the simulation project for the world. Rule tests are tables: place, local time, consent, technology, expected outcome and reason.
- One end-to-end test per row of table 2.2 (36 rows), named after the row, that sends through the real entry and reads the stored decision. V19 has no caller, so it is tested at the provider contract.
- Store, migration, uniqueness and race tests on SQLite, and on PostgreSQL in the distributed project; SQL Server through S1.
- Each item with a screen ships its Playwright journey in `tests/CrestApps.OrchardCore.PlaywrightTests/OutboundRules`, the UX checklist and the docs: the decision list and detail, check a number, campaign preview, rule list, override dialog, consent grant card.
- Fixed failures as replay files.

What builders do not see (S4, held by someone else):

- Scenarios written from the statutes by a separate agent, with a sample checked by the lawyer. Only pass counts come back.
- The sealed planted defects.
- Held-back recorded traces and held-back pacing scenario sets.
- The second reading of the rule table used by the reference checker is visible, but its author must not be the author of the gate or of the data files.

A builder who sees a failure count may ask for the failing category, not the case.

## 8. Risks and the hardest part

- **The law, and keeping it current.** This is the hardest part. Sources disagree, courts differ, and several rules changed in autumn 2026. A wrong "allowed" is worse than no answer, so unknown and expired data stop automated outreach. The cost is real: a tenant's campaign can stop because nobody renewed a review. The warnings and the review sheet exist for that.
- **A fake carrier that flatters us.** A simulator that only produces what we imagined proves little. Planted defects, recorded traces and the SIP lane are the answer, and A12 has to be redone when a carrier changes behavior.
- **Wrong purpose or technology claims.** The gate believes what a tenant says about a campaign. Unknown is treated as telemarketing, and claims are recorded, but a false claim passes.
- **Location evidence is weak.** Mobile numbers move with people. "Lawful in every candidate place" loses some calling time; 07-P5-5 shows how much.
- **Changed behavior on existing sites.** A campaign can wait or stop under the rules. The record state (5.12), the campaign preview (07-P1-21), a clear reason on the phone and one release note listing each rule prepare for it.
- **Speed.** Each decision adds reads to the pacing cycle, which holds a lock. The facts are cached per cycle except at `ConfirmAsync`, and 07-P1-1 and 07-P2-2 measure it; the budget is at most 20 ms at the median for a decision on SQLite, to be confirmed by measurement.
- **Repeatability.** Code that yields to the thread pool in an unplanned place makes a seed useless. 07-P3-2 and the log hash find it early.
- **Merge pressure.** PR #1706 renames the background tasks and PR #1319 changes neighbouring files. 07-P3-6 and P2 start after the one that lands first, or adapt.

## 9. What needs a person

| What | Who | Blocks | What can go on without it |
| --- | --- | --- | --- |
| Review of the rule sheets, first US federal and the states a tenant uses, then the rest; answers to Q1 to Q4; a renewal date for each | A US lawyer who practises telemarketing and messaging law, and a Canadian one; arranged by the maintainer | Marking rules reviewed (A7), turning automated telemarketing on by default | All of P0 to P4 with `Unreviewed` data |
| Access to the National Do Not Call Registry, the Canadian DNCL and the Reassigned Numbers Database (organization accounts, fees) | The maintainer or a tenant | Live checks in 07-P1-6 and 07-P1-11 | Providers against recorded or made-up answers |
| A Telnyx test account with two numbers, a registered brand and campaign, and about 60 short calls and 30 texts between phones we own | The maintainer | 07-P5-1, 07-P5-2, the live part of 07-P1-10 | Everything in P3 and P4 |
| Consent of everyone on the recorded test calls | Whoever makes the calls | 07-P5-1 | The rest of P5 |
| Custody of the sealed defects and scenarios, and running them | A person or agent that builds nothing here (S4, project 02) | A10's sealed score | Published defects |
| A decision to run weekly jobs on the project's CI allowance | The maintainer | 07-P4-7 | The same runner on any machine |

## 10. Dependencies and shared work

- **S2 simulation kit (project 09, phase P1: 09-P1-1 to 09-P1-4).** What this project takes from each: 09-P1-1 `VirtualClock : TimeProvider`, `SimulationQueue` and named random streams, so removing an agent does not change the customers; 09-P1-2 `SimulationScheduler`, `FaultPoint` and `FaultPlan`; 09-P1-3 `Scenario<TOperation>`, `ScenarioShrinker` and `FailureFile`; 09-P1-4 the guide and the callers-and-agents sample, reviewed by an author from here. If 09 has not started when P3 does, those items are built first, as written in 09's plan. The site half (09-P2: clock per server, background work driver, servers as processes) is used by L3 and L4 when it exists; nothing in L1 or L2 waits for it.
- **Findings (project 09).** 09-P0-1 writes down how a finding is handled; 5.9 and 07-P4-7 follow it.
- **S1 databases (project 02):** 07-P4-5 and the SQL Server runs. **S4 sealed checks (project 02):** section 7. **S5 dated rules (project 01):** same pattern, separate code. S3 and S6 are not used.
- **Project 08** changes the speech path of AI calls. The disclosure obligation of 07-P1-9 must reach its greeting code.
- **Project 12** may use the world and personas for service-level checks. The staffing model stays there.
- **PR #1706 and PR #1319:** section 8. **PR #1558** is not needed.
- **Order:** P0, then P1 and P3 side by side, P2 after its entry items, then P4, P5, P6. The smallest useful first delivery is P0, 07-P1-1 to 07-P1-4, 07-P1-6, 07-P1-9, 07-P1-10, 07-P1-13, 07-P1-14 and the path items of P2 (07-P2-1 to 07-P2-8 and 07-P2-14): one decision with its evidence for every call and text. P2's order is free after its entry items.
- `docs/engineering/predictive-dialing.md` and `docs/engineering/contact-center/testing-plan.md` get a pointer to this plan when P2 and P3 land; their decisions stand.

## 11. Open questions

| # | Question | Recommendation | Default until decided |
| --- | --- | --- | --- |
| Q1 | May automated telemarketing run on rules that no lawyer has reviewed? | No, unless a named administrator confirms their own lawyer reviewed them | Off |
| Q2 | How is contact to a place without researched rules treated? | Refuse automated contact; hand-dialed calls follow the federal rule and can be overridden | As recommended |
| Q3 | Is a purpose claim (informational, requested callback) enough, or must some need proof? | Requested callbacks need the request as evidence; other claims need a permission and are recorded | As recommended |
| Q4 | How long are decisions kept, and what survives an erasure request? | 5 years; after erasure keep a keyed hash of the number and the rule results | As recommended, to confirm with the lawyer |
| Q5 | When do the new rule families change from record to enforce? | All at once in 07-P2-13, when every state has data or an explicit entry and sites had the import and the report of 07-P1-23. Opt-outs and do-not-call lists enforce from the first path and wait for nothing | As recommended; an administrator can enforce earlier |
| Q6 | Is the building block named Outbound Rules? | Yes: it covers calls and texts and does not sound like Contact Center | `CrestApps.OrchardCore.OutboundRules` |
| Q7 | May tenants write their own rules? | Only stricter ones: narrower hours, lower caps, extra lists | Stricter only |

## 12. Assumptions and what was not verified

- Nothing was built or run. The path table comes from reading code and two text searches; 07-P0-1 replaces it with one made from compiled code, and may find a path this one missed.
- eCFR, the Federal Register, Cornell, CRTC and state sites could not be opened from this environment. All legal values come from search summaries, some of them from law firms and vendors (checked again the same day; the rows for Oregon, Virginia's 10 years and the two 2026 court decisions were added then). Dates that sources disagree on are marked. No case law was read. Whether FCC 26-67 changes anything beyond revocation and the bank exemption was not checked.
- Where Orchard Core's own code sends texts was read from type names in the 4.0.0-preview-19273 packages, not from its source.
- The simulator's speed is unknown; 2 calls per second per worker is a planning figure, not a measurement, and could be wrong by several times in either direction. The number of free CI jobs that may run at once is to confirm against the project's GitHub plan.
- Telnyx's webhook order and `command_id` behavior are as the adapter code assumes them; 07-P5-2 checks them against recordings.
- No public per-number lookup API was found for the United States or Canadian registry; both document downloads and a web search for subscribers. The addresses the two providers call were not verified. Confirm with an account before a site relies on them; if there is none, 07-P1-24 builds a provider that reads downloaded copies.
- SIPp's licence and its use as a separate tool in CI are to confirm.
- The 2 second, 15 second and 3% values already in the dialer match the search results for the federal rule; the lawyer confirms them with the rest.
