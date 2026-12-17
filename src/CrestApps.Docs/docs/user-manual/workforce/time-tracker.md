---
sidebar_label: Time Tracker
title: Time Tracker
description: "Set up the stages people clock into and the categories their time counts toward, clock in and switch stage through the day, correct time with a reason, and report the hours of each category."
technical_manual:
  - modules/time-tracker
---

Time Tracker records what people do through their working day, such as Work, Break and Lunch, and adds the time up into categories you choose, such as Payable, Billable or Vacation.

| | |
| --- | --- |
| **Menu** | **Time tracker** → **My time**, Time Entries, Stages, Categories; **Reports** → **Workforce & Payroll** → **Hours by category** |
| **Permission** | Track one's own time for My Time; View anyone's time and the time report; Edit anyone's time; Manage time stages and categories |
| **Feature** | Time Tracker; Audit Trail to record every change |

<AskYourAdmin />

<YouTube video="time-tracker" title="Video overview of Time Tracker: stages and categories, tracking time, corrections and the hours report" />

## Set up categories and stages

<YouTube video="time-tracker" title="Video of setting up categories and stages" start={103} end={166} />

1. Go to **Time tracker** → **Categories** and select **Add category** for each total you want in the report, such as *Payable*, *Billable* and *Break*. **Each minute counts** is 1 for most; 1.5 counts the time half again, such as for an overtime premium.
2. Go to **Time tracker** → **Stages** and select **Add stage** for each thing people do, such as *Work*, *Lunch* or *Training*. Under **How its time counts**, tick the categories its time adds to: *Work* to both *Payable* and *Billable*, *Lunch* to *Break*.
3. Untick **People pick it on their clock** for stages that only come from somewhere else, such as *On a call* from the Contact Center.

## Track your time

<YouTube video="time-tracker" title="Video of tracking your time with Clock in, Switch and Clock out" start={166} end={218} />

Go to **Time tracker** → **My time**. Choose a stage in the list and select **Clock in** to start. When you change what you are doing, such as going to *Lunch*, choose the stage and select **Switch**, and switch back to *Work* when you return; your time moves from one to the next without a gap. Select **Clock out** at the end of the day.

**Track one's own time** is not given to any role by default, so give it to the roles whose people use **My time**. **Use the My work portal**, **Request time off** and **Clock in and out**, by contrast, come with the Authenticated role.

**Today** shows the day's stages as a bar and a list, and **This week** your hours in each category by day. An entry a manager changed says so. Times of day follow your language's short time, such as 9:00 AM, and hours are written as decimal hours, such as 7.50 for seven and a half hours, on every time page.

## Correct someone's time

<YouTube video="time-tracker" title="Video of correcting someone's time with a reason" start={218} end={269} />

Go to **Time tracker** → **Time entries**, find the entry by user name with the search box, or by stage or day with the filters, and select **Edit**. Time logged on something, such as a project task or a ticket, names it on its row and links to it; when you may not open it, such as a task of a project you aren't on, the row says only what kind of record it is. Change the stage, the start or the end, and enter the **Reason**. The start and end are in the site's time zone; when yours is another, the editor names the site's zone, such as *Eastern Time (US & Canada)*. The entry keeps what it was, who changed it and why, and the Audit Trail records it when it is on. To add time that wasn't recorded, select **Add time**; to remove an entry, enter a reason under **Remove this time**. Time can't overlap other time of the same person.

With Rates on, an entry has a **Work role**, the kind of work it is billed as. New time gets the person's default work role from their staff record; choose another on the entry, or **The person's default**. Filter the list by work role, and with Time Approval on, by approval (Open, Submitted, Approved or Posted). Submitted time can't be changed until its period is recalled, and a change to approved time is recorded as a reversal: see [Time Approval](./time-approval.md).

## Time from the time clock

<YouTube video="time-tracker" title="Video of time from other clocks" start={269} end={308} />

<YouTube video="time-tracker-other-clocks" title="Video of what people see when the time clock keeps their time" start={123} end={148} />

With the Workforce time clock on, the punches of a worker whose team uses a time clock policy keep their day here: their **Time entries** say **From the Time Clock**, open read-only, and are corrected with punches on the worker's timesheet. Their **My time** says their time is kept by the time clock and shows its buttons, **Clock in**, **Start break**, **Start meal**, the matching **End** buttons and **Clock out**, the same as in My Work. A worker whose team has no time clock policy has no clock to punch, so they clock in and switch stages on My Time as anyone else does. See [Time Clock](./time-clock.md).

## Time from the Contact Center

<YouTube video="time-tracker-other-clocks" title="Video of the stages of agent states and reasons" start={148} end={192} />

With **Contact Center Time Tracker** on, agents' states are kept here while they are signed in: available, on a call, wrap-up, breaks and the rest, each in its stage. For a worker on the time clock, these take the place of their clocked work for that time.

Go to **Time tracker** → **Contact center stages** to choose the stage of each state. **Not tracked** leaves a state out. Under **Reasons**, give a reason a stage of its own, such as *Lunch* for a lunch break; **As its state** uses the state's stage. The usual states get a stage when the feature is turned on. These entries are read-only here; they come from the agent state log.

## Time off

With Workforce Time Off on, every day of approved time off is kept here once the day comes, in the stage of its type, such as *Vacation*. It shows as **From approved time off** and is changed on the time off itself. See [Time Off](./time-off.md#time-off-in-time-tracker).

## Hours by category

<YouTube video="time-tracker" title="Video of the hours by category report" start={308} end={345} />

**Reports** → **Workforce & Payroll** → **Hours by category** shows a row for each person, with a column for each category and the total, for the date range you choose (this week, Monday to Sunday, at first). Days are counted in the site's time zone, whatever your own time zone is. Search by user name with **Person**, and tick **A row per day** to see each day apart, such as *Mon 2 Nov* (an export writes the date as `2026-11-02`). It is a report of the **Reports** feature, so it needs Reports on, and it exports as CSV (and Excel with **Reports (OpenXml)**). A stage's time adds to each of its categories, so the columns don't add up to the total.

## Moving the setup

In a deployment plan, the step **Time stages, categories and entries** exports the time categories and stages and, with **Include the time entries** ticked, the entries of the last **Days back**.

<YouTube video="time-tracker-other-clocks" title="Video of moving the time stages and categories to another site" start={192} end={214} />

## Ask the assistant

With **AI** and **Orchard Core AI Agent** on, six **Time tracker** tools can be ticked on an AI profile's **Capabilities** tab. **My time status** and **Clock my time** work on the signed-in person's own time. **List time entries**, **Get time totals**, **Save time entry** and **Delete time entry** work on everyone's time. The tools don't check the person's permissions: anyone who can chat with the profile can use every tool ticked on it, so tick the last four only on a profile your managers use. A correction needs a reason, which is kept in the entry's history, and deleting an entry asks you to **Allow** it first. Who may chat with the profile is set with **Query AI profile** for the profile, in the role editor. See [Time Tracker tools](../../ai/tools.md#time-tracker-tools) for what each one does.

<YouTube video="time-tracker-ai-tools" title="Video overview of the Time Tracker AI tools: clock in, totals and corrections in a chat" />
