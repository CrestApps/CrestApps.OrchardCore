---
sidebar_label: Phone & SMS Setup
sidebar_position: 40
title: Phone and SMS Provider Setup
description: Connect Telnyx or Asterisk for calls, choose the default phone provider, and set up the SMS provider used by the messaging workspace and automated SMS.
technical_manual:
  - telephony/telnyx
  - telephony/asterisk
  - telephony/index
---

Calls and texts go through a provider account. This page covers the settings an administrator changes once when the site is set up, and again only when the account changes.

| | |
| --- | --- |
| **Menu** | **Settings** → **Communication** → **Telephony**, and **Settings** → **Communication** → **SMS** |
| **Permission** | Manage telephony settings; Manage SMS Settings |
| **Features** | Telephony and a provider feature such as **Telnyx** or **Asterisk**; **Telnyx SMS** or Orchard Core's Twilio SMS for texting |

<AskYourAdmin />

<YouTube video="telephony" title="Video overview of Telephony: providers, the default provider, extensions and the soft phone" />

<YouTube video="contact-center-setup-walkthroughs" title="Video of the Telephony settings tabs and the SMS provider settings" start={38} end={72} />

Each provider you turn on adds its own tab to **Settings** → **Communication** → **Telephony**. The **Soft Phone** tab holds the settings that apply whichever provider you use.

## Connect Telnyx for calls

<YouTube video="telephony-telnyx-settings" title="Video overview of the Telnyx settings: connect, noise suppression, answering machine detection and speech" />
<YouTube video="telephony" title="Video of connecting Telnyx" start={219} end={289} />

Before you start, create an API key in the Telnyx portal under **Account** → **Keys & Credentials** → **API Keys** (a V2 key). Sign in to Telnyx as an account **Owner** or **Admin** when you create it: a key made by a restricted member can read the account but cannot create what **Connect Telnyx** needs, and connecting fails with *Not authorized*.

<YouTube video="telephony-telnyx-settings" title="Video of the Telnyx tab before connecting" start={47} end={92} />

1. Open **Settings** → **Communication** → **Telephony** and choose the **Telnyx** tab.
2. Tick **Enable Telnyx provider**, paste the key into **API key**, and save. The **Connect Telnyx** button appears once the key is stored.
3. Click **Connect Telnyx**. The site creates the Telnyx resources it needs and shows a green **Connected to Telnyx** panel with their ids. The other settings appear once you are connected.
4. Pick the **Default outbound caller id**: the Telnyx number customers see when a call does not bring its own. The list holds your [Omnichannel Addresses](channel-endpoints.md) used for **Voice calls**; Connect suggests one.
5. Paste the **Webhook public key**. You find it in the Telnyx portal under **Account** → **Keys & Credentials**, as the **Public Key**. Until it is set, a yellow **Add the webhook public key to finish setup** panel reminds you, and every call event from Telnyx is rejected: calls do not connect and inbound calls are not routed.
6. Save.

| Field | What it does |
| --- | --- |
| **Enable Telnyx provider** | Turns Telnyx on and makes it selectable as the default telephony provider. When no default is chosen yet, Telnyx becomes the default. |
| **API key** | The Telnyx V2 API key. It is stored encrypted; leave the box empty to keep the stored key. |
| **Default outbound caller id** | The number shown on outbound calls. A dialer profile's **Caller ID** replaces it for the calls that profile places, and a caller sent on from a phone menu to an outside number is shown as the number they dialed. Use a number you own on Telnyx, so calls are not flagged as spam. |
| **Webhook public key** | The key that proves call events really come from Telnyx. It is not a secret you create; you copy it from the portal. Stored encrypted. |
| **Webhook endpoint** | The address Connect set on your Telnyx account, shown for reference. |

<YouTube video="telephony-telnyx-settings" title="Video of what appears after connecting: caller id and webhook key" start={92} end={121} />

<YouTube video="telephony-telnyx-settings" title="Video of noise suppression, answering machine detection and text-to-speech" start={121} end={166} />

