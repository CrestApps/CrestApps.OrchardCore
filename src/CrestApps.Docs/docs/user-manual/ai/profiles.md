---
sidebar_label: AI Profiles
title: AI Profiles
description: Create an AI assistant from a starting point or from scratch, and set its instructions, model, voice, knowledge, tools and reports.
technical_manual:
  - ai/overview
  - ai/chat
  - ai/personas
  - ai/profile-templates
  - ai/realtime-voice
---

An **AI profile** is one AI assistant or task with its own name, instructions, model, knowledge and tools. Every chat, chat widget, AI text or phone conversation and AI workflow task runs on a profile. Create one profile per job, for example a *Website assistant* for visitors, a *Policy helper* for staff, and a *Chat summarizer* that works in the background.

| | |
| --- | --- |
| **Menu** | **Artificial Intelligence** → **Profiles** |
| **Permission** | Manage AI profiles |
| **Feature** | AI Services; chat profiles also need AI Chat |

<AskYourAdmin />

Before you create a profile, an administrator must connect at least one AI provider and add a chat deployment. See [Connections and deployments](connections.md).

<YouTube video="ai-profiles-personas-templates" title="Video overview of AI profiles, personas and templates" />

The video covers why each assistant is described once, how profiles, personas and templates fit together, and each task below.

## Profile types

