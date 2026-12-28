---
sidebar_label: Automate AI Conversations
title: Automate AI Conversations with Workflows
description: Look the customer up before the AI answers, let the AI call your own workflows as tools, and act on what was said after a call, a text thread or a chat.
technical_manual:
  - ai/conversation-workflows
---

An AI conversation can be a website chat, a text thread or a phone call. Workflows can take part in all three, at three moments:

- **Before the first message.** Look the customer up, give the AI the facts it should know, choose which AI profile answers, or decide the conversation should not happen at all.
- **While the conversation is going on.** The AI calls one of your workflows as a tool, for example to check an order, book a time or text a link, and uses what the workflow answers.
- **After it ends.** Save what the AI learned on the contact, update another system, send a follow-up, or alert someone.

| | |
| --- | --- |
| **Menu** | **Design** → **Workflows**, and **Artificial Intelligence** → **Tool instances** |
| **Permission** | Manage workflows, and Manage AI tools for tool instances |
| **Feature** | Workflows and AI Services. Conversation variables, conversation flows and the tasks that set variables or stage a conversation also need AI Chat Services. Calling a workflow as a tool also needs AI Tool Instances. AI Call Action and Transfer AI Call need Contact Center, and Create AI Activity needs Omnichannel Activities. |

<AskYourAdmin />

<YouTube video="ai-conversation-workflows" title="Video overview of automating AI conversations with workflows" />

The video covers why workflows help a conversation, how the pieces fit together, and each task below: running a workflow before the conversation starts, using the variables, a workflow as a tool, guiding a conversation stage by stage, and reacting during and after.

Before you start, turn on the features the workflows need:

<YouTube video="ai-conversation-routing-and-events" title="Video of the features to turn on first" start={87} end={128} />

## Conversation variables

<YouTube video="ai-conversation-workflows" title="Video of using conversation variables" start={174} end={202} />

Every AI conversation keeps a set of named values, called **conversation variables**. A workflow can set them before the conversation starts or while it runs, and the AI captures some of them itself when the profile collects information (see **Enable data extraction** on the AI profile).

The AI profile's instructions can use them. Write a variable's name between double braces in the **System message**, such as `{{ Variables.first_name }}`, and the AI sees the value instead. For example, `You are talking to {{ Variables.first_name }}, a {{ Variables.tier }} customer.`

To include a sentence only when a value is set, put it between `{% if Variables.balance_due %}` and `{% endif %}`.

A call an AI voice agent answers brings the custom SIP headers it arrived with as variables. A phone system or carrier that forwards a call can add `X-` headers, such as the account number the caller typed or the menu option they chose; `X-Account-Id: 42` becomes the variable `sip_account_id` with the value `42`. They are set before the **AI Conversation Starting** workflows run, so a workflow can choose the profile or look the account up with them. Only `X-` headers are kept, up to 20, each up to 256 characters. Today this works for calls that arrive through Telnyx.

The instructions can also read the conversation itself:

| Write | To get |
| --- | --- |
| `{{ Conversation.Channel }}` | `Chat`, `Sms`, `Phone` or `Email` |
| `{{ Conversation.Direction }}` | `Inbound` when the customer reached out, `Outbound` when you did |
| `{{ Conversation.CustomerAddress }}` | The customer's phone number |
| `{{ Contact.DisplayText }}` | The contact's name, when the customer is a known contact |
| `{{ Campaign.DisplayText }}` | The campaign of a call or text you started |

A message without any of these is used exactly as written.

## Run a workflow before the conversation starts

<YouTube video="ai-conversation-workflows" title="Video of running a workflow before the conversation starts" start={96} end={174} />

1. Open **Design** → **Workflows** and click **Create Workflow**.
2. Click **Add event**, find **AI Conversation Starting** under **AI conversations**, and click **Add**.
3. Optionally choose a **Channel** (**Phone calls**, **Text messages**, **Chat** or **Email**) and a **Profile**, so the workflow only runs for phone calls, say, or for one AI profile. Click **Save**.
4. Add the tasks that look the customer up, for example an **HTTP Request** to your system, using `{{ Workflow.Input.CustomerAddress }}` or `{{ Workflow.Input.ContactId }}`.
5. Add one or more of these tasks, found under **AI conversations**:

| Task | What it does |
| --- | --- |
| **Set Conversation Variables** | Sets variables the conversation starts with. Write one `name: value` per line, for example `tier: {{ Workflow.Output.Customer.tier }}`. A name with no value clears the variable. Its outcomes are **Done** and **No conversation**, when there is no conversation to change. |
| **Use AI Profile** | Answers with a different AI profile, for example a VIP assistant, or half of your callers with a new profile you are trying out. Its **Version** field is described under [Conversation quality](conversation-quality.md). Its outcomes are **Done** and **Not starting**, when the workflow is not running for a conversation that is starting. |
| **Decline Conversation** | Stops the conversation: a call or text you were about to send is cancelled with the reason you give, and an incoming call is refused. A website chat cannot be declined. Its outcomes are **Done** and **Not starting**. |

