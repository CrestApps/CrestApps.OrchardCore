---
sidebar_label: Liabilities and filings
title: Payroll tax liabilities, filings and year end
description: "See payroll taxes owed, record deposits, prepare quarterly and annual returns and wage statements, file or amend them and close the year."
technical_manual:
  - modules/payroll
---

Payroll works out what you owe and prepares the forms; you deposit the money and file the forms with the agencies, then record what you did here.

| | |
| --- | --- |
| **Menu** | **Payroll** → **Liabilities and filings** |
| **Permission** | Manage payroll filings (for every employer, or for one) |
| **Feature** | Payroll; the United States forms come with United States Payroll Filings, and the Canadian slips with Canada Payroll Filings |

<AskYourAdmin />

The video prepares a quarterly form, marks it as filed, amends it and prepares the yearly returns.

<YouTube video="payroll-filings" title="Video of preparing, filing and amending a form" />

## Liabilities and deposits

<YouTube video="payroll-liabilities-and-deposits" title="Video overview of tax liabilities and deposits" />

1. Open **Payroll** → **Liabilities and filings** → **Liabilities**, choose the year (with Multiple Employers on, the employer first), and choose **Show**.
2. Each row is a deposit period of the agency the taxes are paid to: what the employees' and the employer's taxes owe, what you deposited, and what is left with its due date. A tax another agency collects is in that agency's row, such as a province's tax in the CRA's (CA). Withholding follows the **Deposits** schedule of the employer's registration: monthly, semi-weekly, quarterly or yearly, or for a Canadian remitter quarterly by the 15th, twice a month or four times a month. US unemployment taxes are by quarter. Backup withholding from contractors' payments is its own row, **Withholding from other payments**: record its deposits with that choice under **Taxes**.

<YouTube video="payroll-liabilities-and-deposits" title="Video of deposit schedules" start={92} end={136} />
3. After you make a deposit, enter it under **Record a deposit**: the jurisdiction, the taxes, the period's first and last days as shown in the list, the amount, the day you paid and the confirmation number. The row shows it as paid once the deposits cover it. A deposit counts toward a row only when its **Period from** is the row's first day. The deposits are listed under the form: choose **Delete** in a deposit's menu to remove a wrong one.

<YouTube video="payroll-liabilities-and-deposits" title="Video of recording a deposit" start={188} end={252} />

A deposit counted in a filed return can't be deleted; amend the return instead.

The forms are tax forms you can change or add to under **Commerce** → **Taxation** → **Tax forms**: see [Tax forms](tax-forms.md).

## Prepare and file a form

1. Open **Filings**, choose the employer and choose **Show**.
2. Under **Prepare a filing**, choose the **Form**, the **Year** and, for a quarterly form, the **Quarter**, then choose **Prepare**. The quarters are **Whole year** and 1 to 4: a quarterly form such as Form 941 takes a quarter, and a yearly form takes **Whole year**. The totals come from the final pay statements with pay dates in the period and the deposits you recorded.

   Here is how a form is prepared:

   <YouTube video="payroll-filings" title="Video of preparing a filing" start={102} end={136} />
3. Check the boxes on the filing's page. For wage statements, each person's statement is listed with a **PDF** to print or check. A W-2 shows the state and local wages and income tax withheld (boxes 15 to 20) of each state and city whose income tax the person paid, with your account id from the employer's registration for that state or city. Correct the pay if needed and choose **Prepare again**, which works the draft out again.

   Here is how a filing is reviewed:

   <YouTube video="payroll-filings" title="Video of reviewing a filing" start={136} end={185} />

   The state and local boxes of a W-2:

   <YouTube video="payroll-us-state-and-local-taxes" title="Video of Form W-2, boxes 15 to 20" start={380} end={423} />

   Here is how the wage statements of a year look:

   <YouTube video="payroll-year-end" title="Video of the wage statements of Forms W-2 and W-3" start={163} end={223} />
