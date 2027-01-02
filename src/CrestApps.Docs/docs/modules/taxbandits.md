---
sidebar_label: TaxBandits
title: TaxBandits
description: "File federal payroll forms, the withholding returns of 15 states and the unemployment returns of 7 through TaxBandits: keys, signature PINs, tests, answers and what isn't covered."
user_manual:
  - user-manual/finance/payroll-filings
---

The **TaxBandits** module files the federal payroll returns and the Forms 1099-NEC of [Payroll](payroll.md) with the Internal Revenue Service, its Forms W-2 with the Social Security Administration, the withholding returns of [15 states](#withholding-returns-of-the-states) and the unemployment returns of [7 states](#unemployment-returns-of-the-states), through the site's own [TaxBandits](https://www.taxbandits.com) account. It adds a format and a channel to [Tax E-Filing](taxation.md#e-filing); Payroll and Taxation never name it, and a second provider is another module with its own `IEFileFormat` and `IEFileTransport`.

| Feature ID | Name | Depends on |
| --- | --- | --- |
| `CrestApps.OrchardCore.TaxBandits` | TaxBandits Payroll Filing | Payroll, Tax E-Filing |

## Set it up

1. In the TaxBandits console, under **Settings** → **API credentials**, copy the client ID, the client secret and the user token. The sandbox is a separate, free account with keys of its own.
2. Under **Settings** → **TaxBandits**, enter the keys of the live account, of the sandbox, or both. Each key can be typed, and is then stored protected, or come from an Orchard Core [secret](credentials-and-secrets.md). `ManageTaxBanditsSettings` (security critical) guards the page.
3. **Test the connection** signs in with the saved keys. It files nothing.
4. On each employer's **TaxBandits** card, choose the title of the person who signs, how returns are signed (the employer's online signature PIN or a reporting agent's PIN), and enter the PIN. The employer also needs its employer identification number, a complete address in the United States, a contact name, phone and email, and the name of the person who signs. Forms W-2 and 1099-NEC and the states' returns need no PIN. For Forms W-2, also choose the kind of employer and the kind of payer that Form W-3 reports.

The settings can go in a recipe without the keys themselves, naming the secrets that hold them:

```json
{
  "steps": [
    { "name": "Feature", "enable": [ "OrchardCore.Secrets", "CrestApps.OrchardCore.TaxBandits" ] },
    {
      "name": "Settings",
      "TaxBanditsSettings": {
        "Live": {
          "ClientId": "your-client-id",
          "ClientSecretSecretName": "TaxBandits.Live.ClientSecret",
          "UserTokenSecretName": "TaxBandits.Live.UserToken"
        }
      }
    }
  ]
}
```

## How a return is filed

1. `TaxBanditsEFileFormat` writes the filing's boxes as TaxBandits' JSON (API version 1.7.3, or 2.0.0 for most states' withholding returns and for the unemployment returns). What is missing is listed on the page, and nothing is sent.
2. `TaxBanditsEFileTransport` adds the signature PIN, saves the return (`Create`) and sends it (`Transmit`). The file kept with the submission has no PIN.
3. The **Tax e-filing acknowledgements** background task asks for the answer (`Status`) every 15 minutes. An accepted return marks the filing as filed, with the agency's reference number when TaxBandits gives one, or else TaxBandits' record ID.
4. A rejected return shows the agency's reasons. After the draft is corrected, filing it again replaces the same return at TaxBandits (`Update`) instead of making another.

Forms 1099-NEC and W-2 differ, because nobody signs them and the agency answers for each person:

- `TaxBanditsStatementSender` adds the full tax ids on the way, like the PIN. The file kept with the submission has none, and each read is recorded on the pay profile like any other.
- A tax id has to be typed with its dashes, because the form asks which kind it is. A contractor with none on file is reported without one. An employee needs a social security number.
- Nothing is sent until TaxBandits has taken every form. When it refuses one, the page names the person.
- The answer counts once no form is waiting. When the agency rejects one, the page names the person and why, and filing again sends only the rejected forms. A change to a form the agency already accepted isn't sent: it needs a corrected form, and the page says so. Amend the filing for it.
- A form accepted with errors counts as filed, and the page says that the agency expects a correction.
- One filing has at most 250 forms.

Of Forms W-2:

- TaxBandits makes Form W-3, the totals, from the forms.
- Each state's wages and tax are on the form, with the account ID of the employer's registration with the state. TaxBandits refuses a form that lacks it or has it in another format than the state's.
- The retirement plan box is checked when box 12 has an amount of such a plan: code D, E, F, H, S, AA or BB. A section 457(b) plan (G or EE) doesn't count. The boxes for statutory employees and third-party sick pay are never checked.
- A filing with an amount in box 11 isn't sent, because TaxBandits has two fields for it and its documentation describes them the other way around than it names them. Use the Social Security Administration's own file, which takes both kinds of plan.

When sending gets no clear answer, the submission counts as sent and is asked about later, so a return is never sent twice. Forms sent before aren't sent again until TaxBandits says what became of them. If TaxBandits says an hour or more later that it never sent it, the submission fails and can be filed again.

Test submissions go to the sandbox only, with the sandbox's keys. A test that is accepted leaves the filing a draft, and a test that is never answered doesn't keep the filing from being sent for real.

The last digits of the employer's identification number choose the sandbox's answer, which comes a minute or two after the return is sent: `200` accepts Form 941, `201` Form 940, `202` Form 943, `203` Form 944 and `204` Form 945, and `303` or `306` rejects any of them. For Forms 1099-NEC, `200` accepts, `400` rejects and `414` accepts with errors. For Forms W-2, `200` accepts, and `400` and `404` reject. Use a made-up employer for it. TaxBandits lists every number under [Form status simulation](https://developer.taxbandits.com/docs/Simulation/FormStatusSimulation).

TaxBandits knows an employer by its identification number alone. The site sends no reference of its own (`PayerRef`), because TaxBandits ties one to the first number it came with, and would refuse the employer's returns after that number is corrected.

The return isn't offered to **Download and file by hand** (`IEFileFormat.CanFileByHand` is false): the file is only for TaxBandits.

### A state's yearly reconciliation with its Forms W-2

Alabama, Connecticut, Idaho, Maryland and West Virginia take one yearly reconciliation together with the state's copies of Forms W-2. File it from the page of the state's own filing, such as Alabama Form A-3:

- The copies come from the year's **W-2** filing, which has to be prepared first. They cover the people with wages or tax of that state, and only that state's amounts. The Social Security Administration doesn't get them again.
- The lines of the state's filing become the reconciliation. The state's answer counts, apart from the federal one.
- When the state rejects a copy, filing again sends only the rejected ones, in a new submission. TaxBandits doesn't send a corrected copy again in the same one.
- **Alabama** asks for each month's payment, so the recorded deposits have to add up to line 1. An overpayment from 100 can be refunded or kept as a credit.
- **Idaho** asks how often the employer deposits, which is on its tax registration. **Maryland** asks for the industry code (NAICS) and the exemptions of each employee's Form MW507.
- A form that counts Forms 1099 isn't sent, because only the copies of Forms W-2 go with it.

### A state's copies without a yearly form

Every other state with an income tax, except California and New York, gets its copies apart. The **States' copies of Forms W-2** card on the page of the year's **W-2** filing lists each state with an amount on the forms and where its copies stand, and opens a page for each one:

- A state's copies have their own submissions and answer. Sending them doesn't mark the filing as filed, which only the Social Security Administration's answer does.
- **Massachusetts** also gets each person's paid family and medical leave contribution, **Oregon** the statewide transit tax, and **New Jersey** the unemployment and workforce contributions, the 401(k) deferrals and whether the person has a retirement plan. TaxBandits takes New Jersey's family leave and disability contributions only with the number of a private plan, so they are sent only for an employer that has one.
- **Missouri** gets Form MO W-3, which TaxBandits files from the totals of the copies.
- A local tax says whether it is a city's, a county's or a school district's, and Ohio's school districts have their number.
- Several states still want a yearly form of their own, such as Oregon's Form WR. The page shows what TaxBandits says of it once the copies are accepted.
- Kansas and Maine have a field for public retirement contributions (KPERS and MEPERS). Payroll doesn't know which deductions those are, so they aren't sent: a public employer there files on the state's own site.
- TaxBandits sends California and New York no copies. The card says so.

For developers: `TaxBanditsStateCopiesTargetProvider` gives each state its own kind of document, such as `TaxBanditsStateCopies-NJ`, and `PayrollFiling` shapes of the `DetailAdmin` display type show on a filing's page, so another module can add a card with a display driver.

### A state's copies of Forms 1099-NEC

The year's **1099-NEC** filing has the same card, **States' copies of Forms 1099-NEC**, with a page for each state. Sending a state its copies doesn't mark the filing as filed: only the Internal Revenue Service's answer does.

- Payroll withholds no state tax from contractors, so no amount says which state a payment belongs to. It is the state of the contractor's own work site, and without one the state they lived in on the pay date. The employer's own state isn't used. A filing prepared before this was added has no states: prepare it again.
- The state gets the amount paid for it (box 7), no state tax withheld (box 5), and the account ID of the employer's registration with the state when there is one (box 6). The contractor's PDF has the same boxes.
- TaxBandits sends copies to 40 states and the District of Columbia, California included. In its sandbox, Alaska, Florida, Nevada, New Hampshire, New York, South Dakota, Tennessee, Texas, Washington and Wyoming were answered with "state filing is not required", so those have no page.
- Some states ask for a copy only when state tax was withheld. TaxBandits doesn't say which, so check the state's rules before you send one.
- After the copies, file Idaho Form 967 and Pennsylvania Form REV-1667 yourself: the page says so once they are accepted. The reconciliations of Alabama and West Virginia are only asked for when state tax was withheld.

## Corrections of Form 941

An amended Form 941 goes to TaxBandits as Form 941-X, for quarters of 2024 and later.

- Only the lines that changed are sent: the right amount, the one reported, the difference and the tax on it. They are worked out as on the form that the filing's page shows.
- The **Electronic filing** card asks what the filing doesn't say: when the mistake was found, what was wrong, how tax due is paid, and that Forms W-2 or W-2c were filed or will be.
- When a tax was reported too high, it also asks whether to credit it or claim a refund, and what happened with the employees' share.

For developers: `Form941XLines` in `CrestApps.OrchardCore.Payroll.Core` works out the lines.

## Corrections of Forms W-2

Amended Forms W-2 go to TaxBandits as Forms W-2c, one for each person with a change. TaxBandits makes Form W-3c itself.

- The Social Security Administration gets a changed name and the changed boxes, each with what was filed and what is right. Someone who shouldn't have been reported goes to zero.
- State and local amounts go to each state from a page of its own, like the states' copies. The **States' corrections of Forms W-2** card on the filing's page lists the states with a change.
- TaxBandits sends corrections to Arizona, the District of Columbia, Georgia, Hawaii, Illinois, Minnesota, Mississippi, Montana, North Carolina, North Dakota, Ohio, Oklahoma, Pennsylvania, Rhode Island, South Carolina, Utah, Virginia and Wisconsin. Its API also takes those of other states, but answers that it doesn't file them: use the state's own site.
- TaxBandits' documentation names tax years 2024 and 2025 for corrections. On January 1, 2027, its sandbox took those for 2025 and refused 2026: the page then shows its message, and nothing is sent.

For developers: `FormW2cPerson` in `CrestApps.OrchardCore.Payroll.Core` compares a person's two statements.

## Corrections of Forms 1099-NEC

An amended **1099-NEC** filing goes as Form 1099-NEC corrections, to the Internal Revenue Service from the filing's page and to each state from its own page:

- Only the contractors with a change are sent: another amount, another name, or another tax id. Someone left out of the amended filing is voided.
- TaxBandits knows the filed form by its number, which the channel looks up as it sends the correction. So the filed forms have to be accepted through TaxBandits first, in the same account. Forms filed another way are corrected on the agency's own site.
- A contractor who had no form needs an original one. When the amendment only adds people, or a state only gets people it had none of, the original forms are sent. Together with corrections they can't be, and the page names the person.
- A contractor reported to the wrong state is voided in that state and gets an original copy in the right one.
- On January 1, 2027, the sandbox accepted these corrections for tax year 2026, federal ones and North Carolina's: amounts, names, voids and a second correction of the same form. No rejected correction was seen. TaxBandits' documentation names 2023 to 2025 only.

## Withholding returns of the states

The withholding returns of Alabama, Arizona, Connecticut, the District of Columbia, Georgia, Iowa, Maine, Minnesota, North Carolina, New York, Oklahoma, Pennsylvania, South Carolina, Virginia and Vermont go to the state from the filing's own page.

- The employer needs its withholding account on its tax registration with the state, and for New York its unemployment insurance account and rate too. Arizona takes the federal number.
- The deposit schedule on that registration decides what the return lists: each month, each half month or each pay day. Those amounts come from the pay runs as the form is sent. When they don't add up to the form, the page asks to prepare it again.
- Maine and New York get each employee with the address and the social security number. The file kept with the submission has no number.
- The District of Columbia, Minnesota and New York ask what becomes of an overpayment, and Georgia's quarterly return asks what an adjustment corrects.

TaxBandits refuses some right returns, or asks what the filing doesn't have. The page says so and sends nothing. File these on the state's own site:

| State | What can't be sent |
| --- | --- |
| Alabama | An overpayment, or a credit of an earlier period (line 5) |
| Arizona | An overpayment, or a yearly deposit schedule |
| Connecticut | An overpayment, or a quarter without wages or tax |
| Georgia | An adjustment (line C) of an employer that deposits monthly or semiweekly |
| Iowa | Credits (line 3), or deposits twice a month |
| Maine | Deposits of an employer that doesn't deposit semiweekly |
| New York | An overpayment of withholding tax kept as a credit: its sandbox fails on one and takes a refund. An overpayment of unemployment insurance goes as a refund too |
| North Carolina | An overpayment |
| Pennsylvania | Semiweekly deposits, or deposits twice a month with a half month without tax |
| South Carolina | Penalty and interest (line 5), which TaxBandits asks for apart |
| Vermont | Employees who paid a quarter or more of the Child Care Contribution: TaxBandits takes only less, though the law allows a quarter |

For developers: these returns use version 2.0.0 of the API, whose field names TaxBandits ignores without a word when they are wrong, so each shape was read back from the sandbox. New York's is only documented for version 1.7.3. `TaxBanditsStateReturns` has the address of each, and `TaxBanditsStateDetailReader` reads the pay runs.

## Unemployment returns of the states

The quarterly returns of Alaska, California, Florida, Illinois, Maine, Pennsylvania and Vermont go to the state with the wages of each employee, from the filing's own page. California's combines withholding and disability insurance with them.

- The employer needs its unemployment insurance account on its tax registration with the state, and the rate the state gave it (tax code such as `US-PA-SUI`), also for a quarter without wages.
- Each employee's wages come from the pay runs as the form is sent. When they don't add up to the form, the page asks to prepare it again.
- Each employee needs a social security number. All but California, Pennsylvania and Vermont also get the address. The file kept with the submission has no number.

What a state asks for besides:

| State | What it asks for |
| --- | --- |
| Alaska | The **Occupation code** and **Work area code** of each employee, on the pay profile |
| California | A wage plan code, which comes from the layout of the state's wage file. Run the recipe **United States payroll: the layouts of state wage files** if the page says it is missing |
| Maine | The **Maine payroll processor license**, on the employer's **TaxBandits** card, which shows it once the employer is registered with Maine. TaxBandits takes no return without one, so a company that files only for itself uses ReEmployME |
| Pennsylvania | The credit weeks of each employee. They are counted from the pay runs, with the least wages of a credit week that the form's recipe has for the year |
| Vermont | The **Gender** of each employee, on the pay profile, and the employer's approval of TaxBandits |

**Vermont's approval** is needed once for each employer:

1. File the form. TaxBandits saves it, and asks Vermont's Department of Labor to make TaxBandits the employer's third-party administrator. The page says that the form isn't sent yet.
2. Approve the request on the department's site.
3. Mark **The employer approved TaxBandits on Vermont's site** and file again.

File these on the state's own site:

| State | What can't be sent |
| --- | --- |
| Florida | A quarter without wages |
| Illinois | The lower contribution of an employer with small wages (line 5A): TaxBandits takes only the employer's full rate |
| Maine | The return of a company without a payroll processor license |

For developers: `TaxBanditsStateWageWriter` writes these returns, `StateCreditWeeks` in `CrestApps.OrchardCore.Payroll.Core` counts Pennsylvania's weeks, and `TaxBanditsClient.AuthorizeAsync` asks for Vermont's approval.

## Which forms can be e-filed

These tables list every payroll form this software makes, compared with [TaxBandits' API documentation](https://developer.taxbandits.com/supported-forms) on December 31, 2026. "TaxBandits takes it" is what that documentation says. Only the forms of the first table were sent to its sandbox.

The **Electronic filing** card of a filing says so when no connected service sends its form.

### Filed from this software

| Form | Name | How it was checked |
| --- | --- | --- |
| `US-1099NEC` | Forms 1099-NEC and 1096 (nonemployee compensation) | Filed in the TaxBandits sandbox: accepted, accepted with errors, and rejected and sent again. Form 1096 is only for paper. 40 states and the District of Columbia get their copies apart, which the sandbox accepted for each. It also accepted the corrections, federal and for North Carolina, and a second correction of the same form |
| `US-940` | Form 940 (annual federal unemployment return) | Filed and accepted in the TaxBandits sandbox |
| `US-941` | Form 941 (quarterly federal return) | Filed and accepted in the TaxBandits sandbox. Its correction, Form 941-X, was taken and sent there for quarters of 2025 and 2026 on January 1, 2027. The sandbox had not answered those yet |
| `US-943` | Form 943 (annual federal return for farm workers) | Filed and accepted in the TaxBandits sandbox |
| `US-944` | Form 944 (annual federal return of a small employer) | Filed and accepted in the TaxBandits sandbox |
| `US-945` | Form 945 (annual return of withheld federal income tax) | Taken and sent in the TaxBandits sandbox on January 1, 2027, by month, by day and below $2,500. The sandbox had not answered any return that day, a Form 941 included |
| `US-W2` | Forms W-2 and W-3 (wage and tax statements) | Filed in the TaxBandits sandbox: accepted, and rejected and sent again, with an employee in two states. Five states get their copies with their own form below, and 35 get them apart, which the sandbox accepted for each. The corrections on Form W-2c were taken and sent there for 2025 on January 1, 2027, also to 18 states, and not answered yet. TaxBandits didn't take any for 2026 that day |
| `US-AL-A3` | Alabama Form A-3 | Filed and accepted in the TaxBandits sandbox, with the state's Forms W-2 |
| `US-CT-CTW3` | Connecticut Form CT-W3 | Filed and accepted in the TaxBandits sandbox, with the state's Forms W-2 |
| `US-ID-967` | Idaho Form 967 | Filed and accepted in the TaxBandits sandbox, with the state's Forms W-2 |
| `US-MD-MW508` | Maryland Form MW508 | Filed and accepted in the TaxBandits sandbox, with the state's Forms W-2. A form with tax due or an overpayment isn't sent, because TaxBandits refuses a right one |
| `US-WV-IT103` | West Virginia Form WV/IT-103 | Filed and accepted in the TaxBandits sandbox, with the state's Forms W-2 |
| `US-AL-A1` | Alabama Form A-1 | Taken and sent in the TaxBandits sandbox on January 1, 2027. Not answered yet |
| `US-AZ-A1QRT` | Arizona Form A1-QRT | Taken and sent in the TaxBandits sandbox on January 1, 2027. Not answered yet |
| `US-CT-CT941` | Connecticut Form CT-941 | Taken and sent in the TaxBandits sandbox on January 1, 2027. Not answered yet |
| `US-DC-FR900Q` | District of Columbia Form FR-900Q | Taken and sent in the TaxBandits sandbox on January 1, 2027. Not answered yet |
| `US-GA-G7` | Georgia Form G-7 | Taken and sent in the TaxBandits sandbox on January 1, 2027. Not answered yet |
| `US-IA-44095` | Iowa Form 44-095 | Taken and sent in the TaxBandits sandbox on January 1, 2027. Not answered yet |
| `US-ME-941ME` | Maine Form 941ME | Taken and sent in the TaxBandits sandbox on January 1, 2027. Not answered yet |
| `US-MN-Quarter` | Minnesota withholding tax return | Taken and sent in the TaxBandits sandbox on January 1, 2027. Not answered yet |
| `US-MN-Year` | Minnesota withholding tax return | Taken and sent in the TaxBandits sandbox on January 1, 2027. Not answered yet |
| `US-NC-NC3` | North Carolina Form NC-3 | Taken and sent in the TaxBandits sandbox on January 1, 2027. Not answered yet |
| `US-NY-NYS45` | New York Form NYS-45 | Taken and sent in the TaxBandits sandbox on January 1, 2027, with its unemployment insurance and each employee. Not answered yet |
| `US-OK-Quarter` | Oklahoma withholding tax return | Taken and sent in the TaxBandits sandbox on January 1, 2027. Not answered yet |
| `US-PA-W3` | Pennsylvania Form PA W-3 | Taken and sent in the TaxBandits sandbox on January 1, 2027. Not answered yet |
| `US-SC-WH1605` | South Carolina Form WH-1605 | Taken and sent in the TaxBandits sandbox on January 1, 2027. Not answered yet |
| `US-SC-WH1606` | South Carolina Form WH-1606 | Taken and sent in the TaxBandits sandbox on January 1, 2027. Not answered yet |
| `US-VA-VA5` | Virginia Form VA-5 | Taken and sent in the TaxBandits sandbox on January 1, 2027. Not answered yet |
| `US-VT-WHT436` | Vermont Form WHT-436 | Taken and sent in the TaxBandits sandbox on January 1, 2027. Not answered yet |
| `US-AK-TQ01C` | Alaska Form TQ01C | Taken and sent in the TaxBandits sandbox on January 1, 2027, with each employee. Not answered yet |
| `US-CA-DE9` | California Form DE 9 | Forms DE 9 and DE 9C together. Taken and sent in the TaxBandits sandbox on January 1, 2027, with each employee. Not answered yet |
| `US-FL-RT6` | Florida Form RT-6 | Taken and sent in the TaxBandits sandbox on January 1, 2027, with each employee. Not answered yet |
| `US-IL-UI340` | Illinois Form UI-3/40 | Taken and sent in the TaxBandits sandbox on January 1, 2027, with each employee. Not answered yet |
| `US-ME-UC1` | Maine Form ME UC-1 | Taken and sent in the TaxBandits sandbox on January 1, 2027, with each employee. Not answered yet |
| `US-PA-UC2` | Pennsylvania Form UC-2 | Forms UC-2 and UC-2A together. Taken and sent in the TaxBandits sandbox on January 1, 2027, with each employee. Not answered yet |
| `US-VT-C101` | Vermont Form C-101 | Taken and sent in the TaxBandits sandbox on January 1, 2027, with each employee. Not answered yet. The sandbox first asked for the employer's approval of TaxBandits |

### Not clear from TaxBandits' documentation

Treat these as not e-filed until TaxBandits confirms them.

| Form | Name | What its documentation says |
| --- | --- | --- |
| `US-AZ-A1R` | Arizona Form A1-R | It files the W-2 records, and names no owner for this form |
| `US-IN-WH3` | Indiana Form WH-3 | It files the W-2 records, and names no owner for this form |
| `US-KS-KW3` | Kansas Form KW-3 | It files the W-2 records, and names no owner for this form |
| `US-LA-L3` | Louisiana Form L-3 | It files the W-2 records, and names no owner for this form |
| `US-MT-MW3` | Montana Form MW-3 | It files the W-2 records, and names no owner for this form |
| `US-NE-W3N` | Nebraska Form W-3N | It files the W-2 records, and names no owner for this form |
| `US-NJ-NJW3M` | New Jersey Form NJ-W-3M | It files the W-2 records, and names no owner for this form |
| `US-UT-33H` | Utah Form 33H | Its overview lists the return, but there is no page on how to send it |
| `US-VA-VA6` | Virginia Form VA-6 | It files the W-2 records, and asks for this form only when a balance is due |

### Can't be e-filed through TaxBandits

File these on the agency's own site. The filing in Payroll has the amount of each line, and a link to the agency.

| Form | Name | Why |
| --- | --- | --- |
| `CA-RL1` | RL-1 slips and RL-1 Summary (Revenu Québec) | Not a form of the United States. File it with Revenu Québec |
| `CA-T4` | T4 slips and T4 Summary (remuneration paid) | Not a form of the United States. Upload the T4 file to the Canada Revenue Agency |
| `US-AR-ARK209B` | Arkansas Form DWS-ARK-209B | Not in TaxBandits' documentation |
| `US-CO-DR1093` | Colorado Form DR 1093 | It files the W-2 records and leaves this form to the employer |
| `US-CO-DR1094` | Colorado Form DR 1094 | Not in TaxBandits' documentation |
| `US-CT-PaidLeave` | Connecticut Paid Leave return | Not in TaxBandits' documentation |
| `US-DC-FR900A` | District of Columbia Form FR-900A | Not in TaxBandits' documentation |
| `US-DC-UC30` | District of Columbia Form DOES-UC30 | Not in TaxBandits' documentation |
| `US-HI-HW14` | Hawaii Form HW-14 | Not in TaxBandits' documentation |
| `US-HI-HW30` | Hawaii Form HW-30 | Not in TaxBandits' documentation |
| `US-IL-IL941` | Illinois Form IL-941 | Not in TaxBandits' documentation |
| `US-KY-K3` | Kentucky Form K-3 | Not in TaxBandits' documentation |
| `US-LA-L1` | Louisiana Form L-1 | Not in TaxBandits' documentation |
| `US-MO-MO941` | Missouri Form MO-941 | Not in TaxBandits' documentation |
| `US-MO-MODES4` | Missouri Form MODES-4 | Not in TaxBandits' documentation |
| `US-MS-89140` | Mississippi Form 89-140 | It says the state needs no form when the W-2 records are filed electronically |
| `US-MT-UI5` | Montana Form UI-5 | Not in TaxBandits' documentation |
| `US-ND-306` | North Dakota Form 306 | Not in TaxBandits' documentation |
| `US-NE-941N` | Nebraska Form 941N | Not in TaxBandits' documentation |
| `US-NE-UI11T` | Nebraska Form UI-11T | Not in TaxBandits' documentation |
| `US-NM-TRD41431` | New Mexico Form TRD-41431 | Not in TaxBandits' documentation |
| `US-OH-IT501` | Ohio Form IT 501 | Not in TaxBandits' documentation |
| `US-OH-IT941` | Ohio Form IT 941 | Not in TaxBandits' documentation |
| `US-OR-OQ` | Oregon Form OQ | Not in TaxBandits' documentation |
| `US-PA-REV1667` | Pennsylvania Form REV-1667 | It files the W-2 records and leaves this form to the employer |
| `US-RI-941` | Rhode Island Form RI-941 | Not in TaxBandits' documentation |
| `US-RI-W3` | Rhode Island Form RI W-3 | It files the W-2 records and leaves this form to the employer |
| `US-SD-21` | South Dakota Form 21 | Not in TaxBandits' documentation |
| `US-VA-VA16` | Virginia Form VA-16 | Not in TaxBandits' documentation |
| `US-VT-WHT434` | Vermont Form WHT-434 | It files the W-2 records and leaves this form to the employer |
| `US-WV-IT101Q` | West Virginia Form WV/IT-101Q | Not in TaxBandits' documentation |

## What isn't covered

- Amended returns other than Forms 941, W-2 and 1099-NEC.
- On Form 1099-NEC: a correction of forms that were filed without TaxBandits, and original forms together with corrections.
- On Form W-2c: a changed social security number, because a filing keeps only its last digits. Box 11, the occupations in box 14b, more than four changed codes in box 12, and the state's own fields, such as New Jersey's insurance amounts, can't be corrected either. Someone who wasn't on the filed form needs an original Form W-2, and the page then sends none of the corrections.
- On Form 941-X: a correction of the employer's share alone (lines 4b and 5c), reclassified workers, an amended Schedule B, changed tax adjustments (line 15) below zero, and a form that lowers one tax but has tax due in total. TaxBandits refuses the last two.
- A person with an address outside the United States, and the states' copies of Forms W-2 that TaxBandits doesn't send, such as California's. Send such a state its Forms W-2 with [the state's file](../user-manual/finance/payroll-filings.md#send-forms-w-2-to-a-state).
- A final return, a business that was sold, and a seasonal employer.
- Payment by debit from a bank account, and an overpayment refunded by direct deposit. Filing a return doesn't pay it.
- An employer with an address outside the United States.
- Signing with Form 8453-EMP.
- TaxBandits' webhooks. The site asks for answers instead.

TaxBandits' API documentation lists tax years 2024 to 2026 for these forms. A return of another year is sent as it is, and TaxBandits answers whether it takes it.
