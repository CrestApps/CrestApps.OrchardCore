---
sidebar_label: My Work Portal
title: My Work Portal
description: "Workers see shifts, time off, open shifts, trades and notifications, and managers handle approvals, on a phone or computer."
technical_manual:
  - modules/workforce
---

**My work** is the workers' own part of the admin, under the **My work** menu. Workers see their schedule, ask for time off, claim open shifts, trade shifts with colleagues and say when they can work. They hear about changes in My Work, by push notification on their phone or computer, and by email. Managers see what waits for their decision and who is working now. A site that wants its own front end for workers can build it on the same services and APIs.

| | |
| --- | --- |
| **Menu** | **My work** → **Home**, Schedule, Timesheet, Time Off, Shifts, Availability, Settings; Approvals and Who's Working for managers |
| **Permission** | Use the My Work portal; Request time off for the time off page; Clock in and out for the time clock |
| **Feature** | Workforce My Work Portal (it needs Workforce) |

<AskYourAdmin />

<YouTube video="workforce-my-work" title="Video overview of the My Work portal for workers and managers" />

A user gets My Work once a manager links their user account to their worker under **Staff** → **All staff** (the **User account** field, which can't be changed once saved). The permissions **Use the My work portal**, **Request time off** and **Clock in and out** come with the Authenticated role, so every signed-in user has them. Workers sign in as usual and land in the admin, where they see the **My work** menu and only the other pages their roles allow: a worker who isn't terminated and has **Use the My work portal** may open the admin without the **Access admin panel** permission. Addresses from before My Work moved into the admin (**/my-work/...**, such as links in older notifications) open the same page in the admin.

## Pages for workers

<YouTube video="workforce-my-work" title="Video of the home page of My Work" start={95} end={143} />

| Page | What it shows |
| --- | --- |
| **Home** | The time clock (when the worker clocks in), the next shift with its breaks and a countdown, what is on today, and the latest notifications. **Mark all read** clears the count in the menu. |
| **Schedule** | The worker's published shifts and approved time off for the next four weeks, by day. |
| **Timesheet** | The worker's hours for each pay period, with their punches, anything that looks off, a way to ask for a missed punch, and **Submit**. It appears when the [Time Clock](./time-clock.md) is on and their team has a time clock policy. |
| **Time off** | What is available under each policy, a form to ask for time off (with **Check first** to see what it counts and what would happen to it), and the worker's requests, which they can withdraw, or cancel once approved. It appears when [Time Off](./time-off.md) is on. |
| **Shifts** | Open shifts of the worker's teams they can **Claim** (or why they can't), shifts offered to them to **Accept** or **Turn down**, and their own shifts to **Trade**: give one to a colleague or anyone who can take it, or swap it for a colleague's shift. It appears when [Shift Planning](./shift-planning.md) is on. |
| **Availability** | When the worker can work, one line per day, such as *Monday 09:00-17:00*, *Tuesday 08:00-12:00 preferred* or *Saturday unavailable*. New schedules follow it. |
| **Settings** | Push notifications on this device, what the worker hears about and how, and their calendar feed. |