4. File the form with the agency. Then, under **Mark as filed**, enter **Filed on** and the **Confirmation number**, and choose **Mark as filed**. A filed form never changes. Each person with a statement in it is told it is ready: the notification's link downloads the PDF, and the statement is listed under **Tax forms** on the **My pay** card in the **Pay** section of their staff profile. When the form had to use a figure of an earlier year, such as a yearly maximum with no value for this year yet, the filing notes it: add this year's figure on the **Tax forms** page and choose **Prepare again**, or check **I checked the figures taken from an earlier year** first.

   Here is how a form is marked as filed:

   <YouTube video="payroll-filings" title="Video of marking a filing as filed" start={185} end={218} />

   Here is how the people are told:

   <YouTube video="payroll-year-end" title="Video of filing a form and telling the people" start={250} end={278} />

### Type an amount on a draft

Some boxes need something the pay statements don't have, such as overtime worked before the site recorded it. On a draft, **Typed amounts** lists the boxes that can be typed:

1. Choose the **Box or line** and, for a statement, the **Person**.
2. Type the **Amount** and the **Reason**, then choose **Save amount**. The filing is prepared again with your amount in place of what the form worked out.

A typed amount is kept when you prepare the draft again, and an amendment starts with it. Choose **Remove** beside it to go back to the form's figure.

### Tips on Form W-2

From 2026, a W-2 reports the cash tips an employee told you about in box 12 with code **TP**, and the occupation they were received in as a code in box **14b**. Tips are the amounts of pay codes that pay for **Tips**, both charged and cash tips. They are still part of boxes 1, 5 and 7.

Choose the occupation on the pay profile, under **United States tax forms**: **Tipped occupation**, and **Second tipped occupation** for someone who had tips in two. The list is the Treasury's. If any of the tips were in an occupation that is not on the list, one of the two codes must be **000**. A person with tips and no occupation is noted on the filing and marked *Check 14b*.

Contributions to a Trump account are box 12 code **TA**: tick *Forms W-2 and W-3: 12 Code TA* under **Tax form fields** on their pay code.

### Overtime on Form W-2

From 2026, box 12 code **TT** reports qualified overtime: only the half of the regular rate that federal law requires for each hour over 40 in a week. Ten hours at time and a half on a rate of 20.00 are 300.00 of overtime pay and 100.00 of code TT. Double time counts for the same 100.00. Overtime that only a state, a contract or your own policy asks for, such as hours over 8 a day in a week of 40, counts for nothing.

Each pay run records it with the overtime line, so there's nothing to do. Three cases need you:

- A person whose overtime the federal rule doesn't cover: on their pay profile, under **United States tax forms**, check **Not covered by the federal overtime rule**. People exempt from overtime and contractors have none.
- Overtime paid before the site recorded it: the filing works it out from the hours and rates of each pay period, names the person in a note and marks them *Check 12TT*. Compare it with your records and type the right amount if it differs.
- Overtime of someone paid a salary, or entered as an amount with no hours: marked the same way, because the hours of the week aren't on the pay run.

### Tips and overtime on Form 1099-NEC

From 2026, a contractor's Form 1099-NEC has three more boxes. Their amounts are part of box 1a, never on top of it:

- **1b** the cash tips, from pay codes of the kind Tips.
- **1c** the tipped occupation, from the contractor's pay profile. When it's missing, the filing says so.
- **1d** the overtime. Payroll doesn't know a contractor's hours, so enter it with a pay code whose form boxes list `US-1099NEC:1d`, or type it on the draft.

An employer with 10 or more information returns files them electronically, and from January 1, 2027 only through the Internal Revenue Service's Information Returns Intake System (IRIS). The filing links to it.

### Form 940 credit reduction and Schedule A

A state that owes the federal unemployment fund raises the federal unemployment tax of its employers. Form 940 works it out on line 11: each person's first 7,000 of the year, in the order they were paid, counted in the state they were taxed in, times the state's rate. For 2026 the only state is California, with 1.5%: one person paid 50,000 there owes 42.00 at the regular 0.6% and 105.00 more.

- When people worked in more than one state, or in one with a reduction, the filing shows **Schedule A** to attach.
- The states and rates are yearly values of the form, such as `CreditReduction.CA`. The Department of Labor sets them each November. When a year has none, the filing says so: add them on the **Tax forms** page.
- Pay with no state unemployment tax counts in the state of the person's work site, and the filing names the person so you can check it.
- The reduction is owed with the fourth quarter's deposit, due January 31, and shows on **Tax liabilities**.
- Lines 9 and 10 depend on the wages your states excluded and on when you paid them. Work them out with the form's instructions and type them on the draft.
- Lines 16a to 17, the liability of each quarter, are filled only when line 12 is over 500.

