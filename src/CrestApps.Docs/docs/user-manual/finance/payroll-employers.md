---
sidebar_label: Your company and payroll access
title: Your company and payroll access
description: "Set up the company that pays your staff, with its tax registrations and the bank account it pays from; turn on Multiple Employers to run payroll for other employers too; give each team a ledger code and a work site's jurisdictions, and give payroll staff access to one employer or all of them."
technical_manual:
  - modules/payroll
---

Payroll pays your own staff as your company: the legal entity whose name and tax id are printed on statements, checks and tax forms. Most businesses need nothing more, and never see an employer anywhere in Payroll.

A business that runs payroll for more than one employer, such as a group with several companies or a payroll service paying its clients' people, turns on **Multiple Employers**. Payroll then lists the employers, asks for the employer of each pay run and pay profile, filters its pages by employer, and lets payroll staff be limited to the employers they work for.

| | |
| --- | --- |
| **Menu** | **Payroll** → **Management** → **Company** (or **Employers** with Multiple Employers on), **Settings** → **Payroll** |
| **Permission** | Manage payroll settings and employers (all employers, or one) |
| **Feature** | Payroll; Multiple Employers to pay the people of more than one employer |

<AskYourAdmin />

## Set up your company

1. Open **Payroll** → **Management** → **Company**. Until you save it the first time, the name is your site's name.
2. Enter the **Name**, and the **Legal name** printed on statements, checks and forms when it differs.
3. Enter the **Employer tax id**, the **Country pack** (such as US) and the **Currency**.
4. Under **Signatory and contact**, enter who signs checks and who to contact about payroll.
5. Under **Tax registrations**, select **Add Registration** for each tax agency account and choose its jurisdiction, then enter the agency, the account id and how often taxes are deposited. The jurisdictions to choose from are the ones under **Commerce > Taxation > Jurisdictions** (add a jurisdiction there with a code such as US-MI or US-MI-DETROIT) and the ones your income tax rules are for, such as CA and CA-QC. When you have two accounts in one jurisdiction, such as a state's income tax withholding account and its unemployment insurance account, choose under **Taxes** what each covers, so the W-2 shows the withholding account. Select the trash button to remove a row.
6. Under **Where people work**, choose the tax jurisdictions of your place of business, such as US-MI and US-MI-DETROIT. People whose pay profile names no work site, or a work site with no jurisdictions, are taxed as working there. A business with one location doesn't need teams for this.
7. Enter the **Address** printed on statements and checks, and choose **Save**.
8. Under **Assigned rates**, enter the rates the agencies gave your company (see below).
9. With Banking on, choose the bank account pay leaves from under **Funding account** → **Pay from**: one of the business's own accounts, added under **Banking** → **Bank Accounts** with no owner (an employer with its own bank and company id gets its own account, with its own bank file settings).

Every new pay run and pay profile belongs to your company: you never choose an employer.

## Assigned rates

Some taxes are charged at a rate the agency sets for each employer, such as a state unemployment insurance rate, Quebec's health services fund rate, or a reduced Employment Insurance rate for a company with a qualified wage-loss plan. The **Assigned rates** card lists those taxes for the jurisdictions your company is registered in: save after adding a registration to see its taxes.

1. Find the tax, such as **Texas unemployment (SUI)**. The text under it shows the rate used when you enter none.
2. Select **Add Rate** (or **Add Multiplier** for a tax charged as a multiple of another, such as the employer's EI premium), and enter the day it starts and the rate, such as 2.7 for 2.7%.
3. When the agency sends a new rate, add a row with the new rate and its first day. Pay runs use the rate in effect on the pay date, so keep the old row for pay dates before it.
4. Choose **Save**.

A tax appears here only when its income tax rule says each payer has its own rate (an administrator sets this under **Commerce** → **Taxation** → **Income Tax Rules**). A tax marked as no longer used by any rule keeps its rates until you remove them.

## Pay the people of more than one employer

Turn on the **Multiple Employers** feature. Then:

- **Payroll** → **Management** → **Employers** lists the employers, with your company marked **Your company**. Choose **Add employer** to add one, with the same steps as your company. Only people who manage payroll settings for every employer can add one, and a new employer starts with the country pack and currency of **Settings** → **Payroll** → **New Employers**.
- A pay run and a pay profile have an **Employer**, your company unless you choose another. A person has one pay profile with each employer, so nobody is paid twice by the same employer.
- **Pay Runs**, **Liabilities**, **Filings** and **Year End** have an employer filter.
- Each employer has its own copy of the payroll permissions (see below).

An employer that no longer pays anyone can't be deleted while it is in use: clear **Runs payroll** instead.

A site that already had more than one employer before Multiple Employers existed has it turned on when it updates.

## Teams: ledger codes and work sites

People who manage payroll settings see a **Payroll** card on each team:

- **Ledger code**: the cost center the team's pay costs go to.
- **Tax jurisdictions**: for a work site, where the people who work there are taxed for that work, separated with commas.

## Give payroll staff access

Give payroll staff the permissions under **Payroll** in the role editor. With Multiple Employers on, every payroll permission, except seeing your own pay and changing your own pay details, exists twice: once for every employer (under **Payroll**), and once per employer (under **Payroll: Contoso**, for example).

- A payroll administrator of the whole group gets the permissions under **Payroll**.
- A payroll clerk of one company gets that company's permissions only, such as **Prepare pay runs for Contoso**. They see only that employer in the employer list and in payroll data, and every page of another employer is refused.

Run **Payroll: sample roles** under **Configuration** → **Recipes** to add three roles to start from: Payroll administrator, Payroll clerk (never approves) and Payroll approver. They cover every employer; copy one and pick the per-employer permissions instead for a clerk of one company.

To see a complete employer before you add your own, run the **Payroll sample** recipe: it adds Contoso with its registrations, funding account, check layout, pay schedule and four people to pay (see [Pay runs](./payroll-pay-runs.md#try-it-with-the-sample)).

Data pipelines read data with the access of the person who published them, so a pipeline a clerk of Contoso publishes reads only Contoso's people. The Data Pipelines pages themselves are for every employer: give **Manage data pipelines** only to people who may see all payroll.

## Settings

Under **Settings** → **Payroll**:

- **The person who prepared a pay run may approve it**: off by default. Turn it on only when one person runs payroll.
- **People may change their own pay in the admin pages**: off by default.
- **New Employers** (with Multiple Employers on): the country pack and currency a new employer starts with.
