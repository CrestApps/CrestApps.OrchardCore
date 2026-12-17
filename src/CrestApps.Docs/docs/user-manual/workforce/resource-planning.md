---
sidebar_label: Resource Planning
title: Plan people's time
description: "See who is free and who is over capacity on the planning board, book people's hours for project tasks, tickets and visits, fill the work roles a project needs, and keep each person's capacity right."
technical_manual:
  - modules/resource-planning
---

Resource planning shows, for each person, how many hours they can work and how many are already booked or scheduled, by day, week or month. Use it to find someone free for a piece of work, book their hours, and see who is over capacity.

| You need | |
| --- | --- |
| **Feature** | Resource Planning |
| **Permission** | **View the resource plans of the people one manages** or **View the resource plans of everyone** to see plans; **Book and change allocations** to book hours; **Book confirmed hours over a person's capacity** to go over it with a reason; **Manage capacity profiles** for profiles and settings |
| **Menu** | **Workforce** → **Resource planning**, **Allocations**, **Capacity profiles** |

<AskYourAdmin />

## Read the planning board

Go to **Workforce** → **Resource planning**. Each row is a person you may see: yourself and the people you manage, or everyone. Each cell shows the hours booked or scheduled over the hours the person can work, in their own time zone, and lists the work behind them:

- a light cell has room; a green one is well used; an amber one is nearly full;
- a red cell is **over capacity**: the work is more than the hours the person can work on one of its days, such as after their time off was approved;
- work you may not see, such as a task of a project you aren't on, shows as **Busy**: it still takes the person's time.

Use the filters at the top to choose the week the board starts on, how many weeks it shows, whether columns are days, weeks or months, and to narrow it to a team, a skill, a work role, an account or a project. Choosing an account or a project shows only the people with work for it. When nobody matches, clear the filters, or add the people under **Staff**: you see your own plan and the plans of the people you manage.

The **Role demand** card lists the work that needs a work role nobody fills yet, such as a project task that needs a technician, and the hours it needs in each column.

## Book hours

1. On the board, select **+** in a person's cell, or **Book someone** beside a role demand, or **Book hours** at the top.
2. On the **Work** card, choose the task, ticket or visit the hours are for (type its number or title to search all the open work you may see), or leave it empty to hold the time.
3. On the **Person or role** card, choose the person, or leave it empty to book a work role nobody fills yet. Turn on **Give the work to the person** to fill a role demand: the task or ticket is assigned to them.
4. On the **Hours** card, choose the **First day** and **Last day**, and either **Hours a day** or, with **Book hours for each working day** off, the **Hours in all**, spread over the person's working days.
5. Choose **Tentative** for hours you plan but haven't promised, or **Confirmed**.
6. Select **Save**.

Confirmed hours that take the person over capacity are refused. If you may override, give a **Reason to go over capacity** and save again.

## Allocations

**Workforce** → **Allocations** lists the hours booked for the people you may see. Filter it by person, by **Booking time** or **Released**, by **Tentative** or **Confirmed**, or to the ones **Over capacity**. From a row, select **Edit** to move, resize, reassign or confirm the hours, **Release** when they are no longer needed, or **Delete** to remove a booking made by mistake.

Hours are released on their own when their work no longer needs anyone: a project task completed or cancelled, a cancelled or closed project, a ticket solved, closed or merged, or a visit that is over or canceled.

## Capacity profiles and settings

A person's capacity is the hours of their contract, or their published Workforce shifts, less holidays, approved time off and the absences on their calendars. Without a profile, a person works the contracted hours a week of their Staff record over the site's work days, or the site's default day.

To set a person's working time, go to **Workforce** → **Capacity profiles** and select **Add capacity profile**:

- **Working time**: published shifts when there are any (else the contract), the contract below, the shift pattern below, or published shifts only;
- the contract: **Hours a day**, or **Hours a week** split over the **Work days**;
- a **Shift pattern**, one **Add shift** per shift: the days each shift starts on, its start, end and break; a shift that ends after midnight belongs to the day it starts on;
- **Holidays**: the Business Hours schedule whose closed dates the person keeps;
- **Utilization target (%)**: the share of their capacity planned work should take.

**Settings** → **Resource planning** holds the defaults: the hours of a default work day, the default work days, everybody's holidays and the default utilization target.
