---
sidebar_label: Contact Center
sidebar_position: 0
title: Contact Center
description: "Provider-agnostic contact center for Orchard Core: interactions, queues, routing, presence and outbound dialing on Telephony and Omnichannel."
user_manual:
  - user-manual/agent-workspace
  - user-manual/calls
  - user-manual/queues
  - user-manual/live-dashboard
  - user-manual/contact-center-settings
---

| | |
| --- | --- |
| **Feature Name** | Contact Center |
| **Feature ID** | `CrestApps.OrchardCore.ContactCenter` |

The **Contact center** module set turns the CRM into a full contact center that agents and supervisors operate without leaving Orchard Core. It extends the [Omnichannel](../omnichannel/index.md) CRM instead of introducing a second work model, and it sits between the CRM and the [Telephony](../telephony/index.md) soft phone: the CRM owns business work data, the Contact Center owns orchestration, and Telephony owns media execution.

Enable `CrestApps.OrchardCore.ContactCenter` for the interaction lifecycle, durable event log, baseline permissions, settings, and administration menu.

:::tip[Operating the Contact Center day to day]
If you just need to *do* something — sign in to a queue, accept a call, request a break, create a queue, load dialer activities, or monitor and whisper to an agent — go to the task-by-task [User Manual](../user-manual/index.md), where each task has its own how-to and screencast. Agents start with [Agent Workspace](../user-manual/agent-workspace.md), and supervisors with [Live Dashboard](../user-manual/live-dashboard.md).
:::

## Feature and administration model

Each Contact Center capability owns both its runtime services and the administration screens required to configure it. There is no separate Contact Center Administration feature to discover or enable. Enabling **Contact Center Outbound Dialer**, for example, registers the Dialer Profiles manager, controller, display driver, and menu together; **Contact Center Paced Dialing** depends on the base Dialer, so Power and Progressive dialing always have access to the same profile UI.

| Capability feature | Included administration screens |
| --- | --- |
| `CrestApps.OrchardCore.ContactCenter` | The **Voice media** library and the administration menu. **Settings** → **Contact center** appears with its first tab, from the features below |
| `CrestApps.OrchardCore.ContactCenter.Agents` | The **Agent states** reason-code screens |
| `CrestApps.OrchardCore.ContactCenter.AgentEntitlements` | The **Agent entitlements** screen |
| `CrestApps.OrchardCore.ContactCenter.BusinessHours` | None of its own: business hours are edited under **Content** → **Business hours** (the Business Hours module it depends on) |
| `CrestApps.OrchardCore.ContactCenter.Queues` | Queue, queue group, and skill screens |
| `CrestApps.OrchardCore.ContactCenter.Dialer` | Outbound dialer profile screens |
| `CrestApps.OrchardCore.ContactCenter.AITools` | No screen of its own: read-only tools in the AI tool picker and the **Contact center manager** profile template. See [AI Tools](ai-tools.md) |
| `CrestApps.OrchardCore.ContactCenter.Voice`, enabled with Inbound Voice, the Outbound Dialer, Voice Media, Call Recording or Supervision | The **External transfer destinations** settings tab |
| `CrestApps.OrchardCore.ContactCenter.Recording` | The **Recording governance** settings tab |
| `CrestApps.OrchardCore.ContactCenter.InboundVoice` | Inbound entry-point screens |

:::note
Enable the outcome you need and let Orchard resolve its dependencies. For paced outbound calling, enable `CrestApps.OrchardCore.ContactCenter.Dialer.Paced` plus a supported voice-provider adapter; the base Dialer (including mandatory compliance screening), queues, routing, voice services, and Dialer Profiles UI are enabled transitively.
:::

:::note
Contact Center depends on the headless **Omnichannel Activities** feature (`CrestApps.OrchardCore.Omnichannel.Activities`), not the full **Omnichannel Management** CRM. That gives it the contact/subject model, the activity and channel-endpoint services, and the message store it needs — without forcing the campaign, subject-flow, disposition, and load-activities admin. If you want the CRM experience (campaign catalog, subject flows, CRM reports), enable **Omnichannel Management** (`CrestApps.OrchardCore.Omnichannel.Managements`) explicitly.
:::

The commercial release is not yet approved. See [Production support](production-support.md) for the finite candidate GA profiles, initial capacity tier, and explicitly unsupported combinations.

The CRM **Activity** is the unit of contact work. Activities can be created before an owner exists, then later reserved and assigned by a dialer, queue, or agent workflow. An **Interaction** is communication history for a single attempt on that activity - for example a busy call attempt, a no-answer attempt, or a connected call - and it never owns workflow or disposition.

## Layer boundaries

```text
Omnichannel CRM        Contacts, activities, campaigns, subjects, dispositions, subject actions
        │              contact work item, business context, disposition, workflow
        ▼
Contact Center         Activity queues/reservations, routing, presence, dialer, wrap-up, interactions, metrics
        │              call-control intents, assignment changes, normalized call/session events
        ▼
Telephony              Soft phone, provider resolver, provider call execution and call state
        │
        ▼
Telephony providers    Dial, answer, transfer, hold, resume, conference, hangup, provider webhooks
```

- **CRM (Omnichannel)** answers *who the customer is, which Activity is the work item, which Subject defines workflow, and which Disposition was selected*.
- **Contact center** answers *which activity happens next, which queue owns it, which agent should reserve it, when a dial occurs, what communication history exists for the activity, and what real-time event the UI should see*.
- **Telephony** answers *how the configured provider executes a call action and what the provider's current call state is*.

