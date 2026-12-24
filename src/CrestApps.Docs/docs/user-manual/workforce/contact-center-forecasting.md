---
sidebar_label: Contact Center Forecasting
title: Contact Center Forecasting
description: "Forecast how much work your queues will get, work out how many agents each 15 minutes needs to meet your service goal, and turn the forecast into the team's coverage for scheduling."
technical_manual:
  - modules/workforce-contact-center
---

Forecasting looks at how much work your queues had in past weeks, forecasts the coming weeks in 15-minute intervals, and works out how many agents each interval needs to meet your service goal. Make the forecast the team's coverage, and the planner shows where the schedule falls short and the auto-scheduler fills the gaps.

| | |
| --- | --- |
| **Menu** | **Workforce** → **Forecasting** → **Intraday**, Forecasts, Planning Groups, Capacity Plans, Forecast Events |
| **Permission** | Manage forecasts |
| **Feature** | Workforce Forecasting (it needs Contact Center Interval Statistics and Workforce Shift Planning); Workforce Intraday for the day as it happens |

<AskYourAdmin />

<YouTube video="workforce-contact-center-forecasting" title="Video overview of contact center forecasting: planning groups, forecasts, events and scheduling" />

## Set up a planning group

<YouTube video="workforce-contact-center-forecasting" title="Video of setting up a planning group" start={98} end={166} />

<YouTube video="workforce-contact-center-managing-forecasts" title="Video of adding, editing and deleting a planning group" start={141} end={171} />

A planning group is the queues forecast and staffed together.

1. Go to **Workforce** → **Forecasting** → **Planning groups** and choose **Add planning group**.
2. In the **Details** card, choose the **Queues**, optionally one **Channel**, and the **Team that staffs it**.
3. In the **Service goal** card, set the share of contacts to answer within a number of seconds (**Answer %** and **within (seconds)**, such as 80% within 20), an **Average answer (seconds)**, or both, and the **Highest occupancy %** agents should run at.
4. In the **Staffing** card, set **Shrinkage %**, the share of paid time agents can't answer (breaks, meetings, absence), **Contacts at once** for chats and messages, and optionally the **Customer patience (seconds)** if customers give up waiting.

| Field | What it does |
| --- | --- |
| **Weeks of history** | How far back the forecast looks. |
| **Customer patience (seconds)** | How long customers wait before giving up, on average. Leave it empty if nobody gives up. |

## Make a forecast

<YouTube video="workforce-contact-center-forecasting" title="Video of making a forecast" start={208} end={265} />

1. Go to **Workforce** → **Forecasting** → **Forecasts** and choose **Make a forecast**, or **Forecast** on a planning group.
2. Choose the **planning group**, the first day, how many weeks (1 to 13), and the model. **The best on the last two weeks** tries both models on the last two weeks of history and keeps the closer one.
3. Select **Make forecast**. It opens as a draft.

The forecast page shows the total contacts, the most agents needed at once, the agent hours, and how close each model came on the last two weeks. Select a day to see its intervals: the contacts, the handle time, the agents needed, the agents to schedule (with shrinkage), and the service level and occupancy they give.

:::note[No history]
A forecast needs the interval statistics of the group's queues before the first day. Turn on **Contact Center Interval Statistics** a few weeks before forecasting.
:::

<YouTube video="contact-center-interval-statistics" title="Video of turning on interval statistics and reading the page" start={81} end={154} />

## Adjust a forecast

<YouTube video="workforce-contact-center-forecasting" title="Video of adjusting a forecast" start={265} end={285} />

When you know something the history doesn't, such as a mailing, enter the days, the change in work (10 for a tenth more, -20 for a fifth less) and why, then select **Adjust**. The days are staffed again, and the adjustments are listed under the form.

## Plan for holidays and promotions

<YouTube video="workforce-contact-center-forecasting" title="Video of adding a holiday to the forecast events" start={166} end={208} />

Under **Workforce** → **Forecasting** → **Forecast events**, choose **Add event** and add the days whose work differs: a holiday, a closure, a promotion. Choose the **Kind** (Holiday, Closure, Promotion, Outage or Other), the **First day** and **Last day**, and the **Change in work %**: -100 for no work at all, such as a closure. Under **Planning groups**, choose the groups it applies to, or choose none for every planning group. Choose **Every year on the same dates** for a fixed holiday. Forecasts made after the event is saved use it.

