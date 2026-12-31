---
sidebar_label: Conversation Workflows
title: AI Conversations and Workflows
description: "The conversation scope, variables, the AI Conversation Starting and AI Tool Called events, the Workflow tool source and the inputs workflows receive."
user_manual:
  - user-manual/ai/conversation-workflows
---

# AI Conversations and Workflows

Website chats, automated text threads and AI phone calls are all AI conversations. This page describes how code and workflows take part in them. How to build the workflows in the admin is in the User Manual under [Automate AI conversations](../user-manual/ai/conversation-workflows.md).

<YouTube video="ai-conversation-workflows" title="Video overview of AI conversations and workflows" />

<YouTube video="ai-conversation-routing-and-events" title="Video of routing, declining and following conversations with events" />

## The conversation scope

`AIConversationScope` (in `CrestApps.OrchardCore.AI.Core.Conversations`) holds the `AIConversationContext` of the conversation the current code runs for. It flows with the async call, so a tool the model calls, the system message rendered while the request is built, and a workflow a tool starts all read the same conversation.

| Property | Meaning |
| --- | --- |
| `Channel` | `Chat`, `Sms`, `Phone` or `Email` (`AIConversationChannels`) |
| `Direction` | `Inbound` or `Outbound` (`AIConversationDirections`) |
| `Session` | The `AIChatSession`, when it exists |
| `Profile` | The `AIProfile` answering |
| `ActivityId` | The omnichannel activity, for calls and texts |
| `Contact` | The contact content item, when known |
| `CustomerAddress`, `BusinessAddress` | The customer's number and ours |
| `Values` | Extra template values: `Activity`, `Subject`, `Campaign`, `Endpoint` |

Text threads and phone calls (both the turn-based engine and the realtime engine) begin a scope for each turn or call with `IOmnichannelConversationContextFactory`. A website or admin chat has no channel scope; `AIConversationScope.Resolve()` then describes it from the chat session in `AIInvocationScope`.

## Conversation variables

Variables are text values kept on the session as `AIConversationVariablesMetadata`. Before a session exists (an outbound call not yet dialed), they are kept on the activity and carried into the conversation from there.

```csharp
session.SetConversationVariable("tier", "gold");
var tier = session.GetConversationVariables()["tier"];
```

They are set by the **Set Conversation Variables** task, by a starting handler, by the **Create AI Activity** task and by data extraction (each extracted field is also stored as a variable).

## Liquid in the system message

`AIConversationLiquidCompletionContextBuilderHandler` renders the author's own instructions inside the composed system message: the system message of the profile or of the chat interaction. What other handlers add, such as the note about a contact, stays as written, because it may repeat braces a customer typed.

The template values are `Variables`, `Conversation` (an `AIConversationTemplateModel`), `Session`, `Profile`, `Contact` and each entry of `Values`.

`IAIProfileTextRenderer` renders the instructions, and the opening message and prompt template of a profile too. It allows the standard Liquid filters and `date`, `format_date`, `local`, `utc` and `t`. No model knows what day it is, so instructions that depend on it say it: `Today is {{ "now" | date: "%A, %Y-%m-%d" }}.` uses the site's clock and the reader's time zone. Write the month as a number: `%B` gives the month of the culture's own calendar, which is a Hijri month for Arabic (Saudi Arabia). Orchard Core's other filters, such as `users_by_name` and `query`, are not available: a person who may edit profiles would otherwise read records they have no permission for. Instructions that use another filter, or don't parse, are used as written and the reason is logged.

## Tools on automated conversations

Automated text threads, messaging conversations and turn-based calls call the completion service directly. Anyone can text the number, write to the address or call, so the customer is a visitor: `AIConversationTools.AttachForVisitorAsync` gives them the profile's tools from `IToolRegistry` (tools, tool instances, MCP connections and agents) that the access gate offers a visitor, plus the channel's system tools (end call, press keys, transfer to a person), held to the same check. A tool a visitor may not call is not offered, even when a staff member's request started the turn. Realtime (speech-to-speech) calls run as the same visitor, so their session is offered the same tools. A tool is offered to a visitor when it is marked safe for anonymous callers, when the Anonymous role holds its permission, or when its policy decides for visitors.