The Contact Center never handles telephony media and never directly bypasses the CRM disposition path. It orchestrates behavior, records communication history, and projects operational state.

## CRM activity extensions

Contact Center extends `OmnichannelActivity` with metadata needed by queues and dialers:

- Nullable ownership so preview, power, progressive, and predictive dialing can create activities before an agent is selected.
- Activity kind and extensible source metadata so the same Activity model can represent calls, SMS, email, meetings, tasks, callbacks, inbound work, workflow-created work, API-created work, and dialer inventory.
- Assignment and reservation metadata so multiple dialer or routing instances do not claim the same record concurrently.
- Load Activities can load either user-assigned manual work or unassigned dialer work. The creation dialog selects a source first, and a dialer activity load picks both a campaign and a dialer profile, so the loaded activities take their campaign from the load and their dialing mode from the profile.

Dispositions are applied to Activities, not Interactions. Agent, provider, AI, workflow, and system outcomes converge through the activity disposition service before Subject Actions or workflow automation runs.

## Capabilities

The Contact Center is delivered as a set of feature-gated modules so tenants enable only the capabilities they need, similar to how commercial platforms separate licensed capabilities:

- **Interaction management** - communication history for activity attempts.
- **Queues** - inbound, outbound, callback, and dynamic activity queues with priority, SLA, and overflow.
- **Routing** - skills-based, priority, sticky-agent, round robin, longest-idle, and business-hours routing with auditable routing decisions.
- **Agents and presence** - agent profiles, real-time presence and reason codes, skills, capacity, and queue membership.
- **Voice** - a voice channel adapter over the Telephony module that maps provider calls to interactions.
- **Dialer** - outbound preview, power, and progressive dialing driven by CRM activities, plus compliance-screened manual dialing from the soft phone.
- **Wrap-up** - disposition-based after-call work, required activity dispositions, CRM activity completion, agent presence release, and post-communication automation.
- **Supervision** - live queue and agent monitoring with audited supervisor call-control intents.
- **Analytics** - queue, agent, and campaign metrics and historical reporting.

Inbound entry points, call recording orchestration, outbound compliance gates, the Orchard Core Workflows bridge (available automatically when `OrchardCore.Workflows` is enabled alongside Contact Center), live dashboards, and AI-assist extension points are now present. Entry points also carry multi-level phone menus (IVR) that route callers to a queue, an agent, voicemail or an approved external number. Provider-side recording storage, quality scorecards, abandonment caps, and predictive dialing remain advanced roadmap items.

## Interaction Center admin menu concepts

Contact Center administration is intentionally split into focused menu entries under **Interaction center**. Each entry owns one concept so a new tenant can configure routing in a predictable order instead of mixing CRM, routing, and telephony settings on one screen.

| Menu entry | What it controls | Example |
| --- | --- | --- |
| **Agent states** | The not-ready reason codes agents can choose when they are unavailable. The selected reason changes presence and leaves an audit trail. | `Lunch` sets the agent to `Break`; `Coaching` sets the agent to `Meeting`. |
| **Agent entitlements** | Provided by the optional Agent Entitlements feature: which queues and campaigns each agent may sign in to, and their administrator-assigned skills. An agent's capacity (`MaxConcurrentInteractions`, a single number) is set only through the `ContactCenterAgentEntitlement` recipe step. | Maria may sign in to the Billing queue and has the `Spanish` skill. |
| **Business hours** | Business Hours schedules (**Content** → **Business hours**) with a time zone, weekly hours and holidays. While the schedule is closed, a queue either holds its waiting work or overflows it, and an entry point applies its closed-hours handling. | The Support calendar is open Monday-Friday 08:00-17:00 America/New_York and closed on holidays. |
| **Campaigns** | Omnichannel CRM grouping and reporting records. Campaigns describe the business initiative; they do not decide routing or media execution. | `July renewal outreach` groups all outbound renewal activities and reports outcomes. |
| **Channel endpoints** | Omnichannel sender/receiver addresses such as SMS numbers, phone numbers, or email addresses. Contact Center references them but Telephony/provider modules still execute media. | `+1 800 555 0100` is the public support number used by an inbound entry point. |
| **Inbound entry points** | Inbound front doors for voice work. They map dialed numbers to queues, apply business-hours behavior, set priority, and define closed-hours handling. | Calls to the support DID route to Tier 1 during business hours and overflow to voicemail after hours. |
| **Queues** | Waiting rooms for activities. A queue owns priority, SLA threshold, reservation timeout, routing strategy, required skills, business-hours behavior, and overflow. | `Billing Voice` requires the Billing skill, uses longest-idle routing, and overflows to General Support after 10 minutes. |
| **Skills** | Routeable capabilities assigned by supervisors/administrators. Queues can require skills, and routing filters out agents who do not have them. | A Spanish-language queue requires both `Spanish` and `Billing`. |
| **Dialer profiles** | Reusable outbound dialing settings: dialing mode, pacing, voice provider, retry, and compliance rules. A profile does not select a queue or campaign; the campaign is chosen when activities are loaded, and for outbound work the campaign itself is the routing queue. | A power dialer profile dials renewal activities for the agents signed in to the campaign, within the allowed calling window. |
| **My workspace** | The agent desktop where agents receive offers, accept or decline work, see active customer context, and complete the activity with a disposition. | An agent accepts an inbound support offer, handles the call, selects `Resolved`, and completes the activity. |
| **Live dashboard** | Supervisor wallboard for queue depth, SLA health, and live agent presence. | A supervisor sees Billing Voice breaching SLA and asks another skilled agent to sign in. |
| **Voice media** | The library of uploaded audio used for hold music and phone-menu prompts. | The `Main menu` prompt plays when callers reach the support line. |
| **Shared voicemail** | Voicemail left on queue lines. Users see the messages for the queues on their own agent entitlement (users with `ManageContactCenter` see all), play them, call the caller back, or return a message to the queue. | A billing agent calls back a caller who left a message after hours. |
| **My voicemail greeting** | Each agent records or uploads the greeting callers hear before leaving them a voicemail; without one, the default greeting plays. | An agent records a greeting that names them. |

