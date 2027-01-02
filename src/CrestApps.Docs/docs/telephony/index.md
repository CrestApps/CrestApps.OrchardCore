---
sidebar_label: Telephony
sidebar_position: 0
title: Telephony Soft Phone
description: Provider-agnostic soft phone, SignalR hub, and telephony provider model for Orchard Core.
user_manual:
  - user-manual/soft-phone
  - user-manual/calls
  - user-manual/telephony-settings
  - user-manual/phone-apps
  - user-manual/voicemail
---

| | |
| --- | --- |
| **Feature Name** | Telephony |
| **Feature ID** | `CrestApps.OrchardCore.Telephony` |

<YouTube video="telephony" title="Video overview of Telephony: providers, the default provider, extensions and the soft phone" />

The **Telephony** module adds a provider-agnostic soft phone to Orchard Core. It exposes a SignalR hub that receives call-control requests from the browser and routes them to whichever telephony provider is configured for the tenant. The UI never talks to a provider directly, so the same soft phone works with any provider that implements the telephony abstractions (for example [Telnyx](telnyx.md) or [Asterisk](asterisk.md)).

In this module, **provider** means the configured **telephony backend adapter** (for example Telnyx, Asterisk,
or another PBX/carrier API integration), not the user's phone company in the business or
billing sense.

`CrestApps.OrchardCore.Telephony` registers the provider-neutral runtime services and the **Settings** → **Communication** → **Telephony** configuration screen. Every provider feature depends on Telephony and contributes its settings tab directly, so enabling a provider always makes its configuration available. The floating widget remains optional and is registered only by `CrestApps.OrchardCore.Telephony.SoftPhone`.

## Architecture

The feature is split into three layers so that providers stay decoupled from the UI and the hub:

```text
Browser command ──SignalR──► TelephonyHub ──► ITelephonyService ──► ITelephonyProvider
                                                                          │
Provider event stream/webhook ──► server projection/reconciliation ────────┘
                                         │
                                         └──SignalR CallStateChanged──► Browser state
```

- **`CrestApps.OrchardCore.Telephony.Abstractions`** contains the provider-agnostic contracts: `ITelephonyProvider`, the per-capability operation contracts (`ITelephonyCallControlProvider`, `ITelephonyInboundCallProvider`, `ITelephonyHoldProvider`, `ITelephonyMuteProvider`, `ITelephonyTransferProvider`, `ITelephonyAttendedTransferProvider`, `ITelephonyConferenceProvider`, `ITelephonyDtmfProvider`, `ITelephonyVoicemailProvider`, `ITelephonySoftPhoneCredentialsProvider`) and their `TelephonyCapabilityContracts` map, `ITelephonyCallStateProvider`, `ITelephonyService`, `ITelephonyProviderResolver`, `ITelephonyClient`, `ITelephonyAuthenticationProvider`, `ITelephonyAuthenticationService`, `ITelephonyUserTokenStore`, `ITelephonyInteractionStore`, `ITelephonyInteractionSynchronizationService`, the request/response and interaction models, `TelephonyProviderOptions`, `TelephonySettings`, and `TelephonyPermissions`. A provider module depends only on this package.
- **`CrestApps.OrchardCore.Telephony`** contains the `TelephonyHub`, the default service and resolver
  implementations, the site settings, and the soft phone widget.
- A **provider module** (such as Telnyx or Asterisk) implements `ITelephonyProvider` and registers itself as a
  selectable provider.

If you are building another provider, see [Custom Telephony and Contact Center Providers](custom-providers.md).

## The provider contract

`ITelephonyProvider` identifies a provider and nothing more. It declares only:

| Member | Purpose |
| --- | --- |
| `Name` | The localized, human-readable provider name. |
| `Capabilities` | A `TelephonyCapabilities` flags value listing the operations the provider supports. |

The executable operations live on separate **capability contracts**, so a provider is never obliged to
answer for an operation it cannot perform. Each advertised capability names the contract that must back it
(`TelephonyCapabilityContracts` holds the authoritative map):

