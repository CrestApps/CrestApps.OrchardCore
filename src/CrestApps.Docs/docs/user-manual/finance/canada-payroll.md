---
sidebar_label: Canadian payroll
title: "Canadian payroll: source deductions, remittances, T4 and RL-1"
description: "Pay people in Canada: register the employer, enter TD1 claims, calculate taxes and contributions, remit them and file T4 and RL-1 slips."
technical_manual:
  - modules/taxation
  - modules/payroll
---

Canadian source deductions come from **Canada Income Tax** in Taxation, which follows the CRA's payroll deductions formulas (T4127) and Revenu Québec's (TP-1015.F). The slips and the remittances come from **Canada Payroll Filings** in Payroll.

| | |
| --- | --- |
| **Menu** | **Commerce** → **Taxation** → **Income tax rules**, **Payroll** → **Management** → **Employers** (**Company** without Multiple Employers), the pay profile's **Tax elections**, **Payroll** → **Liabilities and filings** |
| **Permission** | Manage income tax rules for the rules; Manage employers; Manage pay profiles; Manage payroll filings |
| **Feature** | Canada Income Tax and Canada Payroll Filings |

<AskYourAdmin />

The video sets up Canadian payroll from the year's rules to the T4 slips.

<YouTube video="payroll-canada" title="Video of Canadian payroll" />

## Set up the year's rules

1. Turn on **Canada Income Tax** and **Canada Payroll Filings**.
2. Run **Canada Income Tax: 2026 rules** from **Tools** → **Recipes**. It adds, for pay dates in 2026:
   - federal tax with the TD1 claim and the federal credits;
   - the tax of every province and territory, with the Ontario surtax, health premium and tax reduction, the British Columbia tax reduction and Alberta's supplemental credit;
   - the July 1 changes for British Columbia, Newfoundland and Labrador and Prince Edward Island;
   - Quebec tax by Revenu Québec's formulas, and the federal abatement for Quebec;
   - CPP and the second CPP contribution (CPP2), Employment Insurance, and in Quebec QPP, QPP2, QPIP and EI at Quebec's rate, each with the employer's share.
3. Each year comes as a new recipe. Check its amounts against the CRA's and Revenu Québec's publications before the first pay date of the year.

Here is how the rules are added and read:

<YouTube video="payroll-canada" title="Video of the year's rules" start={105} end={183} />

## Register the employer

On each employer under **Payroll** → **Management** → **Employers** (**Company** without Multiple Employers), set the currency to CAD and add the tax registrations:

- **CA**, agency CRA, with your business number and payroll program account (such as 123456789RP0001) as the account id. Under **Deposits**, choose your remitter type: *Monthly* for a regular remitter, *Quarterly, by the 15th (Canada)*, *Twice a month (Canada)* (accelerated threshold 1) or *Four times a month (Canada)* (accelerated threshold 2).
- **CA-QC**, agency Revenu Québec, with your identification number (such as 1234567890TQ0001), when you pay people who work in Quebec, with its remittance frequency. Then, under **Assigned rates**, add the **health services fund rate** Revenu Québec gives you for your total payroll from January 1; without one, the lowest rate (1.65%) is used.

On the employer, under the card **Canada**, choose the **Dental benefits (T4 box 45)** code the T4's box 45 reports: the dental care you offered that employees could have had on December 31. Enter a contact name and phone on the employer too: the T4 XML file needs them.

Here is how the employer is registered:

<YouTube video="payroll-canada" title="Video of the Canadian employer" start={183} end={308} />

Provincial and territorial tax, and EI, are collected by the CRA under your CA registration. Quebec tax, QPP and QPIP are collected by Revenu Québec under your CA-QC registration.

## Enter each person's claims

