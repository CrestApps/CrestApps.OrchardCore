---
sidebar_label: Reports
sidebar_position: 35
title: Reports
description: Find a report, set its date range and filters, and export it to CSV, Excel or PDF.
technical_manual:
  - contact-center/report-catalog
  - contact-center/agents-queues-dialer
  - modules/report-builder/index
  - modules/reports
  - omnichannel/crm
---

Reports show what happened in your contact center over a period you choose: calls, queues, agents' time, campaigns, leads and AI conversations. Every report lives under the **Reports** menu, grouped by category: *Executive*, *Operations*, *Queue and routing*, *Agent performance*, *Workforce and payroll*, *Billing and usage*, *CRM and campaigns*, *Compliance and audit*, and *Technical and IT*. Reports from other modules can appear under *General*. The menu lists the categories in alphabetical order, and the **Reports** page shows the reports with no category first, without a heading.

| | |
| --- | --- |
| **Menu** | **Reports** → *category* → *report* |
| **Permissions** | View Contact Center reports (supervisors and administrators have it by default); View Omnichannel reports for the CRM and campaign reports (administrators and supervisors have it by default) |
| **Permissions** | Each report has the permission of the module that provides it. **View contact center reports** opens the Contact Center reports (supervisors and administrators have it by default). **View omnichannel reports** opens the CRM and campaign reports (administrators have it by default, and so does anyone who may manage activities). A report with its own permission, such as **Run 'Phone number verifications' report**, needs that one. **Manage report subscriptions** opens **Reports** → **Subscriptions** (administrators have it by default). |
| **Features** | Reports, for CSV export; Reports (OpenXml) adds Excel export, and Reports (PDF) adds PDF export. Contact Center reports appear when Contact Center Work Distribution is also on; the CRM reports come with Omnichannel Management and Omnichannel CRM. |

<AskYourAdmin />

<YouTube video="reports-run-and-export" title="Video overview of finding, running, filtering and exporting reports" />
<YouTube video="contact-center-reports" title="Video overview of Contact Center reports: running, filtering, reading and exporting a report" />

<YouTube video="contact-center-reports-catalog" title="Video tour of the report categories and which report answers which question" />

<YouTube video="reports-run-and-export" title="Video of finding a report in the Reports menu" start={47} end={79} />

You only see the reports your permissions allow.

<YouTube video="reports-run-and-export" title="Video of the permissions that decide which reports you see" start={79} end={121} />

If the **Reports** page says *No reports are available*, ask your administrator to turn on a feature that adds reports, or to give you the permission.

To build your own reports with drag and drop, see [Report Builder](report-builder/build-a-report.md).

## Run a report

<YouTube video="reports-run-and-export" title="Video of running a report and choosing its date range" start={121} end={190} />
<YouTube video="contact-center-reports" title="Video of running a report and choosing the date range" start={108} end={161} />

