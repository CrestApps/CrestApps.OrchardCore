---
sidebar_label: Income tax
title: Income tax rules, country packs and the pay preview
description: "Set up income taxes payroll withholds for any country, add the US or Canada packs, choose a tax provider and preview pay."
technical_manual:
  - modules/taxation
  - modules/payroll
---

Taxes on income are set up in **Taxation**, not in Payroll: income tax withheld at every level (federal, state or province, local) and the contributions taken from earnings, such as US Social Security, Medicare and unemployment, or the Canada Pension Plan and Employment Insurance. Payroll asks a **tax provider** to work them out for each pay. The built-in one uses the **income tax rules** on this page; a module for a commercial tax service can replace it.

| | |
| --- | --- |
| **Menu** | **Commerce** → **Taxation** → **Income tax rules**, **Commerce** → **Taxation** → **Tables**, **Settings** → **Payroll**, and **Preview the next pay** on a pay profile |
| **Permission** | Manage income tax rules for the rules (only Administrators have it until it is given to another role); View pay profiles for the preview |
| **Feature** | Income Tax (turns on Tax Tables); a country pack such as United States Income Tax or Canada Income Tax |

<AskYourAdmin />

The video goes through the rules of a country pack, a flat rate rule, state and local taxes, the other kinds of rule and verifying.

<YouTube video="income-tax-rules" title="Video of income tax rules" />

## Add an income tax rule

1. Open **Commerce** → **Taxation** → **Income tax rules** and choose **Add income tax rule**.
2. In the dialog **Which kind of income tax rule?**, choose the kind of rule. It can't be changed after you save, and the form shows only the fields that kind needs:
   - **Flat rate**: a rate on pay, such as Social Security, Medicare, unemployment insurance, CPP or EI.
   - **Share of another tax**: a multiple of another tax of the same pay, such as the employer's EI premium.
   - **Tax table or brackets**: a table or progressive brackets, such as a state income tax.
   - **Fixed amount**: the same amount each pay.
   - A country's own withholding, listed only when its country pack is on: **Federal income tax (Form W-4)** and **State income tax (withholding certificate)** for the United States; **Federal income tax (TD1)**, **Provincial or territorial income tax (TD1)** and **Quebec income tax (TP-1015.3)** for Canada.
3. Enter the **Name** shown on pay statements, a **Tax code** that stays the same for every version of the tax (such as US-SS or CA-CPP), and the **Jurisdiction** (such as US, US-CA, CA or CA-ON). The tax applies to employers registered in the jurisdiction; one below a country (with a dash) applies only to people who live or work there.
4. When another agency collects the tax, enter it under **Collected by**: a province's tax that the CRA collects is collected by CA. Under **Not for people in**, list the jurisdictions the tax doesn't apply to, such as CA-QC for the Canada Pension Plan.
5. Choose the **Income taxed** (income tax, pensionable earnings, insurable earnings, or one a country pack adds), the **Kinds of income** it is for when it isn't employment income, and who pays it: the earner or the payer. For a local tax, choose who it **Applies to** (anyone there, residents only, or nonresidents who work there), put rules of which only one may apply in the same group under **Only one of the group** (the lowest **priority** wins), and under **Election of** name the jurisdiction whose withholding certificate the rule reads, such as US-MI for a Michigan city.
6. The form's cards are **The tax**, the kind's own (**Rate**, **Share of another tax**, **Table**, **Bonuses and commissions** or **Amount**) and **When**. Fill in the kind's own card:
   - **Flat rate**: the **Rate (%)**, or **Each payer has its own rate** when the agency gives each employer a rate (such as an unemployment insurance rate): each employer enters it under **Assigned rates** on its company page, and the rate here is used for one that has none. For a city tax with an amount per exemption, enter **Each exemption** (such as 600): the exemptions are read from the person's certificate. Add the limits the tax has: the **Wage base** (the most income taxed in a year), the **Wage threshold** (only a year's income above it is taxed, such as an additional rate on high earners or a pension plan's second tier), the **Yearly exemption** (an amount never taxed, taken off each pay in proportion to the pay periods of a year, such as the 3,500 basic exemption of the Canada Pension Plan) and the **Yearly maximum** (the most tax taken in a year).
   - **Share of another tax**: how many **Times** which tax code, such as 1.4 times CA-EI, and its **Yearly maximum**. Check **Each payer has its own multiplier** when an agency can give an employer its own, such as a reduced EI rate; the employer enters it under **Assigned rates**.
   - **Tax table or brackets**: how it is **Worked out** (a table, brackets or a threshold), the **Tax table** (under **Commerce** → **Taxation** → **Tables**, with rates as fractions: 0.1 for 10%), whether to **Work it out on a year's income**, whether **The person's election applies** with what **Each allowance** lowers a year's income by, and the rates for **Bonuses and commissions**.
   - **Fixed amount**: the amount **Each pay** and its **Yearly maximum**.
   - A country's withholding: the tables and amounts its formulas need, whether **The person's election applies**, and, when its formulas don't handle them, the rates for **Bonuses and commissions**.
7. Enter the first pay date it applies to under **From**, and choose **Save**.

When a rate changes, give the current version a last day under **To** and add a new version with the same tax code from the next day. Two versions of one tax can't be in effect on the same day: the page says "Another version of ... is in effect on some of the same days".

<YouTube video="income-tax-rules" title="Video of adding a flat rate rule" start={180} end={264} />

## When rules are about to end