The province of employment is where the person works: the jurisdictions of their work site team (choose it on the pay profile; its province is on the team's **Payroll** card) or, when the profile has no work site team, the employer's **Where people work**. It is never where they live: a person whose work site names no province, or several, can't be paid until it names one. On the pay profile, enter the social insurance number (a number that fails its check digit is refused) and add the **Tax elections** the person gave you:

- **CA**, from the federal TD1: **Total claim amount (TD1, line 13); empty for the basic personal amount**, **Additional tax to deduct each pay**, **Deduction for living in a prescribed zone, a year (TD1, HD)** and **Other deductions a tax services office authorized, a year (F1)**.
  - **CPP or QPP owed from** and **CPP or QPP owed until**, for a person who starts or stops paying in the year: a day in the first month and a day in the last month it is owed. Leave them empty when it is owed all year. For a person who owes none this year, enter a last day in an earlier year.
  - **Commissions: estimated total remuneration of the year (TD1X)** and **Commissions: estimated expenses of the year (TD1X)**, for a person paid commissions who gave you a Form TD1X.
- The province or territory, such as **CA-ON**, from its TD1: the total claim amount (empty for the basic personal amount) and, in Ontario, **Dependants under 19 or disabled (Ontario tax reduction)**.
- **CA-QC**, from the TP-1015.3: the total claim amount (empty for the basic personal amount), the deductions of line 19, any additional tax, or exemption.

Here is how a person's claims are entered:

<YouTube video="payroll-canada" title="Video of each person's claims" start={308} end={383} />

## What each pay withholds

Payroll works out each pay by the published formulas:

- **CPP** is 5.95% of pensionable earnings above the basic exemption for the pay (3,500 a year divided by the pay periods), up to the year's maximum. **CPP2** is 4% of the year's earnings between the first and second ceilings. The employer pays the same.
- **EI** is a share of insurable earnings up to the year's maximum. The employer pays 1.4 times the employee's premium.
- In Quebec, **QPP** and **QPP2** take the place of CPP and CPP2, **QPIP** is added, and EI is at Quebec's lower rate.
- **Federal and provincial tax** annualize the period's pay, apply the brackets and credits, and divide back by the pay periods. Quebec tax uses Revenu Québec's formulas, and federal tax is reduced by the Quebec abatement.
- A **bonus** or retroactive pay is taxed by the bonus method: the year's tax with the bonus, less the year's tax without it. A bonus paid on its own is added to a year of the person's regular pay (from their latest pay, or their salary). In Quebec, a lump sum is withheld at the marginal rate, or at 7% when the year's income with it is 18,952 or less.
- The employer's **health services fund** contribution in Quebec is its assigned rate for the fund times the pay of people who work in Quebec.
- The employer's **EI** premium is 1.4 times the employee's. A company the CRA gave a reduced rate for a qualified wage-loss plan enters it under **Assigned rates** as a multiplier, such as 1.162.

Once a maximum is reached, nothing more is taken for that contribution for the rest of the year, and the tax credit for it counts the year's maximum.

Some people need more than one rule in a year:

- **They start or stop paying CPP or QPP.** The year's maximums, and the earnings above which CPP2 or QPP2 starts, are for the months it is owed: half of them for six months. No contribution is taken outside those months.
- **They move between Quebec and another province.** What they contributed to one plan this year counts toward the other's maximum, at the other plan's rate, for the employee and the employer. EI premiums count the same way between Quebec's rate and the full one.
- **They are paid commissions and gave you a TD1X.** Federal and provincial tax is the tax of the year they estimated, less their expenses, for the part of that year's remuneration each pay is.
- **Their year's pay is small.** When a bonus leaves the year's pay at or below 5,000, tax on the bonus is 15% (10% federal and 5% provincial; 10% federal in Quebec).

These follow the results of the CRA's online calculator (PDOC, version 2026-12-03), saved with the tests.

Here is how the withholding shows on a pay statement:

<YouTube video="payroll-canada" title="Video of the pay statement" start={383} end={422} />

## Remit the source deductions

Open **Payroll** → **Liabilities and filings** → **Liabilities**. The CRA's row (CA) holds federal and provincial tax, CPP and EI, both shares. Revenu Québec's row (CA-QC) holds Quebec tax, QPP and QPIP, both shares, and the health services fund. Each row follows the remitter type of the registration, with its due date. After you remit, record the deposit under **Record a deposit** with the jurisdiction CA or CA-QC.

Here is how a deposit is recorded:

<YouTube video="payroll-canada" title="Video of remitting the source deductions" start={422} end={454} />

## File the T4 and RL-1 slips

1. Open **Filings** and choose the employer. The year doesn't need to be closed first: the slips are worked out from the final pay statements. (Closing the year, under **Year end**, prepares them too.)
2. Prepare **T4 slips and T4 Summary**. Each person paid Canadian source deductions has a T4 with a PDF (a person employed in two provinces has one for each), and the Summary adds the employer's CPP and EI, your remittances and the balance. Box 24 stops at the year's maximum insurable earnings and box 26 at the year's additional maximum pensionable earnings.
3. For people in Quebec, prepare **RL-1 slips and RL-1 Summary** the same way. The RL-1 Summary includes the health services fund.
4. To file the T4 by Internet file transfer, run **Canada Payroll: T4 slips as a T4 XML file** from **Tools** → **Recipes**. Then publish the pipeline it adds, with a delivery step that keeps the file private, such as an SFTP server. Only a user who may see full tax ids gets the social insurance numbers in the file. The T4 slips data set carries them encrypted, so a preview or a CSV never shows them. The file is refused when a slip has no province of employment, a number fails its check digit, or the employer has no dental benefits code or contact.
5. Mark each filing as filed. People then see their slips under **Tax forms** in **My pay**.

Here is how the slips are prepared:

<YouTube video="payroll-canada" title="Video of the T4 and RL-1 slips" start={454} end={522} />

## Not covered yet

- The Record of Employment (ROE) is not prepared.
- Direct deposit pays US dollar ACH files only: pay Canadian employees by check until a Canadian (CPA Standard 005) provider exists.
- Quebec income tax on commissions follows no TP-1015.R.13.1: they are taxed as regular pay or as a bonus. The Revenu Québec guide with that method couldn't be read when this was written.
- For a person paid only when they make a sale, the CPP exemption is for the pay period, not for the days since the last payment as the CRA's calculator has it.
- The rules for 2027 are not included. The CRA's calculator has a 2027 edition, but its formulas (T4127) and Revenu Québec's (TP-1015.F) for 2027 couldn't be read when this was written.
- Quebec employer contributions to the labour standards and the workforce skills development fund are not worked out.
