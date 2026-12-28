---
sidebar_label: AI Workflows
sidebar_position: 11
title: AI Chat with Workflows
description: How to use AI completion tasks in Orchard Core Workflows.
user_manual:
  - user-manual/ai/workflows
---

# AI Chat with Workflows

When combined with the **Workflows** feature, the **AI Services** module introduces new activities that allow workflows to interact directly with AI chat services.

The activities that read or change a chat session (**Set Conversation Variables**, the conversation flow activities, **Evaluate Conversation**, **Simulate Conversation**, **Rerun Conversation Analysis** and **Update Contact Memory**) also need the **AI Chat Services** feature (`CrestApps.OrchardCore.AI.Chat.Core`). A feature such as **AI Chat** or **AI Chat Interactions** enables it. Without it, the workflow editor does not show these activities.

Adding these activities in **Design** → **Workflows**, their fields and outcomes (**Done**, **Drew Blank**, **Failed**), and example uses are described in the User Manual under [AI in workflows](../user-manual/ai/workflows.md). This page covers the output and input contracts.

## AI Completion using Profile Task

This activity lets you request AI completions using an existing **AI Profile**, and store the response in a workflow property.
To use it, search for the **AI Completion using Profile** task in your workflow and specify a unique **Result Property Name**.
The generated response will be saved in this property.

For example, if the **Result Property Name** is `AI-CrestApps-Step1`, you can access the response later using:

```liquid
{{ Workflow.Output["AI-CrestApps-Step1"].Content }}
```

To prevent naming conflicts with other workflow tasks, it's recommended to prefix your **Result Property Name** with `AI-`.

The task's **Prompt template** is a Liquid template rendered with the selected profile available as `Profile`. An empty rendered prompt or an unknown profile ends the task on **Failed**, and an empty model response on **Drew Blank**.

### AI tools