Forecasts made before an event was changed or deleted keep what they had, so **Delete** on an event asks, and says so.

Here is how an event is added:

<YouTube video="workforce-contact-center-managing-forecasts" title="Video of forecast events for holidays and promotions" start={171} end={216} />

## Use the forecast for scheduling

<YouTube video="workforce-contact-center-forecasting" title="Video of making a forecast the team's coverage" start={285} end={329} />

On a forecast that isn't active, such as a draft or a superseded one, select **Make it the team's coverage**. The forecast becomes active, the group's previous forecast is superseded, and the team gets a coverage requirement named *Forecast: group name* for the forecast's days. The planner board shows where the schedule falls short of it, and **Auto-schedule** fills the gaps. Adjusting an active forecast updates the coverage.

The **Forecasts** list shows each forecast with its dates, its model and its contacts, and a badge for its status: **Draft**, **Active** or **Superseded**. Use the **Planning group** filter above the list to see one group's forecasts.

Here is how the forecasts list is used:

<YouTube video="workforce-contact-center-managing-forecasts" title="Video of the forecasts list and making a forecast the team's coverage" start={81} end={141} />

**Delete** asks first. A deleted forecast, or a deleted planning group, leaves the team's forecast coverage in place until another forecast is made active or you change the coverage, so deleting the active forecast doesn't remove what the team is scheduled against.

## Watch the day as it happens

<YouTube video="workforce-contact-center-intraday" title="Video of the intraday page, the day as it happens" start={97} end={144} />

Go to **Workforce** → **Forecasting** → **Intraday** and choose the planning group and the day. Four cards sum the day up: **Work so far**, **Rest of the day**, **Against the forecast** and **Most agents short**. The table gives every 15 minutes its **Time**, **Contacts (forecast)**, **Handle time**, **Needed** agents, **Scheduled** agents, with how many short, the agents **Available** or working, and the **Service level** reached. Today's actuals arrive as the interval statistics are computed, every 15 minutes.

- **Against the forecast** tells how far the work so far is from the forecast. **Reforecast the rest of the day** scales the rest of the day by half that difference and updates the team's coverage. It does nothing when the work so far is within half a percent of the forecast, and the button isn't there until an interval of the day has actual work.
- **Best times for a meeting or training:** enter **People** and **Minutes** (in steps of 15), and select **Find**. The times that leave the queue least short come first, up to three of them.

## Offer extra hours or time off

<YouTube video="workforce-contact-center-intraday" title="Video of offering extra hours and taking an offer in My Work" start={189} end={253} />

On the intraday page, under **Offer extra hours or time off**, choose the offer, the times, how many people and a note, then select **Offer**. Workers in the team see it under **Offers** in My Work, which exists when **Workforce My Work Portal** is on, and select **Take it**, first come, first served:

- **Extra hours** lengthen the worker's shift that ends when the offer starts, or starts when it ends.
- **Time off** comes off the start or the end of the worker's shift.

The worker chose it, so it earns no predictability pay. The intraday page lists the day's offers with who took them; select **Close** to stop an offer early.

## Plan headcount for the months ahead

<YouTube video="workforce-contact-center-intraday" title="Video of planning headcount with a capacity plan" start={253} end={331} />

A capacity plan shows, week by week, the agents a planning group needs against the agents you expect to have, so you know when to hire.

1. Go to **Workforce** → **Forecasting** → **Capacity plans** and select **Add capacity plan**.
2. Enter a name and choose the planning group, the **First week** (the plan starts on its Monday) and how many **Weeks** to plan, up to 78.
3. Under **Work**, enter the **Handle hours a week**, or leave it empty to use the average week of the last four weeks, and the **Growth a year %** you expect.
4. Under **Agents**, enter the **Agents today (full-time)**, in full-time equivalents (leave it empty to count the team), the **Hours of a full-time agent** a week, and the **Attrition a month %**, the share who leave each month.
5. Under **Hiring classes**, add each class you plan with its **First day**, **Agents**, **Training weeks** and **Ramp-up weeks** (the weeks to reach full productivity). Leave a row empty to skip it.
6. Select **Save**.