**Noise suppression** asks Telnyx to clean background sound, such as colleagues talking nearby, out of your agents' calls. Pick **Krisp** for a busy floor, then tick whether to clean the agent's voice (what callers hear, on by default), the caller's voice (what the agent hears), or both. The soft phone's voice isolation usually cleans the agent's voice already, so **Clean the caller's voice** is the one that removes the line hiss and background noise your agents hear. **Suppression strength** sets how hard it works: **Balanced** (the default) removes line hiss while keeping the soft endings of words, **Light** sounds the most natural, and **Strong** removes the most noise but can clip the ends of words and make a voice sound too loud. It is a Telnyx beta feature billed for each voice cleaned; see [Background noise suppression](../telephony/telnyx.md#background-noise-suppression).

The **Advanced — browser WebRTC (optional)** section holds settings you rarely change: **Credential lifetime (minutes)**, **Audio test destination** (a number that plays your voice back, used by the soft phone's **Run audio test**), **Calls with no local record** (what to do with a call left over from a restart: **Report** or **End call**), **Answering machine detection** (**Premium**, **Standard** or **Off**; Telnyx bills the first two per call), **Text-to-speech voice** and **Text-to-speech language** for spoken prompts, the SIP and ICE (STUN/TURN) connection settings, **Preferred audio codecs**, **Soft phone region** and an API address override. Every one has a working default. Change them only when Telnyx support tells you to, or when your network needs a relay server. The [Telnyx reference](../telephony/telnyx.md#browser-webrtc-settings) explains each one.

<YouTube video="telephony-telnyx-settings" title="Video of the advanced Telnyx settings" start={166} end={203} />

**Soft phone region** picks the Telnyx region the browser connects to: **Automatic (chosen by Telnyx)**, or one of the regions in the list. Telnyx can also send texts; its SMS settings are under **Settings** → **Communication** → **SMS** when Telnyx SMS is on, and the numbers on the account are under **Settings** → **Communication** → **Telnyx Numbers** (see [Buy a Telnyx number](channel-endpoints.md#buy-a-telnyx-number)).

**Disconnect** deletes the resources Connect created on Telnyx, after you confirm. To start over, click **Disconnect** and then **Connect Telnyx** again.

## Connect Asterisk for calls

<YouTube video="telephony-asterisk-setup" title="Video overview of setting up Asterisk: call control, voicemail, browser audio and capabilities" />
<YouTube video="telephony" title="Video of connecting Asterisk" start={153} end={219} />

Use Asterisk when your company runs its own Asterisk phone system. The values come from whoever looks after that system.

1. Open **Settings** → **Communication** → **Telephony** and choose the **Asterisk** tab.
2. Tick **Enable Asterisk provider**. The rest of the fields appear.
3. Enter the **ARI base URL**, **ARI user name**, **ARI password** and **Stasis application name**. The application name is required; when several sites share one Asterisk server, each site needs its own name.
4. Optionally fill in the **Endpoint template**, **Outbound caller id**, **Dial timeout (seconds)** and the voicemail fields.
5. For call audio in the browser, fill in the browser audio fields (**SIP WebSocket URL**, **SIP domain**, the ICE and TURN fields, **Browser audio codecs** and the PJSIP fields).
6. Save.

<YouTube video="telephony-asterisk-setup" title="Video of connecting call control: the ARI address, the application name and the endpoint template" start={48} end={110} />

**Voicemail context**, **Voicemail extension template** and **Voicemail priority** say where a ringing call continues when an agent chooses **Send to voicemail**: the dialplan context, the extension (it can use the queue name or the recipient's user name) and the priority to start at. Fill all three, and the soft phone shows its voicemail button; leave them empty and the button stays hidden.

<YouTube video="telephony-asterisk-setup" title="Video of the voicemail settings" start={110} end={140} />

The browser audio fields are **SIP WebSocket URL** (the secure address the browser connects to) and **SIP domain**, both required; **ICE server URLs** (STUN and TURN servers that help audio cross firewalls), **TURN shared secret** (stored encrypted), **ICE transport policy** (direct paths, or force the relay) and **Browser audio codecs** (in order of preference); **PJSIP credential lifetime (minutes)** and **PJSIP contact expiration (seconds)** (how long a browser login and its registration last); and the **PJSIP Realtime provider**, **PJSIP Realtime connection string** (stored encrypted) and **PJSIP Realtime table prefix** that name the database Asterisk reads its endpoints from.

<YouTube video="telephony-asterisk-setup" title="Video of the browser audio fields" start={140} end={199} />

:::note
AI voice calls, such as the AI voice agent and AI outbound calls, work with Telnyx only: Asterisk cannot place or answer them. The demo site in the videos points Asterisk at an address that nothing answers, so the soft phone shows *Ready* but a call never connects.
:::

The [Asterisk reference](../telephony/asterisk.md#tenant-configured-asterisk-settings) explains each field. When no default provider is chosen yet, Asterisk becomes the default. Your IT team can also set up a shared Asterisk connection for every site; it then appears as **Default Asterisk** in the **Default telephony provider** list, with no tab of its own.

## Choose the default provider and soft phone options

<YouTube video="telephony" title="Video of choosing the default provider and the soft phone options" start={289} end={352} />

On the **Soft Phone** tab of the same page, pick the **Default telephony provider** and set the soft phone options described in [Soft phone](soft-phone.md#administrator-options).

When you turn off the provider that is the default, the default is cleared and the soft phone stops working until you choose another one.

## Set what the carrier charges

<YouTube video="ai-deployment-pricing-and-cost" title="Video of entering the carrier's price per minute on the Costs tab" start={239} end={268} />

On the **Costs** tab of the same page, set what your phone carrier charges, so the AI voice usage report can estimate what each AI call cost.

| Field | What it does |
| --- | --- |
| **Currency** | The currency of the carrier's price, such as USD. |
| **Phone call, per minute** | What a minute of a phone call costs with the carrier. Each AI call's estimated cost adds its minutes at this price to what the AI used, at the prices set on its AI deployment. |

## Set up SMS

1. Open **Settings** → **Communication** → **SMS**.
2. On the **Providers** tab, pick the **Default SMS provider**.
3. Fill in that provider's own tab, as described below.
4. Save.
5. Add each SMS number under [Omnichannel Addresses](channel-endpoints.md).

### Telnyx

The **Telnyx** tab appears once **Telnyx SMS** is on. It has three cards: **Provider**, **Webhook** and **Advanced**. The video turns the feature on, fills in the tab, makes Telnyx the default provider and copies the settings to another site.

<YouTube video="messaging-telnyx-sms" title="Video of the Telnyx tab of the SMS settings, and of choosing Telnyx as the SMS provider" />

| Field | What it does |
| --- | --- |
| **Enable the Telnyx SMS provider** | Makes Telnyx selectable as the SMS provider. |
| **API key** | The Telnyx V2 API key. |
| **Messaging profile id** | Optional. Sends through one Telnyx messaging profile; leave it empty to send using only the From number. |
| **Public Key** | The Telnyx public key that proves incoming texts and delivery receipts really come from Telnyx. |
| **API base URL** | In the **Advanced** card. Optional; leave it empty unless Telnyx support asks you to change the address the site calls. |
| **Webhook URL** | Read-only. In the Telnyx portal, create a messaging profile under **Messaging Suite** → **Programmable Messaging**, and set both its **Webhook URL** and **Webhook Failover URL** to this address. |

The tab has buttons that open the right Telnyx portal pages. If your site sits behind a proxy and the **Webhook URL** shows the wrong address, ask your IT team to fix the site's base URL.

### Twilio

Fill in the Twilio account details on the **Twilio** tab. To receive texts, copy the tab's **Webhook URL**. In the Twilio console, open your phone number and, under **Messaging**, set **A message comes in** to **Webhook**, **HTTP POST**, and that address. The **Webhook URL** is shown when the **SMS Omnichannel Automation** or **SMS Messaging Channel** feature is on. The [Omnichannel SMS reference](../omnichannel/sms.md) lists the webhook address.
