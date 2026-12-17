---
sidebar_label: Contact Center Adherence
title: Contact Center Adherence
description: "Give every contact center agent a worker, clock agents in when they sign in, and watch whether agents follow their published schedule: the real-time board, a worker's day, exceptions, rule sets and alerts."
technical_manual:
  - modules/workforce-contact-center
---

Adherence tells you whether contact center agents are doing what their published schedule says: taking calls when they should, and breaks and meetings when those are scheduled. The **real-time board** shows every agent now, and each worker's **day** shows their adherence and conformance once it is over.

| | |
| --- | --- |
| **Menu** | **Workforce** → **Contact Center Agents**; **Workforce** → **Adherence** → **Real-time**, Exceptions, Rule Sets |
| **Permission** | Manage workers; View adherence; Manage adherence rules and exceptions |
| **Feature** | Workforce for Contact Center, Contact Center Sign-in Punches, Workforce Adherence |

<AskYourAdmin />

<YouTube video="workforce-contact-center-adherence" title="Video overview of contact center adherence: workers, sign-in punches, the real-time board, exceptions and rules" />

## Give every agent a worker

<YouTube video="workforce-contact-center-adherence" title="Video of giving every agent a worker" start={80} end={111} />

An agent is scheduled, takes time off and is paid as a worker. A new agent gets a worker when it is added. For agents that existed before:

1. Go to **Workforce** → **Contact center agents**. Agents without a worker come first.
2. Choose the **Team for the new workers** (or **No team**), then select **Create 1 worker** or **Create N Workers**. The button is shown only while an agent has no worker.

An agent and a worker are linked through their user account, so a worker who already has the agent's user is used as is.

## Clock agents in when they sign in

<YouTube video="workforce-contact-center-adherence" title="Video of clocking agents in when they sign in" start={111} end={148} />

With **Contact Center Sign-in Punches** turned on, an agent who signs in to the contact center is clocked in, and clocked out when they sign out. A worker who already clocked in another way, such as from My Work, isn't clocked in again, and signing out of the contact center doesn't clock them out. The team's time clock policy must allow punches from the contact center.

## Watch the real-time board

<YouTube video="workforce-contact-center-adherence" title="Video of the real-time adherence board" start={148} end={191} />

Go to **Workforce** → **Adherence** → **Real-time**. Each agent in the teams you manage shows:

- what their schedule has them doing now, and next;
- their contact center state, and for how long;
- **In adherence**, or **Out** with the minutes out. The card's left edge and badge are green in adherence, yellow out, and red out longer than the alert time.

Agents out of adherence are listed first. The board refreshes every five seconds. Pick a team to see only that team and its sub-teams. Select a name to see the worker's day.

:::tip[Alerts]
An agent out of adherence longer than the alert time starts the **Agent out of adherence** workflow event once, so a workflow can message the team lead. The event's **Teams** filter does not include sub-teams.
:::

<YouTube video="workforce-contact-center-reports-and-automation" title="Video of alerting on an agent who is out of adherence with a workflow" start={165} end={218} />

## See a worker's day

<YouTube video="workforce-contact-center-adherence" title="Video of a worker's day" start={191} end={239} />

The day shows adherence (the share of scheduled time in adherence), conformance (the hours worked against the scheduled work), the scheduled hours and the hours covered by exceptions, then a timeline and each stretch of the day: green in adherence, red out, grey covered by an exception. Times are in the worker's time zone.

A day is saved each hour after it ends. Before that, the page works it out from the schedule and the agent's states. Choose **Save**, or **Compute again** after adding an exception.

## Agents see their own days

<YouTube video="workforce-contact-center-adherence" title="Video of agents seeing their own days in My Work" start={334} end={354} />

With the My Work portal on, an agent who has saved days has **Adherence** in the My Work menu. It lists their latest 14 scheduled days, newest first, with their adherence, conformance and the minutes they were out of adherence, so they can see the same numbers their supervisor does.

## Record an exception

<YouTube video="workforce-contact-center-adherence" title="Video of recording an exception" start={239} end={280} />

Some time shouldn't count against an agent, such as coaching or a phone outage.

1. Select **Add exception** on the board, a worker's day or **Workforce** → **Adherence** → **Exceptions**. On the board the button is only on the cards of agents who are out of adherence, and only for people with **Manage adherence rules and exceptions**.
2. Choose the worker, the day and the times, in the worker's time zone, and the reason.
3. Select **Add**. Compute the worker's day again if it is already saved.

## Set the rules

<YouTube video="workforce-contact-center-adherence" title="Video of setting the adherence rules" start={280} end={334} />

Go to **Workforce** → **Adherence** → **Rule sets** and choose **Add rule set**. Name it and choose its teams; their sub-teams use it too. For each activity:

| Field | What it does |
| --- | --- |
| **In adherence when** | The contact center states that are in adherence. |
| **Reasons** | Optional. The state must have one of these reasons, such as *Meal* for a break. |
| **Start grace (min)** | How long the agent may still be in the previous activity. |
| **End grace (min)** | How long before the end the agent may already be in the next activity. |
| **Shortest slip (min)** | Time out shorter than this is forgiven. |
| **Alert after (min)** | How long out of adherence before an alert. |

A team without a rule set uses the defaults: work is available, offered work, busy or wrap-up; breaks and meals are a break; meetings and training are their own states; two minutes of grace; alerts after five minutes.

To move your rules to another site, add the **Adherence rule sets** step to a deployment plan, under **Tools** → **Deployments** → **Plans** → **Add step**.

## Ask the AI assistant

With **AI**, **Orchard Core AI Agent** and Workforce for Contact Center on, an AI profile can use the **Workforce planning agent** (tick it under **Agents** on the profile's **Capabilities** tab; see [Contact Center Forecasting](./contact-center-forecasting.md#ask-the-ai-assistant)). Supervisors with **View adherence** can ask who is out of adherence now in the teams they manage, with the scheduled activity, the state and the minutes out, and how a worker did on a day, with the adherence, the conformance and each stretch out of adherence. With **Manage adherence rules and exceptions** they can ask it to record an exception, and to compute the day again, as **Add exception** does on the worker's day, to list the exceptions of a team, and to delete one, after which that time counts again.

Here is how the questions are asked and an exception is recorded:

<YouTube video="workforce-contact-center-ai-planning-agent" title="Video of asking about adherence and recording an exception in the chat" start={250} end={302} />

## Reports

<YouTube video="workforce-contact-center-reports-and-automation" title="Video of reporting on adherence in the Report Builder" start={87} end={165} />

In **Reports** → **Report builder**, the **Workforce** data source has **Adherence days** and **Adherence segments**. An AI profile with the **Who's out of adherence** tool can tell supervisors who's out of adherence now in their teams.