| Capability | Contract | Method |
| --- | --- | --- |
| `Dial`, `Hangup` | `ITelephonyCallControlProvider` | `DialAsync` / `HangupAsync` |
| `Hold`, `Resume` | `ITelephonyHoldProvider` | `HoldAsync` / `ResumeAsync` |
| `Mute` | `ITelephonyMuteProvider` | `MuteAsync` / `UnmuteAsync` |
| `Transfer` | `ITelephonyTransferProvider` | `TransferAsync` |
| `AttendedTransfer` | `ITelephonyAttendedTransferProvider` | `StartAttendedTransferAsync` |
| `Merge` | `ITelephonyConferenceProvider` | `MergeAsync` |
| `SendDigits` | `ITelephonyDtmfProvider` | `SendDigitsAsync` |
| `ReceiveCalls` | `ITelephonyInboundCallProvider` | `AnswerAsync` / `RejectAsync` |
| `Voicemail` | `ITelephonyVoicemailProvider` | `SendToVoicemailAsync` |
| `Directory` | `ITelephonyDirectoryProvider` | `GetDirectoryAsync` |
| `BridgedDial` | `ITelephonyCallControlProvider` | `DialAsync` (a keypad dial naming the soft phone's credential) |

The soft phone UI uses the advertised flags to show or hide controls, and `DefaultTelephonyService` repeats
the check server-side before calling the provider so a hidden or forged client command fails closed. It also
requires the provider to implement the capability's declared contract, recorded once in
`TelephonyCapabilityContracts`, so advertising a capability without implementing it and implementing a
contract without advertising it both fail closed instead of dispatching.

A few contracts are optional rather than capability-gated. Implement them when they apply to your provider:

| Contract | Purpose |
| --- | --- |
| `ITelephonySoftPhoneCredentialsProvider` | Issues the bootstrap configuration a browser soft phone needs (`GetClientCredentialsAsync`). A provider driven only from the server does not implement it. |
| `ITelephonyCallStateProvider` | Reports provider-authoritative call state (`GetCallStateAsync`) so stale interactions can be reconciled. |
| `ITelephonyAudioProvider` | Declares how live call audio reaches the agent, and names the browser media adapter when browser audio is supported. |

On `ITelephonyAudioProvider`, `TelephonyAudioCapabilities` distinguishes browser audio from an external device or provider-owned application, and `TelephonyAudioModeResolver` applies these rules:

- A browser-only provider automatically uses browser audio.
- An external-device-only provider automatically leaves microphone and speaker handling outside Orchard.
- A provider that supports both must expose a provider setting and return the administrator-selected `ConfiguredAudioMode`.
- Browser audio fails closed unless the provider also names an executable browser media adapter.

The built-in providers differ in how they carry audio. **[Telnyx](telnyx.md)** advertises `Browser` and delivers the call audio to the browser over WebRTC through the vendored `@telnyx/webrtc` SDK adapter. **Asterisk** advertises `Browser` when the tenant supplies the required WebRTC configuration (a just-in-time SIP.js browser endpoint) and otherwise advertises no browser audio while controlling calls through ARI. A provider that controls calls through a REST integration and its own provider-owned clients would advertise `ExternalDevice`, leaving microphone and speaker handling outside Orchard. Asterisk *External Media* is a separate server-side Contact Center media seam, not the same thing as the embedded browser WebRTC endpoint.

Call operations can also carry an optional provider-neutral metadata bag through `CallReference` and
`TelephonyCall`. This keeps the shared contracts clean while still letting integrations exchange
routing hints or contextual data for scenarios such as voicemail routing.

## Provider event normalization

Modern soft-phone behavior depends on more than keypad actions. A command response only acknowledges that the provider accepted or rejected a request; it does not change the browser's call state. While a command is awaiting that acknowledgement, the widget disables its call controls and ignores duplicate submissions so repeated clicks cannot originate or mutate the same call multiple times. Provider integrations should normalize live provider events into the Contact Center voice-event pipeline so the server becomes the source of truth for:

- call lifecycle transitions
- hold and resume
- mute and unmute
- recording lifecycle
- conference and participant-count changes

The normalized provider contract is `ProviderVoiceEvent`. Providers that can emit richer details should populate those fields and let Contact Center project the resulting state back to the soft phone instead of trying to update the browser directly.

When a provider also implements `ITelephonyCallStateProvider`, Telephony and Contact Center can query the provider's current server truth for an individual call during reconnect, page restoration, authoritative offer accept, tenant-startup recovery, provider-listener reconnect, and periodic reconciliation. If a persisted in-progress Telephony interaction no longer exists at the provider, Telephony closes the orphaned active record and sends a disconnected state to connected clients. A call the user was on stays in their history as completed, ending when the provider last confirmed it; one they never answered is deleted. It performs the same cleanup when the interaction's provider is no longer registered or enabled, because the stale call can no longer be controlled and must not block the agent after a provider configuration change. A transient lookup failure does not silently delete the record because the provider did not authoritatively confirm that the call is gone.

The built-in Asterisk provider now also keeps a tenant-scoped ARI event-stream listener open inside the Orchard shell lifecycle. Server-side Asterisk hangups, hold changes, and other mapped channel events are normalized on the server, written back to persisted telephony history, and pushed through the Telephony hub so a plain soft-phone call does not stay stuck on a stale client-side state after the PBX changes it externally.

## SignalR hub

The hub is registered with the Orchard Core [SignalR](../modules/signalr.md) module:

```csharp
public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
{
    routes.MapHub<TelephonyHub>(SignalRHubRoutes.GetHubPath<TelephonyHub>());
}
```

The soft phone view uses `Html.SignalRHubUrl<TelephonyHub>()` so the generated hub URL includes the current tenant path base.

Every hub method runs in its own Orchard Core shell scope and is authorized against the `Use the telephony soft phone` permission. Authorized connections join a user destination qualified by the immutable Orchard shell name, and every server-side incoming-call or call-state projection uses that tenant-qualified destination. This remains required when a multi-node deployment uses a shared SignalR backplane because Orchard user identifiers are not globally unique across tenants. Call-control methods return a `TelephonyResult` that acknowledges the command but do not optimistically push its returned call as authoritative state. The hub exposes `GetActiveCall` for compatibility and `GetActiveCalls` for provider-authoritative multi-call restoration and recovery, while provider event projections push `CallStateChanged` and `IncomingCall` (with its contextual cards). Through the same strongly typed `ITelephonyClient` interface the server also pushes `CredentialsIssued` when the provider issues new connection credentials, `DialRequested` when a call is started outside the soft phone (such as the call button beside a phone-number field), and `ReceiveError`. It also exposes `Answer`, `Reject`, and `Voicemail` operations for a ringing inbound call.

## Site settings

Telephony settings live under **Settings** → **Communication** → **Telephony** and require the
`Manage telephony settings` permission.

:::note
The settings screen and its admin menu entry are part of the **Telephony** feature itself; there is no separate
administration feature to enable.
:::

The screen follows the same multi-provider tab layout as the Orchard Core SMS settings. For a step-by-step
walkthrough, see [Telephony settings](../user-manual/telephony-settings.md) in the user manual.

- The **Soft phone** tab selects the **default provider** from the list of enabled providers (as its
  first option). When the **Telephony Soft Phone** widget feature is enabled, the same tab also configures
  where the soft phone widget appears (see [Soft phone widget](#soft-phone-widget)).
- The **Soft phone** tab also carries **Allowed short codes**: the short codes this tenant may dial, one per
  line. A short code is not an international number, so it is refused by default; list a code here to open it
  (a carrier service number, for example). Only digits are stored. Emergency codes can never be opened this
  way — see [Dial destination safety](#dial-destination-safety).
- The **Costs** tab sets what the carrier charges: its **Currency** and the price of a **Phone call, per minute**
  (`TelephonyCostSettings`). The estimated cost of each AI call adds the call's minutes at this price to the AI's
  usage; see [Cost per call](../ai/usage-analytics.md#cost-per-call).
- Each enabled provider contributes **its own tab** (rendered by a display driver in the provider
  module) where you enable the provider and supply its credentials.

### Exporting and importing the settings

The shared telephony settings and the soft phone widget settings travel through the standard **Site settings**
deployment steps (**Telephony settings** and **Soft phone widget settings**) and are imported by the built-in
`Settings` recipe step:

```json
{
  "steps": [
    {
      "name": "Settings",
      "TelephonySettings": {
        "DefaultProviderName": "Telnyx",
        "AllowedShortCodes": ["611"]
      },
      "SoftPhoneWidgetSettings": {
        "Enabled": true,
        "DisplayOnAdmin": true,
        "EnableDiagnostics": false,
        "AccentColor": "#2f6fed",
        "RecentCallsCount": 30,
        "DefaultCountryCode": "US"
      }
    }
  ]
}
```

A provider's own settings hold credentials, so they travel through the provider's own step instead; see
[Telnyx](./telnyx.md#exporting-and-importing-the-settings) and [Asterisk](./asterisk.md#exporting-and-importing-the-settings).

## Dial destination safety

Every path that places or transfers a call answers to one policy, `IDialDestinationPolicy`, before a provider is
reached: the soft-phone keypad, the soft-phone transfer field, the soft-phone extension field, and the Contact
Center server-side dial and transfer paths. The default implementation refuses:

- **Emergency short codes**, matched as the whole dialed string after an optional trunk prefix is stripped:
  `911`, `112`, `999`, `000`, `110`, `119`, `100`, `102`, `108`, `113`, `117`, `118`, `122`, `133`, `190`,
  `191`, `192`, `193`, `194`, `997`, `998`. The **Allowed short codes** list can never open one of these.
- **Premium-rate numbers** (`1900`, `1976` and `4470` prefixes).
- Anything that is neither a dialable international number nor an allowed short code.

An ordinary number whose last three digits happen to look like an emergency code (for example
`+14255550911`) is a normal destination and is dialed.

This is a refusal to originate, not an emergency-calling capability. Provide emergency-calling access to your
agents and end users by other, independent means.

What an agent may **transfer** to is decided separately by `ITransferTargetPolicy`. Without Contact Center Voice
the transfer field accepts the destination as typed, once the dial destination policy has cleared it, so provider
directory addresses keep working. With Contact Center Voice enabled, the field accepts only a curated destination
— an approved external destination, an agent, or a queue — and a raw phone number is refused unless the tenant
turned on **Let agents transfer to numbers that are not on this list**, in which case it must still pass the dial
destination policy and may never be one of the contact center's own numbers (entry-point numbers and the
provider's outbound caller id, contributed through `IContactCenterOwnNumberSource`).

A call that belongs to a Contact Center interaction is not transferred through the hub at all. The widget's
configuration carries a `transferService` block with the Contact Center's transfer endpoints (resolved by route
name, so it is empty when the module is not enabled), and for a call whose metadata names an `interactionId` the
panel lists the agents, queues and approved outside numbers those endpoints return and posts blind transfers and
consults to them. Every other call keeps the provider path.

When you enable the only configured provider, it is automatically selected as the default. When you
disable the current default provider, the default is cleared and the soft phone is disabled until a
new default is chosen.

## Soft phone widget

Enable the **Telephony Soft Phone** feature
(`CrestApps.OrchardCore.Telephony.SoftPhone`) to add a floating soft phone to the site. The feature
adds the phone to the admin dashboard automatically, and provides a **Soft phone** widget you can place
on the front end. The options below appear on the **Soft phone** tab of the telephony settings only while
this feature is enabled:

- **Enable the soft phone** is the widget's master switch (a kill switch). When turned off, the floating
  widget is not shown anywhere and its scripts are not loaded, so the widget can be shut off site-wide
  instantly without a redeploy — useful during an incident or maintenance. It is enabled by default. The
  switch covers the widget only: the standalone `/softphone` page and `GET /softphone/extension-config`
  from the [Telephony Soft Phone Extension](#standalone-soft-phone-page-and-browser-extension) feature keep
  working while it is off.
- **Show the soft phone on the admin dashboard** displays the widget on admin pages. This is enabled
  by default. To show the phone on the front end, add the **Soft phone** widget from **Design** → **Widgets**
  (see [Adding the soft phone to the website](#adding-the-soft-phone-to-the-website)).
- **Enable the diagnostics tab** shows a **Diagnostics** tab on the soft phone for troubleshooting (see
  [Diagnostics](#diagnostics)). It is off by default.
- **Default country** selects the country the phone number input uses by default so a national number is normalized to E.164 before it is dialed or screened. Leave it on **Automatic** to derive the country from the current request culture; when the culture does not identify a region, the widget falls back to the browser's locale and finally to the United States, so a country is always selected and national numbers can still be normalized.
- **Accent color** controls the widget's button and control colors.
- **Recent calls to display** controls how many calls the **Recent** tab loads. The default is `30`, and administrators can select a value from `1` through `200`.

**Enable the diagnostics tab**, **Default country**, **Accent color** and **Recent calls to display** are read by the
shared soft phone presenter, so they also apply to the standalone `/softphone` page. The administrator's view of the
tab is in the user manual under [Soft phone administrator options](../user-manual/soft-phone.md#administrator-options).

The widget is rendered only for users who have the `Use the telephony soft phone` permission, so the
soft phone appears for authorized users regardless of where it is placed.

The keypad's phone number field is a country-aware input backed by the [intl-tel-input](https://intl-tel-input.com/) library (provided by `CrestApps.OrchardCore.Resources`). Agents can pick a country from the flag selector, and a national number typed on the keypad is converted to canonical E.164 (for example `7024993350` with the United States selected becomes `+17024993350`) before it is dialed. Only valid phone numbers are normalized this way; other non-number entries are dialed exactly as typed instead of being turned into an invalid international number. This lets outbound compliance screening (do-not-call and calling-window checks) canonicalize a real destination reliably instead of rejecting a bare national number.

To reach a colleague on the same telephone system, agents toggle the **Dial extension** control below the number field. Extension mode hides the country selector, accepts a free-form internal extension, and marks the dial request as an extension so the destination is sent verbatim. An extension is not consumer outreach and cannot be canonicalized to E.164, so extension calls **skip** outbound compliance screening (do-not-call and calling-window enforcement); toggling the control back to **Dial phone number** restores the country-aware input and normal screening. This explicit toggle is why an unrecognized phone number is never silently treated as an extension: fail-closed screening still applies to every real number.

Modules can contribute display-driver tabs and views to the widget by registering a
`DisplayDriver<SoftPhoneWidget>`. Contact Center uses this extension point to add a **Work** tab for
agent queue/campaign sign-in, sign-out, and presence controls when the current user can sign in to
Contact Center work.

For the agent's view of the phone, see [Soft phone](../user-manual/soft-phone.md) (tabs, audio settings and
diagnostics) and [Placing and handling calls](../user-manual/calls.md) (placing, answering, transferring, and merging
calls) in the user manual.

### Standalone soft phone page and browser extension

<YouTube video="telephony-phone-apps" title="Video overview of the soft phone browser extension and Windows app" />

Enable the **Telephony Soft Phone Extension** feature (`CrestApps.OrchardCore.Telephony.SoftPhone.Extension`)
to serve the soft phone outside the admin layout, for the CrestApps Soft Phone browser extension and desktop
app. Because the phone runs in its own window, a call survives the agent navigating other pages and the phone
can ring while no admin page is open. The feature adds two endpoints; both require a signed-in user with the
`Use the telephony soft phone` permission:

| Endpoint | Purpose |
| --- | --- |
| `/softphone` | The same soft phone the widget renders, chromeless and full-window. An optional `answerCallId` query value answers that pending offer when the page loads. Unauthenticated requests are sent to the login page and returned here. |
| `GET /softphone/extension-config` | Returns JSON with the tenant-aware hub URL, the `/softphone` page URL, the Contact Center pending-offer URL (present only when Contact Center is enabled), and the signed-in user's id and display name. The browser extension calls it once after sign-in and then opens its own background connection for inbound calls. |

These endpoints do not depend on the widget feature or its **Enable the soft phone** switch. To install and
sign in to the phone apps, see [Phone apps](../user-manual/phone-apps.md) in the user manual.

### Moving and persisting the widget

The soft phone is draggable by its header. Its position, open/closed state, and the selected footer tab are saved to the browser's `localStorage`, so the widget reappears exactly where you left it after a page reload — and it is restored before the first paint, so there is no flash or jump as the page loads. You can drag the widget anywhere on the screen, including all the way to the right edge and on top of other widgets such as the AI chat widget. By **default**, when the AI chat widget is also present, the soft phone automatically offsets itself so the two widgets sit side by side instead of overlapping.

### Status and call controls

The widget reflects the live connection status reported by the hub and only enables the dial pad and call controls when the provider is **available, connected, and authenticated**:

- When the provider status has not resolved yet (the brief moment right after the page loads), the widget keeps the keypad, the call buttons, and every status message hidden, so it never flashes the keypad before the real state — unavailable, connect, or operating — is known.
- When no provider is enabled, the widget shows a compact warning at the top of the panel that explains how to fix the setup: enable at least one provider and set the default phone provider in site settings. The warning is shown only after the hub resolves the real provider status, so a configured tenant does not flash a false **No provider is configured** warning during page load. The keypad and call buttons stay hidden, and the warning does not stretch to fill the widget.
- When the provider requires a per-user connection, the widget shows the **Connect to provider** button (see [Per-user provider authentication](#per-user-provider-authentication); the built-in providers do not need it). While the connect panel is shown the widget keeps its normal height instead of stretching, because the height-reserving keypad body is collapsed behind the connect panel. Clicking **Connect to provider** opens the provider's authorization window in a new browser tab; if the URL cannot be resolved or the browser blocks the popup, the widget shows an inline error inside the connect panel instead of silently doing nothing.
- During an active call the main floating toggle keeps its normal accent color and phone icon; hang-up remains on the keypad itself. The widget exposes hold/resume and transfer when the provider supports them, and only exposes mute/unmute after the selected call has reached the **Connected** state. End-user error messages stay provider-neutral even when the active provider logs provider-specific details on the server.
- The in-call controls are laid out the way mainstream phones lay them out (the iOS and Android in-call screens, Zoom Phone, RingCentral, Teams, Webex), decided by `planInCallControls` in `Assets/js/soft-phone/in-call-controls.js`: the agent's own controls (**Mute**, **Hold**, **Keypad**, **Hang up**) in one labelled row, and the actions that bring someone else in or hand the call over (**Transfer**, **Add call**, **End all** / **End for all**) in a second, neutral row. **Keypad** is a toggle (`aria-pressed`) that stays closed on a connected call until the agent opens it. **End all** asks for confirmation inside the phone, starting on **Keep talking**. **Add call** holds the current call, never sends digits to the held call, and is unavailable on a provider that cannot hold. Each line in the active-call list shows its state as a chip and its own running time. The user manual describes each control under [During a call](../user-manual/calls.md#during-a-call) and [Add a second call](../user-manual/calls.md#add-a-second-call).
- The **Settings** panel is as tall as the window allows rather than a fixed box. On the standalone page (the desktop app and the browser extension) it fills the window below the header. In the floating widget it grows up to the space above the toggle. It scrolls only when its content does not fit.

### Browser audio adapters

When the active provider resolves to `TelephonyAudioMode.Browser`, the soft phone lazily requests microphone permission immediately before the first dial or answer action. It obtains provider bootstrap credentials through the authorized Telephony hub, initializes the provider's registered browser media adapter, supplies the local microphone stream, and provides a remote `<audio>` element and `setRemoteStream` callback for real-time caller audio. Authoritative provider call-state events continue to control the UI and are forwarded to the adapter; local microphone tracks are enabled only for a connected, unmuted call and are stopped when the last call ends, the hub disconnects, or the page unloads.

Provider scripts register a factory by adapter name:

```js
window.telephonySoftPhone.mediaAdapters.myProvider = function (context) {
    return {
        handleCallState: function (call) {
            // Synchronize the provider SDK session with authoritative call state.
        },
        dispose: function () {
            // Disconnect the provider SDK session and release provider resources.
        }
    };
};
```

The factory receives `credentials`, `localStream`, `remoteAudioElement`, `setRemoteStream`, and `showError`. Registering a JavaScript factory alone is not sufficient: the server provider must implement `ITelephonyAudioProvider`, advertise `Browser`, return the same adapter name, and issue the provider-specific short-lived bootstrap settings needed by that executable adapter.

### Audio device settings

When the soft phone uses browser audio, a **headset** icon (titled **Settings**) appears in the widget header. It opens a **Settings** panel where the agent can choose which **microphone** and **speaker** the soft phone uses, instead of relying on the operating-system default. The choice is saved per agent in the browser's `localStorage` and applied to microphone capture (`getUserMedia`) and speaker output (`setSinkId`, where the browser supports it); the device lists refresh automatically when devices are plugged in or removed.

The same panel holds the rest of the agent's audio settings: **Voice isolation** (on by default, with an **Isolation strength** and an **Isolation model**; see [Voice isolation](#voice-isolation)), the browser's microphone processing (**Echo cancellation**, **Noise suppression**, **Automatic gain control**, applied to the live track immediately; noise suppression and automatic gain control are hidden and off while voice isolation is checked, and shown when it is unchecked), **Microphone boost** (a gain stage with a limiter, up to +12 dB), **Audio delay** (how long incoming audio is held before it plays, applied to the current call), and the connection **Region** (Automatic follows the team's setting and then the provider's own choice; changing it re-registers the phone, so it waits until the current call ends). Each setting, its options, and troubleshooting tips for quiet, delayed, or one-way audio are in the user manual under [Audio settings](../user-manual/soft-phone.md#audio-settings). Some limits no setting removes: a call to an ordinary phone number travels over the telephone network at narrowband quality, and a browser call bridged to the telephone network always has a little more delay than a direct phone-to-phone call.

#### Voice isolation

The browser's own noise suppression removes steady noise such as fans and hum, but it lets the voices of
people nearby straight through, and automatic gain control makes the room louder every time the agent pauses.
**Voice isolation** runs the agent's microphone through a speech-enhancement model and then a noise gate,
inside the browser, before anything is sent:

- The model removes what it recognizes as not the agent's speech, including much of the chatter around them.
  **Enhanced** uses the GTCRN model, which handles nearby voices best. **Light** uses RNNoise, which needs
  less processing. If the Enhanced model cannot load, the phone switches to Light by itself.
- The gate turns the room down while the agent is not speaking. A headset microphone hears its wearer far
  louder than anyone else in the room, so the gate opens on the agent's voice and closes in the pauses.
  **Isolation strength** sets how firmly it does this: use **High** on a loud floor, and **Low** if callers
  say the start or end of the agent's words is cut off.
- **Automatic voice level** (on by default) replaces the browser's automatic gain control, which voice
  isolation has to turn off. Without it, a headset that picks the agent up at -35 to -25 dBFS sends the voice
  at that level, well under what callers expect. The level measures the cleaned-up voice and steers it toward
  about -18 dBFS (measured over roughly 40 ms windows; about -20 dBFS as an average over speech). It moves only
  while the agent's voice is above the gate's opening level, and holds in every pause, so the room is never raised
  on its own. It rises at most 6 dB a second, falls up to 15 dB a second on loud speech, adds at most +20 dB, and
  goes below 0 dB only for a voice already close to full scale. A limiter always follows it. The gain it reaches is
  remembered per microphone in the browser, so the next call starts at the agent's level.
- The gate works on the voice before the automatic level. It separates the agent from the room by how much
  louder the agent is at a close-talk microphone, and leveling first would raise the room by the same amount as
  the voice. If callers say a quiet agent's words are clipped at the start, use the **Low** strength or move the
  microphone closer; no gain added after the gate can restore what the gate removed.
- **Microphone boost**, when set, is applied after the automatic level, as a manual adjustment on top of it.

Changing any of these applies at once, including on a call in progress. Voice isolation works best with a
headset microphone close to the mouth; a laptop or webcam microphone hears the room almost as loudly as the
agent, and no gate can separate the two.

:::note[When voice isolation cannot run]
Voice isolation needs a browser with AudioWorklet and WebAssembly (current Chrome, Edge and Firefox). Where it
cannot run, the phone keeps working with the browser's own noise suppression and automatic gain control, which
it turns on by itself, and the status line under **Voice isolation** says so; the two checkboxes stay hidden
while voice isolation is checked. Browsers also hold back audio processing until the agent has clicked somewhere on
the page, so right after the page loads the phone may use the browser's processing until the first click,
then switch over by itself.
:::

The [Diagnostics](#diagnostics) tab shows what is running on the **capture** line: `vi=gtcrn+gate` or
`vi=rnnoise+gate` when voice isolation is on (with `+level(+9dB)` and the gain applied right now when the
automatic level is on), `vi=pending` while it waits for a click, `vi=failed` when it cannot run here, and
`vi=off` when the agent turned it off. The same value is recorded with each call's quality report. While voice
isolation runs, the report's `Mic` is the raw microphone level measured before processing, on the same scale as
`OutLevel` (the level sent), and `AutoLevel` is the automatic level's gain, so a quiet call shows whether the
microphone itself was quiet. The server log also records `voice-isolation-started`, `voice-isolation-pending`,
`voice-isolation-fallback` and `voice-isolation-unavailable` client diagnostics.

For noise the agent's browser cannot remove, Telnyx can also clean up the audio on its side of the call. See
[Background noise suppression](telnyx.md#background-noise-suppression).

This matters because a browser's *default* input device is not always the agent's real microphone — a common cause of "the other side can't hear me" is a virtual audio device (for example VB-Audio Virtual Cable) being the system default. The picker lists only real, unambiguous devices so the agent can select their actual microphone; the [Diagnostics](#diagnostics) tab's microphone meter shows which device is live and whether it is producing audio.

### Diagnostics

The soft phone includes an optional **Diagnostics** tab for troubleshooting call quality and audio problems — including in production, and without a redeploy. The agent's view of the tab is in the user manual under [Diagnostics](../user-manual/soft-phone.md#diagnostics). It is **off by default** and can be enabled two ways:

- **Enable the diagnostics tab** in the **Soft phone** settings turns it on persistently for everyone (an administrator flips it on to investigate, then off again).
- Adding **`?diag=1`** to the page URL turns it on for that single browser session only — handy for an ad-hoc check on one agent's machine without changing any settings.

The Diagnostics tab shows:

- A live **microphone level meter** that labels the device actually being captured (for example `Using: Microphone Array (Realtek)`), so a wrong or silent input device is obvious at a glance — a flat bar while speaking means the selected microphone is not producing audio.
- The **live call quality** for the active call: estimated MOS, packet loss, jitter, round-trip time, bytes received, negotiated **codec**, and the selected ICE candidate types.
- **Provider warnings** raised by the browser media SDK (for example a low-microphone-audio advisory).
- An **audio test**: place a call to a configurable echo/loopback destination and confirm round-trip audio without a second person (the destination is configured per provider — for Telnyx, the **Audio test destination** advanced setting).
- A **Dump SDP/stats** action that prints the current call's SDP and a full `getStats` snapshot for deep inspection.

Enabling diagnostics does **not** add any browser console logging; the data is shown in the tab and forwarded (throttled and de-duplicated) to server telemetry, where poor call quality and client-side errors are logged for alerting. The soft phone continuously samples media quality during every call regardless of the tab, so a poor connection is reported to the server even when no one has the Diagnostics tab open.

### Keypad, recent calls, and extension tabs

<YouTube video="telephony-calls" title="Video overview of placing and handling calls from the soft phone" />

The widget's footer is a tab bar that switches the panel between built-in and contributed views:

- **Keypad**, **Recent** and **Voicemail** – the built-in views. **Recent** is read from the persisted interaction store (see below) and loads the configured number of calls, `30` by default. **Voicemail** counts unread messages in a badge (see [Voicemail](../user-manual/voicemail.md) in the user manual). What each tab shows the agent is described under [The tabs](../user-manual/soft-phone.md#the-tabs).
- **Diagnostics** – shown only when diagnostics are enabled (see [Diagnostics](#diagnostics)).
- **Contributed tabs** – modules can add their own views through Display Management. For example,
  Contact Center adds a **Work** tab for queue/campaign sign-in and presence when the user can sign in to
  Contact Center work.

Pressing **Enter** while the number field is focused starts the call. The dialed value is cleared immediately to prevent an accidental repeated Enter press. While the selected call is connected, the field remains visible and disabled with the connected phone number formatted for display. After the selected call is placed on hold, the field is cleared again and the keypad becomes available for a second outbound call. The **Active calls** list shows every provider-authoritative in-progress interaction in compact rows with the phone number and state on one line; selecting a row changes which call the individual hold, resume, mute, transfer, and hang-up controls operate on. The active-call list remains on the Keypad because it is the selection context for those controls, while the Keypad view scrolls within a bounded height instead of increasing the widget size.

Merging, leaving a conference, and transferring are described for agents under [Merge calls into a conference](../user-manual/calls.md#merge-calls-into-a-conference) and [Transfer a call](../user-manual/calls.md#transfer-a-call). The rest of this section is how they work.

Every row of the active-call list carries a checkbox. Whenever two or more calls can be joined the list offers **Merge calls**, which stays disabled until two or more rows are ticked (or **Select all** is), then reads **Merge N calls** and names the calls it joins. A running conference counts as one row: ticking any participant and another call reads **Add to conference**, and the merge request names the conference (`MergeRequest.ConferenceName`, carried back from the provider's merge result as `conferenceName` call metadata) so the provider joins the new call to it instead of making a second conference. A call the browser placed itself has no server-side handle, so its checkbox is disabled and the list says it cannot be merged. On a provider that advertises `BridgedDial` (Telnyx), a keypad dial is not placed by the browser: the soft phone invokes `Dial` with `RequestMetadata.SoftPhoneCredentialId` set to the credential it is registered on, arms the same one-shot auto-answer it uses for an extension call, and answers the leg the provider rings back to that credential. The call is then a server-tracked call like any other. A provider that cannot connect the dial that way answers `TelephonyResult.ErrorCode` = `TelephonyConstants.ErrorCodes.BridgeUnavailable` having created no leg, and only then does the soft phone dial from the browser (any other failure is shown, never dialed a second time). The soft phone reports `SoftPhoneClientCapabilities.BridgedDialLeg` after it registers, and a provider rings only a credential that reported it. Each server-tracked call's audio is applied to its own leg (matched by the provider's leg id), so hold, resume and hang-up of one of several such calls never reach another, and a merge takes every merged leg off its local hold. Any number of active calls can be merged; provider-specific participant limits are enforced by the executing provider rather than by the shared UI. After a successful merge the calls are listed under a **Conference** heading with their participant count, each row shows **In conference**, and each has its own hang-up that ends only that participant's call. Asterisk adds all selected channels to one mixing bridge and clears their prior hold markers. Transfer is hidden for a conference until one call row is selected explicitly, preventing an accidental transfer of the conference context.

**Leaving a conference versus ending it for everyone.** In a conference that two or more other parties are still in, **Hang up** reads **Leave**, as on a phone system. The soft phone hangs up each of the agent's calls in it with the request flag `TelephonyConstants.RequestMetadata.ConferenceLeave` (`conferenceLeave`), and the provider takes only the agent's own leg out, so the others stay connected to each other. Two cases differ:

- A Contact Center caller's call is never hung up by the agent leaving. It stays on the phone as a line of its own.
- With only one other party left, leaving would strand them alone in the conference, so **Hang up** ends the call as usual.

**End for all** (after the in-app confirmation) hangs up every call. The hang-up of the call the conference was made from carries `TelephonyConstants.RequestMetadata.ConferenceEnd` (`conferenceEnd`) and the `conferenceName`, so the provider ends the conference for every participant, including any the phone does not know of. Planning both cases is `planConferenceHangup` and `planConferenceEnd` in `Assets/js/soft-phone/conference.js`. A provider that does not implement the flags treats them as an ordinary hang-up of that call. Telnyx implements both; see [Telnyx](telnyx.md#leaving-a-conference-and-ending-it-for-everyone).

Choosing **Transfer** opens the soft phone's own transfer panel in place of the keypad; the phone never uses the browser's prompt, alert or confirm dialogs, which are cut off inside the desktop app's window. The panel has the keypad's **Number / Extension** toggle. In number mode its field is enhanced by the same intl-tel-input country-flag input as the keypad and checked the way the keypad checks a number (the tenant's own number and incomplete numbers are refused before anything is sent), and the number is sent in international form. In extension mode the digits are sent with `TransferRequest.IsExtension` set: the transfer target policy accepts only digits as an extension, `DefaultTelephonyService` resolves the extension to the user it rings (`TransferRequest.TargetUserId`) and fails closed when nobody owns it, and the provider reaches that user the way an extension call does. A call the browser placed itself cannot be transferred by a hub command, so for such a call the panel explains that instead of offering a target. The panel offers **Blind** and **Warm** only when the provider advertises both `Transfer` and `AttendedTransfer`. Providers can also advertise the `Directory` capability and implement `ITelephonyDirectoryProvider`; the panel then lists and searches the provider directory by name, extension or number. Asterisk lists ARI endpoints.

A provider may carry a transfer out as a call of its own instead of handing the call over at once (Telnyx does for a keypad dial; see [Transferring a keypad call](telnyx.md#transferring-a-keypad-call)). On a provider that advertises `BridgedDial`, the soft phone holds the call first, so the caller hears the usual hold tone while the destination rings, and sends `TransferRequest.Metadata` with `RequestMetadata.SoftPhoneCredentialId`; the hub stamps `SoftPhoneUserId` and `SoftPhoneUserDisplayName` over whatever the client sent. When the result's call carries `CallMetadata.ConsultId` and `ConsultStatus`, the panel follows the transfer as a consult: a blind transfer rings until the destination answers (it then completes itself) or does not (the call stays held here, and **Cancel** takes it off hold); a warm transfer's result is the consult call itself (`CallMetadata.ConsultOf` names the call being consulted about), which the hub records as a new call of the agent's and the provider rings back to this phone, and **Complete transfer** is offered once the destination answers. The panel polls the hub's `GetConsult` and finishes with `CompleteConsult` or `CancelConsult` (a provider implements `ITelephonyConsultTransferProvider`); only the call being transferred is authorized against the agent's history, and the provider checks that the leg named was rung for it. A call handed to a colleague that way rings their phone on a leg the phone recognizes, with **Answer** and **Decline** and *Transferred by* and the agent's name; once answered it is a call the platform tracks, so it can be held, transferred and merged again.

The history is read from the hub's `GetInteractions` method and is backed by the persisted interaction store described below, so completed history survives page reloads independently of the provider. Inbound calls are persisted as soon as they are offered, so the **Recent** tab shows inbound and outbound history instead of only calls placed from the keypad. Active-call restoration no longer trusts an `InProgress` history record or assumes that it is connected: reconnect and page load call `GetActiveCalls`, which validates every active record against `ITelephonyCallStateProvider` before rendering it. Button commands do not trigger browser state changes or short provider-polling loops; provider events remain authoritative, while startup, periodic, provider-reconnect, and page-restoration reconciliation repair missed events and close confirmed orphaned active records. A provider event received while a page-restoration lookup is in flight takes precedence over that older lookup result, and a terminal event for an earlier call id cannot clear a newer active call. When Contact Center owns the voice interaction, normalized server-side call-session changes upsert that same telephony history and push `CallStateChanged`, so provider-driven disconnects, hold/resume changes, mute/unmute updates, and other server-side lifecycle changes clear or update the live soft-phone state immediately. Provider-side Asterisk ARI events do the same for plain Telephony calls. The widget also keeps the **Keypad** tab's natural height as the shared body height for **Recent** and contributed tabs such as Contact Center **Work**, so switching tabs does not resize the panel unless the user moves it. When a non-keypad tab needs more room than that shared height, it scrolls within the panel instead of clipping its contents.

## Incoming calls

When an inbound call is offered to a user, the soft phone raises an **incoming-call modal** (the agent's view is
[Answer an incoming call](../user-manual/calls.md#answer-an-incoming-call)) with three buttons:

- **Answer** connects the call (`AnswerAsync`).
- **Voicemail** routes the caller to voicemail (`SendToVoicemailAsync`); it is shown only when
  the provider advertises the `Voicemail` capability.
- **Ignore** declines the ringing call on this device (`RejectAsync`).

When other modules match the caller to records, the modal also lists them as cards, each with an
**Answer and open** shortcut and an **Open** link (see [Enriching the modal from another module](#enriching-the-modal-from-another-module)).

The modal appears for a ringing **inbound** call even when the panel is closed. When Contact Center is using the soft phone for queue offers, the modal restores the current ringing offer after a page refresh or reconnect, reopens immediately when the Contact Center hub reports a new queued offer, and keeps the ringing state visible until the offer is accepted, declined, or the authoritative reservation timeout expires. Those Contact Center offer actions go through the authoritative reservation endpoints without sending an extra duplicate reject/answer device action. If the real-time revoke event arrives while the authoritative accept is still completing, the soft phone preserves the accepted call instead of clearing it back to idle. The successful accept response does not mark the browser connected; the widget waits for the normalized provider state event or provider-authoritative lookup before changing the call state. For provider-only server-side queue flows that do not register a Contact Center voice provider, Contact Center also answers the underlying telephony call during accept so the provider can emit the resulting live state. The keypad **Hangup** control stays hidden while a call is still only ringing and appears only once the provider reports that the call is connected or held.

### Notifications from a desktop app

A desktop app can embed the standalone `/softphone` page with WebView2 and show its own incoming-call notification. The CrestApps Soft Phone for Windows does this. So that the agent does not see the same call twice, the page gives the incoming prompt to the app, but only while the app confirms that its notification is on screen. The agent must always get a notification, so every other result keeps the modal.

The page and the app exchange JSON messages through `window.chrome.webview`. This object exists only inside WebView2. In a normal browser tab or the browser extension, the page does not send any message and the modal shows as before, without delay.

| Direction | Message | Meaning |
|---|---|---|
| Page → app | `softphone-ready` `{ protocol }` | The page loaded. Sent once. |
| App → page | `host-ready` `{ protocol }` | The app takes part in the handoff. Without this reply, the page keeps its modal. |
| Page → app | `incoming-call` `{ callId, from, queue, heading, canVoicemail, cards }` | A call rings. The cards are the matched records of the modal, with absolute `http`/`https` URLs and the resolved **Answer and open** / **Open** labels. The page sends the message again when the details change. |
| App → page | `incoming-call-shown` `{ callId, ringing }` | The app's notification for this call is on screen. `ringing` tells whether the app plays a ringtone. |
| App → page | `incoming-call-dismissed` `{ callId }` | The app's notification closed without an answer. |
| App → page | `incoming-call-action` `{ callId, action }` | The agent chose `answer`, `decline`, or `voicemail` in the app's notification. |
| Page → app | `incoming-call-action-result` `{ callId, action, handled }` | The page ran the action (`handled: true`), or did not have that call. |
| Page → app | `incoming-call-ended` `{ callId }` | The call does not ring on the page any more (answered, declined, expired, or ended). |

The page uses these rules:

- When a call rings, the page sends `incoming-call`, hides the modal, and stays silent while it waits. If the modal was already on screen, it stays on screen until the app confirms.
- After `incoming-call-shown` for that call id, the modal stays hidden. The page rings only if the app does not ring.
- If no confirmation arrives within 2 seconds, or the app sends `incoming-call-dismissed`, the page shows the modal and rings. A late confirmation hides the modal again.
- The page runs an `incoming-call-action` through the same paths as the modal buttons, because the page holds the call audio and the offer. If the call still rings 5 seconds after the action, the page shows the modal.
- If the action is `answer` for a call that the page does not show yet, the page answers that call when it arrives, the same as `/softphone?answerCallId=`. The page does not reload.

Only the visibility of the modal and the page ringtone change. The offer state, the reservation expiry timer, and the held offer leg work the same as without a desktop app.

### Offering a call to a user

Inbound calls are pushed to a specific user through `IIncomingCallDispatcher`. It runs every
registered `IIncomingCallContextProvider`, builds the `IncomingCallContext`, and sends
`IncomingCall(call, context)` to that user's soft-phone connections through
`IHubContext<TelephonyHub, ITelephonyClient>`:

```csharp
await _incomingCallDispatcher.DispatchAsync(agentUserId, call);
```

Telephony owns the modal and the media controls; it does not decide who receives a call. An
orchestration module (such as the [Contact Center](../contact-center/index.md)) resolves the target
user, reserves the agent, and calls the dispatcher.

### Pushing other events to a user's soft phones

A module that drives calls never uses `TelephonyHub` itself. It pushes to every soft phone a user has open
on the tenant through `ISoftPhoneClientNotifier` (in `CrestApps.OrchardCore.Telephony.Abstractions`), which
the Telephony feature implements over the hub, in the user's tenant-scoped group:

```csharp
await _softPhones.CallStateChangedAsync(agentUserId, call);
await _softPhones.IncomingCallAnsweredAsync(agentUserId, new IncomingCallAnsweredNotification { CallId = callId, OfferId = offerId });
await _softPhones.DialRequestedAsync(userId, new TelephonyDialRequest { Number = number });
```

The Contact Center uses it for call-state changes, transfers, answered offers and shared voicemail
call-backs. `SoftPhoneWidgetSettings` (the soft phone's site settings, such as its default country) is in
the same project, so other modules read it without using the Telephony module's classes.

### Enriching the modal from another module

Other modules contribute records and shortcuts to the modal by implementing
`IIncomingCallContextProvider` and adding `IncomingCallCard` entries:

```csharp
public sealed class MyContextProvider : IIncomingCallContextProvider
{
    public Task ContributeAsync(IncomingCallContributionContext context, CancellationToken cancellationToken = default)
    {
        context.Cards.Add(new IncomingCallCard
        {
            Title = "Jane Doe",
            Subtitle = context.Call.From,
            Icon = "fa-solid fa-user",
            Url = "/Admin/Contents/ContentItems/<id>/Edit",
        });

        return Task.CompletedTask;
    }
}
```

Each card is rendered with an **Answer and open** shortcut (answers the call and opens the card's
`Url`) and an **Open** link. A provider can also set `context.Properties["acceptUrl"]` and
`context.Properties["declineUrl"]`; when present, the modal posts to them as the agent answers or
ignores the call, which lets an orchestration module track the offer lifecycle. The
[Contact Center Voice](../contact-center/index.md) feature uses this seam to list customers matched by
the caller's phone number and to drive its reservation lifecycle.

## Adding the soft phone to the website

The **admin dashboard** shows the soft phone automatically when **Show the soft phone on the admin
dashboard** is enabled — the widget is injected into the layout's `Footer` zone for authorized users.

For the **front end**, add the soft phone as a widget:

- Go to **Design** → **Widgets**.
- Add the **Soft phone** widget to a zone (and, if you use layers, to the layers where you want the
  phone available — for example an *Authenticated* layer). The phone floats over the page wherever it
  is placed, and only renders for users who have the `Use the telephony soft phone` permission.

The styles and scripts the phone needs are registered automatically for authorized users, so you do not
need to reference any resources yourself.

If you would rather render the phone directly in a theme layout or template instead of placing a widget,
render the `SoftPhoneWidget` shape through `IDisplayManager<SoftPhoneWidget>` (the same way the admin
filter and the Soft Phone widget do) and register its resources:

  ```html
  <style asp-name="telephony-soft-phone" at="Head"></style>
  <script asp-name="telephony-soft-phone" at="Foot"></script>
  <script asp-name="telephony-phone-field" at="Foot"></script>
  ```

The `telephony-soft-phone` script depends on the `signalr` script, which the SignalR module adds
automatically, and on the shared `telephony-client` helper script, which exposes `escapeHtml`,
`formatDuration`, `normalizeCallState`, and the call-state names on `window.telephonyClient` for the
soft phone and the contact-center clients. ResourceManager resolves both dependencies for you, so you
only reference `telephony-soft-phone`.

<YouTube video="telephony-soft-phone-administration" title="Video of the soft phone administration and the dial button next to phone numbers" />

## Phone field click-to-dial

When the soft phone is present on a page, the [Phone Field](../modules/content-fields.md) editor and
display are enhanced with a **dial** button (titled **Call with the soft phone**) that calls the number with the soft phone. With the
**Telephony Soft Phone Extension** feature enabled, `SoftPhoneExtensionDialerFilter` marks every admin page for authorized
users as having a soft phone, so the button appears on admin pages even without the floating widget, and the hub sends
`DialRequested` to the user's standalone phone. The Phone
Field views expose a neutral `data-phone-dial` placeholder, and the soft phone attaches the button to
it, so the editors are not overridden. Enable the soft phone on the admin to get click-to-dial while
editing content, and on the front end to get it on displayed phone numbers.

## Call history and reporting

Every call the hub handles is recorded through `ITelephonyInteractionStore` and indexed with
`TelephonyInteractionIndex`. Each interaction stores the provider's interaction id, the provider
name, the user id and name, the call direction and outcome, the start and end timestamps, and the
duration. Because the index covers the interaction id, provider name, user name, and call date, the
site keeps a searchable call history for reporting and history tracking that is **independent of the
provider** — the data remains even if the provider integration is later removed.

Interaction updates use optimistic concurrency. If two callers update the same interaction from stale copies, the later save fails instead of silently overwriting the first caller's state.

The soft phone reads this history through the hub's `GetInteractions` method to render its history
panel. Outbound calls placed from the soft phone are recorded automatically. Inbound and missed
calls are fully modeled (direction and outcome). Inbound calls reach the soft phone through
`IIncomingCallDispatcher` (see [Incoming calls](#incoming-calls)); a provider module or an
orchestration module such as the Contact Center reports the inbound event and offers the call to a
user.

## Recording storage

Call recordings are ingested into a provider-neutral, encrypted media store. By default the store keeps the encrypted bytes under a tenant-scoped application-data folder. The backend is pluggable: enable [Recording — Azure Blob Storage](recording-azure-blob-storage.md) to store the same encrypted recordings in Azure Blob Storage instead, without changing any provider or the recording orchestration.

## Writing a provider

To add a new provider:

1. Reference `CrestApps.OrchardCore.Telephony.Abstractions`.
2. Implement `ITelephonyProvider` to give the provider a name and advertise its `Capabilities`, then
   implement the [capability contracts](#the-provider-contract) for each operation you advertised.
3. Register the provider and an `IConfigureOptions<TelephonyProviderOptions>` that reflects whether
   it is enabled based on the tenant settings:

   ```csharp
   services.AddTelephonyProviderOptionsConfiguration<MyProviderOptionsConfigurations>();
   ```

4. Add a `SiteDisplayDriver<MyProviderSettings>` whose `SettingsGroupId` is
   `TelephonyConstants.SettingsGroupId` so the provider gets its own tab on the telephony settings
   screen.
5. For per-user authentication, also implement `ITelephonyAuthenticationProvider` (see below).
   Providers that only use a shared account key do not implement this interface.

See the [Telnyx](telnyx.md) and [Asterisk](asterisk.md) providers for complete examples.

### Per-user provider authentication

The built-in providers authenticate with account-level credentials configured by an administrator, so no
per-user step is needed and the dialer is shown immediately. A custom provider that requires each user to
connect their own account implements `ITelephonyAuthenticationProvider`: it declares the
`AuthenticationScheme` (for example `TelephonyConstants.AuthenticationSchemes.OAuth2`), builds the
authorization URL, exchanges the authorization code for tokens, and refreshes tokens. The framework stores the
tokens encrypted on the user's account and supplies them back to the provider through
`ITelephonyAuthenticationService`.

For such a provider, the widget asks the hub for the user's status (`GetConnectionStatus`) and shows a
**Connect to provider** button until the user is connected, and a **Disconnect provider** action afterwards.
A provider with a different per-user scheme can register a handler for it on
`window.telephonySoftPhone.authHandlers`. The OAuth callback URL is
`{scheme}://{host}/Telephony/Connect/Callback` (prefixed with the tenant URL prefix when one is configured);
register it as an allowed redirect URI in the provider's OAuth application.