The conversation waits for the workflow before its first message: up to 3 seconds when the customer called or texted, and up to 30 seconds for a call or text you start. Keep these workflows quick. If one takes longer, or fails, the conversation starts anyway with what was set by then.

<YouTube video="ai-conversation-routing-and-events" title="Video of choosing who answers" start={128} end={178} />

<YouTube video="ai-conversation-routing-and-events" title="Video of declining a conversation" start={178} end={214} />

:::tip[Choose who answers]
Combine **Use AI Profile** with an **If/Else** on the time of day, the caller's number or a value from your own system to send each caller to the right assistant.
:::

## Let the AI call a workflow as a tool

<YouTube video="ai-conversation-workflows" title="Video of a workflow as a tool" start={202} end={281} />

<YouTube video="ai-tool-instance-parameters" title="Video of the parameters of a tool instance" />

A **Workflow** tool instance gives the AI one of your workflows as a tool. The AI decides when to call it, from the tool's description.

First, create the workflow:

1. In **Design** → **Workflows**, create a workflow that starts with the **AI Tool Called** event (under **AI conversations**).
2. Add the steps the tool needs. What the AI sent is in `Workflow.Input.Arguments`, for example `{{ Workflow.Input.Arguments.date }}`, and the conversation is in `Workflow.Input` as above.
3. End with **Set Output** for each value the AI should get back, for example an output named `slots` with the times you found. If the workflow sets no output, the AI is told the work was done.

Then create the tool:

1. Open **Artificial intelligence** → **Tool instances**, click **Add tool instance** and choose **Workflow**.
2. Give it a **Name** and a **Description**. The description is what the AI reads to decide when to call it, so say what it does and when to use it, for example *Finds free appointment times on a date the customer asks for*.
3. Choose the **Workflow**.
4. Optionally, set a **Time limit on calls**. On a phone call the AI waits this many seconds for the workflow, then tells the caller it could not get an answer. Leave it empty for 8 seconds, or set 0 to wait as long as the workflow takes.
5. Under **Parameters**, declare what the workflow needs, such as a `date`. For each one choose **Filled by**: **AI model provides**, **Fixed value**, or **From context**, such as **Customer phone or email** or a conversation variable (type `variables.` followed by its name). Every parameter also needs **Send as**; for a workflow, **Workflow argument**. A parameter also has a **Type**, and can be **Required**, have a **Default**, list **Allowed values**, be marked **Treat as secret**, and under **Advanced** have a **Target name**. Without parameters, the AI sends a short description of what it needs as `request`.
6. Click **Save**, then add the tool instance to the AI profile under **Capabilities**.

The tool works in website chats, text threads and on phone calls. On a phone call, when any tool takes longer than a second and a half, the caller hears a short "One moment, please." so the silence is not taken for a dropped call, and a tool that takes longer than its time limit (8 seconds unless you set one) is stopped. A workflow that has to wait for something, such as a timer or someone's approval, keeps running after the AI moves on, and the AI tells the customer the request is in hand.

:::note[Inside a tool workflow]
**Set Conversation Variables** in a tool workflow changes the live conversation, so the AI's next answers see the new values.
:::

## Act on a live AI call

<YouTube video="ai-live-call-actions" title="Video of acting on a live AI call" start={93} end={156} />

The **AI Call Action** task (under **AI conversations**) acts on a phone call the AI is holding. Choose an **Action**:

| Action | **Value** |
| --- | --- |
| **Message the AI** | The note, for example *Offer the 10% retention discount*. The AI acts on it in its own words. |
| **Hand the call to an agent** | The agent's user name. The AI stops and the call rings that agent. |
| **Transfer the call to a phone number** | The number, with its country code. The AI stops and the caller is connected to whoever answers. |
| **Answer with another AI profile** | The profile's identifier. It takes over with the same transcript and variables, in its own voice. When the call's own AI runs the workflow through a tool, the new profile answers straight away; otherwise it answers from the caller's next turn. On a realtime call the caller hears ringing while the call is put through to the new profile. |
| **End the call** | Nothing. |

**Call** says which call, and defaults to `{{ Workflow.Input.ActivityId }}`: the call the AI conversation event or the AI tool was raised for. So a workflow the AI calls as a tool can transfer its own call, and an **AI Conversation Turn** workflow can hand a caller who says *lawyer* to a person.