### When each day's taxes were owed: Schedule B, Forms 943-A and 945-A

Prepare Form 941, 943, 944 or 945 and the filing shows, under its boxes, when the taxes were owed:

- An employer whose US registration has the **Semi-weekly** deposit schedule gets each pay day with its amount and the total of each month: Schedule B of Form 941, Form 943-A of Form 943 and Form 945-A of Forms 944 and 945. Attach it to the return.
- A **Monthly** one gets the total of each month, for the lines of the return itself, such as line 16 of Form 941.
- A return whose taxes are under 2,500 needs neither.

If a month's taxes reach 100,000, the employer becomes a semi-weekly depositor from the next day. The filing then lists the days and tells you to change the registration. The total has to equal the return's own total; when an amount you typed makes them differ, the filing says so.

### Form 943 for farm workers

Someone who does farm work is reported on the yearly Form 943, not on Form 941. On their pay profile, under **United States tax forms**, check **Farm worker**. Their taxes then have their own row on **Tax liabilities**, and you record their deposits under **Withholding of farm workers**. Set it before the year's first filing, because it applies to every statement of the year.

Farm workers are on Forms W-2 with everyone else. When you send them in, the ones reported on Form 943 need their own Form W-3, with the box *943* checked.

### Form 944 instead of Form 941

A small employer files Form 944 once a year only when the Internal Revenue Service told it to in writing. On the employer, fill in **Years filing Form 944**. Those years are then prepared as Form 944, and the filing says so if you prepare the other form by mistake. The next year you leave out goes back to Form 941.

To correct a filed form, open it and choose **Amend**: a new draft that says *Corrects the filing of* the period, with a link to the filing, is prepared from the statements as they are now. File it and mark it as filed: only then is the first filing marked **Amended**, and the list tags the correction **Amendment**.

For three United States forms the amendment also shows the correction form to send, with only what changed since the filing it corrects:

| You amend | It shows | With |
| --- | --- | --- |
| Forms W-2 and W-3 | **Form W-2c** for each person with a change, and the totals of **Form W-3c** | What was reported and what is right, for each changed box, name, social security number, state and city. An amount that is now nothing is *-0-*. Only these people are told, and their PDF is the Form W-2c. |
| Form 941 | **Form 941-X** | Columns 1 to 4 of each changed line: the correct amount, the one reported, the difference and the tax on it. |

Someone who had no Form W-2 in the first filing needs an original one, not a Form W-2c: the amendment names them. On Form 941-X you choose yourself between the adjustment and the claim process, enter the day you found the error, and explain it. If you change only the first digits of a social security number, the amendment can't see it, because a filing keeps only the last four: write that Form W-2c by hand.

Here is how a form is amended:

<YouTube video="payroll-filings" title="Video of amending a filed form" start={218} end={249} />

Only a draft can be deleted. A filed form is kept; amend it to correct it.

A yearly form, such as Form 940, Form 945 or Forms W-2 and W-3, is prepared with the **Quarter** set to **Whole year**: a quarterly form without a quarter, or a yearly form with one, is refused.

Here is how a yearly return is prepared:

<YouTube video="payroll-filings" title="Video of the yearly returns" start={249} end={297} />

For the Social Security Administration's wage report, run **United States Payroll: W-2 wage records as an SSA EFW2 file** from **Tools** → **Recipes**, then publish the pipeline it adds with a delivery step that keeps the file private, such as an SFTP server. Add a registration to the employer with the agency **SSA** and your SSA user id as its account id. Only a user who may see full tax ids gets the social security numbers in the file, and each one read is recorded. The file holds boxes 1 to 7 and 10 and codes D to H of box 12. A wage statement with anything else, such as code TA, TP or TT, box 14b or box 11, makes the file refuse and name the people and boxes: file those another way, such as on the Social Security Administration's site. The file's layout has not been checked against the administration's specification for tax year 2026, so check a file with them before you rely on it. Canadian T4 slips have their own file: see [Canadian payroll](./canada-payroll.md).

