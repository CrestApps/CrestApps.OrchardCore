---
sidebar_label: AI Usage Analytics
sidebar_position: 4
title: AI Usage Analytics
description: "Report metered AI requests by model and purpose, chat tokens by user, deployment and profile, and talk time and outcomes of AI voice calls."
user_manual:
  - user-manual/ai/analytics
---

| | |
| --- | --- |
| **Feature Name** | AI Usage Analytics |
| **Feature ID** | `CrestApps.OrchardCore.AI.UsageAnalytics` |
| **Report** | **Reports** → **Billing and usage** → **AI Usage Analytics** (`/Admin/Reports/view/ai-usage-analytics`, `AIUsageAnalyticsReport`) |
| **Permission** | `ViewChatAnalytics` |

The AI Usage Analytics report reports what AI cost a tenant, in four parts:

- **Cost by AI agent** — what each AI profile cost, the most expensive first, with the cost of an agent on its own row even when another profile called it.
- **Metered usage** — every request sent to an AI provider, of every kind and from every feature: chat
  completions, embeddings, images, speech-to-text, text-to-speech and realtime voice, with every unit the
  provider bills in.
- **Completions** — the chat completions that belong to a chat session or a chat interaction: tokens, latency and
  the deployment, model and connection each one ran on.
- **Voice** — one summary per automated AI voice call: how long the caller heard the assistant, how long the caller
  spoke, how long neither did, how the call ended, and which model held it.

All of it is captured only while the **AI Usage Analytics** feature is enabled; the report comes with it. The
feature depends on **Reports**, which lists the report, renders it with its date range filter, and exports it as CSV
(and Excel with **Reports (OpenXml)**). Nothing used before the feature was enabled can be reported.

