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
| **Feature** | Payroll; the United States forms come with United States Payroll Filings, and the Canadian slips with Canada Payroll Filings; electronic filing comes with Tax E-Filing |

<AskYourAdmin />

The video prepares a quarterly form, marks it as filed, amends it and prepares the yearly returns.

<YouTube video="payroll-filings" title="Video of preparing, filing and amending a form" />

## Liabilities and deposits

<YouTube video="payroll-liabilities-and-deposits" title="Video overview of tax liabilities and deposits" />

1. Open **Payroll** → **Liabilities and filings** → **Liabilities**, choose the year (with Multiple Employers on, the employer first), and choose **Show**.
2. Each row is a deposit period of the agency the taxes are paid to: what the employees' and the employer's taxes owe, what you deposited, and what is left with its due date. A tax another agency collects is in that agency's row, such as a province's tax in the CRA's (CA). Withholding follows the **Deposits** schedule of the employer's registration: monthly, semi-weekly, quarterly or yearly, one a state has of its own, or for a Canadian remitter quarterly by the 15th, twice a month or four times a month. US unemployment taxes are by quarter. Backup withholding from contractors' payments is its own row, **Withholding from other payments**: record its deposits with that choice under **Taxes**.

<YouTube video="payroll-liabilities-and-deposits" title="Video of deposit schedules" start={92} end={136} />
3. After you make a deposit, choose **Record a deposit** on its row. The form below the list opens with the period and the amount left filled in: enter the day you paid and the confirmation number, then choose **Record**. The row shows it as paid once the deposits cover it. For a period that isn't in the list, open **Enter another period** and give the jurisdiction, the taxes and the period's first and last days. The deposits are listed under the form: choose **Delete** in a deposit's menu to remove a wrong one.

<YouTube video="payroll-liabilities-and-deposits" title="Video of recording a deposit" start={188} end={252} />

A deposit counted in a filed return can't be deleted; amend the return instead.

The due date follows the agency's rules, and a mark on the row says when one of them changed it:

- **Next working day**: the taxes of a deposit period came to 100,000 or more. From then on, a monthly depositor is a semi-weekly one for the rest of the year and the next.
- **With the return**: the taxes are small enough to be paid with the quarter's return.
- **Carried over**: federal unemployment tax of 500 or less waits for a later quarter, or for the year's return.

A state's paid leave or other agency with its own bill has its own row. A few of them show an amount with no due date: follow their bill.

**Deposit schedules** at the top adds up the taxes an agency looks back to and says which schedule they come to for the year. When your deposits follow another one, check it with the agency, then change **Deposits** on the employer's registration. Pay from before this site ran the payroll isn't counted, and the card says so.

### See what is due

With Calendars on, the deposits left to make and the forms left to file are on your calendar on the day they are due. A deposit leaves it once it is recorded, and a form once it is marked as filed. You also get a notification 5 days before; choose how you get it in your profile under **Payroll taxes due**.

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
4. File the form with the agency. Then, under **Mark as filed**, enter **Filed on** and the **Confirmation number**, and choose **Mark as filed**. A filed form never changes. Each person with a statement in it is told it is ready: the notification's link downloads the PDF, and the statement is listed under **Tax forms** on the **My pay** card in the **Pay** section of their staff profile.

   Here is how a form is marked as filed:

   <YouTube video="payroll-filings" title="Video of marking a filing as filed" start={185} end={218} />

   Here is how the people are told:

   <YouTube video="payroll-year-end" title="Video of filing a form and telling the people" start={250} end={278} />

To correct a filed form, open it and choose **Amend**: a new draft that says *Corrects the filing of* the period, with a link to the filing, is prepared from the statements as they are now. File it and mark it as filed: only then is the first filing marked **Amended**, and the list tags the correction **Amendment**.

Here is how a form is amended:

<YouTube video="payroll-filings" title="Video of amending a filed form" start={218} end={249} />

Only a draft can be deleted. A filed form is kept; amend it to correct it.

A yearly form, such as Form 940, Form 945 or Forms W-2 and W-3, is prepared with the **Quarter** set to **Whole year**: a quarterly form without a quarter, or a yearly form with one, is refused.

Here is how a yearly return is prepared:

<YouTube video="payroll-filings" title="Video of the yearly returns" start={249} end={297} />

For the Social Security Administration's wage report, run **United States Payroll: W-2 wage records as an SSA EFW2 file** from **Tools** → **Recipes**, then publish the pipeline it adds with a delivery step that keeps the file private, such as an SFTP server. Add a registration to the employer with the agency **SSA** and your SSA user id as its account id. Only a user who may see full tax ids gets the social security numbers in the file, and each one read is recorded. Canadian T4 slips have their own file: see [Canadian payroll](./canada-payroll.md).

### File a form through electronic filing

With **Tax E-Filing** turned on, a filing's page has an **Electronic filing** card. It keeps the file you filed, the agency's answer and the confirmation number with the form.

