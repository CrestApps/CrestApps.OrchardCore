---
sidebar_label: Time Clock
title: Time Clock
description: "Clock in and out from My Work or a kiosk, set how time is rounded and paid with time clock policies, pay schedules and pay codes, approve timesheets, handle attendance exceptions and points, and export locked timesheets for payroll."
technical_manual:
  - modules/workforce
---

The time clock records when workers start and stop work, turns their punches into **timesheets**, and exports the hours for payroll. Workers clock in from **My work** in a browser or the installed app, or on a shared **kiosk** with a badge number and PIN. A **time clock policy** sets how time is rounded, what counts as late, when meals come off and when overtime starts. Late starts, missed punches and no-shows become **attendance exceptions**, which can earn points.

| | |
| --- | --- |
| **Menu** | **Workforce** → **Time management** → **Timesheets**, Attendance, Past Payroll Exports, Time Clock Policies, Time Clock Kiosks; **Tools** → **Data pipelines**; **Payroll** → **Management** → **Pay schedules**, Pay Codes |
| **Permission** | Manage time clock policies, Approve timesheets, Edit punches, Lock timesheets for payroll, Export payroll data, Clock in and out |
| **Feature** | Workforce Time Clock (it needs Workforce and Time Tracker) |

<AskYourAdmin />

<YouTube video="workforce-time-clock" title="Video overview of the time clock: policy, clocking in, timesheets and approval" />

<YouTube video="workforce-roles-and-permissions" title="Video of the roles for payroll and planners" start={177} end={238} />

## Your day in Time Tracker

<YouTube video="time-tracker-other-clocks" title="Video of the stages for the time clock" start={86} end={123} />

Every punch of a worker who has a login also keeps their day in [Time Tracker](./time-tracker.md): each stretch of work, each meal and each break is an entry in a stage, and the time report counts it with everyone else's time. Time stays as punched there; rounding and meal rules are for pay, on the timesheet.

- Each activity code has a **stage** (under **Workforce** → **Activity codes**, in the **Time tracker** card). When the time clock is turned on, every code gets a stage with its name, or the one with the same code or name if there is one; a new stage counts toward **Paid** when the code is paid and **Worked** when it counts as work. A meal or a break is kept in the stage of the first meal or break code.
- Punches made before are brought in by themselves, a few workers at a time.
- People correct this time with punches, here, not in Time Tracker: Time Tracker shows these entries as **From the Time Clock** and doesn't let them be changed there. My Time tells the worker their time is kept by the time clock, with a link to My Work.
- A worker without a login, who clocks in only at a kiosk, has no Time Tracker entries.

## Setting it up

1. Under **Payroll** → **Management** → **Pay schedules**, choose **Add pay schedule**: how often workers are paid, the first day of any one period for weekly and two-weekly pay, the day the overtime week starts, and the pay date. The editor shows the next periods. See [Pay schedules and pay codes](../finance/pay-setup.md).
2. Under **Payroll** → **Management** → **Pay codes**, check the codes. Regular, overtime, double time, paid time off, predictability pay, holiday (time and a half), weekend (time and a half) and unpaid codes are added when the feature is turned on. Give a code an **export code** when your payroll system calls it something else.
3. Under **Workforce** → **Time management** → **Time clock policies**, choose **Add policy** (see below).
4. Under **Content** → **Teams**, give the team its **time clock policy**. Sub-teams use their parent's. A team with no policy, and no parent with one, doesn't clock time.
5. For kiosks, give each worker an **employee number** (their badge number) and a PIN under **Staff** → **All staff**, in the row's **Actions** menu, **Time clock**.

<YouTube video="workforce-time-clock" title="Video of giving a team its policy" start={172} end={209} />

<YouTube video="workforce-time-clock-kiosks" title="Video of giving a worker a kiosk PIN" start={86} end={135} />

## Time clock policies

<YouTube video="workforce-time-clock" title="Video of adding a time clock policy" start={98} end={172} />