A country's rules are for a year. From 45 days before the last pay date they cover, **Pay runs** and **Income tax rules** show **Income tax rules are running out**, with each tax and its last pay date, for the taxes an employer is registered for. The people who can manage income tax rules get a notification too, once for each tax. A pay run with a later pay date stops until the next rules are there, so act before then:

1. When the message names a recipe, open the link and run it from **Tools** → **Recipes**.
2. When it says there is no recipe on this site yet, update the site, or add a version of each rule from the next day yourself.

If a tax was abolished and nothing replaces it, check **Ends for good** on its last version, and it is no longer listed.

A rule added or changed for pay that went out already doesn't change that pay. Payroll asks you to check it: see [Find pay that went out without its taxes](payroll-filings.md#find-pay-that-went-out-without-its-taxes).

## Verify a rule

Each rule in the list shows **Verified** or **Not verified**. After you check a rule's amounts against the agency's publications, open the row's actions and choose **Verify**. Any later change to the rule sets it back to **Not verified**. A rule that is not verified is still used. Verify asks for no confirmation: the badge changes at once. Verifying needs the **Verify income tax rules** permission, which only Administrators have until it is given to another role.

<YouTube video="income-tax-rules" title="Video of verifying a rule" start={405} end={511} />

## Country packs

A country pack adds that country's election forms and withholding formulas, and ships its rules for a year as a recipe under **Tools** → **Recipes**. Each new year comes as a new recipe: check its amounts against the agency's publications before the first pay date of the year.

### United States

1. Turn on **United States Income Tax** and run **United States Income Tax: federal rules for 2027** from **Tools** → **Recipes**. It adds the federal income tax, Social Security, Medicare, Additional Medicare and federal unemployment rules, backup withholding on contractors, and the six withholding tables for pay dates in 2027. The **2026** recipe does the same for pay dates in 2026, and both can be on a site at once: each rule applies only to pay dates in its year.
2. On each employer, add a registration for the jurisdiction **US**.
3. On each pay profile, add a **Tax Election** for **US** from the person's Form W-4: the form's year, the filing status, the Step 2 box, the amounts of Steps 3 and 4 (a year, except extra withholding, which is each pay period), or for a form from 2019 or earlier the allowances. A person with no election is withheld as single with no adjustments.

The chapter below shows the federal rules, and the next one the election of a pay profile.

<YouTube video="income-tax-rules" title="Video of the federal rules of the United States pack" start={94} end={180} />

<YouTube video="payroll-tax-elections-and-pay-distribution" title="Video of entering a tax election" start={92} end={162} />

For a nonresident alien, check **Nonresident alien** on the Form W-4 election: the amount of Publication 15-T is added to the year's wages before withholding.

A bonus paid on its own in a period is withheld on the period's total pay less what was already withheld on, unless the run uses the flat method (22%). Supplemental pay over 1,000,000 in a year is always withheld at 37%.

State and local taxes are added as income tax rules. For a state that withholds by the annualized method of its withholding guide (such as Michigan, Massachusetts or Virginia), add a **State income tax (withholding certificate)** rule for the state's jurisdiction (such as US-MI) with its brackets table and amounts: the no-tax threshold, the standard and head of household deductions, the exemption amounts, and for Massachusetts the Social Security and Medicare it deducts (US-SS-EE, US-MED-EE, US-MED-ADD) up to 2,000 a year. On each pay profile, add a **Tax election** for the state from the person's state certificate: exemptions, exemptions for age or blindness, head of household, extra withholding or exempt. A city tax, such as Detroit's, is a **Flat rate** rule for the city's jurisdiction (US-MI-DETROIT) with its resident and nonresident rates as two rules in one group. The person's city comes from their home address, and where they work from their work site or the employer. The federal returns and W-2s come with **United States Payroll Filings**: see [Liabilities and filings](./payroll-filings.md).

<YouTube video="payroll-us-state-and-local-taxes" title="Video of state and local taxes" />

<YouTube video="payroll-us-state-and-local-taxes" title="Video of a state income tax rule" start={104} end={171} />

<YouTube video="payroll-us-state-and-local-taxes" title="Video of city tax rules" start={171} end={236} />

### Canada

Turn on **Canada Income Tax** and run **Canada Income Tax: 2026 rules**. There is no 2027 Canada recipe yet, so add the 2027 rules yourself before paying anyone in Canada with a 2027 pay date: the 2026 rules stop on December 31, 2026. It adds federal tax, the tax of every province and territory, Quebec tax, CPP and CPP2, EI, QPP, QPP2 and QPIP. See [Canadian payroll](./canada-payroll.md) for the registrations, the TD1 claims, the remittances and the T4 and RL-1 slips.

## Choose the provider and the least net pay

Under **Settings** → **Payroll**, **Tax provider** says what works out taxes when there is more than one. **Least net pay** keeps net pay from falling below an amount: deductions taken after tax are cut, the largest priority number first. Leave it empty for no minimum.

<YouTube video="payroll-pay-items" title="Video of the least net pay" start={259} end={318} />

## Preview what a person will be paid

On a pay profile, choose **Preview the next pay**. The page, **Next Pay of** the person's name, works out the current period of the person's pay schedule from the hours and amounts there are now, the pay items and the income tax rules. It shows each line, the taxes, net pay and how it is paid, with any warning (such as a deduction cut because pay was too small). Nothing is kept.

<YouTube video="payroll-pay-items" title="Video of the pay preview" start={192} end={259} />
