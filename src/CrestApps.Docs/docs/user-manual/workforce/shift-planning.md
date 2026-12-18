---
sidebar_label: Shift Planning
title: Shift Planning
description: "Plan a team's shifts as a draft from templates, rotations or the auto-scheduler, see where the schedule falls short of the people needed, publish it to the team's calendar, offer the shifts with nobody as open shifts, and let workers trade shifts, with a log of every change made after publishing."
technical_manual:
  - modules/workforce
  - modules/or-tools
---

Shift Planning builds a team's schedule. You describe your usual shifts once as **shift templates**, set up **rotations** that repeat week after week, and say how many people the team needs with **coverage requirements**. A **schedule** covers one to twelve weeks of one team: you fill it as a draft, by hand, from rotations or with **Auto-schedule**, check it against coverage on the planner board, then **publish** it to the team's Workforce calendar. Workers see their published shifts on the calendar. When you publish again, only the shifts you changed move, and each change is logged.

Shifts with nobody become **open shifts** that the team's workers can claim, and published shifts can be given away or swapped through **shift trades**.

Watch how a schedule is planned, auto-scheduled and published, and how open shifts and shift trades are handled:

<YouTube video="workforce-shift-planning" title="Video of planning, auto-scheduling and publishing a team's shifts" />

<YouTube video="workforce-open-shifts-and-trades" title="Video of open shifts and shift trades" />

| | |
| --- | --- |
| **Menu** | **Calendars** → **Shift schedules**, Open Shifts, Shift Trades, Rotations, Coverage, Shift Templates |
| **Permission** | Plan team schedules, Publish team schedules, Manage open shifts, Approve shift trades, Manage shift templates, Manage the whole workforce |
| **Feature** | Workforce Shift Planning (it needs Workforce) |

<AskYourAdmin />