### Send Forms W-2 to a state

Most states with an income tax take Forms W-2 too, in a file made of the federal records and a record of their own for each person.

1. Type the employer's account number with the state in its **Tax registrations**.
2. Prepare the year's **W-2** filing. A filing prepared before this feature lacks what Indiana, New Jersey, Ohio, Oregon and Vermont ask for, so prepare it again.
3. Run **United States Payroll: a state's W-2 file** from **Tools** → **Recipes**.
4. Under **Tools** → **Data Pipelines**, set the **Filing state** filter of the pipeline's first step to your state, such as `US-GA`. It starts with Ohio. Copy the pipeline for each other state.
5. Publish it with a delivery step that keeps the file private, and send the file on the state's site.

A fact the state asks for and the site doesn't have stops the file, with the person or the employer and what to correct.

| State | Number of forms from which the state wants a file | Account number |
| --- | --- | --- |
| Alabama | 10 | a number below 700000, or R and nine digits |
| Arkansas | 125 | the 11 characters of the Arkansas account number, such as 12345678WHW |
| Connecticut | 25 | as the state gave it |
| District of Columbia | 25 | as the state gave it |
| Georgia | Not found | nine characters, such as 1234567AB |
| Hawaii | 10 | as the state gave it |
| Illinois | Any number | as the state gave it |
| Indiana | 26 | 13 digits: the 10 of the taxpayer number and the three of the location |
| Iowa | Any number | nine digits |
| Kansas | 51 | 036, seven characters, F and two digits |
| Kentucky | 26 | six or nine digits |
| Maine | 10 | at most 11 characters |
| Minnesota | 11 | seven digits, not the unemployment number |
| Mississippi | 10 | as the state gave it |
| Missouri | 250 | eight digits |
| Montana | Not found | as the state gave it |
| Nebraska | 51 | at most nine digits, without the 21- before them |
| New Jersey | Not found | 12 digits: the federal number and its three-digit suffix |
| New Mexico | Any number | as the state gave it |
| North Carolina | Any number | nine digits |
| North Dakota | Any number | as the state gave it |
| Ohio | Any number | eight digits that begin with 51 to 55 |
| Oregon | Any number | as the state gave it |
| Pennsylvania | 10 | eight digits |
| Rhode Island | 25 | as the state gave it |
| South Carolina | 10 | as the state gave it |
| Vermont | 11 | WHT and its digits |
| Virginia | Any number | as the state gave it |
| Wisconsin | 10 | 15 digits |

The numbers were read in December 2026 in each state's own documents. Other rules may apply to you, so check with the state.

These states have no file here. File on the state's own site:

- **Arizona, Colorado, Delaware, Louisiana, Massachusetts, Michigan and Utah**: their layout couldn't be read.
- **Oklahoma**: its documents don't say how the account number is written in the file.
- **Idaho, Maryland and West Virginia**: the file also carries the state's yearly return, with the payments made.
- **Puerto Rico**: it takes Form 499R-2/W-2PR instead of Form W-2.

**California** and **New York** don't take Forms W-2: the wages and the tax are already on their quarterly forms.

:::warning Check a file with the state first
The records follow the Social Security Administration's layout for tax year **2025**, with each state's changes. Its layout for 2026 couldn't be read, so what changed in it isn't here. Some states' documents were also of an earlier year or a draft: those of the District of Columbia, Hawaii, Mississippi, Rhode Island and Vermont are of 2025, Oregon's of 2024 and Arkansas's of 2023, and Maine's for 2026 is a draft.
:::

What the file leaves out or refuses:

- Codes TA, TP and TT and the other amounts the federal EFW2 file can't hold stop a state's file too, except in Alabama, Connecticut and Pennsylvania, whose files have no federal wage record.
- A person with two Ohio school districts or two Indiana counties in the year: the file has room for one.
- Local taxes other than Ohio's school district tax and Indiana's county tax are left out.
- Virginia gets only the people whose Virginia tax was withheld, and Iowa nothing when no Iowa tax was withheld.

A printed Form W-2 has room for two states and two localities. A person with more gets a second page, with the same names and numbers and only the further states and localities.

## Contractors and Form 1099-NEC