1. Open **Reports** and pick a category, then a report.
2. Set the **Date range**. It starts on **today** (from the start to the end of the day), in the site's time zone, unless the report starts on a period of its own: the AI chat and usage reports start on **All time**, the AI QA Dashboard on the last 7 days, and Hours by Category on this week. Pick a preset or a custom range (see [Date range choices](#date-range-choices)). A Contact Center report covers up to 400 days, and a report on agents' time up to 31 days (see [Agent time over long periods](#agent-time-over-long-periods)).
3. Set the filters the report offers, such as **Queue group**, **Queue**, **Agent**, **Channel**, **Direction**, **Campaign group**, **Campaign**, **Source**, **Status**, **Interaction type**, **Dialer profile**, **Queue state**, **Disposition**, **Activity ID** or **Reason**. Each report shows only the filters it uses. In **Disposition** you can tick several dispositions at once.
4. Click **Show**.
5. To keep a copy, click **Export CSV**. When the Reports (OpenXml) or Reports (PDF) feature is on, the button becomes an **Export** menu with **Export CSV**, **Export Excel (.xlsx)** and **Export PDF**. Excel puts each section of the report on its own worksheet. PDF lays the report out as it looks on screen, with its charts, and numbers the pages; a wide table turns the pages sideways.

<YouTube video="reports-run-and-export" title="Video of filtering a report" start={190} end={237} />
<YouTube video="contact-center-reports" title="Video of filtering a report" start={161} end={192} />

How the filters work:

- A filter left on *All* (for example *All queues*) does not narrow the report.
- Filters combine: picking a queue, an agent, the Voice channel and the Inbound direction shows only what matches all four.
- Every number, total, percentage and average is worked out again from the filtered records, so it always matches what you picked.
- An export uses the same date range and filters as the report on screen. It keeps the detail, subtotal and grand-total rows, in the order shown. The file is named after the report and the first and last day of the period, for example `contact-center-call-insights-20260929-to-20261029.csv`; an open-ended period names the day it has (`-from-20260929` or `-to-20261029`), and **All time** ends in `-all-time`.
- A report can need a permission of its own to export, such as **Export AI chat analytics** for the AI chat reports. Without it, the export button is hidden, and a subscription can't attach the file.
- A link in a table, such as the session of a conversation in the AI QA Dashboard, opens what it names. An export writes its text.
- If a report needs a feature your site does not use (for example call transfers or recording), it shows the notice *Capability not enabled*, which names that feature, instead of showing zeroes. A report that still has real figures leaves out only the columns that feature would fill.

<YouTube video="reports-run-and-export" title="Video of exporting a report to CSV, Excel and PDF" start={237} end={313} />

Reports of the modules above can be emailed on a schedule (see [Email a report on a schedule](#email-a-report-on-a-schedule)). Reports you build yourself in the [Report Builder](report-builder/index.md) cannot be subscribed to; to email one, use the **Email report** task in a workflow (see [Report Builder workflows](report-builder/workflows.md)).
The reports of this page can be emailed on a schedule; see [Email a report on a schedule](#email-a-report-on-a-schedule). A report made with the [Report Builder](report-builder/index.md) cannot be subscribed to: use the **Email report** task of a workflow instead.
=======
<YouTube video="contact-center-reports" title="Video of exporting a report to CSV, Excel and PDF" start={257} end={289} />

Any report in this list can also be emailed on a schedule, see [Email a report on a schedule](#email-a-report-on-a-schedule). Reports built with the [Report Builder](report-builder/index.md) cannot be subscribed to; to send one by email, use a workflow with the **Email report** task.

## What the main numbers mean

The cards at the top of **Executive performance dashboard**, **Call insights** and many other reports use the same definitions everywhere, so a number means the same thing in every report. Every percentage is worked out from counts, never by averaging other percentages.

<YouTube video="contact-center-reports" title="Video of the main numbers on the executive dashboard" start={192} end={257} />

| Number | What it means |
| --- | --- |
| **Interactions** | Every call or message in the period. A transfer, consult, conference or callback stays part of the same interaction. |
| **Inbound offered** | The inbound interactions. |
| **Inbound answered** and the answer rate | Inbound interactions an agent took, and that count divided by *Inbound offered*. A caller the platform only answered to play the queue or to record a voicemail is not answered. |
| **Abandoned** and the abandonment rate | Inbound callers who hung up while waiting in a queue or while an agent was being offered the call, before anybody answered. The rate is *Abandoned* divided by *Inbound offered*. Every abandon counts, however short. |
| **Voicemail** | Inbound calls the platform sent to voicemail instead of connecting: the offer rang out, the queue's maximum wait passed, the entry point was closed, or the queue was full. |
| **Callback requested** | Inbound callers who accepted the queue's offer of a callback instead of waiting. |
| **Failed** | Calls that failed for a technical reason: the provider reported an error, or the call could not be placed or bridged. A caller who hangs up before anyone answers is an abandon, never a failure. |
| **Avg speed of answer** | How long inbound callers waited, from the moment the call was created to the moment an agent answered, averaged over answered inbound calls. |
| **Avg handle time** | The talk, hold and wrap-up time of a handled call, averaged over answered calls. Abandoned, voicemail and failed calls are left out. |
| **Transfer rate** | The share of answered calls that were transferred at least once. |
| **Recording coverage** | The share of answered voice calls that have a recording. |
| **Service level** (per queue) | Inbound calls answered within the queue's service-level threshold, divided by inbound answered plus abandoned. Voicemail, callback and failed calls are left out. A queue with no threshold shows none. |
| **Utilization** and **Occupancy** (per agent) | Utilization is busy plus wrap-up time divided by all signed-in time. Occupancy is busy plus wrap-up time divided by the time the agent was available, reserved, busy or in wrap-up. Neither says how well an agent works. |

*Voicemail* and *Callback requested* are neither answered nor abandoned. They count toward *Inbound offered* but not toward the abandonment rate or the service level, and each has its own column.

## Email a report on a schedule

With **Report subscriptions** on, a report can be emailed every day, week or month, such as your queue service level every Monday morning. It is a feature under **Tools** → **Features**, in the *Reporting* category, and it needs the **Reports** feature and the **Email** feature, which it turns on with it. Report Subscriptions adds **Reports** → **Subscriptions**, and **Manage report subscriptions** is the permission that opens it (administrators have it by default). A person can only choose a report they may open.

<YouTube video="report-subscriptions" title="Video overview of report subscriptions" />

<YouTube video="report-subscriptions" title="Video of turning on Report Subscriptions and its permission" start={59} end={111} />

**Email must be set up first.** A subscription goes out through your site's email provider. Under **Settings** → **Email**, the site says *No email providers are currently enabled* until you enable a provider feature, such as the SMTP provider, and enter its settings (sender address, host name, port and, when the server asks for them, credentials). Until then a subscription can be saved, but each send fails, and the list tells you why.

<YouTube video="report-subscriptions" title="Video of setting up the email provider that subscriptions need" start={111} end={164} />

<YouTube video="report-subscriptions" title="Video of adding a subscription" start={164} end={229} />

1. On **Reports** → **Subscriptions**, click **Add subscription**.
2. Choose the **Report**, listed by category. **Name** is optional; the report's name is used when it is blank.
3. Choose when to **Send** it: *Every day, for the day before*, *Every week, for the 7 days before*, or *Every month, for the month before*.
4. Choose the **Day of the week** (for a weekly report) or the **Day of the month**, from 1 to 28 (for a monthly one), and the **Hour**, from 0 to 23, in your site's time zone.
5. Under **Email to**, enter the addresses, separated by commas. Choose a file format under **Attach the report as** (*CSV*, *Excel (.xlsx)* or *PDF*) to get the report as a file too, or leave *No file*. The email shows the report's numbers and tables either way.
6. Leave **On** ticked, and click **Save**, or **Save and send now** to send it straight away for the period before.

<YouTube video="report-subscriptions" title="Video of Save and send now and of reading why a send failed" start={229} end={266} />

The list shows each subscription with its schedule, its recipients and when it goes out next, and you can search it by name. A background task checks every five minutes for subscriptions that are due and sends them. If a send fails, such as when the site's email is not set up, the row says *Last run didn't go out* with the reason, and the subscription's page shows when it goes out next and what happened last time. Fix the cause, and save it again with **Save and send now**. Untick **On** to pause a subscription: it stays in the list with an *Off* badge and is not sent. **Delete** removes it.

<YouTube video="report-subscriptions" title="Video of pausing, searching and deleting subscriptions" start={266} end={291} />

Reports you build yourself in the [Report Builder](report-builder/index.md) cannot be subscribed to. To email one, use the **Email report** task in a workflow (see [Report Builder workflows](report-builder/workflows.md)).

## Show a report on the dashboard

With the **Admin Dashboard** feature on (under **Tools** → **Features**), any report you may view can be a widget on the admin dashboard: its figures, tables and charts for a period that moves with the clock, so the numbers are there without opening the report. The **Report** widget shows any report on this page. The **Custom Report** widget, which comes with the Report Builder, shows a report you built (see [Show a report on the dashboard](report-builder/share-and-run.md#show-a-report-on-the-dashboard)).

<YouTube video="reports-dashboard-widgets" title="Video overview of report widgets on the dashboard" />

<YouTube video="reports-dashboard-widgets" title="Video of turning on the Admin Dashboard and opening its editor" start={55} end={85} />

1. Open the admin **Dashboard** and click **Manage dashboard**, then **Add widget**, and pick **Report**.
2. **Position**, **Width** and **Height** place the tile on the dashboard, and **Title** is the name above it.
3. Choose the **Report**. The list has every report you may view under **Reports**, by category.
4. Choose the **Period**: *Today*, *Yesterday*, *Last 7 days*, *Last 30 days*, *Last 90 days*, *This month*, *Last month*, *This year*, *Last 12 months*, *All time*, or *Custom dates*, which asks for a **From** and a **To** day. Every period except custom dates moves with the clock: the last 30 days is always the 30 days up to now.
5. Choose what to **Show**: *Figures and tables*, *Figures only*, *Tables only*, *Charts only* or *Everything*. A report that has only a table shows nothing under *Figures only*.
6. **Rows per table** limits how many rows of each table appear (it starts at 5), and **Keep for (minutes)** is how long the widget keeps what it shows before it runs the report again (it starts at 30). 0 runs the report on every visit. Saving the widget starts over.
7. Click **Publish**, then **Close Editor**.

<YouTube video="reports-dashboard-widgets" title="Video of adding a Report widget" start={85} end={154} />

Each tile has its title at the top, says its period in words, says when its result was made, and has an **Open the full report** link that opens the report with its filters and exports. A figure with nothing to measure for the period, such as a rate when no tickets were solved, says **No data**.

<YouTube video="reports-dashboard-widgets" title="Video of the dashboard tiles" start={154} end={175} />

Every tile checks the person looking at it. Someone who may open the dashboard but not the report sees *You can't view the report* in its place, instead of numbers, and a widget that has no report chosen says *Choose the report this widget shows by editing it*. If the report cannot run, the tile says so, and the details are in the log. A tile that has nothing for its period says *Nothing to show for this period*.

<YouTube video="reports-dashboard-widgets" title="Video of what each person sees on the dashboard" start={213} end={227} />

The **Access the admin dashboard** permission opens the dashboard, and **Manage the admin dashboard** opens its editor. The person also needs the permission of each report whose tile they should see.

## Ask the assistant

With the **Orchard Core AI Agent** feature on, an AI profile can run, query, build, share and schedule reports from a sentence in the chat. The person chatting needs the same permissions as on the pages: the permission of a report to run it, unless it is a designed report shared with them; **Build reports and manage own custom reports and views** to query data and build reports; and **Manage report subscriptions** to schedule them. A designed report still runs with its owner's access, as on its page.

<YouTube video="report-builder-ai-tools" title="Video of running, querying, building, sharing and scheduling reports by chat" />

- **Reports** tools find, describe, run and export reports, and manage report subscriptions.
- **Report builder** tools (when the Report Builder is on) read data sets, run ad hoc queries, and save, restore, share and delete designed reports, report views and report groups.
- The **Reports agent** and **Report builder agent** carry the same tools: tick an agent on the profile instead when the assistant should hand reporting jobs to it.
- Sharing a report, creating or revoking a share link, deleting, and creating, sending or deleting a subscription ask first: the chat shows **Allow this action?**, and nothing happens until you click **Allow**.

Tick the tools on the profile's **Capabilities** tab with **Select All in Reports** and **Select All in Report Builder**. See [Report tools](../ai/tools.md#report-tools) for every tool.

## Agent time over long periods

<YouTube video="reports-run-and-export" title="Video of a period that is too long and of a report whose feature is off" start={313} end={354} />
<YouTube video="contact-center-reports" title="Video of the 31-day limit on reports about agents' time" start={289} end={343} />

The reports on agents' time read every state change of every agent in the period: all the *Workforce and payroll* reports, **Agent presence audit** and **Agent activity timeline**. To keep them quick, they have these limits:

- **31 days at a time.** A longer period shows *This period is too long for this report*, with the longest period allowed and the number of days you picked, and no figures. Pick 31 days or fewer, for example one month at a time. An export has the same limit. Your administrator can change both limits.
- **5,000 rows on screen.** **Agent presence audit** lists the most recent 5,000 changes and **Agent activity timeline** the first 5,000 entries, with a note above the table that gives the total. Pick an agent or a shorter period to see the rest. An export of **Agent presence audit** lists every change; **Agent activity timeline** exports its first 5,000 entries. The timeline's summary at the top still counts every entry.
- **Too much to read in time.** If the period still holds more than the database can read in time, the report shows *This period is too large to report*. Pick an agent or a shorter period and run it again.

Reports of agents' time over many days are quick because the site keeps a summary of each finished day for every agent. The figures are the same as adding up every change: the first and last day of the period, today, and any day that changed after it was summarized are always worked out from the changes themselves.

### Date range choices

| Choice | What it covers |
| --- | --- |
| **Relative days** | **Today**, **Yesterday**, **Last 24 hours**, **Last 7 days**, **Last 30 days**, **Last 90 days**. |
| **Calendar periods** | **This week**, **Last week**, **This month**, **Last month**, **This quarter**, **Last quarter**, **This year**, **Last year**. |
| **Rolling months** | **Last 3 months**, **Last 6 months**, **Last 12 months**. |
| **Custom range** | A start and an end date and time that you pick. Empty, they default to today from 00:00 to 23:59. |
| **On or before** | Everything up to a date and time, with no start. A report that starts on today reads it from today instead. |
| **On or after** | Everything from a date and time, with no end. A report that starts on today reads it up to today instead. |
| **All time** | Every date. Offered by the reports that start on a period of their own, such as the AI chat reports. |

The button always shows the range you picked in words, for example *From Jan 1, 2026 to Jan 31, 2026*. Weeks start on the first day of the week for your language settings.

## Statistics in 15-minute intervals

<YouTube video="contact-center-interval-statistics" title="Video of the Interval Statistics page, rebuilding days and the interval data sets" />

With **Contact Center Interval Statistics** turned on, the site keeps the numbers of every queue and agent in 15-minute intervals: how much work was offered and answered, the service level, waits and handle time, and how long each agent was signed in and in each state. Workforce planning uses them, and you can build your own reports on them.

1. Go to **Interaction center** → **Management** → **Interval statistics** to see how far they are computed and today's totals so far. Days are UTC days. The **Progress** card shows the **Last run**, the **Last 30 days computed**, **Today computed** and how long the statistics are **Kept for**, 760 days by default. The **Today so far** card shows today's totals.
2. In **Reports** → **Report builder**, add the **Queue intervals** or **Agent intervals** data set. Group by **Half hour** or **Hour** to see longer intervals.
3. After changing a queue's service level threshold, enter the **First day** and **Last day** under **Rebuild** and select **Rebuild**. A few days are computed again every five minutes. Rebuilding needs the **Manage the contact center** permission.

:::note[New sites]
When the feature is first turned on, earlier days are filled in a few at a time, starting from today. Nothing before the first call or agent sign-in is computed.
:::

## The reports by category

<YouTube video="contact-center-reports-catalog" title="Video tour of the report categories and which report answers which question" />

The **Reports** page and the **Reports** menu group the Contact Center reports into the categories below. Each category answers a different kind of question: *Executive* for the whole center at a glance, *Operations* and *Queue and routing* for how calls and queues performed, *Agent performance* for people, *Workforce and payroll* for the time agents spend in each state, *Billing and usage* for what was used, *Compliance and audit* for the records behind the totals, and *Technical and IT* for providers and failures. *CRM and campaigns* holds the campaign and lead reports of the CRM, and the CRM's activity reports sit in *Operations*, *Queue and routing*, *Agent performance* and *Compliance and audit* beside these. The CRM reports are described in [Leads, Accounts and Opportunities](leads-accounts-opportunities.md#reports) and the Omnichannel pages.

### Executive

<YouTube video="contact-center-reports-catalog" title="Video of the Executive reports" start={49} end={78} />

| Report | What it shows |
| --- | --- |
| **Executive performance dashboard** | Enterprise KPI cards and interactive charts for interaction demand, accessibility, channel mix, queue service level, agent workload, and operating efficiency. |

### Operations

<YouTube video="contact-center-reports-catalog" title="Video of the Operations reports" start={78} end={121} />

| Report | What it shows |
| --- | --- |
| **Call insights** | Inbound and outbound call volume, answered, abandoned, and failed calls, handle time, and a daily trend. |
| **Call quality** | How calls rated, the agents and network paths poor calls cluster on, their likely cause, and each poor call's measurements. |
| **Channel performance** | Interaction performance grouped by voice, chat, email, SMS, and other supported channels. |
| **Day-of-week performance** | Interaction demand, outcomes, and response metrics grouped by weekday. |
| **Dialer activity and health** | Whether the dialer is dialing, idle, holding back, has nothing to call or has stalled; its last pacing cycle and call per campaign and dialer profile; calls and routing decisions per hour; and suppressed attempts by reason. |
| **Direction performance** | Inbound and outbound interaction performance with consistent outcome and duration metrics. |
| **Hour-of-day performance** | Interaction demand, outcomes, and response metrics grouped by UTC hour. |
| **Interaction lifecycle duration** | Average wait, connected, wrap-up, and end-to-end duration by interaction status. |
| **Interaction outcome summary** | Interaction volume and response metrics grouped by normalized lifecycle outcome. |
| **Interaction volume trend** | Daily offered, answered, abandoned, and failed interaction volume. |
| **Interval performance** | Daily interaction outcomes, answer and abandonment rates, speed of answer, and handle time. |

### Queue and routing

<YouTube video="contact-center-reports-catalog" title="Video of the Queue and routing reports" start={121} end={171} />

| Report | What it shows |
| --- | --- |
| **Agent availability and wait time** | Live, per agent: how long each has waited for a call, today's calls, session health, stale states, and why each queue or campaign is or is not giving them work. |
| **Dialer decision log** | Every routing decision and dial suppression: the activity, queue, campaign and agents it was about, the outcome and the reason, counts by reason, and queues with work due now that routing has gone quiet on. |
| **High-wait interaction detail** | Interaction-level audit of customers who waited at least 60 seconds. |
| **Queue abandonment analysis** | Inbound queue offered, answered, abandoned, abandonment rate, and wait before abandonment. |
| **Queue handle time analysis** | Total, average, and maximum connected plus wrap-up time by queue. |
| **Queue performance summary** | Interaction volume, outcomes, answer rate, abandonment, ASA, and AHT by queue. |
| **Queue service level** | Queue service level calculated from answered-within-threshold interactions and eligible offered interactions. |
| **Queue transfer performance** | Handled interactions, transferred interactions, transfer events, and transfer rate by queue. |
| **Queue usage** | Per-queue handled, answered, and abandoned volume, handle time, and current waiting depth. |
| **Queue wait time analysis** | Total, average, and maximum customer wait time by queue. |
| **Transfer analysis** | Transfer volume, completion, destination type, result, and completion time. |

### Agent performance

<YouTube video="contact-center-reports-catalog" title="Video of the Agent performance reports" start={171} end={213} />

| Report | What it shows |
| --- | --- |
| **Agent handle time analysis** | Per-agent handled volume, connected time, wrap-up time, and total handle time. |
| **Agent inbound performance** | Inbound handled volume, outcomes, transfers, recording count, and handle time by agent. |
| **Agent interaction volume** | Handled, answered, failed, transferred, recorded, and average handle time by agent. |
| **Agent occupancy** | Busy plus wrap-up time divided by available, reserved, busy, and wrap-up time. |
| **Agent outbound performance** | Outbound handled volume, outcomes, transfers, recording count, and handle time by agent. |
| **Agent outcome performance** | Interaction outcomes and average handle time by agent, ordered by failed volume. |
| **Agent productivity** | Per-agent handled volume, talk time, average handle time, and completed activities. |
| **Agent transfer performance** | Transfer volume and supporting interaction metrics by agent. |
| **Agent utilization** | Busy plus wrap-up time divided by total observed signed-in time. |
| **Agent wrap-up performance** | Per-agent wrap-up starts, completions, completion rate, average duration, and total duration. |
| **Talk, hold, ring and queue wait** | Talk time with hold taken out, hold, ring time and missed offers by agent, and the real queue wait and abandons by queue, from the calls' recorded changes. |

### Workforce and payroll

<YouTube video="contact-center-reports-catalog" title="Video of the Workforce and payroll reports" start={213} end={262} />

| Report | What it shows |
| --- | --- |
| **Agent break and away analysis** | Break count, total time, average duration, and longest duration by agent. |
| **Agent time summary** | Observed signed-in, available, busy, wrap-up, break, and other not-ready time by agent. |
| **Campaign signed-in hours** | Observed signed-in agent time attributed to campaign memberships. |
| **Daily agent timecard** | Daily observed on-duty, productive presence, working, and break time by agent. |
| **Payroll timecard inputs** | Observed on-duty, productive presence, break, meeting, training, and other not-ready time for payroll review; pay rates and schedules are not applied. |
| **Presence reason breakdown** | Observed presence duration and interval count by status and reason. |
| **Presence status duration** | Total observed duration and share of signed-in time for every presence status. |
| **Queue signed-in hours** | Observed signed-in agent time attributed to queue memberships. |
| **Ready versus not-ready time** | Ready, actively working, and not-ready time by agent. |
| **Reconciled payroll timecard** | Per agent per day, signed-in time beside the time in each state to the second, with a check that flags every day that does not add up. |

### Billing and usage

<YouTube video="contact-center-reports-catalog" title="Video of the Billing and usage reports" start={262} end={293} />

| Report | What it shows |
| --- | --- |
| **Agent usage for billing** | Interaction counts and measured service time by agent for staffing, payroll, and chargeback support. |
| **Channel usage for billing** | Interaction counts and measured service time by channel for service allocation and chargeback. |
| **Daily usage for billing** | Daily interaction counts and measured service time for invoice period reconciliation. |
| **Provider usage for billing** | Interaction counts and measured service time by communications provider for vendor invoice reconciliation. |
| **Queue usage for billing** | Interaction counts, connected time, wrap-up, queue wait, transfers, and recordings by queue for invoice support. |

### Compliance and audit

<YouTube video="contact-center-reports-catalog" title="Video of the Compliance and audit reports" start={293} end={333} />

| Report | What it shows |
| --- | --- |
| **Abandoned interaction detail** | Interaction-level audit of inbound customers who left before answer. |
| **Agent activity timeline** | Every agent state, offer, connection and call change in order, with start, end, duration and who made each change. |
| **Agent presence audit** | Detailed auditable presence transitions with status, reason, and membership counts. |
| **Agent recording coverage** | Recorded interaction volume and supporting performance metrics by agent. |
| **Interaction detail** | One row per interaction with routing, agent, provider, timing, and transfer details. |
| **Long interaction detail** | Interaction-level audit of connected sessions lasting at least 15 minutes. |
| **Recording coverage** | Answered voice interaction recording coverage grouped by provider. |

### Technical and IT

<YouTube video="contact-center-reports-catalog" title="Video of the Technical and IT reports" start={333} end={355} />

| Report | What it shows |
| --- | --- |
| **Call leg performance** | Provider call-leg volume, answer state, status, and average duration for technical operations. |
| **Failed interaction detail** | Interaction-level audit of failed communications. |
| **Provider performance** | Interaction outcomes and duration metrics grouped by executing communications provider. |

### CRM and campaigns

| Report | What it shows |
| --- | --- |
| **Campaign summary** | Per-campaign completed-versus-pending progress across the activity inventory, with the pending records split by what the dialer can do with them right now. |
| **Dialer queue inventory** | What each campaign queue holds right now, by the dialer profile its items are stamped with, and why the records that are not being dialed are held back. |
| **Subject inventory** | Per-subject completed-versus-pending progress across the activity inventory. |

## Which report answers which question

| Question | Report |
| --- | --- |
| How many calls came in and out, and how many were answered or abandoned? | **Call insights** |
| Are calls sounding bad, for whom, and why? | **Call quality** |
| How long do agents talk, hold and ring, and how long do callers wait? | **Talk, hold, ring and queue wait** |
| What did each agent handle, and what is their average handle time? | **Agent productivity** |
| How busy is each queue right now and over the period? | **Queue usage** |
| How far along is each campaign or subject, and how many numbers were not in service? | **Campaign summary** (see [below](#campaign-summary)), **Subject inventory** |
| How many of a campaign's pending records can be dialed right now, and why can the rest not? | **Campaign summary** (see [below](#campaign-summary)) |
| What did an agent do, minute by minute? | **Agent activity timeline** |
| Why is an available agent not getting calls, and how long has each agent waited? | **Agent availability and wait time** (see [below](#agent-availability-and-wait-time)) |
| How much paid time did each agent spend in each state? | **Reconciled payroll timecard** and the other *Workforce and payroll* reports |
| Which dispositions are agents choosing? | **Disposition breakdown** |
| Which numbers did the dialer call, and how did each call end? | **Dialer call detail** (see [below](#dialer-call-detail)) |
| Is the dialer dialing, waiting for agents, out of work, or stuck? | **Dialer activity and health** (see [below](#dialer-activity-and-health)) |
| What is waiting in each campaign queue right now, and why is it not being dialed? | **Dialer queue inventory** (see [below](#dialer-queue-inventory)) |
| Why was a record not called, or why did an agent not get a call? Has routing stopped looking at a queue? | **Dialer decision log** (see [below](#dialer-decision-log)) |
| How often did the AI hand a conversation to a person? | **AI handoff and containment** |
| How many leads converted, from which source and list, and what is in the sales pipeline? | **Lead funnel**, **Lead conversion by source and list**, **Opportunity pipeline** (see [Leads, Accounts and Opportunities](leads-accounts-opportunities.md#reports)) |
| What did the store sell, and what did it keep after refunds? What is an average order worth? Which products, categories and countries sold most? How much tax did orders charge, and what did promotion codes take off? | **Sales**, **Sales by product**, **Sales by category**, **Sales by country**, **Tax on orders**, **Discounts on orders**, **Refunds** under *Commerce* (see [Carts and orders](commerce/carts-and-orders.md#store-reports)) |
| Who buys, how many come back, and how many checkouts end in a sale? | **Customers**, **Checkouts** under *Commerce* |
| Which paid orders still have to ship, how fast does the store ship, and what is running out of stock? | **Orders to ship**, **Shipping times**, **Stock on hand**, **Stock movements** under *Commerce* |
| Are buyers downloading what they bought, and what do they think of it? | **Downloads**, **Product reviews** under *Commerce* |

## Agent availability and wait time

**Agent availability and wait time**, under *Queue and routing*, answers "why is this agent not getting calls?". It shows each agent as they are right now: how long they have waited for a call, the calls they took today, whether their workspace is really connected, anything stuck on them, and, for every queue and campaign they can work, whether they can be given work and why not. Use it when an agent says they are free but nothing comes through, when the live dashboard and the time reports disagree, or before you move people between queues.

The report is live: it ignores the **Date range** and reads everything as of the moment you click **Show**. "Today" starts at midnight in the site's time zone. Pick an **Agent** to look at one person.

### Who is listed

- If you oversee queues or campaigns (they are on your own [agent entitlement](skills-and-entitlements.md) record), the report lists every agent who is entitled to, or signed in to, one of them. That includes agents the [live dashboard](live-dashboard.md) leaves out, such as an agent who shows as Available but is signed in to nothing, or only to a queue you do not oversee.
- If you oversee nothing, the report lists every agent.
- If you pick an **Agent**, the report shows that agent, whoever oversees them.

### Agents

| Column | What it shows |
| --- | --- |
| **Presence** | The agent's state now, with its reason, for example *Break (Lunch)*. *Busy* means on a call. |
| **Available since (UTC)** and **Idle time** | For an Available agent, when they last became free and how long ago that was. Routing offers work first to the agent who has been free the longest, by this time. |
| **Last call assigned (UTC)** | When routing last gave the agent work. |
| **Last call ended (UTC)** | When the agent's last call ended. |
| **Calls today** | How many times the agent went on a call today. |
| **Longest wait between calls** | The longest stretch today the agent was ready for a call (Available, or being offered one) without getting one, including the stretch still running now. |
| **Signed in to** | The queues and campaigns the agent is signed in to, or *Nothing*. |
| **Live session** | *Yes* when the agent's workspace is connected and has checked in recently (within 90 seconds, unless your administrator changed it). *No: offline, disconnected or no recent heartbeat* means the workspace was closed, lost its connection or stopped checking in. *No session* means the agent has not opened their workspace. Routing only offers work to an agent with a live session. |
| **Heartbeat age** | How long ago the agent's workspace last checked in. |
| **On live dashboard** | Whether your live dashboard shows the agent, and if not, why: *not signed in to any queue or campaign*, or *not signed in to a queue or campaign you oversee*. |
| **Stale-state flags** | Anything stuck on the agent (see [Stale-state flags](#stale-state-flags)). Shown in red. |
| **History check** | A note when the agent's state now and their recorded history disagree (see [History check](#history-check)). Shown in red. |

### Why each queue or campaign is or is not giving work

One row for every queue and campaign the agent is entitled to or signed in to.

| Column | What it shows |
| --- | --- |
| **Queue or campaign** and **Type** | The queue or campaign, and which one it is. |
| **Entitled** | Whether a manager has allowed the agent to work it. |
| **Signed in** | Whether the agent is signed in to it now. |
| **Waiting** | How many items are waiting in it. |
| **Eligible now** | *Yes* when the agent can be given work from it right now. |
| **Why not eligible** | Every reason the agent cannot be given work from it, or, when they can, why they still may not be getting any. Shown in red when the agent is not eligible. |
| **Routing detail** | When work is waiting and the agent passes the checks above, what routing itself says about the agent for the next waiting item, in its own words: for example a missing skill, their place in the longest-idle line, or that they already had the call. |

The reasons in **Why not eligible** are the checks routing makes, in the same order:

| Reason | What it means and what to do |
| --- | --- |
| **The queue no longer exists**, **The queue is turned off**, **Closed by its business hours** | Nobody gets work from this queue now. Check the queue's settings or its business hours. |
| **Not entitled to this queue** (or campaign) | A manager has not allowed the agent to work it. Change the agent's entitlements. |
| **Not signed in to this queue** (or campaign) | The agent is allowed to work it but did not sign in to it. Ask them to sign in to it from their workspace. |
| **No live session** | The agent's workspace is closed, disconnected or has stopped checking in. Ask them to reopen or reload it. |
| **The live session is not signed in to it** | The workspace the agent has open is not signed in to this queue. Ask them to sign in again. |
| **Not Available (presence is ...)** | The agent is on a break, on a call, in wrap-up or in another state that does not take work. |
| **At capacity (x/y active interactions)** | The agent is already handling as many interactions as they are allowed at once. |
| **Routing passes this agent over for the next waiting item** | The agent passes every check, but routing chose not to offer them the next item; the **Routing detail** says why, for example a missing required skill, or that they declined the call or transferred it away, so it goes to someone who has not had it first. |
| **None: next in line for the waiting work** | Routing will offer the agent the next waiting item. |
| **None: eligible, but another agent is ahead in line** | The agent can take work, but someone else gets the next item first. |
| **None, but no work is waiting** | The agent can take work; there is simply nothing waiting. |
| **None, but no waiting item can be worked now** | Items are waiting, but none can be offered yet, for example campaign records scheduled for later. |

An agent with no queue or campaign at all shows one row: **Not entitled to or signed in to any queue or campaign.**

### Stale-state flags

A flag means something is holding the agent in a state that nothing real is behind. For an agent the live dashboard shows, **Free agent** in the **More** menu of their card releases it.

| Flag | What it means |
| --- | --- |
| **Available with no live session** | The agent is marked Available but their workspace is not connected, so routing passes them over. The time reports still count them as Available. |
| **Unresolved soft-phone call record** | A call is still open on the agent's soft phone although the phone service no longer has it, cannot find it, or the browser that placed it is gone. This is how an agent can show *On a call* with nobody on the line. |
| **Open interaction although the provider reports the call ended** | A Contact Center call is still open although the phone service says it ended. |
| **Busy with no live interaction** and **Reserved with no live interaction** | The agent's state says they are on a call or being offered one, but there is no call or offer behind it. |
| **Held reservation that no offer or call backs** | The agent is still holding an offer that is no longer ringing. |
| **Work assigned with no offer or call behind it** | Work is still assigned to the agent although no offer or call is in progress. |
| **Holds reservation ...** | An offer may be ringing for the agent right now. Not a problem on its own; it turns into a held-reservation flag if it stays. |
| **Stale work not checked** | Stuck calls and states are found by the Contact Center Supervision & Live Dashboard feature, which is off. Ask your administrator to turn it on. |

### History check

The *Workforce and payroll* reports, such as **Agent time summary**, count an agent's time from the state changes the system recorded, up to now when no later change is recorded. The **History check** column says when that record and the agent's state now disagree:

- **No sign-out is recorded after the change to ... so the time summary counts this agent as ... up to now, but the agent has no live session.** The agent left without signing out (for example they closed the browser), so the time reports keep counting them, for example as Available for many hours, although nobody is there.
- **The profile says ..., but the last recorded change is to ...** The agent's state now is not the one the record ends with.
- **No state change is recorded for this agent.** The time reports show no time for an agent who is signed in now.

### Find out why an agent is not getting calls

1. Open **Reports** → **Queue and routing** → **Agent availability and wait time**, pick the **Agent** and click **Show**.
2. In **Agents**, check **Presence**, **Live session** and **Stale-state flags**. A red flag usually is the answer: use **Free agent** on the live dashboard, or ask the agent to reload their workspace.
3. In **Why each queue or campaign is or is not giving work**, find the queue or campaign that has work **Waiting** and read **Why not eligible** and **Routing detail**.
4. If **On live dashboard** says *No*, the row says why the board does not show the agent.

## Dialer call detail

**Dialer call detail**, under *CRM and campaigns*, lists the phone numbers the dialer called, one row per call attempt, with how each one ended. Use it when you want the numbers behind a count: every number that ended as *No answer* today, or everything a campaign dialed this week.

| Column | What it shows |
| --- | --- |
| **Phone number** | The number that was dialed. |
| **Contact** | The contact the number belongs to. |
| **Campaign** | The campaign the call was made for. |
| **Last disposition** | The disposition the attempt ended with. A disposition that has since been deleted shows as *(Unknown disposition)*; an attempt that has not ended yet shows *(No disposition)*. |
| **Attempts** | How many times this contact had been tried, counting this attempt. |
| **Completed** | When the attempt ended, in the site time zone. Empty while the attempt is still scheduled or being dialed. |
| **Agent** | The user the attempt was handed to, or *(Unassigned)*. |
| **Status** | The status of the attempt, such as *Completed*, *Scheduled* or *Dialing*. |

How it works:

- The report opens with **Source** set to **Dialer**, so it shows dialed work only. Change **Source** to see other work, or pick *All sources*.
- The **Date range** covers the time an attempt ended. An attempt that has not ended yet is listed under the time it is scheduled to be dialed.
- Filter by **Campaign group**, **Campaign**, **Channel**, **Source**, **Status** and **Disposition**. Tick several dispositions, for example *No answer* and *Busy*, to list the numbers that ended either way.
- Rows are listed newest first, 100 to a page. The line above the table says which rows you are looking at; type a page number in **Page** and click **Show** to move to another page.
- **Export CSV** (or **Export Excel (.xlsx)**) downloads every matching row, not only the page on screen, so the list can be worked outside the system or loaded again later.

## Dialer activity and health

<YouTube video="contact-center-dialer-reports" title="Video overview of the dialer reports: activity and health, the decision log, the inventory and the last pacing decision" />

<YouTube video="contact-center-dialer-reports" title="Video of the Dialer activity and health report and what each state means" start={50} end={147} />

**Dialer activity and health**, under *Operations*, tells you what the dialer is doing for each campaign it dials automatically, and what it did over the period you pick. It appears when the Contact Center Paced Dialing feature is on.

A dialer that places no calls can be in three very different situations, and the report keeps them apart:

| State | What it means | What to do |
| --- | --- | --- |
| **Stalled** | Records are waiting but the dialer has not finished a pass over the campaign for several minutes (five, unless your administrator changed it). The report shows the warning *Due work is waiting but no pacing cycle has completed for N minutes*. | Tell your administrator: the dialer has stopped, not run out of work. |
| **Idle: no agent available** | The dialer keeps checking the campaign and finds records it may call, but no agent is free to take the call. | Sign more agents in to the campaign, or bring agents back from a break. |
| **Not pacing: pacing lock not acquired** | Records are waiting, but the dialer could not take the lock it needs to pace the campaign, so every pass skips itself. The report shows a warning naming the campaigns and since when. | Tell your administrator: the dialer is not running, and the cause is the lock, not the data. |
| **Nothing to call** / **Nothing due** | The dialer keeps checking and finds nothing it may call right now: the campaign has no records waiting, or they are scheduled for later or waiting out their retry delay. | Nothing, unless you expected records to be due. Load more records if the campaign has run out. |

Other states are **Dialing** (the last pass placed calls), **Holding back** (the dialer chose not to call: the compliance check refused the numbers, the abandoned-call cap was reached, or calls already ringing cover the free agents) and **Starting** (records arrived a moment ago).

The report has these sections:

| Section | What it shows |
| --- | --- |
| **Dialer right now** | The overall state, how many campaigns have records waiting, how many have a pacing lock not acquired, and how many are stalled, idle, holding back, dialing or have nothing due. |
| **Campaign queues** | One row per campaign: its state, when the dialer's last pass started and finished, how it ended (for example *Placed 2*, *No agents* or *Nothing due*, with how many passes in a row ended that way), why, the **Last call placed** and the **Last call assigned** (when, which agent, which record), and how many passes, calls and routing decisions there were in the period. |
| **Dialer profiles** | One row per dialer profile: its mode, its last pass, the last call placed, and the calls placed, answered and abandoned and the attempts suppressed in the period. |
| **Calls per hour** | A chart of calls placed, answered by a person and abandoned, hour by hour (day by day for a period longer than a month). |
| **Campaign routing decisions per hour** | A chart of how often a record was routed to an agent and how often no agent was available. |
| **Suppressed attempts by reason** | How many calls the compliance check refused, by reason: do not call, the national do-not-call registry, outside the calling window, number not in service, compliance check unavailable, abandonment rate cap reached, out of attempts, waiting out the retry delay and no number to dial. |

The state and the **Last cycle** columns always describe right now, whatever date range you pick; the counts and charts cover the date range. Times are shown in the site's time zone. The same state is shown as a banner on the [live dashboard](live-dashboard.md#dialer-banner).

## Dialer queue inventory

<YouTube video="contact-center-dialer-reports" title="Video of the Dialer queue inventory" start={260} end={277} />

**Dialer queue inventory**, under *CRM and campaigns*, shows what the dialer holds right now: what is waiting in each campaign's queue, which dialer profile those records are stamped with, how many can be dialed now, and why the rest are held back. Use it when a campaign has pending records and agents are available but nothing is being dialed. It answers on one screen, without reading logs.

The report always shows the present. The **Date range** does not change it; the times it shows are in the site's time zone. Filter it by **Campaign group** and **Campaign**.

The **Right now** cards at the top add up every row: **Campaign queues**, **Waiting**, **Reserved**, **Assigned**, **Pending**, **Dialable now**, **Held back**, **Not in any queue** and **Not explained**.

The **Campaign queues by stamped dialer profile** table has one row for each campaign queue and dialer profile its records are stamped with, and one row for each campaign's pending records that are not in its queue at all.

| Column | What it shows |
| --- | --- |
| **Campaign** | The campaign. |
| **Queue** | *Campaign queue* for records in the campaign's queue, or *Not in the campaign queue* for pending records that are not in it. |
| **Stamped dialer profile** | The dialer profile the dialer uses for these records. It is chosen when the records are loaded. *(None stamped)* means the records carry none; *(No longer exists)* means the profile was deleted. A turned-off or deleted profile is shown in red. |
| **Mode** and **Profile on** | The stamped profile's dialing mode, and whether it is turned on. |
| **Activity dialer profile** | The dialer profiles the activities themselves carry, with how many carry each. |
| **Waiting**, **Reserved**, **Assigned** | How many of the queue's records are waiting, offered to an agent, or with an agent. |
| **Oldest waiting** | When the record that has waited longest entered the queue. |
| **Pending** | How many of these records have not been started yet. |
| **Source / type / channel** | Where the pending records came from, whether they are worked by people or automatically, and their channel, with a count for each combination. |
| **Dialable now** | How many pending records the dialer could dial right now. |
| **Held back** and **Held back because** | How many cannot be dialed now, and why: the dialer profile is turned off or no longer exists, scheduled for later, waiting out the retry delay, out of attempts, outside the calling window, do not call, number not in service, or another compliance reason. *Not explained* counts the records past the first 2,000 of a campaign, which are counted but not checked one by one. |
| **Queue pacing** | Whether the system is dialing the queue. The system paces a queue by the record at the front of it, so a turned-off or deleted profile there stops the whole queue, even when the records behind it are stamped with a profile that is on. |
| **Flags** | Problems to fix, in red: records stamped with a different dialer profile than their activity carries, pending records that are in no queue, and a stamped profile that is turned off or no longer exists. |
| **Last dialed** | When the queue last placed a call. |

The **Campaign summary** report splits the same pending records the same way (see [below](#campaign-summary)), so the two reports agree. This report's **Held back** counts every record that cannot be dialed now; the Campaign summary shows scheduled, not-in-a-queue and assigned records in columns of their own, so its **Held back** is what is left.

The **Why records are held back** table lists each reason again, with the **Count** of records and, for records that wait by themselves (scheduled for later, retry delay), when the first becomes due.

What to do about a flag:

- **The stamped dialer profile is turned off**: turn the profile on (see [Dialer Profiles](dialer-profiles.md)), or load the records again under a profile that is on (see [Dialer loads](load-inventory.md#dialer-loads)).
- **The stamped dialer profile no longer exists**: load the records again under a profile that exists.
- **Pending activities in no queue**: load the records into the campaign again so they are queued.
- **Stamped differently from their activity**: the dialer uses the stamped profile. Load the records again if they should be dialed under the activity's own profile.

## Campaign summary

**Campaign summary**, under *CRM and campaigns*, shows how far along each campaign is: how many of the records created in the date range are completed, pending, in progress, failed or cancelled, and how many numbers were not in service. Its pending records are also split by what the dialer can do with them **right now**, so you can see per campaign how many can be dialed and why the rest cannot.

Filter it by **Campaign group**, **Campaign**, **Channel**, **Source**, **Status**, **Interaction type** (*Manual* or *Automated*), **Dialer profile** and **Queue state**.

- **Dialer profile** keeps the records whose activity carries the profile and the records whose queue item is stamped with it, because the dialer dials a record under the profile stamped on it. Turned-off profiles are listed too, marked *(turned off)*.
- **Queue state** keeps only the pending records in one state: *Dialable now*, *Held back*, *Scheduled for later*, *Not in any queue* or *Assigned to a user*. Records that are not pending have no queue state, so they drop out.

The **Campaigns** table has these columns beside the progress columns (**Total**, **Completed**, **Pending**, **In progress**, **Failed**, **Cancelled**, **Not in service**, **Attempts**, **Completion**):

| Column | What it shows |
| --- | --- |
| **Dialable now** | Pending records the dialer could dial right now. |
| **Held back** and **Held back because** | Pending records that cannot be dialed now for any other reason, with the reasons: the dialer profile is turned off or no longer exists, waiting out the retry delay, out of attempts, outside the calling window, do not call, number not in service and the other compliance reasons. |
| **Scheduled for later** | Pending records that wait for a time set on them, such as a follow-up after *Try again*. |
| **Not in any queue** | Pending records that are in no queue, so nothing will dial them until they are loaded again. |
| **Assigned to a user** | Pending records a user works from their own list. |
| **Not explained** | Queued records past the first 2,000 of a campaign, which are counted but not checked one by one. |
| **Attempts distribution** | How many of the campaign's records have been tried 0, 1, 2, 3, 4, or 5 or more times. |
| **Last attempt** | When a call was last placed for one of the campaign's records. |
| **Next due** | When the first record that waits for a time becomes due. |
| **Stamped dialer profile** | The dialer profiles stamped on the campaign's queued pending records, with how many carry each. |

**Dialable now**, **Held back**, **Scheduled for later**, **Not in any queue**, **Assigned to a user** and **Not explained** always add up to **Pending**. Pending records that belong to no campaign are not split. The split shows where the records the date range covers stand **now**, whatever the date range; with a date range that covers every record, it matches the **Dialer queue inventory** report.

The **Why pending records are not dialing** table lists every reason a campaign's pending records cannot be dialed now, with the number of records and, for records that wait for a time, when the first becomes due.

## Dialer decision log

<YouTube video="contact-center-dialer-reports" title="Video of the Dialer decision log by reason, by record and by agent, and what each reason means" start={147} end={260} />

**Dialer decision log**, under *Queue and routing*, lists every decision routing and the dialer made about queued work: each time routing looked for an agent for a record, and each time the dialer refused to call a record. Use it to answer "why was this record not called?" or "why did this agent not get that call?" without asking for the system logs.

| | |
| --- | --- |
| **Menu** | **Reports** → **Queue and routing** → **Dialer decision log** |
| **Permission** | View Contact Center reports |
| **Feature** | Contact Center Work Distribution and Reports. Suppressions are listed when the Contact Center Outbound Dialer is on. |

<AskYourAdmin />

### See the decisions made about one record or one agent

1. Open **Reports** → **Queue and routing** → **Dialer decision log**.
2. Set the **Date range**.
3. To see one record, type its activity ID in **Activity ID**. You find the ID in the address of the activity's page.
4. To see one agent, pick them in **Agent**. The report then lists every routing decision that considered or chose the agent, and every dialer refusal of a call that was reserved for them.
5. Click **Show**. The **Decisions** table lists the newest decisions first, with the reason for each.

You can also narrow the report by **Campaign**, **Queue** and **Reason**. Filters combine.

### What the report shows

**Summary** counts the decisions in the period: all of them, the routing decisions, how many assigned work and how many did not, the dialer's suppressions, and how many activities they were about.

**Decisions by reason** counts the decisions of each kind (*Routing* or *Suppression*) by reason, the most frequent first, with when each reason was last seen.

**Queues with work due now** lists each queue and campaign that has work waiting that could be handed out now, with when routing last made a decision for it. Routing looks at a queue about once a minute, so a queue whose **Status** says *No routing decision in the last 15 minutes* (or the time your administrator set) is not being looked at, and its work is stuck. This section describes the queues as they are now, whatever date range you picked. It is shown when no **Agent**, **Activity ID** or **Reason** is picked.

**Decisions** has one row per decision:

| Column | What it shows |
| --- | --- |
| **Last made (UTC)** | When the decision was last made. |
| **First made (UTC)** | When it was first made. |
| **Times** | How many times in a row routing made exactly this decision. While a queue has work and nobody can take it, routing makes the same decision every minute; the report shows those as one row with the count, instead of one row per minute. |
| **Kind** | *Routing* (routing looked for an agent) or *Suppression* (the dialer refused to call). |
| **Queue** | The queue, or *Campaign: name* for a campaign's own queue. |
| **Campaign** | The campaign the record belongs to. |
| **Activity** | The ID of the activity (the record) the decision was about. |
| **Outcome** | *Assigned*, *Not assigned* or *Suppressed*. |
| **Reason** | Why: for example *No agents available*, *No available agent matched the routing policy*, *Do not call* or *Outside the calling window*. |
| **Agent** | The agent routing chose, or the agent the suppressed call was reserved for. |
| **Candidates** | For routing: every agent routing considered, and for each one that could not take the work, why not (for example *At capacity* or a missing skill). |
| **Destination** | For a suppression: the number that would have been dialed. |
| **Details** | For a suppression: the dialer's explanation. |

The screen lists the 500 most recent decisions; **Export CSV** and **Export Excel (.xlsx)** list up to 10,000.

Tips:

- A queue that shows *No routing decision* while it has work due is the first place to look when nothing is dialing. Check that agents are signed in to it on the **Live dashboard**.
- A campaign that uses predictive over-dialing places some calls without asking routing first, so it can show as quiet while those calls are in progress.

## Omnichannel reports

<YouTube video="omnichannel-reports" title="Video overview of the omnichannel reports: which report answers which question" />

The omnichannel reports read your CRM activities (the calls to make, texts to send and follow-ups), the campaigns and dispositions they carry, and your leads and opportunities. Each one needs **View omnichannel reports**, which administrators and supervisors have by default, and so does anyone who may manage activities. They come with **Omnichannel Management**; the three lead and opportunity reports also need **Omnichannel CRM**. They sit in the categories below, and most are under **CRM and campaigns**.

<YouTube video="omnichannel-reports" title="Video of where the omnichannel reports are, their filters and the permission they need" start={43} end={83} />

### The filters they share

The activity reports offer **Date range**, **Campaign group**, **Campaign**, **Channel** (Phone or SMS), **Source** (Automatic, Callback, Dialer, Inbound or Manual), **Status** and **Disposition**, and you can tick several dispositions at once. **Dialer call detail** opens on the **Dialer** source and adds a page picker. **Lead funnel**, **Lead conversion by source and list** and **Opportunity pipeline** use the **Date range** only.

An activity belongs to the period in which it was **created**, except where a report says otherwise: **Disposition breakdown** and **AI handoff and containment** place an activity by when it was **completed**, and **Dialer call detail** by its completion time, or by its scheduled time while it is open. **Activity backlog** and **Activity aging** ignore the start of the range and list all work still open that was created by its end. **Daily user productivity** groups by the day an activity was completed in the site time zone. A row of **Not set** means the activity has no value for the grouping, such as no assigned user or no recorded creator.

The rows show the source as stored, so a dialer activity appears as *PreviewDial*, *PowerDial*, *ProgressiveDial* or *PredictiveDial* while the **Source** filter offers *Dialer* for all four.

### Volume and completion

<YouTube video="omnichannel-reports" title="Video of the volume and completion reports" start={83} end={114} />

| Report | Category | What it answers |
| --- | --- | --- |
| **Activity summary** | Operations | How many activities were created, how many are completed, pending, in progress, failed or cancelled, the completion rate, and the daily trend. Bars break the same activities down by source, channel and status. |
| **Campaign performance** | CRM and campaigns | The same counts for each campaign, and again for each campaign group. |
| **Disposition breakdown** | Compliance and audit | How the activities completed in the period were dispositioned, and each disposition's share. |

### Backlog and age

<YouTube video="omnichannel-reports" title="Video of the backlog and age reports" start={114} end={148} />

| Report | Category | What it answers |
| --- | --- | --- |
| **Activity backlog** | Queue and routing | How much work is still open: the open, unassigned, overdue and reserved counts, and the open work by status. |
| **Activity aging** | Queue and routing | How old the open work is, in bands from under an hour to over seven days, with the unassigned and overdue count of each band. |
| **Overdue workload by user** | Agent performance | Who holds the overdue work: the count per person, how much is unassigned, and the average and maximum age. |

### Workload by group

<YouTube video="omnichannel-reports" title="Video of the reports that group the workload" start={148} end={201} />

These reports share one table, with the total, the completed, in progress, pending, failed and cancelled counts, the completion rate and the average attempts of each group. Only the grouping changes.

| Report | Category | Grouped by |
| --- | --- | --- |
| **Activity source performance** | Operations | Where the work came from: manual, automatic (an AI profile), a callback, an inbound call or a dialer mode. |
| **CRM channel performance** | Operations | Channel: Phone or SMS. |
| **Activity kind performance** | Operations | Kind of work, such as a call or a text. |
| **Contact type workload** | CRM and campaigns | The type of record the activity is about, such as a Lead or a Contact. |
| **Activity assignment performance** | Queue and routing | Assignment status, such as Assigned, Available or Released. |
| **Activity urgency performance** | Queue and routing | Urgency. |
| **Activity attempt analysis** | Operations | The number of attempts: how many activities needed one, two, three or more, and how many of those completed or failed. |
| **Scheduled completion performance** | Operations | Whether an activity was completed by its scheduled time or late, with the average difference. |

### People

<YouTube video="omnichannel-reports" title="Video of the reports about people" start={201} end={234} />

| Report | Category | What it answers |
| --- | --- | --- |
| **Assigned user performance** | Agent performance | Each person's activities, outcomes, completion rate and attempts. |
| **User completion time** | Agent performance | How long finished work took from creation: the average, median and maximum for each person. |
| **Daily user productivity** | Agent performance | The same for each person and each day, with the attempts. |
| **Activity creation by user** | Compliance and audit | Who or what created the work and how it ended, for audits. |

### Campaigns, customers and addresses

<YouTube video="omnichannel-reports" title="Video of the campaign, customer and address reports" start={234} end={258} />

| Report | Category | What it answers |
| --- | --- | --- |
| **Campaign source mix** | CRM and campaigns | For each campaign, the activities, completed, failed and completion rate by source. |
| **Campaign channel mix** | CRM and campaigns | The same by channel. |
| **Campaign disposition mix** | CRM and campaigns | The same by disposition. |
| **Campaign attempt performance** | CRM and campaigns | The same by number of attempts. |
| **Customer workload** | CRM and campaigns | One row per customer: how many activities they received, how they ended, and the attempts. |
| **Address usage** | Technical and IT | The same for each address that handled the work, such as a sales line or a text line. |

### Dialer and AI

<YouTube video="omnichannel-reports" title="Video of the dialer call detail and AI handoff reports" start={258} end={288} />

| Report | Category | What it answers |
| --- | --- | --- |
| **Dialer call detail** | CRM and campaigns | Which numbers the dialer worked: one row per number with its contact, campaign, last disposition, attempts, completion time, agent and status. It shows 100 rows a page, and an export includes every row. |
| **AI handoff and containment** | CRM and campaigns | Of the automated conversations completed in the period, how many the AI contained and how many it passed to a live agent, the containment and escalation rates, the average time to escalate, and the reasons. |

### Leads and deals

<YouTube video="omnichannel-reports" title="Video of the lead funnel, lead conversion and opportunity pipeline reports" start={288} end={322} />

| Report | Category | What it answers |
| --- | --- | --- |
| **Lead funnel** | CRM and campaigns | The leads created in the period by the status they have now, the share of each, and how many converted. |
| **Lead conversion by source and list** | CRM and campaigns | For each lead source and each list, the leads, how many converted, the rate and the average time to convert. |
| **Opportunity pipeline** | CRM and campaigns | The open opportunities by stage with their amount and weighted amount (the amount times the stage's probability), and for deals closed in the period the win rate and the amount won. |

### Build your own from the same data

<YouTube video="omnichannel-reports" title="Video of the omnichannel and messaging data sets in the Report Builder" start={322} end={373} />

The [Report Builder](report-builder/data-sources.md) reads the same records. The **Omnichannel** data source offers **Activities**, **Dispositions**, **Campaigns**, **Campaign groups** and **Activity batches**; contacts, leads, accounts and opportunities are content items, under **Content items**. The **Messaging** data source offers **Conversations** and **Messages**, including each outbound text's delivery status but never its text. Related data sets are joined for you.

The [report catalog](../contact-center/report-catalog.md) in the Technical Manual lists every Contact Center and CRM report with its filters, columns and exact formulas.