The plan's page shows the work and agents in the first and last weeks, how many weeks are short, and when you're first and most short, with the size of a class that would cover it and when it should start. The table shows every week: the work, the agents needed, the agents expected and in training, and how many over or short. The planning group's shrinkage and highest occupancy turn the work into agents.

A plan warns you when the planning group had no handled work in its last four weeks, because there is nothing to take the work from: enter the **Handle hours a week** yourself. When the planning group is deleted, the plan stays and shows the badge **Planning group removed**; edit the plan and choose another group.

Here is how a capacity plan is made and read:

<YouTube video="workforce-contact-center-managing-forecasts" title="Video of capacity plans for the months ahead" start={216} end={262} />

## Report on forecasts

<YouTube video="workforce-contact-center-reports-and-automation" title="Video of reporting on adherence and forecasts in the Report Builder" start={87} end={165} />

In **Reports** → **Report builder**, the **Workforce** data source has **Forecast intervals**: one row per forecast and 15 minutes, with the contacts, the handle time and the agents needed. Filter on **Status** = Active to compare the active forecast with the **Queue intervals** of the Contact Center data source.

## Ask the AI assistant

<YouTube video="workforce-contact-center-reports-and-automation" title="Video of the AI tools for the workforce and asking the assistant" start={218} end={276} />

With **AI**, **Orchard Core AI Agent** and Workforce for Contact Center on, an AI profile can use the **Workforce planning agent**. Open **Artificial intelligence** → **Profiles**, edit the profile, and on its **Capabilities** tab tick the agent under **Agents**. A note under **Tools** says how many tools are hidden because the agent already has them. Planners with **Manage forecasts** can then ask:

- what the forecast is for a planning group for a day, which forecasts the group has and, for one day, the intervals with the agents needed;
- when a capacity plan runs short, and the service goal and other settings of a planning group, a forecast event or an adherence rule set. The agent reads these and can't change them or make a forecast: those stay on their pages;
- how today is going against the forecast, to reforecast the rest of the day, as the button on the Intraday page does, and to offer extra hours or time off and to close an offer. Posting an offer asks you to **Allow** it first.

It also sets the Time Tracker stage of an agent state, and creates workers for the agents of a team that have none. For adherence, see [Contact Center Adherence](./contact-center-adherence.md#ask-the-ai-assistant). Who may use the agent is set with the permission **Access AI agent - Workforce Planning Agent** in the role editor. Instead of the agent, a profile can have only the **Forecast summary** tool, so planners can ask for the day's forecast: "What's the forecast for Sales voice tomorrow?"

Here is how the agent is given to an assistant, and what it answers about forecasts and capacity plans:

<YouTube video="workforce-contact-center-ai-planning-agent" title="Video of giving an assistant the Workforce Planning Agent" start={92} end={130} />

<YouTube video="workforce-contact-center-ai-planning-agent" title="Video of asking about forecasts and capacity plans in the chat" start={130} end={193} />

Here is how the day is run from the chat:

<YouTube video="workforce-contact-center-ai-planning-agent" title="Video of running the day from the chat: reforecast and offers" start={193} end={250} />

Here is how the Time Tracker stages and the workers are set from the chat, and who may use the agent:

<YouTube video="workforce-contact-center-ai-planning-agent" title="Video of the setup jobs and the permission of the agent" start={302} end={370} />

<YouTube video="workforce-contact-center-ai-planning-agent" title="Video overview of the Workforce Planning Agent: forecasts, intraday and adherence in a chat" />

## Set it up with a recipe

<YouTube video="workforce-contact-center-forecasting" title="Video of trying forecasting with the sample recipe" start={329} end={356} />

<YouTube video="workforce-contact-center-reports-and-automation" title="Video of moving the setup with a deployment plan" start={276} end={325} />

The **Workforce for Contact Center sample** recipe, under **Tools** → **Recipes**, sets up a team, a queue, a planning group, a holiday and a promotion, a capacity plan and adherence rules to try everything with. The `WorkforceForecasting` and `WorkforceAdherence` recipe steps set up your own.

To move your setup to another site, add the **Forecasting setup** and **Adherence rule sets** steps to a deployment plan, under **Tools** → **Deployments** → **Plans** → **Add step**. With **Contact Center Time Tracker** on, the **Contact center time stages** step brings the stages of agent states too.