Pay contractors with a pay run of type **Contractors** and an amount for each invoice; their profile's worker type is **Contractor**. Nothing is withheld, unless the contractor has no tax id on file or you checked **Withhold on a contractor's payments** on their profile because the IRS told you to: then backup withholding (24%) is taken. At year end, prepare **Forms 1099-NEC and 1096** like the wage statements: each contractor paid at least the form's reporting threshold in the year, or withheld on, has a 1099-NEC with a PDF. The threshold is the yearly value *ReportingThreshold* of the form (see [Yearly values](tax-forms.md#yearly-values)): 600 before 2026 and 2,000 from 2026. A reported contractor with no tax id on file gets the note `{name}: no tax id on file.` on the filing. Backup withholding is reported on **Form 945** for the year, never on Form 941: prepare it like the other returns.

Here is how contractors are paid and reported:

<YouTube video="payroll-year-end" title="Video of contractors and Form 1099-NEC" start={223} end={250} />

### Send Forms 1099-NEC to the IRS

The Internal Revenue Service takes Forms 1099-NEC on its [IRIS Taxpayer Portal](https://www.irs.gov/filing/e-file-information-returns-with-iris), typed or as a CSV file of up to 250 forms. Signing in there needs a Transmitter Control Code, which the IRS says can take up to 45 days, so apply early.

1. Prepare the year's **1099-NEC** filing under **Payroll** → **Filings**.
2. Run **United States Payroll: Forms 1099-NEC as an IRIS Taxpayer Portal CSV file** from **Tools** → **Recipes**.
3. Under **Tools** → **Data Pipelines**, publish the pipeline it adds with a delivery step that keeps the file private. Whoever publishes it needs to see full tax ids of the employer.
4. Download the 1099-NEC template from the portal, which takes only its own template. The file has the template's columns in the same order, but its header row is written from the IRS's published guidelines, not copied from the template. Compare the two header rows. If they differ, copy the file's rows under the template's header.
5. Upload the file. One with several employers needs a transmitter's TCC.

:::warning Only tax year 2025 for now
The IRS publishes the layout for each tax year. This site has the one of tax year 2025. Form 1099-NEC has new boxes for 2026, and the IRS hadn't published their CSV layout by the end of December 2026, so a 2026 file is refused with a message. Type the forms on the portal, or wait for an update that adds the layout.
:::

The file is refused, with the person's name and the reason, when:

- a contractor's tax id was typed without its dashes. The form asks whether it is a business's (`12-3456789`) or a person's (`123-45-6789`), and only the dashes tell. A number that begins with 9 is another kind, so type that form on the portal;
- an address is outside the United States, or is missing;
- a name or an address is too long. Nothing is cut;
- the filing corrects one already filed. Correct it on the portal, under **View Submitted Forms**.

State boxes, box 2 and the second TIN notice are left empty or **N**: fill them on the portal when they apply to you.

## Close a year

The video checks a year, closes it and reopens it.

<YouTube video="payroll-year-end" title="Video of closing a payroll year" />

1. Open **Year end**. The page opens on last year: choose the employer and, under **Year**, another year if you need it, and choose **Show**.
2. The page lists any pay run of the year that is not paid or cancelled, with its pay date and its status, and tells you to process or cancel it. Do so for each one: **Close the year** stays off until none is left.

   Here is how a year is checked:

   <YouTube video="payroll-year-end" title="Video of checking a year before it closes" start={102} end={132} />
3. Choose **Close the year**. The year's wage statements are prepared under **Filings**: closing prepares the yearly forms that give each person a statement, such as Forms W-2 and W-3 and Forms 1099-NEC and 1096, not Forms 940 and 945, and leaves a form that was already filed as it is. No pay run with a pay date in the year can be opened, calculated or processed any more, nor any statement of it voided. Correct a closed year's pay in the next year's run and amend the wage statement. **Reopen the year** undoes the close.

   Here is how a year is closed:

   <YouTube video="payroll-year-end" title="Video of closing a year" start={132} end={163} />

   Here is how a year is reopened:

   <YouTube video="payroll-year-end" title="Video of reopening a year" start={364} end={381} />

Here is how the wage file for the Social Security Administration is made:

<YouTube video="payroll-year-end" title="Video of the wage file" start={278} end={364} />