1. Open the draft once its period is over. In the **Electronic filing** card, choose how to file it in **File as**, then choose **File electronically**. The manual channel sends nothing: it writes the file for you.
2. Choose **Download** and file the form on the agency's site, such as with the figures in the file. The file has the boxes of the form and how many people it covers, not their names or tax IDs.
3. When the agency answers, choose whether it **Accepted it** or **Rejected it**, enter **Filed on** and the **Confirmation number**, and choose **Record the answer**. An accepted form is marked as filed. After a rejection, correct the draft and file it again.

The file needs the account ID of the employer's registration with the agency: without it, the page asks you to add it.

### A state's combined return

Some states have one return for sales tax and the income tax you withhold. On the company, under **Tax registrations**, choose the state's sales tax registration in **Withholding return**. Its [tax return](tax-returns.md) then has a line with the wages and the tax withheld in the period. The choice is shown only when the site has a sales tax registration of a state. A payroll whose withholding has a return of its own keeps **Its own return**.

## Find pay that went out without its taxes

When a tax rule was missing or wrong at the time people were paid, **Missing taxes** finds the pay it touches and lets you decide what to do about it.

1. Open **Payroll** → **Liabilities and filings** → **Missing taxes**, choose the **Employer** (with Multiple Employers on), the pay dates **Paid from** and **Paid to**, and choose **Check**. The final pay statements of these dates are worked out again with the income tax rules in effect now. Each pay with a missing or different tax is listed; with nothing listed, the taxes are what the rules come to.
2. Open a pay to see each tax: what it is by the rules now, what is recorded, what is already in open pay runs and what is missing.
3. Check the pay you want to decide about, and choose a **Decision**:
   - **Take the employee's share from their pay in an open pay run**. Choose the **Pay run**, and enter the **Number of pays** to spread it: this run takes the first part, and the rest stays listed for the next runs. Never more than the person's net pay is taken. The employer's share is recorded with it.
   - **Record it in an open pay run, and the employer pays the employee's share**.
   - **Record it in a correction run of its own, and the employer pays the employee's share**. A pay run of type **Correction** is added for you to calculate, approve and process.
   - **Leave it as it is**. Say why in the **Note**.
4. Choose **Save the decision**. Who decided, when and the note are kept on the pay's page under **Decisions**.

A correction counts toward the deposit period and the return of the pay it corrects, so a period you had already paid can show an amount left. When a return of that period was filed, the page names it: amend it here and file the corrected form with the agency. Once the year of the pay is over, an employee's income tax can no longer be taken from later pay; the page says so. When the employer pays a tax the employee owed, that amount can itself be taxable pay. It isn't worked out for you, so ask your tax adviser.

When someone adds or changes an income tax rule for pay that went out already, **Pay runs** and **Liabilities** say that the pay needs a check, with a link that opens **Missing taxes** with the dates filled in. Decide about the pay listed, then choose **Mark as done**.

## Report new hires to the state

Employers in the United States report each new employee to the state, and each one who comes back after 60 days or more.

1. Open **Payroll** → **Liabilities and filings** → **New hires**. It lists the people hired in the last 90 days, the ones still to report first, with the day the state wants each report by. A late one says **Late**. For a state whose day isn't on the site, it says **Ask the state for the date**.
2. Open a person to see what the state's form asks for: their name, address, Social Security number and hire date, and your company's name, address and employer identification number. Something that is missing says where to add it. The Social Security number shows its last digits, and **Show the full number**, to people who may view tax IDs; each view is recorded.
3. Report the hire on the state's site. Then enter **Reported on** and the **Confirmation number**, and choose **Mark as reported**. Nothing is sent from this page. **Not reported yet** takes the mark back.

The hire date comes from the person's staff profile; the page says how many employees have none. The report **New hires**, under **Reports**, has the same list to export.

## Contractors and Form 1099-NEC

Pay contractors with a pay run of type **Contractors** and an amount for each invoice; their profile's worker type is **Contractor**. Nothing is withheld, unless the contractor has no tax id on file or you checked **Withhold on a contractor's payments** on their profile because the IRS told you to: then backup withholding (24%) is taken. At year end, prepare **Forms 1099-NEC and 1096** like the wage statements: each contractor paid at least the form's reporting threshold in the year, or withheld on, has a 1099-NEC with a PDF. The threshold is the yearly value *ReportingThreshold* of the form (see [Yearly values](tax-forms.md#yearly-values)): 600 before 2026 and 2,000 from 2026. A reported contractor with no tax id on file gets the note `{name}: no tax id on file.` on the filing. Backup withholding is reported on **Form 945** for the year, never on Form 941: prepare it like the other returns.

Here is how contractors are paid and reported:

<YouTube video="payroll-year-end" title="Video of contractors and Form 1099-NEC" start={223} end={250} />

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