Running the report and reading its figures is described in the User Manual under
[AI Usage Analytics](../user-manual/ai/analytics.md#ai-usage-analytics). This page covers what is recorded
and how each figure is measured.

## Filters

| Filter | Applies to | What it does |
| --- | --- | --- |
| **Date range** | All Time | The dates to report on, picked from presets such as Today or Last 30 Days, or set as a custom range, in the site's time zone. The report starts on **All time**, as the old page did, and takes a single bound as "on or after" or "on or before". Completions are matched on when they were recorded; voice calls on when their summary was written, which is when the assistant's part of the call ended. |
| **AI profile** | All | Limits the report to one chat profile: its conversations, with the agents they called, and what the profile used without one, such as the analysis of a finished session. Metered requests that belong to no profile, such as indexing, are left out while a profile is chosen. |
| **Group metered usage by** | Metered usage | **Model**, **Model and category** or **Model and purpose**. |
| **Group audio usage by** | Audio usage | **Model**, **Model and voice** or **Model and language**. |
| **Group completions by** | Completions | **User and model** (the original breakdown: user, client and model together), **Model**, **Deployment**, **AI profile** or **Connection**. |
| **Group voice calls by** | Voice | **Deployment (model)**, **AI profile**, **Campaign**, **Channel**, **Engine** (realtime or turn-based) or **Day** (the local day the call started). |

## Cost by AI agent

The report starts with what AI cost and who spent it:

- **Estimated cost** — the total per currency.
- **Most expensive AI agents** — up to ten agents, compared by cost, when at least two of them cost something. With several currencies there is one comparison for each.
- **Cost by AI agent** — a row for every AI profile that used AI, of every type (chat, utility, template prompt and agent), the most expensive first.

| Column | Meaning |
| --- | --- |
| **AI agent**, **Type** | The current name and type of the AI profile. A deleted profile keeps the name it had when an agent run recorded it, or else shows its identifier, with the type **Deleted**. |
| **Est. cost** | The cost at the [prices of the deployments](#deployment-pricing) as they are set now. An asterisk means some of the requests went to deployments without prices, so the cost is a minimum. A dash means none of them had a price. |
| **Share of cost** | The share of everything that cost something in that currency. |
| **Requests**, **Tokens** | Every metered request of the profile, of every kind: chat, embeddings, images, speech and realtime voice. |
| **Conversations** | The chat sessions the requests belong to. A profile that runs outside a chat, such as in a workflow, shows a dash. |

Costs in different currencies are never added: a profile that used deployments priced in two currencies has a row for each. **No AI agent**, the last row, holds the requests no AI profile made, so the rows always add up to the total: chat interactions, indexing, the **Update Contact Memory** workflow task, the judge that scores conversations, the customer a model plays in a simulated conversation, the removal of personal data, and features with a model of their own, such as the writing aids of Learning and Surveys.

The cost is the AI provider's part only. What a phone carrier charges for an automated call is in the [cost per call](#cost-per-call).

### Whose cost a request is

A usage record names the AI profile of its chat session in `ProfileId`. When that profile calls an agent, the agent's requests, and those of the tools it runs, belong to the same session, so the record also keeps the agent, as `AIAgentUsage` in its `Properties`. This table counts such a request on the agent's row. The other tables and the Report Builder data set keep reading `ProfileId`. The **AI profile** filter reads it too, and adds the requests without a chat session that the profile made itself: choose a chat profile to see everything it cost, split by the agents it called.

The agent is recorded while the agent runs:

- An agent that a chat, an automated conversation or another profile calls is recorded by the tool registry.
- A request without a chat session is recorded by the feature that runs the profile:
  - the chat page: template prompts, tests of a utility profile, session titles the model writes, the guardrails' check of a message, dictation, read-aloud and spoken conversations;
  - automated SMS, email and voice conversations: the decision whether to reply, the guardrails' checks, the summary for the person who takes over, and the conclusion;
  - the analysis of a finished session, and the contact memory written with it;
  - the workflow task that completes with a profile, the completion API, the help desk's assistant, the answers of the profile under test in a simulated conversation, and the agents served to other systems over the Agent-to-Agent protocol.

The record keeps the agent only when it is not the profile of its session, which `ProfileId` names already.

Two things are not split by agent:

- **Usage recorded before this table was added.** Those records do not say which agent ran, so an agent's requests are on the row of the profile that called it, and a run without a chat session is on the **No AI agent** row.
- **Agents that MCP clients call through the site's MCP server.** CrestApps.Core runs them without the tool registry, so their requests are on the **No AI agent** row.

A module that runs a profile without a chat session begins an `AIAgentUsageScope` (`CrestApps.OrchardCore.AI.Core`) beside its `AIUsageScope`:

```csharp
using var usageScope = AIUsageScope.Begin(contextType: "Leads", purpose: "LeadScoring");
using var agentScope = AIAgentUsageScope.Begin(profile);
var completion = await completionService.CompleteAsync(deployment, messages, context);
```

`AIAgentUsageScopeArchitectureTests` fails for a file, or a deferred task in it, that runs a profile without the scope or a session.

## Metered usage

Every AI client the site creates meters its own requests, whatever the provider: Azure OpenAI, OpenAI, Azure AI
Inference, Ollama, Anthropic, Azure AI Speech, or a provider added by a module. One row is written for each
request sent to the provider, so a single answer can add several: planning, rewriting the search query, each step
of a tool-calling loop, describing an image, and each batch of embeddings are each counted on their own. A
response served from a cache adds none, because nothing was billed.

Every row keeps the provider, the model and the kind of request apart, because each combination is priced on its
own meters:

| Column | Meaning |
| --- | --- |
| **Kind** | Chat, embeddings, images, speech-to-text, text-to-speech, realtime voice, or realtime transcription. |
| **Requests** | Requests sent to the provider. |
| **Input**, **Output**, **Tokens** | Tokens in, out, and in total. |
| **Cached input** | Input tokens the provider served from its prompt cache, usually billed at a discount. |
| **Reasoning** | Output tokens a reasoning model spent before answering. |
| **Audio in**, **Audio out** | Audio tokens, billed at a different rate from text tokens. |
| **Audio minutes** | Audio transcribed, for speech-to-text models billed by duration. Measured up to where the last recognized speech ended. |
| **Characters** | Characters synthesized, for text-to-speech models billed by character. |
| **Images** | Images generated, for image models billed per image. |

A unit a model is not billed in shows as a dash.

### Categories and purposes

**Model and category** splits each model by the feature that made the request:

| Category | Requests |
| --- | --- |
| **Chat sessions** | Chat with an AI profile. |
| **Chat interactions** | Chat interactions. |
| `Sms` | Automated SMS conversations. |
| `Voice` | Automated voice calls, turn-based and realtime. |
| `Api` | The AI completion API endpoints. |
| `Workflow` | AI workflow tasks. |
| `A2A` | Tasks received from other agents. |
| `Tickets` | The help desk's AI assistant: suggested replies, triage and, with AI Suggestions on, every suggestion about a ticket. |

**Model and purpose** splits each model by why the request was made. The framework's purposes are listed in
[CrestApps.Core: AI Usage Metering](https://core.crestapps.com/docs/core/ai-usage-metering#categories-and-purposes);
this site adds `ConversationConclusion` (the review that closes an SMS conversation or a call), `HandoffSummary`,
`ReplyDecision` (whether an SMS needs a reply), `ReEngagement` and `Utility`.

A module records its own category or purpose with `UseUsageLabels` when it creates the client, or with an
`AIUsageScope` around a call to a service that creates the client for it, such as `IAICompletionService`:

```csharp
var client = await clientFactory.CreateChatClientAsync(deployment, builder => builder
    .UseDefaultResilience()
    .UseUsageLabels(contextType: "Leads", purpose: "LeadScoring"));

using var usageScope = AIUsageScope.Begin(contextType: "Leads", purpose: "LeadScoring");
var completion = await completionService.CompleteAsync(deployment, messages, context);
```

### Turning usage into cost

<YouTube video="ai-deployment-pricing-and-cost" title="Video of setting a deployment's prices and reading the estimated cost" />

Each AI deployment can carry its prices (**Artificial intelligence** → **Deployments** → **Edit** → **Pricing**). The report then shows the **Est. cost** of every row of the metered, audio and chat completion tables, and the estimated total per currency and the [cost of each AI agent](#cost-by-ai-agent) above them. Requests to a deployment without prices have no cost. See [Deployment pricing](#deployment-pricing).

Multiplying a row by the provider's list prices gives an estimate. To match what was actually paid, take the cost
of each billing meter from the provider's invoice for a period and divide it in proportion to the units each row
used on that meter in the same period. Discounts, credits and committed capacity are then included, and the shares
always add up to the bill.

### Deployment pricing

A deployment stores its prices as `AIDeploymentPricing` (from CrestApps.Core): a `Currency` and a list of `Prices`. Each price is an `Amount` for `Per` base units of one `Meter`:

| Meter | Base unit | Typical `Per` |
| --- | --- | --- |
| `InputTokens`, `CachedInputTokens`, `CacheWriteInputTokens`, `OutputTokens` | token | `1000000` |
| `InputAudioTokens`, `CachedInputAudioTokens`, `OutputAudioTokens` | token | `1000000` |
| `InputImageTokens`, `OutputImageTokens` | token | `1000000` |
| `AudioSeconds` | second of audio | `60` (per minute) or `3600` (per hour) |
| `Characters` | character | `1000000` |
| `Images` | image | `1` |
| `Requests` | request | `1` |
| `WebSearches`, `WebFetches` | search or page fetch | `1000` |
| `AdditionalCount` | the count named in `CountName` | any |

Cached, cache-write, audio and image tokens are part of the input and output token counts. Each is taken out and billed at its own price only when the deployment has a price for it; otherwise it stays in at the token price. Several prices for the same meter add up. `AboveInputTokens` makes a price a long-context price, which replaces the meter's regular price for requests with more input tokens. `Increment` rounds each request's quantity up, such as `15` for audio billed in 15-second steps.

The **AIDeployment** deployment step exports the prices in a `Pricing` section of each deployment, and the **AIDeployment** recipe step imports them from it. Leave `Pricing` out to keep a deployment's prices, or set it to `null` to remove them. Prices under `Properties.AIDeploymentPricing` are read the same way.

```json
{
  "steps": [
    {
      "name": "AIDeployment",
      "Deployments": [
        {
          "Name": "gpt-4o",
          "ClientName": "OpenAI",
          "ConnectionName": "default",
          "Pricing": {
            "Currency": "USD",
            "Prices": [
              { "Meter": "InputTokens", "Amount": 2.5, "Per": 1000000 },
              { "Meter": "CachedInputTokens", "Amount": 1.25, "Per": 1000000 },
              { "Meter": "OutputTokens", "Amount": 10, "Per": 1000000 }
            ]
          }
        }
      ]
    }
  ]
}
```

The recipe schema of the **AIDeployment** step describes `Pricing` and its fields.

## Audio usage

The **Audio usage** table reports speech-to-text and text-to-speech on their own, with the units audio models are
billed in. It is built from the same metered requests, so it needs no extra setup.

| Column | Meaning |
|---|---|
| **Requests** | Speech-to-text or text-to-speech requests |
| **Hours** | Total length of the audio. Speech-to-text runs to where the last recognized speech ended. Text-to-speech length is known when the provider reports it or the audio is WAV |
| **Speech hours** | Speech-to-text length without the silence before the first word |
| **Characters** | Characters synthesized by text-to-speech |
| **Audio in**, **Audio out** | Size of the audio sent for transcription and of the audio generated |
| **Segments** | Pieces of text a transcription returned |
| **Tokens** | Tokens, for models that bill audio by token |

**Group audio usage by** is **Model**, **Model and voice** or **Model and language**. An asterisk next to the
hours means some requests did not report an audio length, so the figure is a minimum. Each request also keeps the
sample rate, audio format, speed, pitch and target language, for reporting outside this page.

Requires the CrestApps.Core release that records audio usage details.

## Completions

The completion table is the one the page always had: calls, sessions, interactions, input, output and total
tokens, and average latency for each group. Only completions that belong to a chat session or a chat interaction
are counted, and only chat completions: the embeddings, speech and realtime requests made for the same sessions
are in the metered usage table.

The review that concludes every automated call — the completion that writes its summary and chooses its
disposition — runs on the call's own chat session, so its tokens are counted with the call.

## Voice

Every automated AI voice call leaves one **AI voice session summary** when the assistant's part of it ends: at the
end of a live session, at the handoff to a person, or at the hangup. The summary records the activity, AI session,
AI profile, campaign, channel and channel endpoint, the provider call, the engine that held the call, the deployment
with the model and connection behind it, when it started and ended, and how it ended.

### Totals

| Figure | Meaning |
| --- | --- |
| **Calls** | Automated calls in the range, one per activity. |
| **AI minutes** | Minutes the caller heard the assistant speak. |
| **Caller minutes** | Minutes the caller was heard speaking, on calls whose engine can hear it. |
| **Silence minutes** | Minutes neither side was speaking, on the same calls. |
| **Average call** | The average length of the assistant's part of a measured call. |
| **Handoff rate** | The share of calls handed to a live agent. |
| **Barge-ins per call** | How often, on average, the caller talked over the assistant and it stopped, on calls that can be talked over. |

The table adds call minutes, the average wait for the assistant's first word, idle prompts, the text tokens
recorded against the calls' chat sessions, and audio tokens once they are reported.

### How each metric is measured

Everything is measured from the call's audio and the provider's voice events, never from transcript timestamps:
a transcript only exists once a turn is over, and says nothing about how long it took to say.

| Metric | Realtime (speech-to-speech) calls | Turn-based calls |
| --- | --- | --- |
| **Session duration** | From the moment the call was answered and handed to the live session until the session ended. | From the provider's answered event to the handoff or the hangup. |
| **Assistant speaking** | The playback schedule of the audio written to the line. The model delivers speech faster than it plays, so each piece is counted for the time it actually plays, back to back after what is already queued. When the caller talks over the assistant and its queued speech is cleared, whatever had not yet played is not counted. Audio still queued when the call ends is not counted. | The provider's *speak started* to *speak ended* events, on the times the provider reports them rather than when its webhooks arrived. A line whose start was never reported leaves the figure unknown rather than zero. |
| **Caller speaking** | The provider's voice-activity events: from *speech started* to the commit of the caller's turn. The commit follows the detector's end-of-turn silence, so this includes that short tail. | Not measurable: the provider only reports what the caller said once it is transcribed. Shown as unknown. |
| **Mutual silence** | The session duration minus the time either side was speaking. Overlap is counted once, so a caller talking over the assistant is neither silence nor double the talk. | Unknown, because caller speech is. |
| **Time to first assistant audio** | From the answer to the moment the assistant's first audio starts playing, including the time the session took to open. | From the answer to the provider's first *speak started*. |
| **Assistant turns / caller turns** | The lines each side said, from the stored transcript. | Same. |
| **Barge-ins** | Times the caller talked over the assistant *and* its speech was stopped: the provider reported speech while the echo guard heard a voice over the assistant. The closing line is left to finish and is not counted. | Not applicable: a turn-based call stops listening while it speaks. |
| **Idle prompts** | Times the session asked whether the caller was still there because the line had been quiet on both sides: at most two in a row, after which the next silence ends the call. | The "are you still there?" lines it said. |
| **Echo held** | Caller audio heard while the assistant was speaking that the echo guard sent to the model as silence. | Not applicable. |
| **Answer latency** | For each answer, the time from the caller's voice stopping on the line to the assistant's first audio: the turn detector's wait plus the model's time to first audio. The call keeps the median, 90th and 95th percentiles and the longest. | For each answer to a caller's line, the time from the line being taken to the provider's *speak started*: the model's completion plus the start of speech. A voicemail message is not counted. |
| **Model latency** | From the provider taking the caller's turn as finished to the model's first audio. Median per call. | The completion's time. Median per call. |
| **Turn detection wait** | From the caller's voice stopping on the line to the provider taking the turn as finished, where the voice was heard. Median per call. | Not measurable. |

Durations that an engine cannot measure are stored as unknown and left out of that figure's totals and averages,
so a turn-based call counts toward **Calls** and **AI minutes** but does not dilute caller minutes or barge-ins with
zeros it never measured.

### Outcomes

| Outcome | Meaning |
| --- | --- |
| **HandedToAgent** | The assistant transferred the caller to a live agent. |
| **CompletedByAI** | The assistant finished the conversation and ended the call. |
| **Voicemail** | The call reached a voicemail. |
| **NoAnswer** | Nobody answered. |
| **CallerHungUp** | The caller hung up before the assistant ended the conversation. |
| **Failed** | The call failed, or the live session reported an error it could not continue from, or was lost and could not be replaced. An error that only refuses one request, such as trimming a line the caller talked over, does not fail the session. |

### Tokens

- **Text tokens** are the text tokens recorded against the call's chat session: every reply of a turn-based call,
  the text part of every realtime response, and the review that concludes every call. They are joined from the
  metered records when the report is built, so they are always current.
- **Audio tokens** are the audio tokens the realtime provider reported for the call's responses and for the
  transcription of the caller's speech. A call held by the turn-based engine has none.

### Storage and limits

- Summaries are stored in the AI collection beside the completion usage records, indexed by day and by activity.
  Like the completion records, they are not aged out automatically.
- A turn-based call's measurements are held in memory between the provider events that make up the call. A call
  whose events reach more than one server is still summarized, with its audio measurements left unknown.
- A call is summarized once. When the hangup and the end of a live session race, the summary that measured the
  audio is kept.

## Report Builder data source

<YouTube video="ai-usage-analytics" title="Video of the AI chat data sets in the Report Builder" start={299} end={345} />

The usage records are also two data sets of the **AI chat** data source (technical name `AIChat`), so the [Report Builder](../modules/report-builder/index.md) can build your own usage and cost reports from them, such as the cost per model per month or the tokens each profile used per day. The same source has the **Chat sessions** (`ChatSessions`) and **Chat session metrics** (`ChatSessionMetrics`) data sets.

| | |
| --- | --- |
| **Data source** | `AIChat` |
| **Registered when** | **Data Pipelines Core** (`OrchardCore.DataPipelines.Core`) and **AI Chat Session Analytics** (`CrestApps.OrchardCore.AI.Chat.Analytics`) are enabled. That feature indexes the usage records, so the two data sets are listed only while it is on. |
| **Permission** | **View AI Chat Analytics** (`ViewChatAnalytics`), the permission of the AI Usage Analytics page. |

| Data set | Technical name | Rows | Main date |
| --- | --- | --- | --- |
| **AI completion usage** | `CompletionUsage` | One row for each request sent to an AI provider, of every kind and from every feature: the rows of the metered usage table, not only the completions the completion table counts. | `CreatedUtc` |
| **AI voice usage** | `VoiceUsage` | One row for each AI voice session summary. | `CreatedUtc` |

Both data sets are filled only while **Enable AI usage tracking** is on. A usage record has no success flag: a request is recorded when the provider answered it. A voice summary has no user, because the caller is not a user of the site.

### AI completion usage fields

| Group | Fields |
| --- | --- |
| **Request** | `CreatedUtc` (when the request was recorded), `OperationType` (the kind: `Chat`, `Embedding`, `Image`, `SpeechToText`, `TextToSpeech`, `Realtime` or `RealtimeTranscription`; a request recorded before kinds were recorded is `Chat`), `ContextType` (the category), `Purpose`, `IsStreaming`, `ResponseLatencyMs` |
| **Model** | `ClientName` (the provider), `ConnectionName`, `DeploymentName`, `ModelName` (the model the provider reported, empty when it reported none), `Model` (the model the provider reported, or the deployment when it reported none) |
| **Context** | `ProfileId` (identifier), `ProfileName` (the current name of the AI profile), `SessionId` (identifier, references `AIChat.ChatSessions.SessionId`), `InteractionId` (identifier), `UserId` (identifier, references `Users.UserId`), `UserName`, `IsAuthenticated` |
| **Billing units** | `InputTokenCount`, `OutputTokenCount`, `TotalTokenCount`, `CachedInputTokenCount`, `ReasoningTokenCount`, `InputAudioTokenCount`, `OutputAudioTokenCount`, `AudioDurationMs`, `AudioMinutes`, `CharacterCount`, `ImageCount`, `CacheWriteInputTokenCount`, `CachedInputAudioTokenCount`, `InputImageTokenCount`, `OutputImageTokenCount`, `RejectedPredictionTokenCount`, `WebSearchCount`, `WebFetchCount` |
| **Cost** | `EstimatedCost` (the request at the prices set on its deployment; empty when the deployment has no prices), `CostCurrency` |

The client identifier, the visitor identifier and the provider's response identifier are not exposed.

### AI voice usage fields

| Group | Fields |
| --- | --- |
| **Call** | `ItemId` (identifier), `ActivityId` (identifier, references `Omnichannel.Activities.ItemId`), `AISessionId` (identifier, references `AIChat.ChatSessions.SessionId`), `Channel`, `ChannelEndpointId` (identifier), `ProviderName` (the telephony provider), `CampaignId` (identifier, references `Omnichannel.Campaigns.ItemId`), `CampaignName`, `Engine` (`Realtime` or `TurnBased`), `Outcome`, `StartedUtc`, `EndedUtc`, `CreatedUtc` (when the summary was written) |
| **Model** | `AIProfileId` (identifier), `AIProfileName` (the name of the profile when the call ended), `DeploymentName`, `ModelName`, `ConnectionName` |
| **Talk time** | `SessionDurationMs`, `SessionSeconds`, `SessionMinutes`, `AssistantSpeakingMs`, `AIMinutes`, `CallerSpeakingMs`, `CallerMinutes`, `MutualSilenceMs`, `SilenceMinutes`, `TimeToFirstAssistantAudioMs`, `EchoHeldMs` |
| **Turns** | `AssistantTurns`, `CallerTurns`, `BargeIns`, `IdlePrompts` |
| **Tokens** | `InputAudioTokens`, `OutputAudioTokens`, `InputTextTokens`, `OutputTextTokens`, `CachedInputTokens` |
| **Latency** | `ResponseLatencyP50Ms`, `ResponseLatencyP90Ms`, `ResponseLatencyP95Ms`, `ResponseLatencyMaxMs`, `ModelLatencyP50Ms`, `DetectorWaitP50Ms`, `LatencySamples` (the answers measured), in the **Talk time** group |
| **Cost** | `EstimatedCost`, `CostCurrency`, in the **Call** group |

A measurement that the engine of the call cannot make is empty, as described in [How each metric is measured](#how-each-metric-is-measured). The provider's call identifier is not exposed. The names keep at most 255 characters, as the index does. The AI Usage Analytics page counts one summary per activity; in the rare case that a call has two summaries, count the distinct `ActivityId` values to count calls.

### Cost per call

Each AI call's summary carries an estimated cost when prices are set on the **Costs** tab of **Settings** → **Communication** → **Telephony**:

- the **Currency** of the carrier's price;
- the carrier's price of a **Phone call, per minute**.

The AI part of the cost comes from the [prices of the deployment](#deployment-pricing) that answered the call: its text, audio and cached tokens at the token prices, and the call's length at an **Audio duration** price for a model billed by the minute.

The cost is the call's minutes at the carrier's price, plus its tokens or minutes at its deployment's prices. When the carrier's price and the deployment's prices are in different currencies, they cannot be added, and the summary keeps the AI part in the deployment's currency. It is written when the call ends, with the prices of that moment, so a price change applies to later calls only. It is an estimate: to match an invoice, see [Turning usage into cost](#turning-usage-into-cost).

### Cost per model

The `EstimatedCost` field prices each request at the prices set on its deployment, in the `CostCurrency`. Group **AI completion usage** by `Model` (or `DeploymentName`) and `CostCurrency`, and add `EstimatedCost` as a measure with the **Sum** aggregate.

To price models that have no prices on their deployment, or to use other prices, group **AI completion usage** by `Model` (and `OperationType` when a model is billed for more than one kind of request), and add a [calculated field](../modules/report-builder/formulas.md) that multiplies each billing unit by the provider's price for it. For example, with prices per million tokens, and `Usage` as the alias of the data set in the report:

```text
IF([Usage.Model] = 'gpt-4o', ([Usage.InputTokenCount] - [Usage.CachedInputTokenCount]) * 2.50 / 1000000 + [Usage.CachedInputTokenCount] * 1.25 / 1000000 + [Usage.OutputTokenCount] * 10.00 / 1000000, 0)
```

Add the field as a measure with the **Sum** aggregate, and add one such term for each model you use.

Use `AudioMinutes` for speech-to-text models billed by the minute, `CharacterCount` for text-to-speech models billed by the character, and `ImageCount` for image models billed by the image. To match the invoice instead of the list prices, see [Turning usage into cost](#turning-usage-into-cost).

Each data set reads its newest rows first, a page at a time, and narrows the read to the date range of the report's filters on `CreatedUtc`, to the join keys of its identifier fields, and to the values the filters allow for the category, provider, connection, deployment and model (and for the voice usage, the channel, engine and outcome). A report that only groups and adds up the fields the index holds is calculated in the database.

## Related

- [AI Chat Session Analytics](chat-analytics.md) — per-session conversation metrics for chat.
- [Realtime Voice](realtime-voice.md) — the speech-to-speech sessions the voice figures are measured on.
