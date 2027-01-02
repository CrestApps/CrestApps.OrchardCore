---
sidebar_label: Your company and payroll access
title: Your company and payroll access
description: "Set up paying companies with tax registrations and bank accounts, multiple employers, ledger codes and payroll staff access."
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

The video sets up a company from its name to the rates the agencies assigned.

<YouTube video="payroll-company-setup" title="Video of setting up the company" />

## Set up your company

1. Open **Payroll** → **Management** → **Company**. Until you save it the first time, the name is your site's name.
2. Enter the **Name**, and the **Legal name** printed on statements, checks and forms when it differs.
3. Enter the **Employer tax ID**, the **Country pack** (such as US) and the **Currency**. The **Logo** is a path in the media library, printed on statements and checks.
4. Under **Signatory and contact**, enter who signs checks and who to contact about payroll.
5. Under **Tax registrations**, select **Add registration** for each tax agency account and choose its jurisdiction, then enter the agency, the account id and how often taxes are deposited (**Monthly**, **Semi-weekly (US)**, **Quarterly**, **Quarterly, by the 15th (Canada)**, **Twice a month (Canada)**, **Four times a month (Canada)** or **Once a year**; **Monthly (default)** until you choose). The jurisdictions to choose from are the ones under **Commerce > Taxation > Jurisdictions** (add a jurisdiction there with a code such as US-MI or US-MI-DETROIT) and the ones your income tax rules are for, such as CA and CA-QC. When you have two accounts in one jurisdiction, such as a state's income tax withholding account and its unemployment insurance account, choose under **Taxes** what each covers, so the W-2 shows the withholding account. Select the trash button to remove a row.
6. Under **Where people work**, choose the tax jurisdictions of your place of business, such as US-MI and US-MI-DETROIT. People whose pay profile names no work site, or a work site with no jurisdictions, are taxed as working there. A business with one location doesn't need teams for this.
7. Enter the **Address** printed on statements and checks, and choose **Save**.
8. The **Assigned rates** card sits above the address, but it lists a registration's taxes only after a save: enter the rates the agencies gave your company afterwards (see below).
9. With the **Bank Accounts** feature on (**Tools** → **Features**), choose the bank account pay leaves from under **Funding account** → **Pay from**: one of the business's own accounts, added under **Banking** → **Bank Accounts** with no owner (an employer with its own bank and company id gets its own account, with its own bank file settings).

Every new pay run and pay profile belongs to your company: you never choose an employer.

The chapters below show the company card, the registrations and the address with the funding account.

<YouTube video="payroll-company-setup" title="Video of the company card" start={99} end={143} />

<YouTube video="payroll-company-setup" title="Video of the tax registrations" start={163} end={229} />

<YouTube video="payroll-company-setup" title="Video of the address and the funding account" start={229} end={264} />

<YouTube video="payroll-us-state-and-local-taxes" title="Video of registering the company for a state and a city" start={236} end={293} />

## Assigned rates

:::note New York
Enter the normal rate plus the subsidiary rate of the notice, without the 0.075% of the re-employment service fund. That fund is a tax of its own (`US-NY-RSF`), so a total that includes it would take it twice.
:::

<YouTube video="payroll-company-setup" title="Video of the assigned rates" start={264} end={306} />

Some taxes are charged at a rate the agency sets for each employer, such as a state unemployment insurance rate, Quebec's health services fund rate, or a reduced Employment Insurance rate for a company with a qualified wage-loss plan. The **Assigned rates** card lists those taxes for the jurisdictions your company is registered in. Until a registration is saved the card says so in a sentence instead of a list: save after adding a registration to see its taxes.

