---
sidebar_label: AI Chat
sidebar_position: 2
title: AI Chat
description: AI chat capabilities for Orchard Core with admin and frontend chat widgets.
user_manual:
  - user-manual/ai/chat
  - user-manual/ai/chat-widgets
  - user-manual/ai/profiles
---

| | |
| --- | --- |
| **Feature Name** | AI Chat |
| **Feature ID** | `CrestApps.OrchardCore.AI.Chat` |

Provides UI to interact with AI models using the profiles.

This page covers the features, prerequisites, runtime behavior and security settings of AI Chat. For day-to-day use, see the User Manual:

- [Chat with an AI assistant](../user-manual/ai/chat.md): starting chats, chat history, attachments, dictation, conversation mode, read-aloud, citations and **Invoke profile**.
- [AI profiles](../user-manual/ai/profiles.md): the **New AI profile** picker and every field of the profile editor.
- [Chat widgets](../user-manual/ai/chat-widgets.md): turning on the admin widget and placing the website widget.

<YouTube video="ai-chat" title="Video overview of AI chat" />

The video shows how an administrator and staff use the chat page, the admin chat widget and the website chat widget, and how the chat engines are chosen.

## AI Chat Feature

The **AI Chat** feature adds profile-driven chat capabilities to **AI Services**. Once enabled, any chat-type AI profile with the **Show On Admin Menu** option appears under **Artificial Intelligence** in the admin menu. The menu entry requires `QueryAnyAIProfile` (or the per-profile `QueryAIProfile_{profileName}` permission), and the menu is cached and invalidated whenever a profile is saved.