Claims and trades are checked as they are made, the same way as in the admin (see [Open shifts](./shift-planning.md#open-shifts) and [Shift trades](./shift-planning.md#shift-trades)), including the worker's [labor rules](./labor-rules.md).

## Notifications

<YouTube video="workforce-my-work" title="Video of notifications and the calendar feed in My Work" start={264} end={321} />

Workers hear about:

- a schedule with their shifts being published, once per publish, and changes when it is published again;
- a shift of theirs added, moved, removed or given to someone else, outside a publish;
- an open shift they claimed being given to them;
- their time off being approved, declined or canceled;
- a trade offered to them, and their own trades being accepted, turned down or declined;
- a shift of theirs about to start, an hour before by default.

Every notification goes to the **My work** inbox on the home page. **Settings** has four cards, **Channels**, **Topics**, **Reminders** and **Quiet hours**. Under **Channels**, **My work notifications (always on)** is the inbox, and a worker chooses which other ways to use (**Push notifications**, and **Email** when the site sends email). Under **Topics**, they choose which topics to hear about, which include timesheets (**My timesheet needs me, or is decided**) and attendance (**Something about my attendance**) as well as the ones above. Topics turned off still show in the inbox.

<YouTube video="workforce-timesheets-in-my-work" title="Video of choosing what you hear about in My Work" start={280} end={299} />

Under **Reminders**, choose how long before a shift to be reminded of it, or **Never**. Under **Quiet hours**, enter the hours when nothing should be pushed to the phone or emailed, such as 22:00 to 07:00; everything still shows in the inbox, and the hours are in the worker's time zone.

### Push notifications

Under **Settings**, choose **Turn on** and allow notifications when the browser asks. The device is listed below the button; **Turn off** removes it. The card says how many devices you can use, 10 unless your site sets another number. Turning on one more replaces the one you added first, and a message names it. A device in the list that says **Gets no notifications** is over the limit, or uses a browser your site no longer sends to; to use a device over the limit, open **Settings** on it and choose **Turn on** again. If the card says that the site can't send push notifications any more, tell your administrator; your notifications still show in My Work. A device that the push service says no longer exists is removed by itself. On an iPhone or iPad, add My Work to the home screen and open it from there first.

## Calendar feed

**Settings** → **My calendar app** shows a private address to subscribe to in Google Calendar, Outlook or a phone's calendar. The calendar shows the worker's shifts from four weeks ago to twelve weeks ahead, and their approved time off. Anyone with the address can see the schedule, so **Replace this address (the old one stops working)** makes a new one.

If the card says that the site can't show your address any more, for example after the site moved to another server, a calendar app that already has the address keeps working. Choose **Make a new address** only when you need the address again: the old one stops working then, and you subscribe again with the new one.

## Pages for managers

<YouTube video="workforce-my-work" title="Video of the pages for managers in My Work" start={321} end={359} />

A user who manages teams also sees:

| Page | What it shows |
| --- | --- |
| **Approvals** | Time off waiting for a decision, trades accepted and waiting for approval, open shifts with claims, submitted timesheets, punches workers asked for, and open attendance exceptions, each with buttons to decide them. **Details** and **Review** open them in the admin. |
| **Who's working** | Who is on shift now in the teams they manage, with their hours and whether their scheduled break or meal is now, and who is off. **Off now** lists the people whose approved time off is in progress. |

The **Timesheets** and **Missed punches** sections of **Approvals** need the permission **Approve timesheets** as well as a managed team. A manager without it sees the page without those two sections.

<YouTube video="workforce-timesheets-in-my-work" title="Video of deciding on a missed punch from Approvals" start={150} end={176} />

<YouTube video="workforce-timesheets-in-my-work" title="Video of approving and sending back timesheets from Approvals" start={176} end={226} />

## Ask the assistant

With **AI** and **Orchard Core AI Agent** on, an AI profile can use the **My work agent**, so a worker can ask the chat for their own work: when they work, how much time off they have left, to ask for a day off, which open shifts they can pick up and to claim one, and to clock in or out or start a meal or break. Tick it under **Agents** on the profile's **Capabilities** tab. Every tool acts only for the person chatting, on their own work.

Give the role of your staff **Query AI profile** for the profile. The **My work agent** is open to signed-in users, so it needs no permission of its own. The tools also need the permissions of the pages: **Request time off** to ask for a day off, **Use the 'My work' portal** for open shifts, and **Clock in and out** for the time clock. The person must be signed in, and their user account must be linked to a worker.

<YouTube video="workforce-my-work-agent" title="Video overview of the My Work Agent: shifts, time off and the time clock in a chat" />

## Notifications on this device

My Work works in any browser. Under **My work** → **Settings**, turn on push notifications to get them on this phone or computer; the site's service worker shows them and opens their page when you tap one. Without a connection, a My Work page shows a message saying it needs one, except the pages that work offline, such as **Field**, a My Work link that the Dispatch module adds.