1. Find the tax, such as **Texas unemployment (SUI)**. The text under it shows the rate used when you enter none.
2. Select **Add rate** (or **Add multiplier** for a tax charged as a multiple of another, such as the employer's EI premium), and enter the day it starts and the rate, such as 2.7 for 2.7%.
3. When the agency sends a new rate, add a row with the new rate and its first day. Pay runs use the rate in effect on the pay date, so keep the old row for pay dates before it.
4. Choose **Save**.

A tax appears here only when its income tax rule says each payer has its own rate (an administrator sets this under **Commerce** → **Taxation** → **Income tax rules**). A tax marked as no longer used by any rule keeps its rates until you remove them.

## Pay the people of more than one employer

The video turns on the employers list, then shows the employer on pay runs and pay profiles, the filters, the permissions of each employer and an employer that stops paying.

<YouTube video="payroll-multiple-employers" title="Video of paying the people of more than one employer" />

Turn on the **Multiple Employers** feature. Then:

- **Payroll** → **Management** → **Employers** lists the employers, with your company marked **Your company** and each employer's country pack, currency and number of registrations. An employer that no longer runs payroll carries the badge **Inactive**. Choose **Add employer** to add one, with the same steps as your company. Only people who manage payroll settings for every employer can add one, and a new employer starts with the country pack and currency of **Settings** → **Payroll** → **New employers**.
- A pay run and a pay profile have an **Employer**, your company unless you choose another. A person has one pay profile with each employer, so nobody is paid twice by the same employer.
- **Pay runs**, **Liabilities**, **Filings** and **Year end** have an employer filter: a list on the Pay Runs toolbar (**Every employer** shows them all), a list next to the year on **Liabilities** and **Year end**, and a card with a **Show** button on **Filings**. Liabilities, Filings and Year End show nothing until you choose an employer.
- Each employer has its own copy of the payroll permissions (see below).

An employer that no longer pays anyone can't be deleted while it is in use: clear **Runs payroll** instead.

A site that already had more than one employer before Multiple Employers existed has it turned on when it updates.

## Teams: ledger codes and work sites

<YouTube video="payroll-us-state-and-local-taxes" title="Video of work sites and homes" start={293} end={348} />

<YouTube video="payroll-settings-teams-and-access" title="Video of the Payroll card on a team" start={243} end={279} />

With the **Teams** feature on (teams are under **Content** → **Teams**), people who manage payroll settings see a **Payroll** card on each team:

- **Ledger code**: the cost center the team's pay costs go to.
- **Tax jurisdictions**: for a work site, where the people who work there are taxed for that work, separated with commas.

## Give payroll staff access

Give payroll staff the permissions under **Payroll** in the role editor (the permissions of pay schedules and pay codes, **Manage pay setup** and **Export payroll data**, are under **Pay Setup**). The chapter below shows the sample roles and the permissions.

<YouTube video="payroll-settings-teams-and-access" title="Video of the payroll permissions and the sample roles" start={314} end={400} />

With Multiple Employers on, every payroll permission, except **View own pay**, **Manage own pay details** and **View the pay of managed staff**, exists twice: once for every employer (under **Payroll**), and once per employer (under **Payroll: Contoso**, for example).

- A payroll administrator of the whole group gets the permissions under **Payroll**.
- A payroll clerk of one company gets that company's permissions only, such as **Prepare pay runs for Contoso**. They see only that employer in the employer list and in payroll data, and every page of another employer is refused.

The chapter below ticks the permissions of one employer for a role.

<YouTube video="payroll-multiple-employers" title="Video of the permissions of one employer" start={235} end={282} />

Run **Payroll: sample roles** under **Tools** → **Recipes** to add three roles to start from: Payroll administrator, Payroll clerk (never approves) and Payroll approver. The first two can also view staff, to open people's pay profiles and choose someone who left for a final pay. If you added the roles before, give them **View staff** yourself. They cover every employer; copy one and pick the per-employer permissions instead for a clerk of one company.

To see a complete employer before you add your own, run the **Payroll sample** recipe: it adds Contoso with its registrations, funding account, check layout, pay schedule and four people to pay (see [Pay runs](./payroll-pay-runs.md#try-it-with-the-sample)).

Data pipelines read data with the access of the person who published them, so a pipeline a clerk of Contoso publishes reads only Contoso's people. The Data Pipelines pages themselves are for every employer: give **Manage data pipelines** only to people who may see all payroll.

## Settings

The chapters below go through the cards of **Settings** → **Payroll**: separation of duties, the calculation and the journal accounts.

<YouTube video="payroll-settings-teams-and-access" title="Video of the payroll settings" start={88} end={243} />

Under **Settings** → **Payroll**:

- **Separation of duties**:
  - **The person who prepared a pay run may approve it**: off by default. Turn it on only when one person runs payroll.
  - **People may change their own pay in the admin pages**: off by default.
  - **Employees review their coming pay before the run is submitted**: once a run is calculated, each employee with a user is told to look at their pay in **My pay** and say it is right or ask about it; the run shows their answers and warns before it is submitted with a question open.
- **Calculation**: the **Tax provider**, **Least net pay** (deductions taken after tax are cut so net pay is never below it), **Minimum wage of tipped people** and **Most tips count an hour** (empty for no check).
- **New employers** (with Multiple Employers on): the country pack and currency a new employer starts with.
- **Journal accounts**: the eight ledger accounts each line of a final pay statement is posted to, and **Pay code and tax accounts**: the accounts a pay code or a tax uses instead of them.