### Warm and screened transfers

<YouTube video="ai-live-call-actions" title="Video of warm and screened transfers, and what happens when nobody answers" start={156} end={241} />

The **Transfer AI Call** task (under **AI conversations**) transfers a live AI call to a phone number. **Call** says which call, as on **AI Call Action**. **How** is one of:

- **Cold: connect the caller and drop off** connects the caller to whoever answers and the AI drops off, like **Transfer the call to a phone number** above.
- **Warm: brief whoever answers, then connect** rings the number while the caller holds. Whoever answers hears a private **Briefing** first, which the caller does not hear, and then the two are connected. Leave the briefing empty to have the AI write it from the conversation.
- **Screened: ask whoever answers whether they can take it** rings the number the same way, reads the briefing and asks *Press 1 to take the call now, or 2 if you cannot.* On 1 the two are connected.

On a warm or screened transfer, the caller goes back to the AI when the number is busy, nobody answers within **Ring for**, a voicemail answers, or the person presses 2 or hangs up. The AI is told why and offers to take a message or arrange a callback.

| Setting | What it does |
| --- | --- |
| **Phone number** | The number to ring, with its country code. Liquid is supported. |
| **Briefing** | What the person answering hears before they are connected. |
| **Introduction** | A line spoken once the two are connected, such as *You're through to our billing team now*. |
| **Ring for** | How long the number rings, 5 to 120 seconds. |
| **Hold audio** | What the caller hears while they hold: the URL of an MP3 or WAV file, or the name of audio stored with the phone provider. Empty asks the caller to hold. |
| **Show the caller's number** | The person rung sees the caller's number instead of ours, where the carrier allows it. |

Warm and screened transfers need a phone provider that can place a second call (Telnyx). With another provider, the caller is transferred cold.

## Take a card or account number on the keypad

<YouTube video="ai-live-call-actions" title="Video of taking numbers on the keypad" start={241} end={294} />

When the **Contact Center Secure Data Capture** feature is on, AI phone calls can take a card number, expiry date, security code, bank account number or identity number typed on the caller's keypad, without the AI ever hearing it. The AI uses its **Collect digits securely** tool before it asks: from then on the caller's keys go to secure data capture, not to the AI, until they press **#** (or the entry is full), or **\*** to cancel.

The AI is told only that the number was saved and its masked value, such as *ending in 1111*. The token and the masked value are kept as the conversation variables `secure_card_number_token` and `secure_card_number_masked` (and the same for `card_expiry`, `card_security_code`, `bank_account`, `national_id` and `entry`), so a workflow tool can charge the card with the token. The digits are never written to the transcript, the activity or a log. A security code is not kept at all.

## Guide a conversation stage by stage

<YouTube video="ai-conversation-workflows" title="Video of guiding a conversation stage by stage" start={281} end={347} />

<YouTube video="ai-conversation-routing-and-events" title="Video of the outcomes worth connecting" start={214} end={250} />

A **conversation flow** is a workflow that leads the AI through a conversation in stages, such as *verify identity*, then *check the balance*, then *take a promise to pay*, each with its own instructions and its own ways out. Build it in the workflow designer with two activities, under **AI conversations**:

- **AI Conversation Flow Started** starts the flow when a conversation of the profile takes its first turn. Its input is the conversation, as for the other AI conversation events.
- **AI Conversation Stage** is one stage: a **Stage name**, **Instructions** (Liquid) added to the profile's instructions while the conversation is in the stage, and **Ways out**, one per line: a name, a colon, and when the AI should take it, for example `Verified: the date of birth matches`. Each way out is an outcome of the activity. A stage has one more outcome, **Not in a conversation**, for when the workflow runs outside a conversation.

Connect each way out to the next stage, or to any other activity first: **If/Else** to branch on a variable, **Script**, **HTTP Request** to look something up, **Send Text Message**, **Transfer AI Call** or **AI Call Action** to end the call. The flow ends when the workflow finishes without reaching another stage.

While the conversation is in a stage, the AI has a `moveToStage` tool listing the stage's ways out. When it decides one applies, it calls the tool, the workflow goes on by that outcome to the next stage, and the AI gets the new stage's instructions in the same turn.

To use a flow, open the AI profile and, in its **Conversation flow** card, choose it in **Flow**. Tick **Flexible** to give the AI every stage's instructions at once, so a caller who jumps between tasks is followed; the AI still moves between stages with the ways out.

The stages a conversation went through, the way out it left each by, and how long each move took the workflow are kept on the conversation, in its `AIConversationFlowState`, and returned by the conversations API.