The model can call AI tools while the task runs: the profile's tools, tool instances, agents and connections on the profile task, and the ones ticked on the **Capabilities** tab of the [direct config task](#ai-completion-using-direct-config-task). It is offered only those that the task's identity (see [Run AI tools as](#run-ai-tools-as)) may use, and each call is checked again for that identity, never for the user whose action started the workflow. A tool that asks for approval is not run, since nobody is there to approve it: the model is told why instead. The exception is a profile whose tool approval setting lets such tools run without asking: they run here too.

As in a chat, the model is also offered what nobody has to tick, when the identity may use it: the always-available agents, the built-in tools of the enabled features, and the search of the data source chosen on the profile or task. Don't rely on a built-in tool that hands something to the person in a chat, such as a file to download: a workflow has nobody to give it to, and the result holds only the text.

The result property holds the model's answer after its last tool call. What it wrote before a call, such as "Let me check", is left out, and a run that ends without an answer ends on **Drew Blank**. An answer based on the data source may contain citation markers such as `[doc:1]`; the result doesn't list the sources they stand for.

### Run AI tools as

A workflow has no person behind it, so by default the AI tools of both tasks run as a visitor, with the permissions of the **Anonymous** role. **Run AI tools as** picks a role instead: the tools then hold exactly that role's permissions, but not the **Authenticated** role's, and a tool that needs a signed-in person still refuses. Only a user who holds every permission of a role may pick it, and the **Administrator** role, or a role with the site owner permission, another security-critical permission or a permission that runs the site (such as managing tenants, features, settings, secrets or AI API keys), is never offered. While a role someone with more access picked stays on the task, a user who can't pick it can't change the task's prompt or settings; they may switch it to **Visitor** first. Nor can they change what the task's profile does (its tools, agents, connections, instructions or deployments) while the task runs it as that role, or what an agent does that the direct config task names. The AI tools that write and copy workflows apply the same rule. A recipe sets it with `RunToolsAsRoleName`; a role that does not exist or may not be chosen is ignored and logged, and the tools run as a visitor. Each run with a role is logged with the workflow and the role. See [Running AI work as a role](./tools.md#running-ai-work-as-a-role).

## AI Completion using Direct Config Task

This activity allows you to request AI completions by defining the configuration directly within the workflow, without relying on a predefined AI Profile.
To use it, search for the **AI Completion using Direct Config** task in your workflow and specify a unique **Result Property Name**.
The generated response will be saved in this property.

This task exposes the same parameters available in the **Chat interactions** experience, and its editor is organized into the same tabs. Each enabled feature contributes its own fields through dedicated display drivers, so the options you see depend on which features are turned on:

- **Content** — result property name, prompt template, orchestrator, chat deployment, utility deployment, system instructions, prompt template selectors, max response tokens, temperature, top P, frequency penalty, and presence penalty.
- **Knowledge** — data source, restrict answers to retrieved data only, strictness, retrieved documents, and the OData filter (contributed by the **AI Data Sources** feature); document retrieval mode and uploaded knowledgebase files (contributed by the **AI Documents** feature).
- **Capabilities** — tools, tool instances (contributed by the **AI Tool Instances** feature), MCP connections (contributed by the **AI MCP** feature), and A2A connections (contributed by the **AI A2A** feature). The tools card lists only the tools the editing user may pick, as the profile editor does: a tool someone with more access picked stays on the task and is shown as kept, and a forged post can't add one.

The **Run AI tools as** setting on the **Content** tab works as on the [profile task](#run-ai-tools-as).

:::note
This task requires the **AI Chat Interactions** feature (`CrestApps.OrchardCore.AI.Chat.Interactions`) to be enabled, because it reuses the same configuration model and completion flow used by Chat Interactions.
:::

When the **AI Documents** feature is enabled, the **Knowledge** tab also lets you upload text-based documents that act as a knowledgebase for the activity. Uploaded files are chunked, embedded, and indexed against the configured document index profile, keyed by the activity's embedded interaction identifier.

:::warning
The task doesn't search the uploaded documents yet: it calls the model directly, and the document search is prepared only for a chat. The same goes for the documents of the profile that the profile task uses. To give a workflow task your own content, use a data source.
:::

For example, if the **Result Property Name** is `AI-CrestApps-Step1`, you can access the response later using:

```liquid
{{ Workflow.Output["AI-CrestApps-Step1"].Content }}
```

As with other AI tasks, it's recommended to prefix your **Result Property Name** with `AI-` to avoid conflicts.

## Chat Session Workflow Events

The AI Services module triggers workflow events at key points in the chat session lifecycle. These events include full `Session` and `Profile` objects in their input dictionaries, enabling rich workflow automation.

### AI Chat Session Closed

Triggered when a chat session is closed (either naturally or by inactivity timeout).

| Input Property | Type | Description |
| --- | --- | --- |
| `SessionId` | string | The unique session identifier. |
| `ProfileId` | string | The AI profile identifier. |
| `Session` | AIChatSession | The full session object with extracted data and metadata. |
| `Profile` | AIProfile | The full AI profile configuration. |
| `ClosedBecauseFarewellDetected` | bool | Whether the session closed due to farewell intent detection. |

### AI Chat Session Post-Processed

Triggered after post-session processing completes on a closed session.

| Input Property | Type | Description |
| --- | --- | --- |
| `SessionId` | string | The unique session identifier. |
| `ProfileId` | string | The AI profile identifier. |
| `Session` | AIChatSession | The full session object. |
| `Profile` | AIProfile | The full AI profile configuration. |
| `Results` | Dictionary | Post-session processing results keyed by task name. |

### AI Chat Session Field Extracted

Triggered each time a data extraction field value is collected from the conversation.

| Input Property | Type | Description |
| --- | --- | --- |
| `SessionId` | string | The unique session identifier. |
| `ProfileId` | string | The AI profile identifier. |
| `Session` | AIChatSession | The full session object. |
| `Profile` | AIProfile | The full AI profile configuration. |
| `Changes` | List&lt;ExtractedFieldChange&gt; | The field changes extracted in this turn. |

Each `ExtractedFieldChange` has:
- `Key`: The field name.
- `Value`: The extracted value.
- `PreviousValue`: The previous value (if updated).

### AI Chat Session All Fields Extracted

Triggered once when **all** configured data extraction fields have been collected for a session. Unlike the per-field event, this fires only when every entry in the profile's data extraction configuration has at least one value.

| Input Property | Type | Description |
| --- | --- | --- |
| `SessionId` | string | The unique session identifier. |
| `ProfileId` | string | The AI profile identifier. |
| `Session` | AIChatSession | The full session object. |
| `Profile` | AIProfile | The full AI profile configuration. |
