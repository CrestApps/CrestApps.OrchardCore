---
sidebar_label: AI Chat Session Analytics
sidebar_position: 3
title: AI Chat Session Analytics
description: "Analytics for AI chat sessions in Orchard Core: conversation metrics, performance tracking, user segmentation and feedback analysis."
user_manual:
  - user-manual/ai/analytics
---

| | |
| --- | --- |
| **Feature Name** | AI Chat Session Analytics |
| **Feature ID** | `CrestApps.OrchardCore.AI.Chat.Analytics` |

Provides comprehensive analytics and reporting for AI chat sessions. Track conversation metrics, user engagement, model performance, and user satisfaction through reports on the [Reports](../modules/reports.md) framework.

## Overview

The **AI Chat Session Analytics** feature captures detailed metrics about every chat session — including session duration, message counts, resolution outcomes, response latency, token usage, and user feedback. The data is shown in three reports of the Reports module, which share its date range filter, renderer and CSV and Excel exports.

### Enabling Analytics

Enable the **AI Chat Session Analytics** feature, then tick **Enable session metrics** on each chat profile that should collect data (on the profile editor's **Data processing and metrics** tab). The feature depends on **Reports** (`CrestApps.OrchardCore.Reports`), which is enabled with it. The reports are under **Reports** → **Artificial intelligence reports**: **AI Chat Session Analytics** (`/Admin/Reports/view/ai-chat-session-analytics`), **AI Chat Extracted Data** (`ai-chat-extracted-data`) and **AI Chat Conversion Goals** (`ai-chat-conversion-goals`), all gated by `ViewChatAnalytics`. **AI Usage Analytics** (`ai-usage-analytics`) belongs to the **AI Usage Analytics** feature, needs the same permission, and is listed under **Reports** → **Billing and usage**.

> **Note:** Session metrics collection is disabled by default. You must enable it per-profile in the profile editor.

Running and reading the reports is described in the User Manual under [Analytics](../user-manual/ai/analytics.md).

### Prerequisites

- **AI Chat Services** (`CrestApps.OrchardCore.AI.Chat.Core`) must be enabled.
- At least one AI completion provider must be configured (e.g., OpenAI, Azure OpenAI, Ollama).

---

## Analytics Report

The **AI Chat Session Analytics** report (`AIChatSessionAnalyticsReport`) gives a view of your AI chat performance in sections: the overview, sessions by time of day and by day of week (in the site's time zone), who chats, performance, resolution and conversion, and feedback. It is filtered by the Reports date range, which applies to the session start, and an optional AI profile. The three reports start on **All time**, every session, as the old pages did (`DefaultDateRange => ReportDefaultDateRange.AllTime`), and take a single bound as "on or after" or "on or before"; relative ranges such as *Last 30 Days*, or custom dates, are a click away. Each section says what it measures, each figure has a tooltip, and a section with no data says how to start collecting it, such as turning on resolution detection. The performance section shows the average total, input and output tokens per session. The extracted data and conversion goals reports need an AI profile, since each profile extracts its own fields and has its own goals. The User Manual page [Analytics](../user-manual/ai/analytics.md#ai-chat-session-analytics) walks through the report with a screencast.

---

## Metrics Reference

### Conversation and Usage Metrics

These metrics provide an overview of how your chatbot is being used.

| Metric | Description |
| --- | --- |
| **Total Sessions** | The total number of chat conversations started within the selected period. |
| **Unique Visitors** | The number of distinct visitors who interacted with the chat, identified by visitor ID or user account. |
| **Containment Rate** | The percentage of sessions that were fully resolved by the bot without requiring human escalation. Higher is better. Also known as **Bot-Only Resolution Rate**. |
| **Abandonment Rate** | The percentage of sessions where the user left without reaching a resolution. May indicate user frustration or irrelevant responses. |
| **Avg Session Duration** | The average time from the first message to the last message in a session. |
| **Avg Messages/Session** | The average number of messages (user + assistant) exchanged per session. Indicates conversation depth and engagement. Also known as **Messages per Bot Session**. |
| **Returning User Rate** | The percentage of unique visitors who engaged with the bot in more than one session. A high rate indicates users find the bot useful enough to come back. |
| **Avg Steps to Resolve** | The average number of messages needed to reach a resolution in resolved sessions. Fewer steps means faster problem-solving. |
| **Resolved Sessions** | The number of sessions that ended with a natural resolution (the bot successfully handled the request). |
| **Abandoned Sessions** | The number of sessions that ended due to inactivity timeout without resolution. |
| **Active Sessions** | The number of sessions currently in progress that have not yet ended. |

### ⏰ Usage Distribution

#### Time of Day

Shows how chat sessions are distributed across the 24 hours of the day. Each hour displays a bar chart showing relative session volume. Use this to:
- Identify **peak usage hours** for capacity planning
- Schedule maintenance during low-traffic periods
- Optimize staffing if human escalation is available

#### Day of Week

Shows how chat sessions are distributed across the seven days of the week. Helps identify:
- **Busiest days** that may need additional resources
- **Weekend vs. weekday** usage patterns
- Seasonal or recurring trends

> **Localization:** Day-of-week names (Sunday, Monday, etc.) and time labels (AM/PM) are fully localizable through the standard Orchard Core localization system (PO files).

### 👥 User Segmentation

Breakdown of chat sessions by user authentication status.

| Metric | Description |
| --- | --- |
| **Authenticated Sessions** | Sessions initiated by logged-in users with a known user account. |
| **Anonymous Sessions** | Sessions from visitors who were not logged in, tracked by a browser-generated visitor ID. |
| **Unique Logged-in Users** | The number of distinct authenticated user accounts that initiated sessions. |
| **Unique Anonymous Visitors** | The number of distinct anonymous visitors identified by their browser-generated visitor ID. |

A stacked progress bar shows the **authenticated vs. anonymous split** as a percentage.

### Model and System Performance

Metrics about AI model response speed and resource consumption. These are captured automatically when the AI provider returns token usage and latency data.

| Metric | Description |
| --- | --- |
| **Avg Response Latency** | The average time (in milliseconds) the AI model takes to generate a complete response. Lower latency means faster responses. |
| **Total Tokens Used** | The total number of tokens (input + output) consumed across all sessions. Token usage directly affects API costs. |
| **Input Tokens** | The total prompt tokens sent to the AI model, including conversation history, system instructions, and user messages. |
| **Output Tokens** | The total completion tokens generated by the AI model in assistant responses. |
| **Avg Tokens/Session** | The average total tokens consumed per session. Useful for estimating per-conversation costs. |
| **Avg Input Tokens/Session** | Average input tokens per session. High values may indicate lengthy conversation histories or verbose system prompts. |
| **Avg Output Tokens/Session** | Average output tokens per session. Indicates how verbose AI responses are on average. |

:::note
Performance metrics are only available when the AI provider reports token usage. Not all providers return this data for streaming responses.
:::

### Resolution and Conversion Metrics

These metrics are powered by AI-based post-session analysis.

#### Resolution Detection

| Metric | Description |
| --- | --- |
| **Resolution Rate** | The percentage of closed sessions that were determined to be semantically resolved. Unlike simple timeout-based detection, this uses semantic analysis of the conversation content to determine if the user's needs were met. |
| **Resolved** | Sessions where semantic analysis determined the user's query or task was successfully addressed, regardless of how the session ended. |
| **Unresolved** | Sessions where semantic analysis determined the user's needs were not fully met. Review these to identify areas for improvement. |

#### Goal-Based Conversion

| Metric | Description |
| --- | --- |
| **Avg Conversion Score** | The average conversion score as a percentage of the maximum possible score across all evaluated sessions. Based on AI evaluation of configured conversion goals. |
| **Evaluated Sessions** | The number of sessions that were evaluated against the configured conversion goals. |
| **High Performing** | Percentage of evaluated sessions that scored 70% or higher on conversion goals. These sessions are meeting or exceeding expectations. |
| **Low Performing** | Percentage of evaluated sessions that scored below 30% on conversion goals. These sessions need attention and may indicate configuration or response quality issues. |

A progress bar visualizes the **overall conversion progress** as a ratio of total score to maximum possible score.

:::note
Resolution and conversion metrics require enabling **Resolution Detection** and/or **Conversion Metrics** in the profile's analytics settings. Data only appears after sessions have been closed and processed.
:::

### 😊 User Feedback

Summary of user satisfaction ratings collected during chat sessions.

| Metric | Description |
| --- | --- |
| **Positive Ratings** | The number of sessions where users gave a thumbs up (👍), indicating a satisfactory experience. |
| **Negative Ratings** | The number of sessions where users gave a thumbs down (👎), indicating a poor experience. Review these sessions to identify improvement areas. |
| **Satisfaction Rate** | The percentage of positive ratings out of all sessions that received feedback. Higher is better. |
| **Feedback Rate** | The percentage of total sessions where users provided a rating. A low rate may indicate users aren't being prompted to rate. |

A stacked progress bar visualizes the **positive vs. negative feedback ratio**.

:::tip
If the feedback rate is low, consider adding more prominent rating prompts to your chat widget configuration.
:::

:::tip
When session metrics are enabled, thumbs up (👍) and thumbs down (👎) buttons appear on all assistant messages in the chat widget, the admin chat widget, and the AI Chat UI. Users can rate the session to provide feedback.
:::

---

## Export

Every report exports through the Reports export formats: CSV, and Excel when **Reports (OpenXml)** is enabled. An export of these three reports is one flat table, the only section of the document in `ReportRunMode.Export`, with the invariant column names of the old pages' CSV, so scripts that parse it keep working:

- **AI Chat Session Analytics**: a row per session, with the columns below.
- **AI Chat Conversion Goals**: `SessionStartedUtc`, `SessionId`, `TotalPoints`, then a column per goal, named after it.
- **AI Chat Extracted Data**: `SessionStartedUtc`, `SessionId`, then a column per extracted field, named after it.

The CSV starts with a UTF-8 byte order mark, as every report CSV does, and guards values that start like a formula.

### Session Fields

| Column | Description |
| --- | --- |
| `SessionId` | Unique identifier for the chat session |
| `ProfileId` | The AI profile used in the session |
| `VisitorId` | Persistent anonymous visitor identifier |
| `UserId` | Authenticated user ID (if available) |
| `IsAuthenticated` | Whether the user was logged in |
| `SessionStartedUtc` | Session start timestamp (ISO 8601) |
| `SessionEndedUtc` | Session end timestamp (ISO 8601) |
| `MessageCount` | Total messages in the session |
| `HandleTimeSeconds` | Session duration in seconds |
| `IsResolved` | Whether the session was resolved |

### Permissions

| Permission | Description |
| --- | --- |
| **View AI chat analytics** (`ViewChatAnalytics`) | Run the AI chat reports and the AI usage report, and export the AI usage report. |
| **Export AI chat analytics** (`ExportChatAnalytics`) | Export **AI Chat Session Analytics**, **AI Chat Conversion Goals** and **AI Chat Extracted Data**, with **View AI chat analytics**: their `ExportPermission`. Without it the export buttons are hidden, the export is refused, and a report subscription can't attach their file. |

---

## How Metrics Are Collected

### Session Lifecycle

1. **Session Start**: When a user sends their first message, a session event record is created with the session ID, profile ID, visitor/user ID, and start timestamp.
2. **Message Completion**: After each AI response, token usage and response latency are accumulated on the session event record.
3. **Session End (Resolved)**: When the bot naturally concludes the conversation (e.g., farewell intent), the session is marked as resolved.
4. **Session End (Abandoned)**: A background task periodically checks for inactive sessions and closes them as "abandoned" after the configured inactivity timeout.

### Data Storage

Analytics events are stored as documents in the YesSql database using the AI collection. A map index (`AIChatSessionMetricsIndex`) provides optimized querying across multiple dimensions including:
- Session ID, Profile ID
- Date ranges (`SessionStartedUtc`, `SessionEndedUtc`)
- Time-of-day (`HourOfDay`, `DayOfWeek`)
- Visitor and user identifiers
- Resolution status

---

## Configuration

### Per-Profile Session Metrics

Session metrics collection is **disabled by default**. To enable it for a specific AI profile:

Tick **Enable session metrics** in the analytics section of the profile editor's **Data processing and metrics** tab. The analytics fields only appear on profiles saved with the **Chat** type.

When enabled, the following data is captured for each chat session:
- Session start/end timestamps and duration
- Message counts and resolution outcomes
- Token usage (input/output) per completion
- Response latency per completion
- User feedback ratings (thumbs up/down)

### User Feedback (Thumbs Up / Down)

When session metrics are enabled on a profile, assistant messages in the chat UI display thumbs up and thumbs down buttons alongside the copy button. This applies to:
- The **frontend chat widget** (Widget-AIChat)
- The **admin chat widget** (AIChatAdminWidget)
- The **AI Chat session UI** (AIChatSessionChat)

Ratings are per-session (not per-message). The most recent rating is stored and displayed in the analytics feedback section.

### Inactivity Timeout

Sessions are considered "abandoned" when they exceed the **Session inactivity timeout (minutes)** configured on the AI profile's **Data processing and metrics** tab (default 30 minutes). The background task runs every 10 minutes to close inactive sessions.

### AI Resolution Detection

By default, sessions closed by inactivity timeout are marked as "abandoned." When **Enable AI resolution detection** is checked in the analytics section, the system uses AI to analyze the conversation transcript and determine if the user's query was semantically resolved — even if no explicit close action occurred.

This dramatically reduces false-positive abandonment rates. For example, a user who asks a question, receives a satisfactory answer, and simply stops chatting would be correctly classified as "resolved" rather than "abandoned."

AI Resolution Detection is enabled by default when session metrics are active.

### Conversion Metrics

Conversion metrics allow you to define **custom goals** for each AI profile and measure how well chat sessions achieve them. This follows industry-standard approaches similar to CSAT (Customer Satisfaction), NPS (Net Promoter Score), and task completion rate — but is fully customizable per profile.

#### Configuring Conversion Goals

Goals are added under **Enable conversion metrics** on the profile editor's **Data processing and metrics** tab (see [AI profiles](../user-manual/ai/profiles.md#data-processing-and-metrics)). Each goal has:

- **Name**: A unique identifier for the goal (alphanumeric + underscores).
- **Description**: Instructions for the AI on how to evaluate this goal. Required.
- **Min score** / **Max score**: The scoring range (default: 0–10). The minimum cannot be negative and the maximum must be greater than the minimum.

Per-session goal scores are listed in the **AI Chat Conversion Goals** report.

After a session closes, the AI evaluates the conversation against each configured goal and assigns a score within the defined range. The results include per-goal scores with reasoning, an aggregate conversion score, and a conversion rate percentage.

#### Example Goals

| Goal | Description | Range |
| --- | --- | --- |
| `customer_satisfaction` | Rate how satisfied the user appeared based on their responses and tone. | 0–10 |
| `issue_resolution` | Rate whether the user's primary issue was fully resolved. | 0–10 |
| `product_recommendation` | Rate whether the assistant successfully recommended relevant products. | 0–5 |

#### Analytics Dashboard

Conversion metrics appear in the analytics report and are available through the `queryChatSessionMetrics` AI tool. The tool returns:
- Number of sessions evaluated
- Average conversion rate (percentage)
- Average score and max score

### Token Usage

Token usage data is captured from AI completion responses when available. The amount of data depends on the AI provider:

- **Azure OpenAI**: Reports `InputTokenCount`, `OutputTokenCount`, and `TotalTokenCount`
- **OpenAI**: Reports token usage for non-streaming completions
- **Ollama**: Token reporting may vary by model

Provider usage across every completion, and the talk time of automated voice calls, is reported on the
[AI Usage Analytics](./usage-analytics.md) page.

---

## Extending Analytics

The analytics are reports of the [Reports](../modules/reports.md) framework, so a module adds its own figures as another report rather than as a section of these:

1. Read the sessions through `IAIChatSessionEventReader` (`ListAsync(new AIChatSessionEventQuery { ProfileId, FromUtc, ToUtc })`).
2. Implement `IReport` with a static `Name`, `DisplayName`, `Description`, `Category` and `Permission`, and build a `ReportDocument` from the sessions.
3. List `AIChatReportFilters.Profile` (or `AIChatReportFilters.RequiredProfile`) in `IReportFilterMetadata.FilterNames` to get the AI profile filter, and read it with `context.Filter.GetOrDefault<string>(AIChatReportFilters.ProfileId)`.
4. Register it with `services.AddReport<TReport>()` in a startup that requires `ReportsConstants.Feature`.

```csharp
public sealed class LongSessionsReport : IReport, IReportFilterMetadata
{
    private readonly IAIChatSessionEventReader _reader;

    public LongSessionsReport(IAIChatSessionEventReader reader) => _reader = reader;

    public static string Name => "my-long-ai-sessions";
    public static LocalizationSource DisplayName { get; } = LocalizationSource.Create<LongSessionsReport>("Long AI chat sessions");
    public static LocalizationSource Description { get; } = LocalizationSource.Create<LongSessionsReport>("Sessions with more than 20 messages.");
    public static string Category => ReportsConstants.Categories.AIReports;
    public static Permission Permission => ChatAnalyticsPermissionProvider.ViewChatAnalytics;

    public IReadOnlyCollection<string> FilterNames { get; } = [AIChatReportFilters.Profile];

    public async Task<ReportDocument> RunAsync(ReportContext context, CancellationToken cancellationToken = default)
    {
        var range = context.Filter.GetDateRange();
        var sessions = await _reader.ListAsync(new AIChatSessionEventQuery
        {
            ProfileId = context.Filter.GetOrDefault<string>(AIChatReportFilters.ProfileId),
            FromUtc = range.FromUtc,
            ToUtc = range.ToUtc,
        }, cancellationToken);

        return new ReportDocument().Add(ReportSection.ForMetrics("Long sessions",
        [
            new ReportMetric("Sessions", ReportFormat.Number(sessions.Count(session => session.MessageCount > 20))),
        ]));
    }
}
```

---

## AI Tools for Analytics

When the **AI Chat Session Analytics** feature is enabled alongside the **Orchard Core AI Agent** feature, three AI tools become available for use in chat profiles:

### Query Chat Session Metrics

| | |
| --- | --- |
| **Tool Name** | `queryChatSessionMetrics` |
| **Category** | AI Analytics |

Queries aggregated chat session metrics from the analytics index. Returns statistics like total sessions, average messages per session, resolution rate, average handle time, token usage, rating distribution, and breakdowns by hour-of-day and day-of-week.

**Parameters:**

| Parameter | Type | Description |
| --- | --- | --- |
| `profileId` | string | Optional. Filter metrics to a specific AI profile by its ID. |
| `startDateUtc` | string | Optional. Start date in ISO 8601 format. |
| `endDateUtc` | string | Optional. End date in ISO 8601 format. |

:::tip
Combine this tool with the **Generate Chart** tool to create visual dashboards. The AI model can query metrics and then render them as Chart.js visualizations.
:::

### List AI Profiles

| | |
| --- | --- |
| **Tool Name** | `listAIProfiles` |
| **Category** | AI Profiles |

Lists AI profiles with optional filters for type and enabled features.

**Parameters:**

| Parameter | Type | Description |
| --- | --- | --- |
| `type` | string | Optional. Filter by profile type: `Chat`, `Utility`, or `Embedding`. |
| `onlyWithMetricsEnabled` | boolean | Optional. Only return profiles with session analytics enabled. |
| `onlyWithDataExtraction` | boolean | Optional. Only return profiles with data extraction enabled. |
| `onlyWithPostSessionProcessing` | boolean | Optional. Only return profiles with post-session processing enabled. |

### View AI Profile

| | |
| --- | --- |
| **Tool Name** | `viewAIProfile` |
| **Category** | AI Profiles |

Retrieves detailed configuration for a specific AI profile including analytics settings, data extraction entries, and post-session processing tasks.

**Parameters:**

| Parameter | Type | Description |
| --- | --- | --- |
| `profileId` | string | The unique ID of the AI profile. |
| `profileName` | string | The technical name (used if `profileId` is not provided). |

---

## Post-Session Processing

Post-session processing runs after a chat session is closed and performs AI-powered analysis on the full conversation transcript. Configure tasks in the **Data processing and metrics** tab of each AI profile.

### Task Types

| Type | Description |
| --- | --- |
| **Predefined options** | The AI selects one or more values from a predefined list. Used for dispositions, classifications, or any scenario where outcomes are known upfront. Each option has a **Value** (the identifier stored as the result) and an optional **Description** (helps the AI understand when to select this option). An **Allow multiple values** checkbox controls whether the AI can select more than one option. |
| **Semantic** | The AI generates freeform text based on the provided instructions. Used for summaries, sentiment analysis, or any open-ended analysis task. |

### Configuring Tasks

Tasks are configured under **Enable post-session processing** on the profile editor's **Data processing and metrics** tab; the fields are described in the User Manual under [AI profiles](../user-manual/ai/profiles.md#data-processing-and-metrics). Rules enforced on save:

- Task names must be unique and use only letters, digits and underscores.
- A **Predefined options** task needs at least one option, and option values must be unique.
- Enabling post-session processing requires at least one task.
- The **Instructions** field uses a Markdown editor, and tools selected on the post-session **Capabilities** tab are only available during post-session processing.

For data extraction entries on the same **Data processing and metrics** tab, entry descriptions use multiline textareas so longer extraction guidance is easier to author and review.

### Tool Capabilities

When AI tools are registered in the system, a **Capabilities** tab appears alongside the Tasks tab in the post-session processing configuration. Tools selected here are made available to the AI model during post-session analysis, enabling it to perform actions beyond text generation — such as querying external systems or updating records. Post-session processing runs with no signed-in user and no conversation. By default it runs as a visitor, so tools that need a permission, such as `sendNotification`, `sendEmail` and `sendSmsMessage`, don't run there. **Run post-session tasks as**, on the **Post-session processing** card of the profile or the profile template, picks a role instead: the tasks and **Analyze again** then hold exactly that role's permissions, never those of the staff member who clicks; the conversation simulator does too for a user who may pick the role, and runs as a visitor for anyone else. Pick a role made for the task, such as one with **Send notifications with AI tools** to notify a team. Only a user who holds every permission of a role may pick it, and the **Administrator** role, or a role with the site owner permission or another security-critical permission, is never offered. While a role someone with more access picked stays, a user who can't pick it can't change the post-session tasks. See [Running AI work as a role](./tools.md#running-ai-work-as-a-role).

Only tools the current user has permission to access are shown. Tools are organized by category with search and bulk-selection controls.

### Example: Disposition Task

A typical disposition task classifies the outcome of a conversation:

- **Name**: `disposition`
- **Type**: Predefined Options
- **Instructions**: "Classify the outcome of this conversation based on the user's final state."
- **Options**:
  - Value: `Resolved`, Description: "The user's question or issue was fully addressed."
  - Value: `Escalated`, Description: "The user requested to speak with a human agent."
  - Value: `Abandoned`, Description: "The user left without completing their request."

### Example: Semantic Summary Task

- **Name**: `summary`
- **Type**: Semantic
- **Instructions**: "Write a concise 2-3 sentence summary of the conversation."

### Retry Behavior

Each post-session task is attempted up to **3 times** before being permanently marked as failed. If a task attempt errors or the AI model returns malformed or truncated structured output (for example, only `{` or other non-parseable JSON after tool execution), that attempt is recorded as `Failed` with an error message and retried on the next background processing cycle. The `Attempts` counter on each task result tracks how many times processing has been attempted.

Tasks are considered fully processed when they are either **Succeeded** or **Failed** (after exhausting all retry attempts). Once every configured task reaches a terminal state, the session's post-session processing is marked as complete and the **AI Chat Session Post-Processed** workflow event is triggered.