AI profiles are source-agnostic in the admin UI. **Add profile** opens the **New AI profile** picker: **Blank profile** opens the profile editor directly, and every other card creates the profile from a profile template (see [Creating a profile from a starting point](profile-templates.md#creating-a-profile-from-a-starting-point)). Either way, the selected chat and utility deployments determine which client and model are used.

### AI Profile and Template Editor Layout

The profile editor and the editor of profile-source AI templates share one layout. The first tab holds the **General**, **Deployments and interactions**, **Instructions**, **Parameters** and **Prompt security** cards; the **Knowledge**, **Capabilities** and **Data processing and metrics** tabs are contributed by the enabled features through display drivers. Every field is described in the User Manual under [AI profiles](../user-manual/ai/profiles.md#the-profile-editor).

For chat profiles, the required **Past messages included** parameter loads the default value automatically when a profile is opened without an explicit saved value.

When the AI Documents features are enabled, the **Knowledge** tab for **AI profiles**, **profile-source AI Templates**, and **Chat interactions** also exposes a **Document retrieval mode** selector. Leaving it blank uses the site default from **Settings** → **Artificial Intelligence** → **Documents**. **Chunk** keeps chunk-level context, while **Hierarchical** retrieves matching chunks and then injects the full text of the matched documents.

**Note**: This feature does not provide completion client implementations (e.g., OpenAI, Azure OpenAI, etc.). To enable chat capabilities, you must enable at least one feature that implements an AI completion client, such as:

- **OpenAI AI Chat** (`CrestApps.OrchardCore.OpenAI`): AI-powered chat using OpenAI service.
- **Azure OpenAI Chat** (`CrestApps.OrchardCore.OpenAI.Azure`): AI services using Azure OpenAI models.
- **Azure AI Inference Chat** (`CrestApps.OrchardCore.AzureAIInference`): AI services using Azure AI Inference (GitHub models) models.
- **Ollama AI Chat** (`CrestApps.OrchardCore.Ollama`): AI-powered chat using Ollama service.

### Welcome Message Behavior

When an AI profile has a **Welcome Message** configured, it is displayed as placeholder text for new sessions. It is not automatically added to the model conversation history.

If **Start the conversation automatically** is enabled on the profile, the welcome message is ignored for new sessions. The opening message is now saved lazily: Orchard creates and persists the chat session only after the visitor sends the first real message, then the configured assistant **Opening message** is inserted ahead of that first user prompt in the stored conversation history.

This avoids creating empty anonymous chat sessions just because a page or widget loaded.

### Chat Mode

AI Chat supports three chat modes that control how users interact with the AI. The **Chat mode** dropdown appears on the AI Profile editor (and AI Profile Template editor for Profile source templates) only for profiles saved with the type **Chat**.

| Mode | Description | UI Element |
| --- | --- | --- |
| **Text only** (default) | Standard text-based chat. Users type prompts and receive text responses. | — |
| **Audio input** | Adds a microphone button for speech-to-text dictation. Users speak their prompts, review the transcribed text, and click send manually. | Microphone button |
| **Conversation** | Two-way voice interaction the user switches on and off beside an ordinary message box. Starting a session hands the turn to speech; ending it gives the message box back, and both kinds of turn land in the same thread. | Soundwave button |

How each mode looks and works for the person chatting is described in [Talk instead of type](../user-manual/ai/chat.md#talk-instead-of-type).

#### Prerequisites

- **Audio input** requires a **Default Speech-to-Text Deployment** configured in **Settings** → **Artificial intelligence** → **Default deployments** (any deployment supporting the `ISpeechToTextClient` interface, such as Azure Speech or OpenAI Whisper).
- **Conversation** is carried by a realtime (speech-to-speech) deployment when one resolves — the profile's own **Conversation deployment**, then the site's default realtime deployment, then the first realtime-capable deployment. See [Realtime Voice](realtime-voice.md). When none resolves it falls back to the client-driven speech-to-text plus text-to-speech cascade, which requires both a **Default Speech-to-Text Deployment** and a **Default Text-to-Speech Deployment**.
- Optionally, set a **Default Text-to-Speech Voice** in **Settings** → **Artificial intelligence** → **Default deployments**. This voice is used when no profile-specific voice is selected.
- If an AI Profile leaves its chat model set to **Default deployment**, chat sessions use **Default Chat Deployment** from **Settings** → **Artificial intelligence** → **Default deployments** after checking the connection-level default.

#### Configuring Chat Mode

Chat mode is set per profile, in the **Deployments and interactions** card (see [AI profiles](../user-manual/ai/profiles.md#deployments--interactions)). The **Conversation deployment** and **Voice** fields are always shown: the chat uses them when **Conversation** is selected, and the phone calls the profile answers or places always use them. The voices are fetched from the model that will speak — the resolved realtime deployment's own voices, or the text-to-speech provider's when the conversation runs as the cascade. If no voice is selected, the default voice from site settings (or the provider's default) is used.

The **Chat deployment** is a separate question: it names the text model the profile talks to, and it answers typed messages including those typed during a voice conversation. Its picker lists text-capable deployments only.

Once configured, the selected chat mode applies to all chat UIs associated with that profile:

- Admin session chat
- Frontend widget
- Admin widget

#### Runtime behavior

- **Audio input** streams the recorded audio to the server over SignalR in chunks of approximately one second. The server transcribes it with the configured speech-to-text provider and streams the transcript back as it becomes available, so words appear while the user is still speaking. The final transcript is placed in the input field for review; it is not sent automatically.
- **Conversation** keeps the audio stream open for continuous back-and-forth. Each recognized utterance is added to the chat as a user message and sent automatically. The response streams as text and is synthesized to speech at the same time. Speech from the user while the AI is responding interrupts the current response (text and audio), and the new prompt is processed instead. Sending a typed message ends any live voice session first, so the two kinds of turn take turns rather than overlapping.

:::info
If the speech-to-text service encounters an error (e.g., authentication failure), the error is reported immediately and the recording stops automatically — the microphone button resets so you can try again.
:::

:::info
Text-to-speech synthesis occurs after the full response text has been received — it does not interrupt or delay the text streaming experience.
:::

### Text-to-Speech Playback

Even when a profile is not using the full **Conversation** chat mode, on-demand text-to-speech playback can add a **Read aloud** button to each AI-generated message.

#### Enabling TTS Playback

TTS playback can be enabled at two levels:

- **Site level (Chat Interactions)**: **Enable text-to-speech playback** in the **Chat interactions** section of **Settings** → **Artificial intelligence** enables playback across all Chat Interaction sessions.
- **Profile level**: **Enable text-to-speech playback** on the AI Profile editor enables playback for all chat UIs associated with that specific profile.

#### Prerequisites

- A **Default Text-to-Speech Deployment** must be configured in **Settings** → **Artificial intelligence** → **Default deployments**.
- The playback feature works with any chat mode (Text only, Audio input, or Conversation). In Conversation mode, TTS is already built-in and always active, so the per-message playback button is hidden.

#### Behavior

When a user clicks the playback button on a message, the text is sent to the configured TTS provider and audio is streamed back to the browser. Starting another message's playback stops the current one. The chat hub reads aloud only for a profile with **Enable text-to-speech playback** on or in Conversation mode, counts each read-aloud against the profile's message limit, and refuses a text longer than 10,000 characters. See [Listen to an answer](../user-manual/ai/chat.md#listen-to-an-answer) for what the user sees.

### Session document uploads

Session uploads require the **AI Documents for Chat Sessions** feature (`CrestApps.OrchardCore.AI.Documents.ChatSessions`) and are opted in per profile with **Allow session document uploads** and **Allow session image uploads**. Image uploads also need a vision deployment. How users attach files is described in [Attach files to a chat](../user-manual/ai/chat.md#attach-files-to-a-chat).

If a profile allows session document uploads or session image uploads, the chat UI keeps restored widget sessions aligned with the current profile before uploading files. This avoids sending attachment requests through a different profile.

Session uploads are not offered in a chat embedded in a frame on another site. The upload and remove routes need Orchard Core's antiforgery cookie, which is `SameSite=Strict`, and a browser never stores such a cookie in a cross-site frame. So a page the browser loads into a frame of another site (its `Sec-Fetch-Site` is `cross-site` and its `Sec-Fetch-Dest` is `iframe`) gets a chat with no attachment bar, and no antiforgery cookie is issued there, which would also add `X-Frame-Options: SAMEORIGIN` to the page. The same chat served on the site itself, or framed by a page of the same site, keeps its uploads.

The admin and frontend chat widgets restore their saved toggle and panel positions before the chat app finishes initializing.

The admin session chat and both widgets show a compact **Supported formats** note above the input attachment bar. Document extensions follow the profile's **Allow session document uploads** setting, and image extensions only appear when **Allow session image uploads** is enabled and a vision deployment is available.

The module packages the upstream CSS source maps for the main chat UI and widget styles alongside the compiled assets, so browser developer tools can resolve `ai-chat.css.map` and `chat-widget.css.map` without 404 warnings. The chat UI scripts and styles come from the `@crestapps/ai-chat-ui` npm package and are copied into the module's `wwwroot`.

By default, session-document uploads are stored on the local file system through the shared AI Documents storage pipeline. If you want widget uploads stored in Azure Blob Storage instead, enable `CrestApps.OrchardCore.AI.Documents.Azure` and configure it as described in [AI Documents - Azure Blob Storage](./documents/azure-blob-storage.md).

### Citations and references

When a chat response includes document markers such as `[doc:1]`, the AI Chat UIs convert them into superscript citations and render a linked reference list below the assistant message when a resolver can provide a URL for the reference.

This linked citation rendering applies consistently across the admin chat UI, the admin widget, and the frontend widget.

### Sending Messages While the AI Answers

The AI chat page, the admin widget, the frontend widget and Chat Interactions no longer lock the message box during an answer. A message sent meanwhile waits on a card above the message box and is sent when the answer is complete. **Send now** on a card delivers it at once: while the AI works with its tools it joins the answer at its next step, and while the AI writes, the answer is stopped and the message is answered next. A stopped answer stays in the conversation, marked as stopped, and an answer goes on on the server when the page is reloaded or closed. What a user does with it is in the User Manual under [Send messages while the assistant answers](../user-manual/ai/chat.md#send-messages-while-the-assistant-answers), and how it works is in the CrestApps.Core docs under [AI chat concepts](https://core.crestapps.com/docs/core/chat).

For developers:

- **The script.** The queue is the `chat-queue` script resource of the Resources module (`window.CoreAIChatQueue`, from `@crestapps/ai-chat-ui`). `AIChatApp` and `ChatInteractionApp` depend on it, so every chat surface loads it. A chat without it takes one message at a time.
- **Texts.** `ChatQueueTexts` passes the texts of the cards (`queueLabels`) and the line under a stopped answer (`stoppedLabel`) in the user's language. `AIChatUIConfiguration` adds them to the AI chat and its widgets, and the Chat Interactions view adds them itself.
- **Stopped answers.** `AIChatSessionPrompt.IsStopped` and `ChatInteractionPrompt.IsStopped` are sent to the page as `isStopped`, also by `GET api/ai/chat/session`. A message template of your own shows the line with `v-if="message.isStopped"` and `{{ stoppedLabel }}`.
- **Hub methods.** `SteerRun`, `WithdrawSteer`, `WatchAnswer` and `StopAnswer` come from the CrestApps.Core hubs and check access to the session or interaction like the other methods.
- **Session handlers.** `MessageCompletedAsync` runs once for a complete answer, which can now follow several user messages. A stopped answer runs no handler; its messages come with the next complete answer. The **AI Conversation Turn** workflow event reports each of them once: the session keeps `ReportedConversationTurns`, the last message it reported.

### Admin Chat User Interface

The admin chat page is served at `ai/chat/session/{profileId}/{sessionId?}`, and the chat history at the profile's **View chat history** action. Deleting one session requires `DeleteChatSession`; deleting all of a profile's sessions requires `DeleteAllChatSessions`. Both are granted to the Administrator role by default.

<YouTube video="ai-chat" title="Video of opening a chat with a profile on the admin chat page, asking a question and a follow-up, and finding it in Chat History" start={108} end={163} />

### Invoking Utility and Agent Profiles

For **Utility** and **Agent** profile types, the AI profile list includes an **Invoke profile** action (route `ai/chat/test/{profileId}`, requires `QueryAnyAIProfile`). It opens a single-response screen that keeps no chat session, history, metrics or ratings. See [Try out a utility or agent profile](../user-manual/ai/chat.md#try-out-a-utility-or-agent-profile).

---

### Admin Chat Widget

| | |
| --- | --- |
| **Feature Name** | AI Chat Admin Widget |
| **Feature ID** | `CrestApps.OrchardCore.AI.Chat.AdminWidget` |

Provides a floating AI chat widget on every admin page, allowing users to interact with a predefined AI profile.

The widget is configured in the **Admin widget** section of **Settings** → **Artificial intelligence** (stored as site settings, editable with the **Manage AI profiles** permission): the chat profile, the maximum number of history sessions (1–50, default 10), the display style (`Floating`, the default, or `Offcanvas`, a full-height side panel docked to the end edge of the screen), the primary color (default `#41b670`), and whether it tells the AI which page the user is on (on by default; see [Page context](#page-context)). It renders on every admin page for signed-in users who are authorized to query the selected profile, and it stores its position, size, open state and current session in the browser's local storage.

<YouTube video="ai-admin-assistant-side-panel" title="Video of the admin assistant as a side panel" />

Setting it up and using it are described in [Chat widgets](../user-manual/ai/chat-widgets.md#turn-on-the-admin-chat-widget).

:::tip[Pro Tip]
It's best to enable **Orchard Core AI Agent** (i.e., `CrestApps.OrchardCore.AI.Agent`). Then when creating a profile, select the tool capabilities the profile needs to perform tasks on your website.
:::

---

### AG-UI: the assistant works on the page with the user

<YouTube video="ai-chat-approvals-and-page-context" title="Video of the tool cards, the approvals and the page context of the admin widget" />

The chat page, the admin widget, the frontend widget and the profile test page run the chat as an [AG-UI](https://docs.ag-ui.com) agent, over CrestApps.Core's AI chat hub (`RunAgent`). Nothing needs to be turned on. The user sees what the assistant does and keeps control of it:

- **Tool calls.** Each tool the assistant calls shows as a card in its message, with the tool's title, its input and its result, while it runs and after the chat reloads. The cards use the titles the tools are registered with (`.WithTitle(...)`), and every text is localized through `AIChatUIConfiguration`.
- **Tool approvals.** Tools that delete, send outside the site, or change access, sign-in or what the site runs ask the user first (see [Tool approvals](#tool-approvals)).
- **Page context.** The admin widget tells the assistant which page the user is on (see [Page context](#page-context)).
- **Page tools.** With the [WebMCP](mcp/webmcp.md) module and a profile that has **Allow page tools**, the assistant reads the page, outlines the field, button or record it means, fills in forms, opens other pages of the site, and saves a form once the user allows it. While something is outlined, the answer shows a **Clear highlight** button.

#### Tool approvals

A tool registered with `.RequireApproval()` does not run until the user answers. The run ends with an interrupt, the tool card shows **Allow** and **Deny**, and the answer starts a new run that makes the call, or tells the assistant it was denied. The tool's [access rule](tools.md#who-may-call-a-tool) is still checked before it runs. Where nobody can answer, such as in an SMS or voice conversation, a workflow or an MCP client, a tool that asks does not run.

Most **Orchard Core AI Agent** tools ask first because of their kind: they delete something (Destructive), send something outside the site or call a paid service (External), or change access, sign-in, secrets or what the site runs (Security). [AI Tools](tools.md) marks each tool that asks, and the card shows the tool's title, such as **Delete content item**. Mark your own tools the same way, and declare who may call them, because a tool without a rule is refused:

```csharp
services.AddCoreAITool<ArchiveOrdersTool>(ArchiveOrdersTool.TheName)
    .WithTitle(S["Archive Orders"])
    .RequirePermission(OrdersPermissions.ManageOrders)
    .RequireApproval()
    .Selectable();
```

WebMCP page tools marked `consequentialHint` ask too, such as the one that saves the form on the page, unless the profile has **Allow consequential page tools**. The card of that tool also shows **What changes**: every visible field that changed, with its old and its new value. When the page changes before the user answers, nothing is saved and the card asks again. See [Saving a form](mcp/webmcp.md#saving-a-form).

#### Page context

With each message, the admin widget sends the page title and address, the text the user selected, and what the page is about:

| Context | Added by |
| --- | --- |
| The content item being edited or viewed (title, content type, id, published or draft), or the content type being created | `ContentItemPageContextProvider`, when Orchard Core's **Contents** feature is on |
| The site name and tenant | `SitePageContextProvider` |

The model reads it as data, never as instructions: at most 10 entries from the providers, of at most 1,000 characters each. **Tell the AI which page the user is on** in the **Admin widget** settings (`AIChatAdminWidgetSettings.SendPageContext`, on by default) turns all of it off.

A module adds the context of the concept it owns with an `IAIChatPageContextProvider`. Providers run when the widget renders, once per admin page, so read only what the page already loaded or what a cached service answers:

```csharp
public sealed class OrderPageContextProvider : IAIChatPageContextProvider
{
    public async Task PopulateAsync(AIChatPageContext context)
    {
        if (context.GetRouteValue("area") == "MyCompany.Orders" && context.GetRouteValue("orderId") is { } orderId)
        {
            context.Add("Order being edited", $"Order {orderId}");
        }
    }
}

// In the startup of the feature that owns orders:
services.AddScoped<IAIChatPageContextProvider, OrderPageContextProvider>();
```

#### Runs that continue on the next page

When the assistant opens another page with `page_navigate`, or saves a form that loads one, its turn ends there, and the widget on the new page continues it with that page's tools, up to five pages in a row. Then the assistant asks whether to go on, with a **Keep going** button. The next message the user sends starts a new chain. A run also keeps going on the server for two minutes after its page closed, so its answer is saved and shown on the next page.

#### The AG-UI endpoint

With the **AI Chat API** feature (`CrestApps.OrchardCore.AI.Chat.Api`), any AG-UI client, such as a CopilotKit front end, runs the chat profiles over HTTP: `POST /api/ai/v1/agui` with a `RunAgentInput`, answered with the run's events as Server-Sent Events. Send the profile id in `forwardedProps.profileId` and the chat session id in `threadId` (empty starts a session). The caller authenticates like the other AI APIs, with an [AI API key](conversations-api.md#api-keys) whose areas include `ai.chat` (in the `X-Api-Key` header or as a bearer token) or an OpenID bearer token, and gets 401 otherwise. A key or token whose areas leave out `ai.chat` gets 403, and each caller shares the completion API's quota of model calls (attempt policy `ai-api-completions`) and its `ai-completion` rate-limit group. The chat hub then authorizes the profile and the session as it does for the widget. The endpoint reads JSON only, so it needs no antiforgery token.

An AG-UI client can declare tools of its own, which it runs itself (in the browser for a web page). The model is offered them only by a chat profile whose **Allow tools declared by the browser** box (on its **Tools of the client** card, `AIClientToolSettings.AllowClientTools` in its settings) is ticked. It is off by default, including for existing profiles. Turn it on only for a client you trust: the client decides what those tools do. Profile templates have the same box and give it to the profiles made from them.

### Frontend Chat Widget

A **frontend chat widget** is available to add to your site's public-facing pages using the Orchard Core Widgets system. The module registers the `AIChat` widget content type (displayed as **Artificial Intelligence Chat**) with the `AIProfilePart`, when the **Widgets** feature (`OrchardCore.Widgets`) is enabled. The part stores the chat profile and the number of history sessions to show; the history list is only populated for authenticated visitors.

The widget is only rendered for visitors who are authorized to query its profile, so grant the `Anonymous` role the per-profile `QueryAIProfile_{profileName}` permission for a public assistant.

Placing the widget in a layer through the admin UI is described in [Add a chat box to your website](../user-manual/ai/chat-widgets.md#add-a-chat-box-to-your-website).

The frontend widget also normalizes theme paragraph spacing inside rendered chat messages so theme-level `p` margins and padding do not add extra blank space above or below each response.

Frontend widgets also work with the shared anonymous-visitor protection flow:

- Anonymous visitors receive a stable first-party visitor cookie for more accurate unique-visitor analytics.
- Chat message throttling and anonymous session-start throttling use that visitor identity together with the configured remote-address mode.
- Widgets no longer auto-create sessions on page load just because a profile has an opening message.
- **Settings** → **Artificial intelligence** includes **Prompt security** and **Anonymous visitor identity** sections so operators can tune rate limits, prompt filtering, and remote-address handling.

---

### Security and Visitor Identity Settings

Both the admin widget and the frontend widget share a common protection layer that guards against prompt injection, prompt leakage, abusive traffic, and anonymous session churn. These options are configured per tenant under **Settings** → **Artificial intelligence**, and require the **Manage AI Profiles** permission.

Saving either section may restart the tenant so the updated options take effect.

#### Prompt Security

The **Prompt security** section tunes the shared AI chat protections.

| Setting | Default | Description |
| --- | --- | --- |
| Enable injection detection | Enabled | Blocks known prompt-injection and instruction-override patterns before they reach the model. |
| Enable output filtering | Enabled | Filters generated responses for leaked system prompts, tool details, and unsafe disclosures. |
| Enable security preamble | Enabled | Prepends a hardened security instruction to chat system prompts. |
| Enable input delimiters | Enabled | Wraps user input with clear boundaries so the model can distinguish user text from system instructions. |
| Enable audit logging | Enabled | Records prompt security decisions for diagnostics and abuse investigations. |
| Maximum prompt length | `8000` | Prompts longer than this character count are rejected. Must be between `1` and `100000`. |
| Blocking threshold | `High` | Prompts classified at or above this risk level (`None`, `Low`, `Medium`, `High`, `Critical`) are blocked. |
| Maximum messages per window | `20` | How many chat messages one rate-limit partition can send within the message window. Governs authenticated callers, and anonymous callers only when no anonymous message tiers are configured. Set to `0` to disable message throttling. |
| Message rate-limit window (seconds) | `60` | Duration of the shared chat message rate-limit window. Must be between `1` and `86400`. |
| Anonymous message rate-limit tiers | `5, 00:00:30`<br />`30, 00:05:00`<br />`150, 01:00:00`<br />`500, 1.00:00:00` | Multi-tier sliding-window message limits applied to anonymous callers only. Leave blank to fall back to the single message window above. |
| Maximum anonymous sessions per window | `20` | Limits how many new anonymous chat sessions can be started within the anonymous session window. Used only when no anonymous session-start tiers are configured. Set to `0` to disable anonymous session-start throttling. |
| Anonymous session window (seconds) | `600` | Duration of the anonymous chat session-start rate-limit window. Must be between `1` and `86400`. |
| Anonymous session-start rate-limit tiers | `5, 00:00:30`<br />`10, 00:05:00`<br />`150, 01:00:00`<br />`500, 1.00:00:00` | Multi-tier sliding-window session-start limits applied to anonymous callers only. Leave blank to fall back to the single session window above. |

Message and session-start throttling are keyed by the resolved visitor identity (authenticated user id or anonymous visitor id) together with the configured remote-address mode described below. Authenticated callers are additionally keyed by their network address, so signing out does not shed the per-address allowance.

When a visitor is throttled while starting a new chat, the message shown to them is deliberately generic and discloses neither the configured limit, the current count, nor the retry delay, since those values would let an abuser tune their traffic to sit just under the throttle.

##### Anonymous rate-limit tiers

The two tier fields accept one tier per line in the form `limit, window`, where the window is a .NET `TimeSpan` such as `00:00:30`, `01:00:00`, or `1.00:00:00` for a day. A request is throttled when it would exceed **any** configured tier, which lets a short burst tier sit alongside longer sustained tiers. Blank lines are ignored, and clearing the field falls back to the single-window limits above. Tiers apply to anonymous callers only — authenticated callers are always governed by **Maximum messages per window** and **Message rate-limit window**.

:::caution[Tiers take precedence over the single-window values]
The single-window settings are **fallbacks used only when the matching tier field is empty**. Because the shipped defaults populate both tier fields, lowering **Maximum anonymous sessions per window** on its own has **no effect**.

For example, setting **Maximum anonymous sessions per window** to `5` while the default `10, 00:05:00` tier is still present throttles anonymous visitors at **10**, not `5`. To make the single-window value authoritative, clear the tier field; to tighten the limit while keeping tiers, lower the relevant tier instead. The same applies to **Maximum messages per window** for anonymous callers.
:::

##### Per-profile throttle overrides

The six anti-spam **throttle** limits above are site-wide defaults. Individual AI profiles can raise or lower them for their own use case from the **Prompt security** card on the **Content** tab of the AI Profile editor, and AI profile templates (source `Profile`) can seed the same overrides so a template acts as a reusable throttle preset.

| Override | Behavior |
| --- | --- |
| Maximum messages per window | When left blank, inherits the site default. Set to `0` to disable message throttling for this profile only. |
| Message rate-limit window (seconds) | When left blank, inherits the site default. Must be between `1` and `86400`. |
| Anonymous message rate-limit tiers | When left blank, inherits the site tiers. Enter one tier per line as `limit, window` to replace them for this profile. |
| Maximum anonymous sessions per window | When left blank, inherits the site default. Set to `0` to disable anonymous session-start throttling for this profile only. |
| Anonymous session window (seconds) | When left blank, inherits the site default. Must be between `1` and `86400`. |
| Anonymous session-start rate-limit tiers | When left blank, inherits the site tiers. Enter one tier per line as `limit, window` to replace them for this profile. |

Each tier field also has a **Do not use tiered ... limits for this profile** checkbox. The three states are:

| Tier field | Checkbox | Result |
| --- | --- | --- |
| Blank | Unchecked | Inherits the site tiers. |
| One tier per line | Unchecked | Uses the profile's tiers instead of the site tiers. |
| Blank | Checked | Opts this profile out of tiered limits entirely, falling back to the profile's single-window values. |

Filling in the tiers *and* checking the box is rejected, because one of the two would have to be silently discarded.

The same precedence trap applies per profile: while a profile inherits or defines tiers, its **Maximum anonymous sessions per window** override is ignored. Check the box to make the single-window overrides authoritative for that profile.

Each override is optional and independent: an unset field always falls back to the corresponding site-wide default, so a profile can override only the message limit while still inheriting the anonymous session limits. Overrides are stored on the profile settings and applied by the chat message and session-start rate limiters. When a profile is created from a profile-source template, the template's throttle overrides are copied onto the new profile. The higher-level prompt-injection, output-filtering, and prompt-length guards remain site-wide only and cannot be overridden per profile.

#### Anonymous Visitor Identity

The **Visitor identity** section controls how anonymous widget visitors are tracked for unique-visitor analytics, abuse controls, and optional remote-address storage. Anonymous visitors receive a stable first-party cookie during page load so repeat visits are recognized as the same visitor instead of a new one for each chat session.

That identity is also what a visitor's chat history is listed by: an anonymous visitor sees the sessions their own cookie owns, exactly as a signed-in user sees theirs. A visitor whose cookie has not been issued yet, or whose browser refuses it, has no history to list.

| Setting | Default | Description |
| --- | --- | --- |
| Visitor cookie name | `crestapps-ai-visitor` | Stable first-party cookie used to identify anonymous visitors across chat sessions. |
| Cookie lifetime (days) | `180` | How long the anonymous visitor cookie remains valid before a new visitor identity is issued. Must be between `1` and `3650`. |
| Allow cross-site embedding | Off | Writes the cookie `SameSite=None; Secure` so it survives inside a frame on another site. See below. |
| Partition the cookie per embedding site | On | Adds the `Partitioned` attribute (CHIPS) while cross-site embedding is on. |
| Remote address storage mode | `Hashed` | How the remote address is captured. See the modes below. |

Turn **Allow cross-site embedding** on only when the chat is embedded in a frame on another site, such as the external chat widget. The cookie is otherwise written `SameSite=Lax`, which a browser refuses in a third-party context and reports as "Cookie 'crestapps-ai-visitor' has been rejected because it is in a cross-site context". Every request from inside the frame then looks like a brand new visitor: the conversation does not survive a page load, and the visitor rate-limit partition never accumulates, so throttling falls back to the coarser network-address, session, and connection keys. The cookie stays `HttpOnly` either way, and it identifies a visitor rather than authenticating one, so it grants no privilege of its own.

`SameSite=None` is only legal together with `Secure`, and a `Secure` cookie never reaches a plain HTTP page, so a request that did not arrive over HTTPS keeps the `SameSite=Lax` cookie rather than losing it altogether.

Leave **Partition the cookie per embedding site** on unless a deployment needs one identifier across sites. `SameSite` is not part of a cookie's identity key, so without partitioning the cookie written inside a frame replaces the first-party cookie of the same name and downgrades that one to `SameSite=None` everywhere. Partitioning also keeps the cookie working in browsers that are phasing out unrestricted third-party cookies, and gives a visitor a separate identifier per embedding site, which is what per-site abuse control wants.

The **Remote address storage mode** supports the following values:

- **Disabled** &mdash; do not capture or persist any remote-address data.
- **Hashed** (recommended) &mdash; store only a keyed hash of the remote address for privacy-first abuse controls.
- **Plain text** &mdash; store the remote address in plain text for operational controls such as blocklists.
- **Encrypted** &mdash; store the remote address encrypted at rest with Data Protection while still using a keyed hash for throttling keys.

:::warning
The hash is an HMAC with a random key that each tenant makes once and keeps in its database, protected by ASP.NET Core Data Protection. The key is loaded just after the request that starts the tenant ends. When the Data Protection keys that protected it are missing, for example after restoring the database on another machine or on servers that don't share their keys, the tenant makes a new key and the chat keeps working, but hashes stored before that, such as older sessions' address hashes and address rate limits, stop matching. Visitors still find their own sessions, which are tied to their cookie, not to the hash. Persist the Data Protection key ring, and share it between every instance of the site.
:::

:::info
The remote address is the connection's remote IP address; a client's `X-Forwarded-For` header is never read, so a visitor cannot pick the address the chat limits count. An IPv6 visitor is counted by its /64 network. When running behind a reverse proxy, enable Orchard Core's **Reverse Proxy** feature and list only your own proxies, so the connection carries the visitor's address instead of the proxy's.
:::

---

### Chat Analytics

| | |
| --- | --- |
| **Feature Name** | AI Chat Session Analytics |
| **Feature ID** | `CrestApps.OrchardCore.AI.Chat.Analytics` |

Provides comprehensive analytics and reporting for AI chat sessions, including conversation metrics, performance tracking, user segmentation, and feedback analysis.

For complete documentation, see the [AI Chat Session Analytics](./chat-analytics.md) guide.