The practical setup sequence is: create channel endpoints and campaigns in Omnichannel, configure subject flows and dispositions, define skills and business hours, create queues, map inbound entry points or dialer profiles, assign agents, then use My workspace and Live dashboard for daily operations.

## Real-time experience

The Contact Center publishes its own real-time event stream over SignalR for agent desktops, supervisor dashboards, and queue monitors. It does not reuse the Telephony soft-phone hub for routing, queue, or supervisor data; voice call state continues to flow through Telephony and is projected into the interaction.

The **Contact Center Real-Time** feature (`CrestApps.OrchardCore.ContactCenter.RealTime`, depends on **Work Distribution** and the Orchard Core **SignalR** framework feature (`OrchardCore.SignalR`)) is enabled by dependency only: it is not a feature you toggle directly but is switched on automatically whenever the **Agent Desktop** or **Supervision & Live Dashboard** capability is enabled. It adds:

- **`ContactCenterHub`** - a SignalR hub mapped through the Orchard Core SignalR framework's `SignalRHubRoutes` helper. Agents connect with the `ContactCenterSignIntoQueues` permission and join their own user group plus a group per signed-in queue; supervisors connect with the new `MonitorContactCenter` permission and join the supervisor group. Every user, queue, and supervisor destination is qualified by the immutable Orchard shell name before it reaches the SignalR backplane, preventing equal user or queue identifiers in different tenants from receiving each other's events. Supervisors can also call `WatchQueue`/`UnwatchQueue` to subscribe to a single queue's group for a wallboard.
- **Live agent sessions** - a volatile `AgentSession` aggregate, separate from the administrator-owned `AgentProfile`, that tracks an agent's open SignalR connections and last heartbeat. Splitting live state from configuration means a closed browser no longer leaves an agent `Available`.
- **Heartbeat and stale-session cleanup** - the client sends a `Heartbeat` every 30 seconds. A per-minute background task sets any agent whose heartbeat is older than 90 seconds to **Offline**, takes back their soft phone credentials and deletes the session. It keeps their queues and campaigns, so they go on where they were once they are available again. A brief disconnect (for example a page refresh) is tolerated by the grace window. An agent whose sign-in ended because it sat idle or lasted too long ([session policy](../modules/users.md#session-policy)) is set to **Offline** as soon as a page of theirs asks about the session, unless they are connected on another device, and keeps their queues and campaigns too. Signing out by hand, a changed password or being signed out everywhere signs the agent out of their queues and campaigns at once.
- **Reconnect snapshots** - the hub's `GetSnapshot` method returns an `AgentDesktopSnapshot` combining the durable profile (presence, reason, queue/campaign membership, active reservation) with live session state, so a reconnecting desktop restores itself without replaying the event history.
- **Event projection** - `ContactCenterRealTimeEventHandler` listens to the durable domain event log and broadcasts presence changes (`PresenceChanged`), work offers (`OfferReceived`/`OfferRevoked`), and queue depth (`QueueStatsChanged`) to the affected agent, queue watchers, and supervisors. Only the affected agent's copy of an offer event tells a screen to open the record: `OfferReceived` carries `autoOpenActivity`, and `OfferRevoked` carries `activityItemId`, for that agent alone. Queue watchers and supervisors receive the same events without them, and a client opens a record only for an event whose `userId` is its own user. The projection is read-only with respect to domain state.

A small client helper (`contact-center-realtime` script resource, depending on the `signalr` resource) wraps the SignalR client to connect, send heartbeats, fetch the reconnect snapshot, and dispatch the strongly-typed callbacks:

```html
<script asp-name="contact-center-realtime" at="Foot"></script>
<script at="Foot" depends-on="contact-center-realtime">
    const client = window.contactCenterRealTime.connect({
        hubUrl: '@Html.SignalRHubUrl<ContactCenterHub>()',
        onSnapshot: (snapshot) => { /* restore desktop state */ },
        onPresenceChanged: (n) => { /* n.userId, n.status, n.reason */ },
        onOfferReceived: (n) => { /* show the offer until n.expiresUtc */ },
        onOfferRevoked: (n) => { /* dismiss the offer (n.reason) */ },
        onQueueStatsChanged: (n) => { /* update wallboard (n.queueId, n.waitingCount) */ }
    });
</script>
```

The [agent desktop and supervisor dashboard](agent-desktop.md) build directly on this layer.

For a technical deep dive into the live voice paths, see [Inbound and Outbound Voice Routing Architecture](voice-routing.md). For which document owns assignment, reservation, and attempt state — and which one a routing decision must read — see [Routing Work State and the CRM Activity](routing-work-state.md). For how a live call describes who is actually on it — legs, bridges, consults, and supervisor engagements — see [Live Call Topology](live-call-topology.md).

## Domain events and reliable dispatch

Everything the Contact Center does is recorded as an immutable `InteractionEvent` in a durable, ordered event log, and published through `IContactCenterEventPublisher`. Handlers (`IContactCenterEventHandler`) react to those events — for example the real-time projection that broadcasts presence, offers, and queue depth — without being coupled to the component that raised the event.

Dispatch is **at-least-once**. The publisher records the event and schedules `IContactCenterOutbox` dispatch after the current Orchard shell transaction commits; callers outside a shell transaction dispatch immediately. A single `IContactCenterScopeExecutor` owns after-commit scheduling and child-scope creation, while typed operation contexts expose only the dependencies required by event dispatch, real-time projection, queued-work recovery, hub operations, and inbound routing lock release. This prevents handlers and hubs from locating services through `IServiceProvider` or directly coupling themselves to Orchard's ambient `ShellScope`.

Handlers whose work is a push to someone's screen (the agent bar and workspace, the soft phone) implement `IContactCenterRealTimeEventHandler`. As soon as a change commits, they run for every event that change published, in order, before any other handler runs for any of them; each event's full dispatch then skips the ones that already completed. An agent connected to a call therefore sees its record straight away, rather than after the dialer pacing, workflow, metrics and other handlers of every event raised with it. A real-time handler that fails there runs again with the event's other handlers, so it must be cheap and naturally idempotent.

The outbox runs every handler for low latency. If a handler throws, it persists a durable `ContactCenterOutboxMessage` instead of silently dropping the event, and the per-minute `OutboxDispatchBackgroundTask` retries it with exponential back-off (30s, 60s, 120s, … capped at 30 minutes). After ten failed attempts the message is **dead-lettered** for inspection rather than retried forever. A retry re-runs the handlers that have not yet completed for the event, so every handler must declare and honor a machine-readable replay-safety contract.

Each handler is checkpointed by an explicit stable **`HandlerId`** (for example `ContactCenter/RealTimeProjection/v1`) rather than its CLR type name and registration index, so a rolling deployment, a handler rename, an assembly version bump, or a change in registration order never re-runs a handler that already completed for a pending message. The outbox refuses to construct if any handler exposes a null, blank, or duplicate `HandlerId`, so a duplicate id can never let one handler's checkpoint skip a different, still-failed handler. Checkpoints written by earlier builds (which stored `{AssemblyQualifiedName}:{index}`) are transparently recognized and repaired to the stable id on the next dispatch. Idempotency-key uniqueness for the interaction event log is database-enforced through a portable, non-null claim column, so even a racing concurrent publish of the same provider event cannot persist a duplicate.

Each due message runs in its own fresh Orchard child scope, and each event handler runs in a nested isolated child scope. A handler exception therefore rolls back its effect and replay marker together without canceling the message session, while a poison message or concurrency loss leaves that message pending and does not block later due work.

Every `IContactCenterEventHandler` declares `ContactCenterHandlerReplaySafety`, and every `IProviderWebhookInboxHandler` declares the same contract as `WebhookHandlerReplaySafety` (the inbox is the [Webhooks](../modules/webhooks.md#provider-webhook-inbox) building block). `NaturallyIdempotent` handlers converge when repeated, `DeduplicatedByEventId` handlers reserve a durable `(HandlerId, EventId)` marker in the same transaction as their effect, and `GuardedByDurableStore` handlers rely on a downstream unique constraint or compare-and-set invariant. Registration rejects `Unspecified`. The metrics projection and Workflows bridge use durable event-id deduplication so replay cannot double-count a metric or start a duplicate workflow; daily metric rows also use optimistic concurrency and portable date/event uniqueness so concurrent distinct events cannot lose increments.

Because the event log is the source of truth and dispatch is durable, transient failures in a downstream projection (a momentary SignalR, index, or external-service hiccup) no longer lose work — the event is redelivered until it succeeds or is dead-lettered.

Because the daily event-metrics projection derives entirely from the durable event log, it is also **rebuildable and auditable**. A durable projection checkpoint records the replay cursor, projection logic version, and last rebuild time per projection. `IContactCenterMetricsProjectionMaintenanceService.RebuildAsync` recomputes every per-day, per-event-type count from the event log and reconciles the stored metrics — creating missing rows, correcting wrong counts, and deleting orphaned rows — then advances the checkpoint, while `DetectDriftAsync` runs the same recomputation read-only and reports any discrepancy without changing state. Rebuild is deterministic: it counts events by their recorded occurrence date and skips events that carry no type or no occurrence time, because the live recording path substitutes the wall clock for a missing timestamp and that substitution cannot be reproduced during a replay.

## Agent soft-phone work controls

Agents receive Contact Center work inside CRM-integrated surfaces while the Telephony soft phone stays the home for availability and call-adjacent actions. When Contact Center is enabled, it adds a **Work** tab to the floating soft phone where agents sign in to allowed queues and outbound campaigns and sign out. Presence lives in a dropdown button on the soft-phone header so agents can change availability without switching tabs. It supports available, request break, away, meeting, training, do not disturb, after-hours unavailable, and offline states. This avoids a separate sign-in navigation page and keeps availability changes next to call handling.

Break requests are approved by the routing system, not by another user. If nothing is currently being routed to the agent, **Request break** is granted immediately as `Break`. If a reservation or route is already in progress, the request stays pending, the in-flight assignment continues, and `Break` is granted automatically when that work is released. Agents in request-break or break states are ineligible for new routing decisions.

The [Agent Workspace](agent-desktop.md) is the full-screen desktop where agents spend the shift: it handles activity offers, accept/reject actions, active CRM activity context, interaction history, and completion handoff to the shared Omnichannel activity completion page. When an agent accepts a ringing offer, the workspace (and the soft-phone incoming modal) drive a single server-side command that accepts the reservation and connects the media before the agent's device answers, so the same live call is never answered while it is being re-offered to another agent.

Managers configure queue membership, campaign assignment, dialer mode, priority, capacity, and compliance rules. Inbound queues, callback queues, preview dial queues, power/progressive campaigns, and future channels all offer Activities through the same real-time agent-offer model.

The current soft-phone **Work** tab lets agents choose queues and campaigns. Campaigns come from the Omnichannel Management **Interaction center** → **Management** campaign catalog. Routing skills come from **Interaction center** → **Management** → **Skills**, but they are assigned by administrators/supervisors rather than self-selected by agents. Skill, queue, and dialer profile admin screens use display drivers and extensible summary/editor shapes so providers and future desktop panels can extend the model without replacing the base UI.

## Voice provider integration

The Telephony module continues to own soft-phone call control and media execution. Contact Center adds optional voice-provider abstractions for PBX providers that can participate in contact-center orchestration beyond basic call control:

- Dial on behalf of a dialer.
- Assign an existing provider call to an agent after Contact Center chooses the assignment.
- Place or move provider calls in provider-side queues after Contact Center chooses the queue.
- Publish queue events and synchronize PBX presence when supported.

Contact Center remains the brain: the **Voice Contact Center Call Router** selects or receives the Activity, queue, agent, campaign, dialer mode, and compliance gates, then sends provider-neutral voice intents to the provider adapter.

Providers register `IContactCenterVoiceProvider` implementations and are resolved through `IContactCenterVoiceProviderResolver`. The router uses those providers for outbound dialing and keeps provider-side queue placement and call assignment behind the same voice boundary.

### Call delivery models

Every voice provider declares a **delivery model** so the orchestration layer knows whether it must bridge media to the agent itself:

- `AgentDeviceNative` - the provider rings the agent's own registered device or soft-phone client (for example WebRTC). The live call already reaches the agent, so the Contact Center reserves, offers, and tracks the work, and the agent answers the media on their device.
- `ServerSideAcd` - the provider parks or queues the live call server-side. The Contact Center explicitly asks the provider to connect (bridge) the call to the selected agent through `ConnectToAgentAsync` once the offer is accepted (inbound) or the dialed call is answered (outbound).

Providers advertise `ContactCenterVoiceProviderCapabilities.AgentConnect` when they can bridge calls. The agent desktop and supervisor UI hide or disable actions the active provider cannot perform, the same way the Telephony soft phone gates controls on `TelephonyCapabilities`.

### Unified call commands

Accepting or declining an offered call is a single, authoritative server-side command rather than several uncoordinated client actions. `IContactCenterCallCommandService` accepts the reservation, connects the media to the agent (for `ServerSideAcd` providers), and advances the interaction and call session together, so the orchestration state and the provider media state can never diverge. The result tells the soft phone whether the agent's device still has to answer the media (`RequiresDeviceAnswer` is `true` only for `AgentDeviceNative` providers). Declining rejects the reservation, returns the work to its queue, and re-offers it to the next available agent.

### Call sessions and normalized provider events

A **call session** (`CallSession`) is the Contact Center's business-oriented projection of a voice call. It maps a provider call to an interaction, agent, and queue and tracks the normalized call lifecycle (`Planned`, `Dialing`, `Ringing`, `Connected`, `OnHold`, `Ending`, `Ended`, `Failed`, `NoAnswer`, `Rejected`, `Canceled`, `Transferred`) plus talk and hold durations, without owning media execution.

Providers and PBX webhooks feed call-state changes in as normalized `ProviderVoiceEvent` instances through `IProviderVoiceEventService`. The service matches the event to the interaction and call session by provider call identifier, advances their state and timestamps, bridges the agent for answered outbound calls on `ServerSideAcd` providers, and publishes the corresponding Contact Center domain events. Each canonical provider-call stream is serialized with Orchard's tenant-scoped distributed lock, and the domain/session/outbox transaction commits before the lock is released. Multiple application nodes may therefore receive the same Asterisk stream payload or provider webhook delivery without applying it concurrently. Each event's idempotency key is scoped by its canonical provider (`{provider}|{deliveryId}`) before the duplicate check and publication, so the serialized retry observes the first commit and exits without republishing.

Before any interaction, call, or event key is built, the service resolves the event's provider name to a single **canonical identity** through `IProviderIdentityResolver`. Provider modules contribute their canonical name and aliases through the implementation-free `IProviderIdentityProvider` contract — for example the Asterisk adapter maps its configuration-backed `Default Asterisk` runtime name to the canonical `Asterisk` — so an alias delivery resolves to the same stored call session instead of mutating the stored provider identity, and Contact Center never references provider implementation assemblies to do it.

A `ProviderVoiceEvent` may carry an optional monotonic `SequenceNumber`. When a provider supplies it, the call session persists it as a `HighWaterSequence`, rejects any delivery at or below the high-water mark, and rejects later unsequenced deliveries because they cannot safely advance the established ordering domain. Providers that only supply timestamps or idempotency keys are still monotonic: ingestion rejects older timestamps and any lifecycle-rank regression regardless of receipt time, so a delayed or timestampless `Ringing` event cannot reopen a `Connected`, `OnHold`, `Ending`, or terminal call. `Connected` and `OnHold` share one lifecycle rank so legitimate hold/resume transitions remain available. Call session writes also retain optimistic concurrency and one call session per **canonical provider-call identity** is database-enforced through a portable, non-null claim column. A canonicalizing upgrade migration resolves legacy provider aliases, preflights and repairs legacy rows, and fails with actionable guidance on irreconcilable duplicates rather than deleting call history.

Provider webhook inbox deliveries are likewise keyed by canonical provider name, and one inbox message per canonical provider delivery is database-enforced. A canonicalizing upgrade migration rewrites legacy alias-stored deliveries to their canonical provider before the unique index is created, and the inbox index provider canonicalizes `ProviderName` on reindex so legacy documents cannot recreate alias index values.

### Recording governance

> **Feature ID** `CrestApps.OrchardCore.ContactCenter.Recording`

Recording orchestration is governed by a tenant-scoped policy that is enforced server-side **before** any provider media capture. The **Recording governance** section on the Contact Center settings screen configures whether recording is enabled for the tenant, the consent model (all parties must consent, or single-party consent is sufficient), whether explicit consent must be captured on the interaction before recording may start, the retention window in days, and whether captured recordings begin under legal hold. Its **Agent secure pause** part sets whether agents may pause recording (**Allow agents to pause recording**), the **Maximum secure-pause window** in seconds before the platform resumes a forgotten pause (zero keeps the pause until it is resumed), and whether an agent must give a reason to pause (**Require a reason to pause**).

On every start or resume, the recording service evaluates `IRecordingGovernancePolicy` before invoking the provider. Recording **fails closed** — the provider is never called — when recording is disabled for the tenant, or when the all-parties consent model requires explicit consent that has not yet been captured on the interaction; a `RecordingDenied` domain event is published carrying the machine-readable deny reason. Pause and stop are never gated, so a tenant can always halt an in-progress capture.

When recording is permitted, the interaction is stamped once at capture time with the resolved retention deadline (`RecordingRetainUntilUtc`, computed from the retention window through the injected clock, or left indefinite when the window is zero) and, when configured, its legal-hold flag is raised. The retention deadline is established a single time so a later resume never extends it, and legal hold is only ever raised — never silently cleared — by resuming a recording. This governance layer is additive to, and independent of, the provider capability and support gates, which remain the hard gate on whether recording can execute at all.

#### Recording disclosure and consent

The **Recording disclosure** settings give callers one tenant-wide notice that the call is recorded. `IRecordingDisclosureProvider` (in `CrestApps.OrchardCore.ContactCenter.Abstractions`) returns the text for a `RecordingDisclosureCallType`, or `null` when none is given on that type of call. It is registered only while this feature is enabled, so consumers resolve it as an optional dependency.

- **Inbound.** Inbound routing marks the entry point's announcement as including the disclosure (`EntryPointAnnouncement.IncludesDisclosure`). It does this even when the entry point has no welcome message, for a caller who goes on to the menu, an agent or a queue. `IvrCallRouter` speaks the disclosure and the message as one announcement. When the provider reports that the speech ended, it records the disclosure before the caller is routed on.
- **Automated voice agents.** The turn-based loop puts the disclosure at the start of its opening line. A realtime session gets it as `RealtimeVoiceConversationContext.RecordingDisclosure` and is instructed to say it word for word first.
- **Agents.** On a live voice interaction with no `RecordingDisclosedUtc`, the agent workspace state carries the disclosure text. The agent confirms it through `POST Admin/contact-center/workspace/recording/disclosed`, which accepts only the agent's own active interaction.

`IRecordingDisclosureService.RecordDisclosedAsync` stamps `Interaction.RecordingDisclosedUtc` and sets `RecordingConsentCapturedUtc` if it is not already set. It publishes a `RecordingDisclosed` event carrying the method (`announcement` or `agent`) and the words used. If the tenant records every call but requires consent under the all-parties model, it also starts the recording that was refused when the call connected.

#### Access audit and right to erasure

Because the Contact Center orchestration layer never stores recording media — the interaction holds only an opaque recording reference and the retrieval metadata needed to fetch the media from the owning media store — post-capture governance is handled by `IRecordingAccessGovernanceService`. Every recording retrieval is audited: `RecordAccessAsync` publishes a `RecordingAccessed` domain event capturing who accessed the recording, the stated purpose, and the reference that was accessed. Access is not audited when the interaction has no captured recording.

Right-to-erasure requests are served by `EraseAsync`. A recording under **legal hold** is exempt from erasure until the hold is released, so an erasure request against a held recording is denied with the `legalHold` reason and a `RecordingErasureDenied` event, leaving the reference intact. Otherwise the orchestration layer clears the opaque recording reference and its retrieval metadata, stamps the erasure instant (`RecordingErasedUtc`), and publishes a `RecordingErased` event that carries the original reference so the owning media store can delete the underlying media. Deletion of the media bytes is delegated to that store — the Contact Center layer never touches the media itself.

#### Encrypted media store and secure ingest

The media the orchestration layer references is owned entirely by the media-execution layer, never by Contact Center. That ownership is expressed through the provider-neutral `IRecordingMediaStore` abstraction in Telephony, which stores a completed recording — or the master copy of a voice media clip — under an opaque, deterministic storage key and later opens it for reading or deletes it by that same key. The default `LocalEncryptedRecordingMediaStore` persists every recording to a tenant-scoped application-data folder and encrypts it at rest with the ASP.NET Core data protection provider, so the bytes on disk are always ciphertext and the plaintext recording only ever exists in memory while it is being ingested or read back. The abstraction is pluggable, so a deployment can substitute a cloud-backed store without changing any ingest caller.

For the Asterisk provider, the recording bytes are not captured inline when a recording stops. Instead, stopping a recording enqueues a durable, per-tenant **ingest job** keyed by the deterministic recording name; enqueueing is idempotent, so a given recording is only ever queued once. A background task drains due jobs once a minute: it downloads the stored file from Asterisk through the ARI stored-file endpoint and hands the bytes to the media store for encrypted persistence, then best-effort deletes the unencrypted source file from Asterisk so plaintext media does not linger on the telephony host. Because a freshly stopped recording may not be flushed to disk yet, a download that returns nothing — or a transient ARI or store failure — is retried with exponential back-off; a recording that never becomes ingestible is dead-lettered after the attempt budget is exhausted, so it is neither retried forever nor silently lost. This is the **failed-upload recovery** guarantee behind recording governance: once a recording stops, its secure ingestion survives process restarts and transient outages.

For the Asterisk provider, a recording captures the **mixed audio of the conversation bridge as a single mono WAV file** — every party in that bridge is summed into one channel. It is **not** a dual-channel (stereo) recording that separates the caller onto one track and the agent onto another. Supervisor **monitor** and **whisper** legs run on a separate supervisor bridge and are therefore **not** captured in the recording (a whispering supervisor's coaching audio never appears in the recording); a supervisor **barge**, which joins the conversation bridge, **is** captured. Tooling that expects per-party channel separation — for example, speech analytics or QA scoring that attributes talk-time to a specific speaker by channel — must account for this: speaker separation, when needed, has to be derived by diarization rather than by reading a dedicated channel. The recording format is WAV.

## Inbound voice

> **Feature ID** `CrestApps.OrchardCore.ContactCenter.Voice` (enabled by dependency only)

The **Contact Center Voice** feature adds the server-side Voice Contact Center Call Router for inbound and outbound voice work. It depends on the Work Distribution feature and provider-agnostic [Telephony](../telephony/index.md), so provider routing and webhook processing can run without the Telephony soft-phone UI. You do not enable it directly: it is turned on automatically as a dependency whenever you enable a voice-facing capability such as Inbound Voice, the Dialer, Recording, or Supervision. Contact Center Voice in turn pulls in **Contact Center Real-Time**, and each provider's contact center voice adapter activates on its own once that provider module and Contact Center Voice are both enabled.

The Contact Center soft-phone projection and the CRM-integrated Agent Workspace are integration glue rather than selectable features: the projection activates whenever Contact Center Voice, Contact Center Real-Time, and `CrestApps.OrchardCore.Telephony.SoftPhone` are all enabled, and the workspace additionally requires Contact Center Agents. The glue owns the Contact Center soft-phone display driver, resources, and agent endpoints, so agents receive Contact Center call-state projections in the Telephony soft phone.

When a normalized inbound call arrives, the feature:

1. Resolves the dialed number to an Omnichannel **channel endpoint**, then resolves the configured **subject flow** for that endpoint to obtain the subject content type and campaign.
2. Looks up the **contact** by the caller's phone number, matched in E.164 form against every phone number on the contact, whatever type each is saved as (see [Matching a number to a contact](../omnichannel/management.md#matching-a-number-to-a-contact)).
3. Creates an `OmnichannelActivity` (`Kind = Call`, `Source = Inbound`) with its **Subject** content item, and an `Interaction` (`Voice`, `Inbound`) linked to that activity.
4. Enqueues the activity into the inbound **queue** and reserves the available agent, signed in to that queue, whom the queue's routing strategy picks (longest idle by default).
5. Offers the ringing call to that agent through `IIncomingCallDispatcher`, which raises the soft-phone modal.

When the agent accepts the offer, the [unified call command](#unified-call-commands) accepts the reservation, connects the media to the agent for `ServerSideAcd` providers, and creates the [call session](#call-sessions-and-normalized-provider-events) and marks the interaction connected in one server-side step.

### Routing the dialed number to a queue

A dialed number is routed by the call entry point that picks its omnichannel address (`ContactCenterEntryPoint.AddressIds`, feature **Contact Center Inbound Entry Points**). Entry points that still list typed numbers (`DialedNumbers`, from older recipes) match them in E.164 form. When no entry point answers the number, a tenant without inbound entry points can still map it on the queue (`InboundChannelEndpointId`); otherwise, when exactly one enabled queue has no number mapped, that queue is used as the default inbound queue, so a single-queue tenant works without extra configuration.

### Matched customers in the modal

The feature contributes an `IIncomingCallContextProvider` to the Telephony modal. For a ringing inbound call offered to an agent, it lists the customers matched by the caller's number - each card links to the contact content item and offers an **Answer and open** shortcut - and wires the accept and decline offer-lifecycle actions back to the reservation. The agent's signed-in inbound queue scopes the context shown. See [Incoming calls](../telephony/index.md#incoming-calls) for the modal contract.

### Ingress

A provider or PBX integration posts a normalized `InboundVoiceEvent` to the authenticated ingress endpoint:

```text
POST /api/contact-center/voice/inbound
```

The endpoint requires the `Manage interactions` permission. Provider-specific webhooks that validate their own provider signature can instead call `IVoiceContactCenterCallRouter` directly, the same way the Omnichannel SMS webhook handles inbound messages.

For local burst testing, the repository includes the **Asterisk Web** startup sample at `src\Startup\CrestApps.OrchardCore.Asterisk.Web`. It signs in to Orchard, originates one or more Asterisk channels into the configured Stasis application, then forwards the normalized inbound voice events after Asterisk confirms the channels entered Stasis. That lets you exercise queueing, routing, and agent offers with a provider call id that comes from the real Asterisk channel the dashboard is already showing. The sample splits the experience into an **Asterisk Dashboard** page for live ARI telemetry and an **Inbound Simulator** page for burst generation. In that simulator, **To address** is the dialed service address that Contact Center uses to resolve the inbound entry point or queue mapping, while **Caller number seed** only generates distinct caller identities for the burst.

### Shared disposition for inbound and outbound

Both inbound and outbound work is an `OmnichannelActivity` with a Subject, and both are dispositioned through the single, source-neutral `IActivityDispositionService`. Completing an activity records the disposition and completion metadata and then runs the configured Subject Actions, so inbound and outbound calls are wrapped up through the same subject workflow.

## Subject Flow is the single decision controller

The decision of "what happens when this work completes" is owned by the **Subject Flow**, and it is the same for CRM, inbound, and outbound work — there is no separate wrap-up concept:

- The **Subject** (any content type that attaches `OmnichannelSubjectPart`) and its **Subject Flow settings** define what the work is (channel, endpoint, interaction type, campaign, AI configuration).
- The **Manage flow** screen defines disposition-driven **Subject Actions** (`(Subject, Disposition) → Finish / Try again / New activity` plus communication-preference updates). This is the decision logic.
- A **Disposition** is the outcome that selects which Subject Action branch runs.
- **`IActivityDispositionService.ApplyAsync`** is the one completion path. It applies the disposition, marks the activity `Completed`, and runs the Subject Flow. The disposition can be applied by an agent, AI, or the system — the path is identical, so inbound and outbound complete the same way.

### Require a disposition

A Subject Flow can mark a subject as **requiring a disposition**. When set, an activity using that subject cannot be completed until a disposition is selected — enforced centrally in `IActivityDispositionService` so the rule holds for every completion path (CRM screen, agent desktop, dialer, or automation) for both inbound and outbound work. This replaces the need for a separate wrap-up entity: "must disposition" is a property of the subject's decision flow, and after-call agent timing/capacity release is handled by the agent desktop and agent presence (see the agent desktop phase).

## Reports and analytics

Contact center **reports and analytics** contribute to the reusable [Reports](../modules/reports.md) framework, so they appear under the top-level admin **Reports** menu, grouped by category (such as Operations, Queue and routing, Agent performance, Workforce and payroll, and Compliance and audit), alongside CRM and other reports. They are not a separate feature: the reports activate automatically whenever both Contact Center Work Distribution (`CrestApps.OrchardCore.ContactCenter.Queues`) and the Reports framework (`CrestApps.OrchardCore.Reports`) are enabled. Every report shares the standard from/to date-range filter and exports to CSV, and to Excel (.xlsx) when the **Reports (OpenXml)** feature is enabled.

The combined Contact Center and Omnichannel Management catalog contributes runnable executive, interaction, queue, agent, transfer, recording, campaign, subject, and CRM activity reports. See the [Enterprise report catalog](report-catalog.md) for the full list of reports plus the exact formulas, columns, filters, grouping, sorting, drill paths, permissions, export behavior, validation rules, and known data limitations.

- **Call insights** - inbound/outbound volume, answered, abandoned, and failed counts; average handle time and speed of answer; breakdowns by channel and status; and a daily volume trend.
- **Agent productivity** - per-agent handled volume (inbound/outbound), talk time, average handle time, and completed activities.
- **Queue usage** - per-queue handled volume, answered, abandoned, average handle time and speed of answer, current waiting depth, and the configured SLA threshold.
- **Campaign summary** - per-campaign *completed vs pending* progress across the activity inventory, with in-progress, failed, cancelled, attempt, and completion-rate columns so administrators can see what is done versus what still needs to be worked.
- **Subject inventory** - the same completed-vs-pending progress grouped by subject type.
- **Dialer queue inventory** - what each campaign queue holds right now, one row per queue and stamped dialer profile, with dialable-now versus held-back counts and the reasons, how the queue is paced, when it last dialed, and flags for mismatched or missing profiles and pending records in no queue.

Reports are derived read models built directly from the durable interaction history and the CRM activity inventory, so they are always consistent with the underlying data. Access is gated by the **View contact center reports** (`ViewContactCenterReports`) permission, which is granted to the built-in **Supervisor** role and to administrators by default.

Report tables resolve campaign and campaign-group catalog identifiers to their current display text. User columns render Orchard's `UserDisplayName` shape so an enabled user display-name provider can replace the username without changing the stable grouping key.

## UI extensibility

All Contact Center UI is built with Orchard Core display management: shapes, display drivers, placement, templates, and shape alternates. The skill, queue, and dialer profile CRUD screens follow the Omnichannel Campaigns UI pattern: controllers load catalog entries through managers and build summary/editor shapes with `IDisplayManager<T>`. Activity screens remain Omnichannel screens that Contact Center augments with display drivers for reservation state, interaction history, dialer controls, wrap-up, and supervisor decorations.

## Status

The Contact Center now has a usable voice contact-center MVP: managers can configure agents, skills, queues, business hours, entry points, campaigns, dialer profiles, callbacks, reason codes, and optional workflow automation; agents can sign in, receive offers, handle inbound and outbound calls, disposition work, and review recent history in the CRM; supervisors can monitor queue health and start provider- gated live engagements from the dashboard. The design still deliberately leaves advanced capabilities such as predictive pacing, abandonment caps, quality scorecards, and provider-specific recording storage for later phases.

See [Agents, Queues & Dialer](agents-queues-dialer.md) for the setup reference, [Agent desktop & supervisor dashboard](agent-desktop.md) for day-to-day agent and manager workflows, [Workflows automation](workflows.md) for reacting to domain events and driving presence, queueing, callbacks, and recording without code, and [Configuration deployment](configuration-deployment.md) for exporting a configured tenant and replaying it into another environment.