| Type | What it is for |
| --- | --- |
| **Chat** | An assistant people talk to: on its chat page, in a chat widget, or in automated text and phone conversations. |
| **Utility** | A task that runs in the background, for example from a [workflow](workflows.md), such as summarizing or classifying text. It has no chat page. |
| **Template generated prompt** | A ready-made prompt that runs against an existing chat, such as "Summarize this conversation". It appears in the wrench menu beside the chat's message box. |
| **Agent** | A specialist that other assistants can call for help, such as a research or writing agent. See [Tools and agents](tools-and-agents.md#agents). |

## Create a profile

<YouTube video="ai-profiles-personas-templates" title="Video of starting a profile from the New AI Profile picker" start={124} end={200} />

1. Open **Artificial intelligence** → **Profiles** and click **Add profile**. The **New AI profile** picker opens.
2. Pick a starting point and click its **Start** button, or pick **Blank profile** to fill in everything yourself.
3. For a starting point, complete the short setup step and click **Create profile**. For a blank profile, fill in the editor and click **Save**.

When a site has no profiles yet, the empty list shows a **Choose a starting point** button that opens the same picker.

### Pick a starting point

![The New AI Profile picker, with a filter box and categories on the left and a card for each starting point](/img/docs/ai-profile-new-picker.png)

- **Blank profile** is always the first card. It opens the full editor with nothing filled in.
- Every other card is a ready-made starting point. It shows a title, a description, the kind of profile it creates (**Chat**, **Utility**, **Agent**) and a **Start** button.
- Type in **Filter** to narrow the cards, or pick a category on the left. **All** shows everything again.
- A card that needs a feature that is not turned on is greyed out with "Enable *feature name* to use this." Ask your administrator to turn the feature on.

The site comes with these starting points (some only when their feature is on):

| Category | Starting points |
| --- | --- |
| **Talk to people** | **Website assistant** (a friendly assistant for your site's visitors), **Answers from your docs** (answers from documents you upload), **Guided intake** (collects details from a visitor step by step) |
| **Office work** | **Office assistant** (does daily office work, such as invoices, orders, stock, customers, tickets, appointments and reports, for your staff) |
| **Do work in the background** | **Background summarizer** (a utility profile) |
| **Text messaging** | **Qualify leads by text**, **Customer care by text** |
| **Phone calls** | **Answer calls at the front desk**, **Qualify leads by phone**, **Confirm appointments by phone** |
| Agent categories, such as **Research**, **Content** and **Analysis** | Building-block agents such as **Research Agent**, **Writer Agent**, **Summarizer Agent**, **Data Analyst Agent**, **Reviewer Agent**, **Code Assistant Agent**, **Executor Agent** and **Planner Agent** |

Profile templates that your team creates under **Artificial intelligence** → **Templates** also get a card. See [Templates](prompt-templates.md).

### Set it up

![The setup step, showing the chosen starting point above the Title, Technical name and Chat deployment fields](/img/docs/ai-profile-new-setup.png)

| Field | What it does |
| --- | --- |
| **Title** | The name people see. It starts with the starting point's name. |
| **Technical name** | A unique name used behind the scenes. It follows the title as you type, and cannot be changed later. |
| **Chat deployment** | The model the profile talks to. Leave **Default** to use the site's default chat deployment. A warning shows when the site has no default. |

Click **Create profile**. The profile is saved at once and opens in the full editor with the note "Everything below is optional". Click **Back** to return to the picker.

After you create one of these, finish it in the editor:

- **Answers from your docs**: upload your documents on the **Knowledge** tab.
- **Guided intake**: choose the details it collects under **Enable data extraction** on the **Data processing and metrics** tab.
- **Office assistant**: check the **Agents** on the **Capabilities** tab. It gets the agents of the features that are on, and a notice names the ones it left out; when you turn one of their features on later, tick its agent here. Untick the agents for work it should not do. Your staff open it under **Artificial intelligence** in the admin menu. **Give their roles the agents they may use**: each agent needs **Access AI agent - *agent name*** under **Access control** → **Roles**, besides the permissions for the work itself, such as viewing invoices. Without it the assistant can't help them. See [Who can use agents](tools-and-agents.md#who-can-use-agents).
- **Text messaging** and **Phone calls** starting points: add your business name to the **Opening message**, and fill in the **About the business** part of the **System instructions**. Until you do, the assistant treats anything in square brackets as unknown and offers a follow-up from your team instead of guessing. Then choose the profile where the conversations start, as described in [Automated AI SMS and Voice](../automated-ai.md).

![The office assistant in five steps: its card in the picker, the setup step, its agents on the Capabilities tab, the chat with an answer about overdue invoices, and the same chat on a phone](/img/docs/ai-office-assistant.png)

## Edit, clone and delete

<YouTube video="ai-profiles-personas-templates" title="Video of profile types, cloning and the profile list" start={313} end={372} />

- Click **Edit** on a profile to change it, then **Save**.
- Open the profile's **Actions** menu and choose **Clone** to start a new profile from a copy. The copy opens unsaved, named "Copy of" the original; check its title and technical name, then **Save**.
- **Actions** → **Delete** removes a profile after you confirm. Profiles marked **System** cannot be deleted.
- To delete several profiles, tick them, then choose **Actions** → **Delete** above the list.

The **Actions** menu also has **New chat**, **View chat history** and **Delete chat history** for chat profiles, and **Invoke profile** for utility and agent profiles. See [Chat with an AI assistant](chat.md).

## The profile editor

<YouTube video="ai-profiles-personas-templates" title="Video of the cards and tabs of the profile editor" start={200} end={313} />

The editor opens on the **Content** tab, a page of collapsible cards with the main settings: **General**, **Deployments and interactions**, **Instructions**, **Parameters** and **Prompt security**. Other settings sit on the **Capabilities** and **Data processing and metrics** tabs, and on a **Knowledge** tab when document or data source features are on. Some fields only appear for some profile types, or when a feature is turned on.

### General

| Field | What it does |
| --- | --- |
| **Title** | The name people see. Required. |
| **Technical name** | A unique name used behind the scenes. Set once, when you create the profile. |
| **Orchestrator** | The engine that plans the answer and decides which tools to use. Shown only when your site has more than one, for example a GitHub Copilot or Claude engine. Leave the default unless you were told otherwise. |
| **Profile type** | **Chat**, **Utility**, **Template generated prompt** or **Agent** (see [Profile types](#profile-types)). |
| **Description** | Agents only, required. Tells other assistants what this agent does, so they know when to call it. |
| **Availability** | Agents only. **On demand** (included only when it matches what the user asks) or **Always available** (included in every AI request, which uses more tokens and costs more). |
| **Title type** | Chat only. Use the first question as the chat title, or let the AI generate a title from it. |
| **Start the conversation automatically** | Chat only. The assistant speaks first. Then you write an **Opening message** instead of a **Welcome message**. Automated text and phone conversations only offer profiles with this turned on. |
| **Welcome message** | Chat only. Text shown in an empty chat before the user types, for example "Hi! Ask me about our products." |
| **Opening message** | Chat only, when the assistant starts the conversation. The first message the assistant sends. Required in that case. |
| **Prompt subject** | Template generated prompt only. A title shown as the header of each answer the prompt produces. |
| **Show on admin menu** | Chat only. Adds the assistant to the **Artificial Intelligence** menu, so people can open its chat page. On by default for new chat profiles. |
| **Initial response handler** | Shown only when your site has other handlers, such as a live agent platform. **Default (AI)** lets the AI answer new chats; another handler sends the messages of a new chat to that system instead. |

When the **Orchestrator** is GitHub Copilot or Claude, a configuration block appears with a model picker, an **Effort level** (**Default**, **Low**, **Medium**, **High**) and, for Copilot, a **Sign in with GitHub** button and **Allow all tool executions**. Your administrator sets these engines up first under **Settings** → **Artificial intelligence**.

### Deployments & Interactions

| Field | What it does |
| --- | --- |
| **Chat deployment** | The model the profile talks to. **Default** uses the site default. It also answers typed messages during a spoken conversation. |
| **Model parameters** | Options the chosen model supports, such as reasoning effort. **Use deployment default** keeps the model's own setting. |
| **Chat mode** | Chat only. **Text only** (typing), **Audio input** (adds a microphone to dictate) or **Conversation** (adds spoken back-and-forth). Shown only after the profile is saved as a chat profile and the site has a speech model. |
| **Conversation deployment** | Chat only. The voice model that carries the profile's spoken conversations: in the chat when the chat mode is **Conversation**, and on every phone call the profile answers or places. Leave it empty to use the site's default realtime deployment. |
| **Voice** | Chat only. The voice the assistant speaks with, in the chat's **Conversation** mode and on phone calls. **Default voice** uses the site's default. When the list of voices can't be loaded, the voice the profile has stays selected. |
| **Enable text-to-speech playback** | Adds a **Read aloud** button to every answer. |
| **Utility deployment** | A smaller, cheaper model for side jobs, such as planning and working out what the user wants. Leave it on the default unless told otherwise. |

The deployment fields are hidden when a GitHub Copilot or Claude orchestrator is chosen, because those engines pick their own model.

### Voice & Speech

How the profile sounds and listens on phone calls and in spoken chats. A setting the voice or recognition provider does not support is ignored.

| Field | What it does |
| --- | --- |
| **Speaking rate** | From 0.5 to 2; 1 is normal. Empty uses the voice's own pace. |
| **Emotion** | The emotion the voice speaks with, such as *calm* or *friendly*, where the provider supports it (Cartesia). |
| **Pronunciations** | One `word = how to say it` per line, such as `CrestApps = Crest Apps`. Start a line with `!` to match the word's case. |
| **Fallback voice** | The text-to-speech deployment used when the first one fails during a call. |
| **Boosted keywords** | Names and terms recognition should listen for, one per line. |
| **Recognition languages** | The languages recognition listens for, such as `en-US, es-US`. |
| **Interruption sensitivity** | From 0 (the caller barely interrupts) to 1 (the AI stops at the first sound). |
| **Backchannel** | The AI says short acknowledgements, such as "mm-hm", while the caller talks; list your own phrases or leave them to the defaults. |
| **Languages** | The languages the AI may switch to when the caller speaks one. Empty allows any. |
| **Starting language** | The language it greets in, or a conversation variable's value. |

Spoken replies can use two marks the voice reads rather than says: `<break time="500ms"/>` for a pause and `<spell>A1B2</spell>` to spell something out. Voices that do not support them skip the marks.

### Instructions

| Field | What it does |
| --- | --- |
| **AI persona** | The character the assistant plays: its name, personality, voice and picture. Shown when the **AI Personas** feature is on. **No persona** keeps the profile's own instructions only. See [Personas](#personas). |
| **System instructions** | What the assistant is, what it should and should not do, and how it should answer. This is the most important setting. Write it in plain language. |
| **Prompt template** | Template generated prompt only, required. The prompt that runs against the chat. |
| **Prompt templates** | Reusable pieces of instructions added on top of yours, such as "Use Markdown syntax". Click **Add prompt template**, search, and pick one. See [Templates](prompt-templates.md#reuse-pieces-of-instructions). |

:::tip[Writing good instructions]
Say who the assistant is for, what it helps with, what it must never do, and what to do when it does not know: "You help customers of Contoso Bikes with orders and repairs. Answer only from the provided documents. If you are not sure, offer to have the team call back." Short, direct sentences work best.
:::

### Parameters

These fine-tune how the model writes. Leave them empty to use the defaults.

| Field | What it does |
| --- | --- |
| **Max response** | The longest answer, in tokens (roughly word pieces). Lower values keep answers short and costs down. |
| **Temperature** | From 0 to 1. Lower values give focused, predictable answers; higher values give more varied, creative answers. Change this or **Top P**, not both. |
| **Top P** | From 0 to 1. Another way to control how varied the answers are. |
| **Frequency penalty** | From 0 to 1. Higher values make the assistant repeat the same words less. |
| **Presence penalty** | From 0 to 1. Higher values make the assistant bring up new topics more. |
| **Past messages included** | Chat only, 2 to 20. How many earlier messages of the chat the assistant sees with each question. More gives better follow-ups but costs more. |
| **Use caching** | Shown only when the site caches AI answers. Lets the profile reuse answers to identical requests. |

### Prompt Security

<YouTube video="ai-prompt-security" title="Video of the limits of one profile" start={219} end={244} />

You only need this card for a public chat profile, or when a profile needs limits that differ from the site's. Each field overrides the site-wide limit for this profile; leave it empty to keep the site's value, shown in the field.

| Field | What it does |
| --- | --- |
| **Maximum messages per window** / **Message rate-limit window (seconds)** | How many messages one person can send in the given time. 0 turns the limit off for this profile. |
| **Anonymous message rate-limit tiers** | Several message limits for visitors who are not signed in, one per line, such as a short burst limit and a daily limit. Tick **Do not use tiered anonymous message limits for this profile** to use the single limit above instead. |
| **Maximum anonymous sessions per window** / **Anonymous session window (seconds)** | How many new chats a visitor who is not signed in can start in the given time. |
| **Anonymous session-start rate-limit tiers** | Several new-chat limits for visitors, one per line. Tick **Do not use tiered anonymous session-start limits for this profile** to use the single limit instead. |

The format of the tier lines and how the limits combine are explained in the [Technical Manual](../../ai/chat.md#per-profile-throttle-overrides).

### Knowledge tab

Give the assistant your own content, and let users attach files. See [Knowledge](knowledge.md) for how each option works.

| Field | What it does |
| --- | --- |
| **Enable user memory** | Lets the assistant remember signed-in users' preferences between chats. See [Memory](memory.md). |
| **Allow session document uploads** | Lets users attach documents to a chat. |
| **Allow session image uploads** | Lets users attach pictures to a chat. Needs a model that can read images. |
| **Largest document that can be indexed** / **Describe figures in uploaded documents** | Limits for attached documents. Leave on the site default. |
| **Document top N** | How many matching passages from the profile's documents the assistant reads for each question. Default 3. |
| **Document retrieval mode** | **Chunk** (only the matching passages) or **Hierarchical** (the whole documents the passages come from). **Default setting** uses the site's choice. |
| **Data source** | A knowledge base the assistant answers from. **No data source** for none. |
| **Filter** | Narrows which entries of the data source are searched. Ask your technical team for the expression. |
| **Restrict answers to retrieved data only** | The assistant answers only from your content, never from general knowledge. |
| **Strictness** | From 1 to 5: how closely a passage must match the question to be used. Empty uses the default of 3. |
| **Retrieved documents** | From 3 to 20: how many passages are retrieved. Empty uses the site default. |
| **Documents** | Drag files here or click **Browse files** to upload documents the assistant always uses. **Supported formats** lists the file types. Files are added or removed when you save. |

### Capabilities tab

Let the assistant do things beyond answering. See [Tools and agents](tools-and-agents.md).

| Section | What it does |
| --- | --- |
| **MCP connections** | External tool servers the assistant may use. |
| **A2A connections** | Remote AI agents the assistant may call. |
| **Agents** | Agent profiles on this site the assistant may call. **Select all agents** picks all of them. |
| **Tools** | Built-in actions, grouped by category. Search with **Search tools...**, or use **Select all tools** and **Select All in** *category*. |
| **Tool instances** | Tools your team set up, such as a call to your order system. |
| **Allow page tools** | With the **WebMCP** feature on, the chat can use the tools of the page a message is sent from, such as filling the form being edited. See [WebMCP](webmcp.md#let-the-sites-chat-use-the-page-you-have-open). |
| **Allow consequential page tools** | Also lets the chat use the page tools marked as having consequences, such as saving the form or placing an order, without asking first. Needs **Allow page tools**. |

A user can only use a tool their role is allowed to use, even when the profile has it. See [Who can use tools](tools-and-agents.md#who-can-use-tools).

### Data processing and metrics

The **Data processing and metrics** tab decides what happens with a chat while it runs and after it ends.

<YouTube video="ai-data-extraction-post-session" title="Video overview of data extraction, post-session processing and metrics" />

The video covers the timeout, extraction entries, post-session tasks and the metrics below, and where the results go.

| Field | What it does |
| --- | --- |
| **Session inactivity timeout (minutes)** | A chat with no messages for this long is closed. At least 1 minute; default 30. Closing a chat starts post-session processing and the **AI Chat Session Closed** workflow event. |
| **Enable data extraction** | The AI picks out details from the conversation as it goes, such as a name, an email address or a product of interest. |
| **Extraction check interval** | Check for new details every this many user messages. Default 1 (every message). |
| **Extraction entries** | Click **Add entry** for each detail: a **Name** (letters, numbers and underscores, such as `customer_email`), a **Description** that tells the AI what to look for, a **Type** (**Text**, **Number**, **Yes or no**, **Date**, **Choice** from **Allowed values**, or **List** of several values), **Allow multiple values**, and **Updatable** (a later answer may replace the value). **Write to contact field** names a field of the conversation's contact, as `PartName.FieldName` such as `Contact.Company`, that the value is written to when the conversation closes, with **How**: replace what it holds, fill it only when empty, or add to a text field. |
| **Enable post-session processing** | After the chat closes, the AI analyzes the whole conversation. |
| **Post-session tasks** | On the **Tasks** tab, click **Add task**: a **Name**, a **Type** (**Semantic** for free text such as a summary, or **Predefined options** to pick from a list such as *Resolved*, *Escalated*, *Abandoned*) and **Instructions**. For **Predefined options**, add each choice with **Add option** (a **Value** and a **Description**) and choose **Allow multiple values** if needed. On the **Capabilities** tab, pick tools the AI may use while it analyzes. |
| **Enable session metrics** | Chat only. Collects the numbers for the chat analytics report, and adds thumbs up and down buttons to answers. |
| **Enable AI resolution detection** | Chat only. The AI decides whether each closed chat solved the user's problem. |
| **Enable conversion metrics** | Chat only. The AI scores each closed chat against your goals. Click **Add goal** for each: a **Name** (letters, numbers and underscores only, such as `booked_demo`), a **Description** of what to judge, and a **Min score** and **Max score** (0 to 10 by default). |

<YouTube video="ai-data-extraction-post-session" title="Video of extraction entries, post-session tasks and metrics" start={49} end={177} />

Extracted details and post-session results can be reviewed in the [analytics reports](analytics.md) and used in [workflows](workflows.md). The analytics fields appear only after the profile is saved as a chat profile, and only when the **AI Chat Session Analytics** feature is on.

## Personas

<YouTube video="ai-profiles-personas-templates" title="Video of creating a persona and choosing it in a profile" start={372} end={440} />

An **AI persona** is a reusable character: who the assistant is and how it talks, apart from what it does. The profile's **System instructions** still say what the assistant does and which rules it follows. Keeping the two apart lets one persona serve many profiles, such as a support assistant and a sales assistant that share the same friendly character.

| | |
| --- | --- |
| **Menu** | **Artificial Intelligence** → **Personas** |
| **Permission** | Manage AI personas |
| **Feature** | AI Personas |

1. Open **Artificial intelligence** → **Personas** and click **Add persona**.
2. Fill in the fields below and click **Save**.
3. Edit a profile, and pick the persona in the **AI persona** field of the **Instructions** card. Profile templates, chat interactions and the **AI completion with configuration** workflow task have the same field.

| Field | What it does |
| --- | --- |
| **Title** | The name shown in lists and pickers. |
| **Technical name** | A unique name that profiles link to. It cannot be changed later. |
| **Description** | Optional. Helps editors choose the right persona. |
| **Persona instructions** | Required. Who the assistant is and how it talks: its personality, tone and manners. Leave the task and the rules to the profile. |
| **Assistant name** | The name the assistant uses for itself, such as *Casey*. Chat screens show it on the assistant's messages. |
| **Language** | Optional, such as `en-US`. Spoken conversations listen in this language when nothing else sets one. |
| **Voice** | Optional. Choose a deployment, then a voice from its list. The persona speaks with this voice only on deployments of the same provider. A profile that picks its own voice overrides it. |
| **Avatar URL** | Optional. A picture that chat screens show next to the assistant's messages. |

A persona is **linked**, not copied. When you edit it, every profile that uses it follows from the next message. A profile template, in contrast, is copied once when a profile is created from it. See the [Technical Manual](../../ai/personas.md) for how personas are provided by files.

## Things to know

- **Chat mode** and the analytics fields depend on the saved profile type. After you change a profile to **Chat**, save it once to see them.
- Profiles created from a starting point copy everything the template carries, including its documents, so later changes to the template do not change existing profiles.
- A profile can only be as good as its model, its instructions and its knowledge. When answers are off, check the **System instructions** first, then the **Knowledge** tab.