`AIConversationToolParameterContextResolver` fills tool-instance parameters bound to these context keys:

| Key | Value |
| --- | --- |
| `conversation.channel`, `conversation.direction`, `conversation.session_id` | The conversation |
| `conversation.customer_address`, `conversation.business_address` | The customer's number and ours |
| `activity.id`, `contact.id`, `contact.name` | The records the conversation is about |
| `variables.<name>` | Any conversation variable |

On turn-based calls, `AIConversationTools.LimitRunTime` wraps every tool but the system tools in a `TimeLimitedAIFunction`. A tool gets 8 seconds (`AIConversationTools.DefaultCallToolTimeout`) unless its function sets the `CrestApps.TimeoutSeconds` additional property (`TimeLimitedAIFunction.TimeoutSecondsProperty`; zero means no limit). When the limit passes, the tool's token is cancelled and the model receives a result telling it the tool did not answer, so it can tell the caller. When a tool runs longer than 1.5 seconds, the caller hears one short filler line per turn ("One moment, please.", in the call's language), and the end of that line does not restart listening.

`AIConversationTools.RecordRuns` reports each tool that has run as an `AIToolRun` (name, arguments and result), whatever the provider's response shows of it. Automated SMS keeps these with the customer's message and, when a reply that was never sent is asked for again, passes those of every message the reply answers to `AIConversationTools.Replay`, so a tool that already ran returns its first result instead of running a second time. A tool whose kind is `Read` still runs when the model calls it with other arguments, because it changes nothing and the reply may need what the first attempt did not look up.

## Before the conversation starts

`IAIConversationStartingService` runs every `IAIConversationStartingHandler` before a conversation's first message, within a budget of 3 seconds for inbound conversations and 30 seconds for outbound ones. Each handler adds to an `AIConversationStartingResult`: `Variables`, a `ProfileId`, or `Declined` with a `DeclineReason`. Failures and timeouts are logged and the conversation starts anyway.

It runs for inbound AI calls before the call is answered, inbound texts to an AI number before the conversation is created, automated activities before they are placed (by the background pass and by **Place Call or Send Message**), and website chats before their first answer (variables only).

The Workflows feature registers a handler that triggers the **AI Conversation Starting** event (`AIConversationStartingEvent`). Its tasks write to the result in `Workflow.Input.StartingResult`.

## Workflow tools

The **Workflow** tool-instance source (`WorkflowToolConstants.SourceName`) runs a workflow type that starts with the **AI Tool Called** event (`AIToolCalledEvent`). The function:

1. resolves the instance's declared parameters with `AIToolParameterBinder` (an instance without parameters exposes one `request` string);
2. starts the workflow in the current request with `IWorkflowManager.StartWorkflowAsync`, correlated to the session;
3. sets `CrestApps.TimeoutSeconds` from the instance's **Time limit on calls** (`WorkflowToolSettings.TimeoutSeconds`), when set;
4. returns the workflow's `Output` as JSON, `{"status":"accepted"}` when the workflow halted on a blocking activity, or `{"status":"error","message":...}` when it faulted.

## Workflow input

Every AI conversation workflow receives `AIConversationWorkflowInput.Build(conversation)`:

| Key | Value |
| --- | --- |
| `Channel`, `Direction`, `SessionId`, `ProfileId`, `ActivityId` | The conversation |
| `ContactId`, `ContactName`, `Contact` | The contact |
| `CustomerAddress`, `BusinessAddress` | The numbers |
| `Variables` | The conversation variables |
| `Arguments`, `ToolName` | **AI Tool Called** only |
| `StartingResult` | **AI Conversation Starting** only |

The AI session events (**Field Extracted**, **Closed**, **Post-Processed**) also carry `Variables`, and **Closed** and **Post-Processed** carry `Transcript` (one `Customer:` or `Assistant:` line per turn) and `Turns` (`AIConversationTurn` records), built by `AIConversationTranscript`.