| Field | What it does |
| --- | --- |
| **Pay schedule** | The periods the team's timesheets cover. |
| **Round punch times to** | Not at all, or to 1, 5, 6 or 15 minutes; to the nearest step, or with starts rounded down and ends rounded up so the worker never loses time. |
| **Early grace** | Clocking in this early, or out this late, is paid from the shift's start or to its end. |
| **Late grace** | Clocking in this late, or out this early, is paid as on time and isn't an exception. |
| **Workers can punch from** | The browser, the My Work app, kiosks, the contact center and other systems through the API. Tick none to allow all. Managers can always add and correct punches. |
| **Earliest clock-in** | Optional. Clocking in more than this long before a shift is refused. |
| **Workers clock in at the work site** | Punches from the browser or the app must share a location. A punch farther from the team's **site coordinates** than the **site radius** is recorded and raised as *away from the site*. |
| **A forgotten clock-out** | Isn't paid until a manager fixes it, or is paid to the end of the shift. Either way it is raised as a missed punch. |
| **Take a meal off after** | A day longer than this with no meal punched has the **meal taken off**. |
| **Longest meal** | A longer meal is a *long meal*. |
| **Overtime** | Hours past the weekly limit, or past the daily limit, are overtime; hours past the double-time limit are double time. Only regular hours count toward the weekly limit, so hours already paid as daily overtime aren't counted again. |
| **Seventh day in a row is overtime** | When all seven days of a week are worked, the seventh day's first eight hours are overtime and the rest double time. |
| **Holidays** | Dates, one a line, such as 2026-12-25. Regular hours worked on them are paid with the **Holiday** pay code; hours past an overtime limit stay overtime. |
| **Weekend days** | Regular hours worked on these days are paid with the **Weekend** pay code instead of the regular one. |
| **Attendance points** | The points each kind of exception earns, **Points count for** (how many days they count), and **Tell the manager at** (the points at which the worker's line manager is told in My Work). |

<YouTube video="workforce-attendance" title="Video of attendance points in the policy" start={89} end={132} />

Site coordinates are set on the team's **Workforce** card, under **Teams**, when the time clock is on.

:::info[Overtime comes from the policy]
The time clock pays overtime from its policy's limits. The labor rules' Overtime rule warns when a schedule plans too many hours; keep the two in step.
:::

### Overtime by state

<YouTube video="workforce-pay-codes-and-payroll-export" title="Video of overtime, holiday and weekend pay" start={167} end={232} />

Each team uses one policy, so teams in places with different overtime laws use different policies:

- **Overtime after 40 hours a week:** set **Overtime after** to 40 and leave **Daily overtime after** empty.
- **Overtime after 8 hours a day, and after 40 a week:** set both, 8 a day and 40 a week; add **Double time after** 12 hours a day and tick **Seventh day in a row is overtime** where the law asks for them.
- **Time and a half on holidays or weekends:** list the **Holidays**, tick the **Weekend days**, and set the **Holiday** and **Weekend** pay codes' multipliers to 1.5. Without a Weekend or Holiday code in use, those hours are paid as regular hours.

## Clocking in

<YouTube video="workforce-time-clock" title="Video of clocking in and out" start={209} end={244} />

In **My work**, the home page shows a **Time clock** card: whether the worker is clocked in, on a meal or on a break, since when, and buttons for what they can do next (**Clock in**, **Start meal**, **End meal**, **Start break**, **End break**, **Clock out**). Punches follow each other: a worker can't clock in twice or end a meal they didn't start. A worker who forgot to clock out can clock in again the next day; the forgotten punch is raised as missed.

### Kiosks

<YouTube video="workforce-time-clock-kiosks" title="Video overview of time clock kiosks" />

Under **Workforce** → **Time management** → **Time clock kiosks**, choose **Add kiosk**, name it, and optionally limit it to a team with **For** (**Any worker** is the first choice). After saving, the kiosk's **private address** is shown once: open it on the device and leave it open. Workers enter their badge number and PIN, then choose what to punch. After five wrong PINs in a row, the kiosk refuses that worker's PIN for 15 minutes. **Give it a new address** when the address is lost or seen by someone it shouldn't be; the old one stops working.

## Timesheets

<YouTube video="workforce-time-clock" title="Video of the worker's timesheet, correcting punches, submitting and approving" start={244} end={388} />

Each worker has a timesheet for each pay period. It is worked out from their punches:

- punches pair into work, paid breaks and unpaid meals;
- grace and rounding apply;
- days split at midnight in the worker's time zone, so a night shift is paid on both days, and the nights the clocks change are paid the hours really worked;
- hours are regular, overtime or double time by the policy's limits, and regular hours on its holidays and weekend days are holiday and weekend hours;
- approved time off is added under its type's pay code (or paid time off), and approved predictability pay under the predictability pay code;
- shift differentials add a premium for the hours in their window.

Workers see theirs under **My work** → **Timesheet**: the hours each day, their punches, anything that looks off, and the periods before. A timesheet reads **Open**, **Sent to your manager** once submitted, **Sent back to you** (with "Your manager asks: ..." and what to fix), **Approved**, **Reopened** when a manager reopens an approved one, and **Paid** once it is locked. **Forgot to punch?** asks the manager for a punch they missed: they choose **Clocked in**, **Clocked out**, **Meal** or **Back from meal** (no break punches), a day of the open pay period and a reason. **Submit** sends the timesheet with their confirmation that the hours are right.

<YouTube video="workforce-timesheets-in-my-work" title="Video of asking for a missed punch from My Work" start={113} end={150} />

The worker is told in My Work when a punch is missing, when a punch they asked for is added or declined, and when the timesheet is sent back or approved. A manager decides on the punches workers asked for, and on submitted timesheets, from **Approvals** in My Work as well as from the Timesheets page (see [Pages for managers](./my-work-portal.md#pages-for-managers)).

Managers open **Workforce** → **Time management** → **Timesheets**, choose the pay period, and open a timesheet. It shows each day's punches, hours and exceptions, the totals by pay code, and the punches the worker asked for. From there a manager can:

- **Approve** the timesheet, **Send back** a submitted one with what to fix, or **Reopen** an approved one;
- **Add a punch**, or **change or remove** one, with a reason. The original stays in the history;
- **Add hours by hand**, such as holiday hours or a call-back;
- add or decline a punch the worker asked for.

Several timesheets can be approved at once from the list. **Make this period's timesheets** makes the timesheets of every worker of your teams with a policy; others appear when their worker punches, has a shift, or opens them. Timesheets of the last day and a half are worked out every hour, so missed punches and no-shows show up on their own.

**Lock** the approved timesheets of a period once it has ended. Locked timesheets go to payroll and no longer change; add any later change to the next period.

<YouTube video="workforce-pay-codes-and-payroll-export" title="Video of locking a pay period" start={260} end={287} />

<YouTube video="workforce-timesheets-in-my-work" title="Video overview of timesheets in My Work: missed punches, send back and approve" />

## Attendance

<YouTube video="workforce-attendance" title="Video overview of attendance exceptions and points" />

**Workforce** → **Time management** → **Attendance** lists the exceptions found against the published schedule:

| Exception | When |
| --- | --- |
| **Late start** | Clocked in after the shift started, past the grace. |
| **Early finish** | Clocked out before the shift ended, past the grace. |
| **Missed punch** | Clocked in and never out. |
| **No-show** | A shift with no punches and no approved time off. |
| **Unscheduled absence** | An absence the schedule did not plan for. |
| **Long meal** | A meal longer than the policy allows. |
| **Away from the site** | A punch farther from the site than the radius. |

**Confirm** an exception, or **Excuse** it so it earns no points: tick two or more rows in the list and choose the action from the bulk actions, or use the links on the day of the worker's timesheet. The row's own button opens the timesheet. When a missed punch is fixed, its exception goes away. Managers can also do this under **Approvals** in My Work. A worker's points are shown under **Staff** → **All staff**, in the row's **Actions** menu, **Time clock**.

## Payroll export

<YouTube video="workforce-pay-codes-and-payroll-export" title="Video overview of pay codes, locking a period and the payroll export" />

Locked timesheets go to payroll as **pay inputs**. To send them to an outside payroll system, use a data pipeline:

1. Under **Tools** → **Recipes**, run **Payroll: export pay inputs to a CSV file**. It adds the draft pipeline **Pay inputs export**: one row per person, period, pay code and rate, with the hours and the amount (the hours times the rate and the code's multiplier, or times a differential's premium).
2. Under **Tools** → **Data pipelines**, open it. Add how the file is delivered after **Payroll CSV**, then **Publish**: **Save to the media library** needs no outside service, and **Upload to an SFTP server** or **Send by email** send it elsewhere. Without a destination the file is discarded when the run ends.
3. Choose **Run**, or schedule it with a workflow timer. The **Export to payroll** link on **Timesheets** opens Data Pipelines.

Each timesheet is exported once: the pipeline marks the timesheets it read as exported only when the whole run succeeds, so a failed delivery exports them again next time. To export again what was already exported, add the parameter `IncludeExported=true` to its **Pay inputs** step. Change the columns, their headings or their order in the **Columns** step.

Rates come from the staff member's **Pay** card (Staff Compensation). People who manage staff pay or may export payroll data see them, read only, under **Staff** → **All staff**, in the row's **Actions** menu, **Time clock**, in **Pay rates**.

If your site had chosen CSV columns for the earlier export, the update turned them into the draft pipeline **Payroll CSV export**, to publish the same way. The files the earlier export wrote stay under **Workforce** → **Time management** → **Past payroll exports**.

## Pay codes

Pay codes are kept under **Payroll** → **Management** → **Pay codes** and shared with payroll (see [Pay schedules and pay codes](../finance/pay-setup.md)). The time clock uses the earning and memo codes in use: regular, overtime and double time for worked hours, holiday and weekend codes instead of the regular one on those days, and a shift differential for the hours in its window. A shift differential's hours, in the worker's time, and the days it starts on are set in the **Shift differential hours** card of the pay code (**Hours** and **On**).

<YouTube video="workforce-pay-codes-and-payroll-export" title="Video of pay codes and a shift differential" start={94} end={167} />

## Ask an assistant

With **AI** and **Orchard Core AI Agent** on, an AI profile can use the **Time and attendance agent**. Open **Artificial intelligence** → **Profiles**, edit the profile, and on its **Capabilities** tab tick the agent under **Agents**. A manager can then ask the chat which timesheets are still open, read one, approve or send back timesheets, prepare the timesheets of a team, add, correct or remove punches, add hours by hand under a pay code, decide the punches workers asked for, list, confirm or excuse attendance exceptions, and read a worker's time clock setup. It works on that manager's teams, or on every team with **Manage the whole workforce**, and asks you to **Allow** an action that changes a worker's punches, hours or timesheet before it runs. It never shows a kiosk PIN, and it does not lock a pay period, export payroll or change a pay rate.

Who may use it is set with the permission **Access AI agent - Time and attendance agent** in the role editor. Its tools also need the permissions of the pages: **Approve timesheets** for timesheets and attendance exceptions, **Edit punches** too to change a punch, and **Manage workers** to read a worker's time clock setup.

<YouTube video="workforce-time-and-attendance-agent" title="Video overview of the Time and Attendance Agent: timesheets, punches and attendance from the chat" />