Schedules, rotations and coverage belong to a team, so a manager or scheduler only sees those of the teams they manage, as described in [Workers and Teams](./workers-and-teams.md#who-can-see-what). Shift templates are shared by every team.

## Shift templates

Open **Calendars** → **Shift templates** and choose **Add shift template**. The editor has the cards **Shift** and **Who can work it**.

Here is how a shift template is added:

<YouTube video="workforce-shift-templates-and-coverage" title="Video of shift templates" start={89} end={146} />

| Field | What it does |
| --- | --- |
| **Name** | The template's name, such as *Day* or *Night*. |
| **Hours** | When the shift starts and ends. An end at or before the start is on the next day, so *22:00 to 06:00* is a night shift. |
| **Breaks and activities** | One per line: a time range, then an activity code, such as *13:00-13:30 Meal*. The hint lists your activity codes. Each must fit inside the shift. |
| **Color** | The color the shift is drawn in on the planner board. |
| **Teams** | The teams that use the template. Leave it empty for every team. |
| **Skills needed** | The skills a worker needs to work the shift. |
| **Enabled** | Untick to stop offering the template. |

Whether a break counts as paid time, or as time the worker is available for work, comes from its [activity code](./workers-and-teams.md#activity-codes).

## Rotations

A rotation is a pattern of shifts that repeats every few weeks, such as *days Monday and Tuesday, then Wednesday the week after*. Open **Calendars** → **Rotations** and choose **Add rotation**. The editor has the cards **Details**, **Pattern** and **Workers**.

Here is how a rotation is built:

<YouTube video="workforce-shift-templates-and-coverage" title="Video of rotations" start={146} end={204} />

| Field | What it does |
| --- | --- |
| **Name** | The rotation's name. |
| **Team** | The team that uses it. Choosing a team reloads the page with its workers and templates, and the reload clears a **Name** and **Weeks** you have already typed, so choose the team first, or start from the team filter of the rotations list. A saved rotation keeps its team. |
| **Weeks** | How many weeks the pattern lasts before it repeats, from 1 to 12. |
| **Pattern** | For each day of each week, the shift template worked that day, or **Off**. |
| **Workers** | The team's workers who follow the rotation. |
| **New workers start** | The day the workers you add now start week 1. Workers already following the rotation keep their day, which is listed under **Workers**. |
| **Enabled** | Untick to stop using the rotation. |

## Coverage

Coverage says how many people the team needs at each time. Open **Calendars** → **Coverage**, choose the team in the list's filter, and choose **Add requirement**. The list always shows the requirements of one team, so its filter has no *All teams*, and **Add requirement** appears only while a team is chosen. The editor has the cards **Details**, **Staffing needs** and **Dates**.

Here is how a coverage requirement is added:

<YouTube video="workforce-shift-templates-and-coverage" title="Video of coverage requirements" start={204} end={262} />

| Field | What it does |
| --- | --- |
| **Name** | The requirement's name, such as *Front desk*. |
| **Team** | The team it is for. |
| **Skill** | Optional. The skill the people must have. Only workers who hold the skill that day count toward it. |
| **Rows** | One per line: a weekday (such as *Monday* or *Mon*) or a date (such as *2026-12-24*), a time range, then the **minimum**, the **target** and, if you want one, the **maximum** number of people. For example *Monday 09:00-17:00 2 3*. Use *24:00* for midnight. A date replaces that weekday's rows for the day, which suits holidays. |
| **Applies** | Optional. The first and last day the requirement applies. |

A line that can't be read is shown back to you with the reason, and nothing is saved until every line is right.

## Plan a schedule

Shift planning is part of the calendars: a published schedule is the team's Workforce calendar, and on **Calendars** → **Manage calendars** that calendar's menu has **Shift schedules**. Open **Calendars** → **Shift schedules** and choose **Start a schedule**. Choose the **Team**, the **First day** (next Monday is proposed) and the number of **Weeks** (1 to 12; 2 is proposed), and optionally a **Name**. The planner board opens.

Watch a schedule being started and filled:

<YouTube video="workforce-shift-planning" title="Video of starting a schedule and filling the board" start={91} end={199} />

The board shows one week at a time; use the arrows above it to move between weeks. Each row is a worker on the team that week, then **Open shifts**, which have nobody yet. The **Hours** column adds up each worker's shifts for the week, less unpaid breaks. A worker who has shifts but isn't on the team that week is marked **Off team**.

- **Auto-schedule** adds shifts from the team's templates to cover its coverage requirements. See [Auto-schedule](#auto-schedule).
- **Apply rotations** adds the shifts of the team's rotations for everyone who follows one. A worker's day that already has a shift is left alone, so you can apply rotations again after changing them.
- **Copy** copies the shifts of another schedule of the same team, moved by the days between the two schedules. Shifts that would fall outside this schedule are left out.
- Point at a day and choose **Add** to add a shift, or choose a shift to change it.

The shift editor has two cards, **Who and when** and **Shift**. Choose the **Worker** (or **Nobody yet** for an open shift), the **Day** and the **Hours**, and list its **Breaks and activities** as in a template. Choose a **Template** and **Use its times** to fill the hours and breaks from it. **Notes** are shown to the worker on the calendar. **Delete** removes the shift.

A shift must fall inside the schedule's dates, end after it starts, last at most 24 hours, and belong to a worker who is on the team that day.

### Check coverage

The **Coverage** row under the board shows each day against the team's coverage requirements, in half hours. Breaks and meals that don't count toward staffing are left out, so a worker on a meal isn't counted.

Here is how the coverage row reads:

<YouTube video="workforce-shift-planning" title="Video of checking coverage on the board" start={234} end={274} />

| Badge | Means |
| --- | --- |
| **Covered** | Every half hour has at least the target. |
| *n* **under target at** *time* | Every half hour has the minimum, but some have fewer than the target. It shows the worst one. |
| *n* **below the minimum at** *time* | Some half hours have fewer people than the minimum. It shows the worst one. |
| **No requirement** | Nobody is needed that day. |

### Auto-schedule

Watch **Auto-schedule** fill a draft:

<YouTube video="workforce-shift-planning" title="Video of Auto-Schedule" start={199} end={234} />

**Auto-schedule** fills the draft for you. It looks at every half hour of the schedule, finds where the team has fewer people than its coverage requirements ask for, and gives shifts from the team's templates to the workers who can take them, until no shift would help. It then tries handing shifts to other workers, swapping templates and dropping shifts nobody needs, while that makes the schedule better. It stops after 30 seconds at most.

It keeps to these rules:

- Only active workers who are on the team that day, and not marked unavailable for the whole day, get shifts.
- A shift fits inside the worker's available hours for that day, when they have any, and never overlaps hours they are unavailable. A shift inside their *preferred* hours is favored.
- A worker gets at most one shift a day, and only a template whose skills they hold for the whole schedule.
- A worker rests at least 10 hours between shifts, works at most 6 days in a row, and stays within their **Max hours per week** (or their contracted hours, or 40), and **Max hours per day**.
- The shifts already in the draft stay. They count toward coverage, and so do the worker's shifts on other teams for their own time.

Falling short of the minimum counts far more than falling short of the target, and people beyond the target or the maximum count against a shift. After the run, a message says how many shifts were added and what share of the people wanted and needed the schedule now covers; the share also shows above the board. You can change any shift it added, and run it again after changing the coverage or the templates.

With **OR-Tools Shift Scheduling** on, Auto-Schedule also hands the schedule to the OR-Tools solver, which looks for a better one under the same rules and keeps whichever is better. After every successful run a second message names the solver that made the schedule and how long it took; without OR-Tools it is the built-in scheduler.

## Publish

Choose **Publish** to put the schedule on the team's Workforce calendar. Open shifts stay off the calendar until you give them to someone. You need **Publish team schedules**; **Plan team schedules** alone lets you prepare the draft. **Team calendar** on the board opens the calendar on the current week, so a schedule that starts in a later week looks empty until you page forward.

Here is how a schedule is published and changed afterwards:

<YouTube video="workforce-shift-planning" title="Video of publishing and changing a published schedule" start={274} end={386} />

Shifts with nobody are offered as [open shifts](#open-shifts). When the team has a [labor rule set](./labor-rules.md), the board lists the rules the draft breaks, and a rule that blocks or needs an override stops the publish.

After the first publish, the button reads **Publish changes**. Publishing again adds new shifts, moves or reassigns the ones you changed, and removes the ones you deleted. Shifts you didn't touch stay as they are. If a shift can't be published, a warning says which one and why, and the others are still published.

To change one shift now, without publishing the whole schedule, open it from the board. Under **On the published schedule**, enter a reason, then choose **Change the hours now**, **Give it to them now** or **Take it off the schedule now**. Each change is checked against the labor rules, logged, and counts for predictability pay, unless you tick **The worker asked for it**. The draft follows, so the next publish keeps the change.

An assistant with the **Workforce scheduling agent** can find who can cover a shift and give it to them, asking you first:

<YouTube video="workforce-scheduling-agent" title="Video of finding cover for a shift from the chat" start={215} end={268} />

**Change log** lists every shift added, moved, reassigned, swapped, filled from an open shift, removed or whose breaks changed after the first publish, newest first, with the version, who made the change and when. Changes a worker asked for, through a trade or a claim, are marked **Worker's request**. A schedule that was never published can be deleted from its **Actions** menu. A published one can't: remove its shifts and publish again instead.

Here is what a swap leaves in the change log:

<YouTube video="workforce-open-shift-rules-and-swaps" title="Video of what a swap leaves in the change log" start={309} end={340} />

## Open shifts

Open **Calendars** → **Open shifts** to see the shifts with nobody of the teams you manage. Publishing a schedule posts its shifts with nobody here, and publishing again updates them, or stops offering those you deleted or gave to someone in the draft. Choose **Post an open shift** to offer one that isn't in any schedule, such as cover for someone off sick: choose the team, the day, the hours and, if you want, a template, whose skills a worker then needs. The list starts filtered on **Open and claimed**, so filled and canceled shifts stay hidden until you change the status filter.

Here is how an open shift is posted, claimed and decided:

<YouTube video="workforce-open-shifts-and-trades" title="Video of posting an open shift and deciding on claims" start={138} end={227} />

Choose **View** to open a shift. It lists its claims and the card **Give it to someone**, with the team's workers who can take it, each with a **Give the shift** button: on the team that day, holding its skills, with no other shift at that time, resting at least 10 hours before and after, and within their weekly and daily hours. A worker who can't take it isn't listed; a claim from one shows why.

How a shift is given depends on the team's **Open shifts go to** setting (see [Team settings](#team-settings)):

| Setting | What happens |
| --- | --- |
| **Whoever a manager approves** | Claims wait. Choose **Approve** on a claim, or give the shift to anyone listed. The other claims are declined. |
| **The first eligible worker to claim** | The first worker who claims it and can take it gets it at once. |
| **The most senior claimant, after a day** | Claims are taken for a day (or until the shift starts, if sooner). Then the claimant with the earliest seniority date, or hire date, who can still take it gets it. If none can, a manager decides. |

Here is how the first-to-claim rule gives a shift:

<YouTube video="workforce-open-shift-rules-and-swaps" title="Video of the first-to-claim rule for an open shift" start={87} end={140} />

Here is how the seniority rule gives a shift:

<YouTube video="workforce-open-shift-rules-and-swaps" title="Video of the seniority rule for an open shift" start={140} end={201} />

On a shift's page, each claim shows when it was made and its **Seniority** date, and a shift given by seniority carries the badge **Awarded** with the date and time.

A filled shift goes on the team's calendar and into its schedule, so publishing again leaves it alone, and the change log shows **Open shift filled**. **Record a claim** claims for a worker who asked you, and **Stop offering** takes a shift off the list.

An assistant with the **Workforce scheduling agent** can post an open shift and give it to a worker from the chat, asking you first:

<YouTube video="workforce-scheduling-agent" title="Video of posting and filling an open shift from the chat" start={268} end={305} />

## Shift trades

Workers can give a published shift to a colleague, let anyone eligible pick it up, or swap it for a colleague's shift. Open **Calendars** → **Shift trades** to see the trades of the teams you manage, and choose **Offer a trade** to offer one on a worker's behalf:

| Field | What it does |
| --- | --- |
| **Worker** | The worker offering one of their shifts. |
| **Trade** | **Give the shift away**, or **Swap it for a colleague's shift**. |
| **Shift** | One of their published shifts in the next 60 days. |
| **Colleague** | Who it is offered to. Leave **Anyone who can take it** for a shift any eligible colleague can pick up. A swap needs a colleague. |
| **Their shift** | For a swap, the colleague's shift wanted in exchange. |
| **Note** | A note to the colleague. |

Choose **View** to open a trade. While it is offered, it lists who could accept it and why the others can't, by the same rules as open shifts. In a swap, both workers are checked for the shift they would get. **Accept for** *name* accepts on a colleague's behalf, **Turn Down for** *name* does so for the colleague it was offered to, **Take Back for** *name* withdraws it for the worker who offered it, and **Decline** turns it down for the team, while it is offered as well as once it is accepted.

Here is how a trade is offered, accepted and approved:

<YouTube video="workforce-open-shifts-and-trades" title="Video of offering, accepting and approving a shift trade" start={227} end={300} />

Here is how two shifts are swapped:

<YouTube video="workforce-open-shift-rules-and-swaps" title="Video of swapping two shifts" start={201} end={259} />

Here is how a trade is turned down or taken back:

<YouTube video="workforce-open-shift-rules-and-swaps" title="Video of turning down and taking back a shift trade" start={259} end={309} />

An assistant with the **Workforce requests agent** can offer a trade for a worker, accept it for the colleague and approve it, asking you first:

<YouTube video="workforce-requests-agent" title="Video of offering, accepting and approving a shift trade from the chat" start={239} end={284} />

Workers claim open shifts and trade their own shifts on the **Shifts** page of [My Work](./my-work-portal.md):

<YouTube video="workforce-my-work" title="Video of claiming and trading shifts in My Work" start={219} end={264} />

When the team's **Shift trades** setting needs a manager, an accepted trade waits for **Approve** or **Decline**. Otherwise it applies as soon as the colleague accepts. Applying a trade moves the shifts on the calendar and in the schedule, so publishing again leaves them alone, and the change log shows **Reassigned** or **Swapped** as the worker's request. A trade is checked again when it is approved, and refused if a shift changed since it was offered or a rule would now be broken.

## Team settings

When Shift Planning is on, a team's editor under **Teams** has two more settings on its **Shift planning** card, after **Work site** (and **Time clock** when the time clock is on), and a third when [Time Off](./time-off.md) is on too. A team left at **As the parent team** takes its parent's setting; at the top, a manager approves both.

| Field | What it does |
| --- | --- |
| **Open shifts go to** | Whoever a manager approves, the first eligible worker to claim, or the most senior claimant after a day. |
| **Shift trades** | Whether a manager approves trades, or they apply when the colleague accepts. |
| **Shifts under approved time off** | Keep a worker's published shifts flagged for cover when their time off is approved (the default), or take them off the schedule. |

Watch the settings being chosen:

<YouTube video="workforce-open-shifts-and-trades" title="Video of the open shift and shift trade settings of a team" start={92} end={138} />

<YouTube video="workforce-open-shift-rules-and-swaps" title="Video overview of open shift rules and swaps: first to claim, seniority, swapping shifts and turning trades down" />

## Ask an assistant

With **AI** and **Orchard Core AI Agent** on, an AI profile can use the **Workforce scheduling agent**. Open **Artificial intelligence** → **Profiles**, edit the profile, and on its **Capabilities** tab tick the agent under **Agents**. A planner can then ask the chat to list a team's schedules, templates and coverage requirements, start a draft, add or remove draft shifts, fill it from rotations or the auto-scheduler, check it against the labor rules, publish it, find cover for a shift, and post or fill open shifts. It works on that planner's teams, or on every team with **Manage the whole workforce**. It asks you to **Allow** the action before it publishes a schedule, changes a published shift or posts an open shift. Who may use it is set with the permission **Access AI agent - Workforce Scheduling Agent** in the role editor. Its tools also need the permissions of the pages, such as **Plan team schedules**, **Publish team schedules** and **Manage open shifts**. See [AI tools and agents](../ai/tools-and-agents.md).

<YouTube video="workforce-scheduling-agent" title="Video overview of the Workforce Scheduling Agent: planning and publishing shifts from the chat" />
