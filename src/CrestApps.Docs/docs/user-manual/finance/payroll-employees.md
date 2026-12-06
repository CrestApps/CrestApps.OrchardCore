---
sidebar_label: Pay profiles
title: Pay profiles and pay items
description: "Set up how each person is paid by each employer: the pay schedule, the tax id kept protected, tax elections with their history, where net pay goes, and standing pay items such as an allowance or a loan."
technical_manual:
  - modules/payroll
---

A **pay profile** is what an employer needs to pay a staff member. A person paid by two employers of the group has two profiles, one for each.

| | |
| --- | --- |
| **Menu** | **Staff** → *a staff member's profile* → **Pay** → **Payroll** card |
| **Permission** | View pay profiles, Manage pay profiles (all employers, or one), View full tax ids |
| **Feature** | Payroll |

<AskYourAdmin />

Pay profiles live on the staff member: there is no separate list of employees. Open **Staff**, open the person's profile and choose **Pay**. Pay is private, so the section first asks for your password (see [Confirm your password to see pay](#confirm-your-password-to-see-pay)). What keeps people from being paid also shows on each pay run.

The video shows a pay profile from adding it to the moment it reads **Ready to pay.**

<YouTube video="payroll-pay-profiles" title="Video of pay profiles" />

## Add a pay profile

1. On the **Payroll** card of the staff member's **Pay** section, choose **Add Pay Profile**.
2. The **Staff member** is the person you opened. The **Employer** is asked only with Multiple Employers on. Choose the **Pay schedule**, the **Worker type** and whether the person is paid overtime.
3. Choose **Save**. The page opens again with every card and a list of what is still missing before the person can be paid.

<YouTube video="payroll-pay-profiles" title="Video of adding a pay profile" start={100} end={164} />

## Fill in what is missing

The yellow box at the top lists what keeps the person from being paid, and goes green (**Ready to pay.**) once nothing is missing:

- **Tax id**: type it under **New tax id**. Only its last characters show afterwards. When the same number is on file for someone else, the page says who.
- **Tax Elections**: under **New Tax Election**, add one for each jurisdiction the box names: type the jurisdiction and the day it starts under **Jurisdiction and day**. The box names only the places whose tax reads an election today: a city with no income tax of its own, or whose tax uses the state's certificate, asks for none. An election is never edited: to change one, add a new one from the day it changes, and the old one stays in the history. When someone else adds an election, the person gets a notification (**Your tax election was changed**).

  <YouTube video="payroll-tax-elections-and-pay-distribution" title="Video of entering and changing a tax election" start={92} end={206} />
- **Net Pay**: choose how net pay is paid, in order. Each row has **Paid by** (**Deposit** or **Check**), **Bank account**, **Takes** (an amount, a percent or what is left) and **Amount or %**. A deposit needs a bank account the person owns under **Banking** (their staff record's or their user's; anyone else's account is refused, and is checked again when the deposit is made) and the account must be **Verified** before the person is paid. The card refuses an amount row with no amount above zero, percents over 100, a deposit with no bank account, and a row that takes what is left before the last one. The last row takes what is left. When someone else changes where the pay goes, the person gets a notification (**Where your pay goes was changed**).

  <YouTube video="payroll-tax-elections-and-pay-distribution" title="Video of where net pay goes" start={206} end={287} />
- **Pay rate**: enter the rate or salary on the staff member's **Pay** card.
- **Home address**: for taxes and forms.

The profile also has the **Pay Profile** card with a **Status**, a **Legal name**, a **Work site** and **Retro pay from**, and the card **Where the Cost Goes** (the department, and the activity and job). They are optional.

<YouTube video="payroll-pay-profiles" title="Video of what a pay profile still needs" start={290} end={329} />

The video below shows the tax elections and the net pay from start to finish.

<YouTube video="payroll-tax-elections-and-pay-distribution" title="Video of tax elections and net pay" />

## See a full tax id

People who may see full tax ids get **Show the Full Number** next to the last characters. The page it opens says "This view was recorded." and has **Back to the Pay Profile**. Every time the number is shown, who saw it and when is written to the Audit Trail. Don't copy the number anywhere it isn't needed.

<YouTube video="payroll-pay-profiles" title="Video of showing a full tax id" start={218} end={260} />

## Pay items

A **pay item** is an amount paid or taken every pay period until it ends: an allowance, a loan repayment, a contribution. Choose **Pay Items** at the top of the profile's page (the row on the **Payroll** card has only **Open**), then **Add Pay Item**:

1. Choose the **Pay code**.
2. Under **Each period**, enter an **Amount** or a **Percent**, not both, with a dot for decimals.
3. Under **From and to**, enter the first day, and the last day when there is one.
4. On the card **Limits and Match**, **Most taken** (for a period and for a year), the **Goal** and the **Employer match** (a percent, up to a percent of pay) are optional. For a loan, enter the **Goal**: the item stops once it has been paid.

When **Least net pay** cuts a deduction that carries arrears, such as a loan repayment, the amount cut is carried as **In arrears** and taken from the next pay.

The video adds a retirement contribution with an employer match and a loan with a goal, then previews the pay.

<YouTube video="payroll-pay-items" title="Video of pay items" />

A profile with pay items can't be deleted: remove its items first, or set its status to **Terminated**.

## Your own pay

Nobody can change their own pay profile in these pages, even with the permission, unless **Settings** → **Payroll** allows it.

## Confirm your password to see pay

Every page that shows pay statements or pay details, yours or someone else's, first asks for your password, so nobody can read pay at a computer you left signed in. Type your password and choose **Confirm**: pay pages then open without asking again for 10 minutes. Your own pay, in your profile's **Pay** section, asks every time you open it. A user who signs in only with an outside account (such as Microsoft) sets a password on their profile first.