:::note[A collections flow]
**AI Conversation Flow Started** → stage **Verify identity** (`Verified: the date of birth matches`, `Failed: two wrong tries`). **Verified** → **If/Else** on `{{ Workflow.Input.Variables.balance_due }}` greater than 0 → stage **Discuss balance** (`Promise: the caller commits to a date and an amount`, `Dispute: the caller disputes the debt`, `Agent: the caller asks for a person`). **Promise** → **Set Conversation Variables** and stage **Confirm** (`Done: the caller confirmed`). **Dispute** and **Agent** → **Transfer AI Call**. **Failed** → **AI Call Action** with **End the call**.
:::

## React while the conversation is going on

<YouTube video="ai-conversation-workflows" title="Video of reacting during and after a conversation" start={347} end={392} />

The **AI Conversation Turn** event (under **AI conversations**) starts a workflow after each turn is saved, on every channel, while the conversation is still going on. What was said is in `Workflow.Input.Text`, and who said it in `Workflow.Input.Role` (`Customer` or `Assistant`). Choose **What the customer says** to run only on the customer's turns.

In a website or admin chat the event runs when an answer is complete. A message the user sent while the assistant was still answering, and the messages of an answer the user stopped, are reported then, each one once and in the order they were said.

For example, an **If/Else** on `{{ Workflow.Input.Text | downcase }}` containing *cancel* followed by **Notify** tells a supervisor, who can follow the call on the dashboard, message the AI or take the call over. These workflows run between turns, so keep them short: a slow one delays the AI's next reply.

## Act on a conversation after it ends

<YouTube video="ai-conversation-routing-and-events" title="Video of following an AI call with events" start={292} end={344} />

These events start a workflow when a conversation ends or the AI captures something. Each one passes the conversation's `Transcript` (the whole conversation as text, one `Customer:` or `Assistant:` line per turn), its `Variables`, the `Session` and the `Profile`.

| Event | When it runs |
| --- | --- |
| **AI Chat Session Field Extracted** | The AI captured a value the profile collects. The value is also a conversation variable from then on. |
| **AI Chat Session Closed** | The conversation ended. |
| **AI Chat Session Post-Processed** | The conversation's summary and analysis are ready, in `Workflow.Input.Results`. |

For phone calls and texts, the **Contact Center Event** also has **AI call answered**, **AI conversation ended** and **AI handoff requested**.

## Starting points

<YouTube video="ai-live-call-actions" title="Video of the workflows to build first" start={336} end={377} />

Each of these is a short workflow you build once.

**Save what the AI learned on the contact.** Start with **AI Chat Session Field Extracted**, then an **Update Content Item** task on the contact with the value in `{{ Workflow.Input.Value }}`.

**Remember each customer.** Start with **AI Chat Session Post-Processed**. Add **AI Completion using Profile** with a prompt such as *Merge these notes with this conversation, keep what is still open, in under 2,000 characters:* followed by the contact's notes field and `{{ Workflow.Input.Transcript }}`. Save the answer on the contact with **Update Content Item**. In the AI profile's system message, add `Notes about this customer: {{ Contact.Content.Customer.Notes.Text }}` (use your own part and field names).

**Update your CRM or another system.** Start with **AI Chat Session Post-Processed** and add an **HTTP Request** that sends the summary, the transcript and the variables to the other system.

**Post to Slack, Teams, Zapier, Make or n8n.** Add an **HTTP Request** to the incoming webhook address the service gives you, with a body such as `{"text": "{{ Workflow.Input.Results.summary.Value }}"}`.

**Start an AI call or text from another system.** Start with an **HTTP Request Event** and add **Create AI Activity** (under **AI conversations**): choose the **Channel** (**Phone call** or **Text message**), the **AI profile** and the number it comes from (**From**), set **To** to the customer's number from the request, for example `{{ Workflow.Input.phone }}`, and give it the variables the conversation starts with. **Contact**, **Subject type** and **Campaign** say who the call is with and what it is about. The call or text goes out on the next pass of the automated activities, after the usual opt-out, do-not-call and calling-hours checks. Put it inside a **For Each** to start a list of them.

<YouTube video="ai-live-call-actions" title="Video of starting a call or a text" start={294} end={336} />

<YouTube video="ai-conversation-routing-and-events" title="Video of giving a call its contact and subject" start={250} end={292} />

**Follow up after a call.** Start with **Contact Center Event** filtered to **Activity disposition applied**, then **Send Text Message**, **Schedule Callback** or **Schedule Dialer Retry**.

**Alert someone when things go wrong.** Start with a **Timer** (every hour, say), run a report whose rows are the problem, such as conversations handed to a person in the last hour, with **Run report**, and connect its **Done** outcome (there are rows) to **Notify** or an email. The **No rows** outcome means all is well.
