# 01. Payroll tax for every state, proven against the official tables

Status (2026-12-30): built, except what the lines "Not built", "Not started" and "Open" under each item in section 6 name. Most of what is open waits for an official document that couldn't be opened from the build environment, or for an account at an agency. The taxes that ship for each state and year are in the manual under [Payroll tax coverage](../../../src/CrestApps.Docs/docs/user-manual/finance/payroll-tax-coverage.md). Sections 1 to 5 describe the plan as it was written on 2026-12-28. Progress is tracked in [#1733](https://github.com/CrestApps/CrestApps.OrchardCore/issues/1733).

This project makes the Payroll and Taxation modules calculate the taxes on wages for the 50 states, the District of Columbia and the main territories, keep them current every year, and prepare the returns and files that go with them. It also keeps federal and Canadian payroll correct when the year changes. It is for a business that runs its own payroll on this platform. The maintainer decided: build payroll tax for all 50 states, prove every number against the official tables, and improve or add what the existing Payroll and Taxation modules miss.

**Do first:** the federal and Canadian rules the modules ship end on 2026-12-31. A pay date of 2027-01-01 calculates with no tax and no warning (section 2.2). Phase 0 fixes that in small pull requests: the federal 2027 rules (01-P0-2, built in #1731), then the block. It starts now and does not wait for anything else in this plan.

## Contents

1. [Outcome and limits](#1-outcome-and-limits)
2. [What exists today](#2-what-exists-today)
3. [Gaps](#3-gaps)
4. [Definition of complete](#4-definition-of-complete)
5. [Design and where the code goes](#5-design-and-where-the-code-goes)
6. [Work](#6-work)
7. [Tests](#7-tests)
8. [Risks and the hardest part](#8-risks-and-the-hardest-part)
9. [What needs a person](#9-what-needs-a-person)
10. [Dependencies and shared work](#10-dependencies-and-shared-work)
11. [Open questions](#11-open-questions)
12. [Assumptions and what was not verified](#12-assumptions-and-what-was-not-verified)

## 1. Outcome and limits

### 1.1 What it is

- Withholding, employer taxes and contributions for federal, 50 states, DC, Puerto Rico and the US Virgin Islands (plus Guam, American Samoa and the Northern Mariana Islands for income tax withheld for the territory), as dated data with a source for every figure.
- Local income taxes, reciprocity between states, work in several states, and the credit a home state gives.
- State unemployment at the employer's own rate, state disability and paid leave, and the FUTA credit reduction.
- Year-end and quarterly returns and files: W-2, W-2c, state W-2 records, 940, 941 with Schedule B, 943, 944, state withholding returns, unemployment wage files, 1099-NEC, T4, RL-1, ROE.
- A gate: a pay run is not submitted or processed while a supported tax has no rule for the pay date, unless the employer recorded that it is handled elsewhere.
- A yearly routine that finds agency changes, turns them into reviewable pull requests, and proves them.

### 1.2 What it is not

| Not included | Why |
| --- | --- |
| Paying taxes to an agency, or holding a client's money | Decided in [`payroll-plan.md`](../payroll/payroll-plan.md) section 10 (first point) and decision 4: the business funds and files. The software shows what is due, when, and records the confirmation number. |
| Filing on behalf of other businesses (reporting agent) | Needs Form 8655 authorizations and agent status (IRS Publication 1474). Not a software feature. |
| Garnishment limits set by each state | Another body of law, and `GarnishmentOrder` already takes the limit, protected amount and exempt amount from the order. This plan only tests that disposable earnings stay right once state taxes exist (01-P2-8). Plan it separately. |
| New-hire reports sent to a state | A list with due dates is in (01-P6-12), because the data is already here. Sending it to each state's site is out until someone needs it. |
| Sales tax, including the running total of sales against an economic nexus threshold | `MerchantTaxRegistration.ThresholdAccumulatedAmount` is compared but nothing in the repository adds to it. That is sales tax, with a different source (orders) and a different owner. It needs its own small item in Taxation with Commerce, not this plan. |
| Workers' compensation premiums, except taxes per hour that payroll must withhold (Oregon, Washington) | Premiums are insurance by job class. |
| Household employers, railroad employers, clergy, and nonresident treaty rates | Rare here. Form 943 (farm) is in because it shares the 941 work. |
| A paid tax engine | It still fits behind `IIncomeTaxProvider`. This plan changes nothing that would close that door. |

### 1.3 A decision this reopens

[`payroll-plan.md`](../payroll/payroll-plan.md) decision 3 said: ship federal tables, and leave states to a commercial engine or hand-entered rules, because maintaining every state is "a standing yearly duty". The maintainer has now chosen to maintain them. The yearly duty has not gone away; phase 8 is where it lives. Decision 4 (the business funds and files) stands. 01-P1-1 updates the old plan's decision table.

### 1.4 Legal position, stated plainly

- The employer is responsible for the right tax, deposit and return, whatever software calculated it. The software is offered under the MIT licence, without warranty. No screen, document or release note may say "guaranteed", "compliant" or "certified" for this module.
- "Proven" in this plan means: the result equals the agency's own published table cell, worked example or calculator, for the cases tested. It does not mean the agency approved the software.
- Electronic filing needs enrolment, and for some channels software testing, by a named business (section 9). Until that is done the software produces files and figures for a person to file.
- Testing a file format (AccuWage, the IRS assurance tests, Revenu Québec's cases) shows that the file is accepted. It says nothing about whether the tax in it is right. This plan found no agency that certifies a payroll's withholding calculation.
- The gate only knows the taxes the software knows. A tax nobody added, or an employer registered in the wrong place, gives no blocker. The coverage page says so.
- Each jurisdiction shows its evidence level (section 5.6), and "not supported" is a valid, visible state.

## 2. What exists today

How this was checked: every file below was opened at 159a3d2b. The two US recipe checks marked "recomputed" were run by a script that repeats the method's arithmetic outside the solution; the .NET solution was not built or run.

### 2.1 Pieces

| Area | What it does | Files |
| --- | --- | --- |
| Rule record | `IncomeTaxRule`: jurisdiction, category, payer, method, rate, table, wage base, threshold, yearly exemption and maximum, share of another tax, residency, exclusive group, elections from another jurisdiction, supplemental rates, tables and parameters by key, effective dates, a "verified" mark | [`IncomeTaxRule.cs`](../../../src/Abstractions/CrestApps.OrchardCore.Taxation.Abstractions/Models/IncomeTaxRule.cs) |
| Built-in provider | `IncomeTaxRulesProvider` picks the rules for a payment and works them out in three passes: contributions, methods that read them, shares | [`IncomeTaxRulesProvider.cs`](../../../src/Core/CrestApps.OrchardCore.Taxation.Core/Services/IncomeTaxRulesProvider.cs) |
| Provider seam | `IIncomeTaxProvider`, `IncomeTaxRequest`, `IncomeTaxResult` (lines and warnings) | [`IIncomeTaxProvider.cs`](../../../src/Abstractions/CrestApps.OrchardCore.Taxation.Abstractions/Services/IIncomeTaxProvider.cs) |
| Federal | Form W-4 fields and the Publication 15-T Worksheet 1A method | [`UnitedStatesFormW4.cs`](../../../src/Core/CrestApps.OrchardCore.Taxation.Core/UnitedStates/UnitedStatesFormW4.cs) |
| States | One annualized method for every state that fits it, and one certificate form (`US-*`). **No state rule ships.** | [`UnitedStatesStateCertificate.cs`](../../../src/Core/CrestApps.OrchardCore.Taxation.Core/UnitedStates/UnitedStatesStateCertificate.cs) |
| Federal 2026 figures | 6 tables and 8 rules, all ending 2026-12-31. Recomputed: the tables and parameters give all 4,794 cells of the 2026 Publication 15-T wage bracket tables for Forms W-4 from 2020 or later | [`income-tax-united-states-2026.recipe.json`](../../../src/Modules/CrestApps.OrchardCore.Taxation/Recipes/income-tax-united-states-2026.recipe.json) |
| Canada | TD1 and TP-1015.3 claims, T4127 and TP-1015.F methods, CPP, CPP2, EI, QPP, QPP2, QPIP, Quebec health services fund, all provinces; 17 tables and 32 rules, all ending 2026-06-30 or 2026-12-31 | [`CanadaWithholdingMethods.cs`](../../../src/Core/CrestApps.OrchardCore.Taxation.Core/Canada/CanadaWithholdingMethods.cs), [`income-tax-canada-2026.recipe.json`](../../../src/Modules/CrestApps.OrchardCore.Taxation/Recipes/income-tax-canada-2026.recipe.json) |
| Employer's own values | Dated rates by tax code (`Employer.TaxValues`), read by a rule with `PayerValue`. Built; see [`payer-assigned-tax-values-plan.md`](../payroll/payer-assigned-tax-values-plan.md) section 8. A value per hour is out of its scope | [`EmployerTaxValues.cs`](../../../src/Core/CrestApps.OrchardCore.Payroll.Core/Services/EmployerTaxValues.cs) |
| Pay calculation | `TaxesPayCalculationStep` maps a statement to the request and the result to lines | [`PayCalculationSteps.cs`](../../../src/Core/CrestApps.OrchardCore.Payroll.Core/Calculation/PayCalculationSteps.cs) |
| Pay runs | Calculate, submit, process, void. An issue with `IsBlocker` stops submission. A person's blockers come only from the pay profile, never from the tax result | [`PayRunServices.cs`](../../../src/Core/CrestApps.OrchardCore.Payroll.Core/Services/PayRunServices.cs), [`PayRunProcessing.cs`](../../../src/Core/CrestApps.OrchardCore.Payroll.Core/Services/PayRunProcessing.cs), [`PayProfileServices.cs`](../../../src/Core/CrestApps.OrchardCore.Payroll.Core/Services/PayProfileServices.cs) |
| Home and work places | Country, region and city codes from the home address, plus the code of every `TaxJurisdiction` record that matches the address (a county, for example); the work site team's list, else the employer's | [`PayrollHomeJurisdictions.cs`](../../../src/Core/CrestApps.OrchardCore.Payroll.Core/Services/PayrollHomeJurisdictions.cs), [`PayrollWorkSites.cs`](../../../src/Core/CrestApps.OrchardCore.Payroll.Core/Services/PayrollWorkSites.cs) |
| Forms | Forms are records with formulas (941, 940, 945, W-2/W-3, 1099-NEC, T4, RL-1); EFW2 with records RA, RE, RW, RT, RF; T4 XML | [`payroll-united-states-tax-forms.recipe.json`](../../../src/Modules/CrestApps.OrchardCore.Payroll/Recipes/payroll-united-states-tax-forms.recipe.json), [`UnitedStatesFilings.cs`](../../../src/Core/CrestApps.OrchardCore.Payroll.Core/UnitedStates/UnitedStatesFilings.cs), [`CanadaFilings.cs`](../../../src/Core/CrestApps.OrchardCore.Payroll.Core/Canada/CanadaFilings.cs) |
| Liabilities | Periods and due dates from a deposit schedule, deposits recorded by hand | [`PayrollFilings.cs`](../../../src/Core/CrestApps.OrchardCore.Payroll.Core/Services/PayrollFilings.cs) |
| E-filing | Submission life cycle for any document: formats, channels, test submissions, acknowledgements. Only tax returns are registered as a document; payroll filings are not | [`IEFilingService.cs`](../../../src/Abstractions/CrestApps.OrchardCore.Taxation.Abstractions/Services/IEFilingService.cs), [`EFiling.cs`](../../../src/Core/CrestApps.OrchardCore.Taxation.Core/Services/EFiling.cs) |
| Tests | Hand-worked cases: federal, Michigan with Detroit, Massachusetts, Virginia (2025 figures written inside the test), Canada, 14 gross-to-net files | [`UnitedStatesStateWithholdingTests.cs`](../../../tests/CrestApps.OrchardCore.Tests/Taxation/UnitedStatesStateWithholdingTests.cs), [`CanadaIncomeTaxTests.cs`](../../../tests/CrestApps.OrchardCore.Tests/Taxation/CanadaIncomeTaxTests.cs), [`PayEngineGoldenTests.cs`](../../../tests/CrestApps.OrchardCore.Tests/Payroll/PayEngineGoldenTests.cs) |

### 2.2 What happens on a pay date of 2027-01-01, field by field

The cause: `IncomeTaxRulesProvider.CalculateAsync` keeps only rules where `rule.AppliesOn(request.PayDate)`, and `AppliesOn` is false once `EffectiveTo` has passed. A rule dropped there leaves no trace. The user manual tells people to run a new recipe each year ([`income-tax.md`](../../../src/CrestApps.Docs/docs/user-manual/finance/income-tax.md), "Each new year comes as a new recipe"), but nothing in the software checks that they did, and a site that has not run the 2027 recipe (01-P0-2) gets no message.

Example: an employee paid 2,000.00 every two weeks, single, no other W-4 entries, employer registered in `US`. The 2027 column uses the 2027 IRS figures in 01-P0-2.

| Field | Pay date 2026-12-31 | Pay date 2027-01-01 today | Correct for 2027 |
| --- | --- | --- | --- |
| Rules used | 7 for an employee | none | 7 |
| Federal income tax (`US-FIT`) | 156.15 | no line | 153.54 |
| Social Security, employee and employer | 124.00 each | no lines | 124.00 each |
| Medicare, employee and employer | 29.00 each | no lines | 29.00 each |
| FUTA (`US-FUTA`), if under the wage base | 12.00 | no line | 12.00 |
| `PayStatement.Net` and `Payments` | 1,690.85 | **2,000.00** | 1,693.46 |
| `IncomeTaxResult.Warnings`, `PayStatement.Warnings` | none | **none** | none |
| `PayRun.Issues` | none | **none** | none |
| `PayRun.Totals.EmployeeTaxes` / `EmployerTaxes` | 309.15 / 165.00 | 0 / 0 | 306.54 / 165.00 |
| `PayRun.Status` | Calculated | Calculated; submit, approve and process all go through | same |

Checked by running, on 2026-12-28, with two temporary tests against a Release build of `main` at 159a3d2b: the shipped federal recipe, imported as in `UnitedStatesPayrollTests`, gave exactly the six amounts of the second column for 2026-12-31, and no line and no warning for 2027-01-01. A pay run built as in `PayRunTests`, whose one tax rule ends on 2026-12-31, reached Approved for both days: with the tax line on 2026-12-31, and on 2027-01-01 with net pay equal to gross pay, no warning and no issue. Paying such a run and the Canadian recipe were read in code, not run.

What follows from the missing lines:

- **Missing certificates stop being reported.** The profile check asks the provider which certificates are read **today** (not on the pay date). From January 1 the answer is an empty list, so the "Enter the tax election" blocker disappears too.
- **Garnishments grow.** Disposable earnings are gross less employee taxes, so a percentage order takes a percentage of gross.
- **A take-home bonus is not grossed up.** The target is reached at once with gross equal to net.
- **Contractors.** The backup withholding rule (`US-BWH`) ends too, so a contractor with no tax id on file is paid in full.
- **Liabilities and forms.** No liability rows appear for the period. Form 941 shows wages on line 2 and zero on lines 3, 5a, 5c and 5d, because those read tax lines. W-2 boxes 2 to 6 miss the pay.
- **Nothing changes for an employer with no registration.** No tax is calculated for it on either date, by design, and nothing on the run says so.
- **It does not catch up by itself.** After the 2027 rules are added, later pays are taxed on their own wages only. The missed tax has to be found and corrected (01-P0-9).
- **A partly configured site hides it.** A rule somebody entered by hand with no last day, such as a state unemployment rate, still gives a line, so the statement does not look empty.

Canada behaves the same way. No CPP, EI, QPP, QPIP, federal, provincial or health services fund line is made. The warning about an unknown place of work is also skipped, because it is added only for a rule in effect. The province of employment blocker still works, since it does not read rules. T4 slips need tax lines to know the province, so an employee paid only this way gets no province on the slip.

Two related facts:

- A rule in effect whose tax table is out of date does give a warning, but a warning does not block. The same is true for "no tax provider is set up", "the payer has no rate" and "no place of work is known". In all four the tax is not calculated.
- Form values work the opposite way: `VALUE()` uses the latest year at or before the filing year ([`TaxFormFormulas.cs`](../../../src/Core/CrestApps.OrchardCore.Taxation.Core/TaxForms/TaxFormFormulas.cs)). A 2027 T4 would silently use the 2026 maximums.

## 3. Gaps

**Year change and safety**

- **G1.** Rules that ended leave no trace, and no pay run blocker exists for a tax that could not be calculated (section 2.2).
- **G2.** No 2027 federal rules. The IRS published the figures (01-P0-2).
- **G3.** No 2027 Canadian rules, and several rates change (01-P0-3). The July 2026 rules hold amounts prorated for half a year: British Columbia's reduction is 575 then 805 in the recipe, an average of 690, and Newfoundland and Labrador's basic amount is 11,188 then 15,000, an average of 13,094. Search results of the CRA's 123rd edition give 690 and 13,094 as the full-year amounts. Copying the July rules forward would be wrong.
- **G4.** Nothing expires a Form W-4 that claims exemption. The 2027 Publication 15 says the employee must give a new form by February 15 (section 9), and its calendar says old exempt forms have expired on February 16.
- **G5.** Form values carry forward silently (T4 maximums; the 1099-NEC threshold, 2,100 for 2027 payments).
- **G27.** An employer with no tax registration gets no tax and no note about it.
- **G28.** The nonresident alien amount is added only for a Form W-4 from 2020 or later. Publication 15-T has a second amount (table 1, page 6) for an employee first paid before 2020 whose form is older. The 2026 rules and the 2027 rules of 01-P0-2 both miss it.
- **G30.** Backup withholding takes 24% from a contractor's first payment. For nonemployee pay it starts only when the year's payments to that person reach a threshold (2,000 in 2026, 2,100 in 2027: Publication 15 (2027), "What's New"; Publication 1099 (2026), "What's New"). `WageThreshold` cannot say this: it taxes only the part over the amount.

**2026 year end**

- **G6.** The W-2 form has no box 12 codes TA, TP and TT, and no box 14b. The 2026 instructions require TP (cash tips reported), TT (qualified overtime) and TA (Trump account contributions), and up to two three-digit occupation codes in box 14b. Form boxes hold decimals only, so an occupation code has nowhere to go. A shipped form is added once and never updated on a site that has it.
- **G7.** The EFW2 file refuses any person with box 12 codes other than D to H, or with boxes 8 or 11, so the new codes and code W, DD, AA and others cannot be filed from it.
- **G29.** The 1099-NEC form has boxes 1 and 4 only. The December 2026 revision, used for 2026 payments, adds 1b (cash tips), 1c (tipped occupation codes) and 1d (qualified overtime).
- **G8.** Form 940 has no lines 9 to 11 and no Schedule A. California is the only credit reduction state for 2026, at 0.015 (2026 Schedule A, page 2). The federal liability list does not show the extra tax either.

**States**

- **G9.** No state, local, unemployment, disability or leave rule ships. The sample recipe has one Texas unemployment rule.
- **G31.** A person with no home address and no place of work matches every state rule of every state the employer is registered in (`IncomeTaxRulesProvider.Selection.cs`, the `place.Count == 0` test). Nothing blocks or warns. It matters as soon as more than one state has rules.
- **G10.** The state method takes one bracket table and flat deductions. It has no filing status, no credits, no phase-outs, no rounding rule, no federal tax deduction, and no way to use the federal W-4's status. Section 5.3 maps this state by state.
- **G11.** One certificate form serves all states, with six fields. California, New York, Connecticut, New Jersey, Arizona and others ask different questions.
- **G12.** A rule matches the home **or** the work region, and each matching rule takes tax on all the wages. A person who lives in one state and works in another, with the employer registered in both, has both states' tax withheld in full. There is no credit, no reciprocity certificate and no split of wages by place.
- **G13.** `WorkJurisdictions` is a flat list per person. Time and pay input rows carry a site (`PayInputAllocation.SiteTeamId`), but the taxes step does not use it.
- **G14.** Unemployment rules also match home or work, so a person living in one state and working in another could be charged in both. The state of coverage is a legal test, not an address.
- **G15.** Tax treatment of a pay code is per category, not per jurisdiction. Some states tax pre-tax deductions that the federal law exempts.
- **G16.** A tax line of zero is dropped. State wages of a person who earned them with no tax withheld never reach W-2 box 16, and wages at a 0% unemployment rate never reach a wage report or count toward the wage base.
- **G17.** Hours are not in the tax request, so taxes per hour cannot be calculated.
- **G18.** Rates on supplemental pay: one flat rate per rule. Some states set two (California: bonuses and stock options against other supplemental pay).
- **G19.** Local codes are the city's name in capitals. A county resolves only when someone entered its `TaxJurisdiction` record; none ships. School districts and Pennsylvania's political subdivision codes have no field, and a residence on January 1 (Indiana counties) is not kept.

**Returns and files**

- **G20.** No W-2c, no state (RS) records, no state withholding returns, no unemployment wage files, no Forms 943, 944, 941-X or 941 Schedule B.
- **G21.** Due dates ignore weekends for most schedules and holidays for all, and the 100,000 next-day rule, the 500 FUTA rule and the split of a deposit period at a quarter's end are missing.
- **G22.** Every non-unemployment tax of a jurisdiction is one liability group. A state's paid leave agency and its revenue agency are different payees with different calendars.
- **G23.** Payroll filings are not a document kind for e-filing. No provider gives withholding figures to a state's combined sales and withholding return (`ITaxReturnDataProvider` has no implementation in the repository).
- **G24.** Canada: no ROE, no remittance voucher (PD7A), no RL-1 file, no commission method, no proration of CPP for part of a year, no transfer between Quebec and another province; Quebec labour standards, training levy and other provinces' employer health taxes are not calculated.

**Proof and upkeep**

- **G25.** Test figures are hand-worked samples. No test reads a published table. Several Canadian figures were never confirmed against an official source (listed in [`payroll-plan.md`](../payroll/payroll-plan.md), "For Mike", item 10).
- **G26.** No register of source documents and no process that notices a change.

## 4. Definition of complete

| # | Criterion | How it is checked |
| --- | --- | --- |
| A1 | A run with a supported tax that applies to a person and has no rule in effect cannot be submitted or processed, except under a recorded exception. | Test: for each shipped tax code, remove or end its rule, calculate, and expect a blocker naming the tax. One generated case per tax code, US and Canada. |
| A2 | Pay dates in 2027 calculate with 2027 figures for federal, Canada and every supported jurisdiction. | The same tests on 2026-12-31, 2027-01-01 and 2027-12-31. |
| A3 | Federal: every cell of Publication 15-T sections 2 and 3 for the year is reproduced. | Cell test (section 5.6). Zero unexplained differences. |
| A4 | Each supported jurisdiction reproduces 100% of the cells of its published wage bracket tables, or, when it publishes only a formula, 100% of the agency's worked examples plus a second, separately written calculation on at least 500 generated cases. | Cell and vector tests in the main test run. |
| A5 | Held-back checks: at least 40 cases per jurisdiction from the agency's calculator, worked examples or withheld table pages, written by someone who did not build the rule, match to the agency's own rounding. | Sealed runner (S4). It reports a score, never the cases. |
| A6 | All 51 state-level jurisdictions reach "ready" (section 5.6), or are listed as "not supported" with the reason. Same for each territory and each local tax family. | The status page and its generated table in the docs. |
| A7 | A person who lives and works in different states gets the right results for the two-state cases of section 7.2, with and without a certificate on file. | Scenario tests. |
| A8 | Year totals equal the sum of statements for every form box, state record and wage file, on the reference company (S3) with staff in at least 12 states. | Reconciliation test: 941 for four quarters against W-3; state W-2 totals against state returns; wage files against unemployment returns. |
| A9 | The EFW2 file passes SSA AccuWage Online with zero errors; each state wage file passes the state's test upload where one exists. | A person with an account runs it and records the result (section 9). |
| A10 | Every shipped rule has a source id, page, a last day no later than its publication's year, and an evidence level. | Architecture test over all recipes. |
| A11 | A change published by an agency becomes a pull request with a figure-by-figure difference and passing tests. | Rehearsed with the 2027 to 2028 change and one mid-year change (01-P8-2). |
| A12 | No page or document claims that a return was filed unless a confirmation was recorded. | Review checklist plus a text test over the filing pages. |

## 5. Design and where the code goes

### 5.1 Owners

| Concept | Owner | Ladder step |
| --- | --- | --- |
| Rules, methods, certificates, rounding, reciprocity, places in the request, problems in the result | Taxation Income Tax (`Taxation.Abstractions`, `Taxation.Core`) | 3: add the missing extension points |
| State and local figures | Taxation module recipes, one file per jurisdiction and year | 2: extend by data |
| Blockers on a run, wages by place, employer exceptions, unemployment state | Payroll | 3 |
| Forms, liabilities, filings, wage files | Payroll (forms as `TaxForm` records) | 2 and 3 |
| Submission life cycle | Taxation E-filing; Payroll registers its document kind | 1: use |
| Jurisdiction from an address | Taxation `ITaxJurisdictionResolver` over `TaxJurisdiction` | 1, plus data |
| Source register and extraction | Test projects and [`utilities`](../../../utilities) | 5: private to the build |

No new module. The states stay in the existing United States Income Tax feature, so a site turns on one feature and then adds the states it needs.

### 5.2 The gate

New in Taxation.Abstractions:

- `IncomeTaxProblem(string Code, string TaxCode, string Jurisdiction, string Message)` and `IncomeTaxResult.Problems`. A problem means "a tax that may be owed was not calculated". A warning stays information.
- Codes: `RuleEnded`, `TableNotInEffect`, `NoPayerValue`, `NoPlaceOfWork`, `NoRuleForJurisdiction`, `NoProvider`.
- `IncomeTaxRule.EndsForGood` (bool): the tax was repealed or replaced, so its end is not a problem.

How the provider finds an ended rule: apply every existing filter except the date, then group what is left by tax code. A code with a version in effect on the pay date is fine. Otherwise:

| Versions of the tax code | Result |
| --- | --- |
| The latest one before the pay date has ended (another may start later: a gap between versions) | `RuleEnded`, a problem |
| That version has `EndsForGood`, or every version is turned off | Nothing |
| All versions start after the pay date | A warning only. A tax that is new next year must not block this year's pay |

This runs before the exclusive group picks a winner, so a lower-priority city rule cannot hide an ended one. A tax somebody replaced with a different tax code in the past also reads as ended. The person turns the old rule off or marks it `EndsForGood`; the message says so, and so do the upgrade notes.

In Payroll: `PayCalculationContext.Blockers`, cleared by `Reset` like `Warnings`. `DefaultPayRunService.CalculateAsync` writes them as issues with `IsBlocker`, which already stops `SubmitAsync` and gives the workflow's `Blocked` outcome. `ProcessAsync` asks again before anything changes, so a run approved before the update is refused too. It uses `IIncomeTaxProvider.GetProblemsAsync(request)`, a default interface method that returns nothing (the interface already has one), which needs no amounts, so Process does not work out the pay again. The preview page shows them.

**What the gate does to sites that rightly have no rule** (each one is a test):

| Site | First pull request (01-P0-1) | Second (01-P0-11) |
| --- | --- | --- |
| Employer with no registration | No change | A warning on the run: no registration, so no tax was calculated |
| Contractors with a tax id on file | No change; the step returns before the provider is asked | No change |
| Pay history import (type Historical), reversals | No change; they are not calculated | No change |
| Registered in a country with no pack, taxes entered as deductions | No change | A warning, never a blocker |
| Registered in a state with no rule at all | No change | A warning until that state ships, then a blocker |
| Registered in US or CA, the pack's rules never added, taxes worked out elsewhere | No change | **Blocked** until the recipe runs or an exception is recorded. In the upgrade notes |
| Another tax provider is used | No change unless it reports problems | The same |
| Rules with no last day, entered by hand | No change | No change |

A country pack says which taxes it ships rules for, by jurisdiction and tax code (the recipe `payroll-tax-expected-us.recipe.json`; `AddIncomeTaxCoverage` before 01-P9-3). That list is what makes "no rule at all" a problem, and each item adds its taxes to it. A list of jurisdictions alone is not enough: a hand-entered unemployment rule would hide a missing income tax, and a state's income tax ships before its unemployment and leave.

In the second pull request an employer can mark a jurisdiction as **calculated elsewhere** (`Employer.TaxExceptions`: jurisdiction, optional tax code, reason, last day, who, when). The run then shows a warning every time instead of a blocker. It needs the permission that edits the employer. Rejected: a site setting that turns the gate off.

**What a person with a pay date of 2027-01-01 does:**

1. Before the update: the 2027 federal recipe can be imported as JSON under **Tools** > **Deployments**, or its figures typed as new rules, because it uses only fields that exist today. Without that, taxes are missing (section 2.2).
2. After the update, with only the 2026 rules: Calculate shows one blocker per tax, naming it, its last day and the page to fix it. Nothing can be submitted.
3. **Tools** > **Recipes** > the 2027 rules. The 2026 rules stay as they are.
4. Check the values the agency gives this employer for 2027 (the unemployment rate) on the company page, then calculate again and submit.
5. If the official figures are not in the product yet (Canada may be late, section 9): enter them from the agency's publication, or move the old rules' last day forward and correct the pay afterwards (01-P0-9). That is the employer's decision, and the rule records it.
6. If a pay already went out without taxes: 01-P0-9.

### 5.3 What the rule engine can express, and what the states need

The engine today can express: a percent, a fixed amount, a bracket table, a wage base, a threshold, a yearly exemption and maximum, a share of another tax, annualizing, allowances and exemptions with one amount each, one standard deduction, one head of household deduction, one no-tax threshold, deduction of named taxes up to a limit, one flat supplemental rate, extra withholding, exempt, resident or nonresident versions, and one winner in a group.

Extensions needed:

| Id | Extension | Example of who needs it |
| --- | --- | --- |
| E1 | Tables and amounts by filing status or certificate code (`Brackets.Married`, `StandardDeduction.Single`) | Most bracket states |
| E2 | Credits taken from the year's tax: a fixed amount per allowance, or a rate on an amount | Arkansas, California, Delaware, Iowa, Oregon |
| E3 | Deductions that are a percent of wages with a floor and a ceiling | South Carolina, Maryland (check the current rule) |
| E4 | Amounts that phase out with income (linear or by a step table) | Connecticut, Maine, Utah, Wisconsin, Alabama, Rhode Island |
| E5 | Withheld federal income tax as a deduction, capped or by income | Alabama, Oregon |
| E6 | Reading the federal W-4 (status, dependents, step 4) for a state's formula, without its exempt flag or extra amount | Colorado, New Mexico, North Dakota, Utah |
| E7 | A rate the employee chooses on the certificate | Arizona |
| E8 | Recapture or a minimum withholding check | New York, Connecticut, Nebraska |
| E9 | Rounding rules: to the dollar, income to a midpoint, truncation to cents, on a named step | North Carolina, Oklahoma, Arkansas, Canada already in code |
| E10 | A tax worked out from another tax of the same jurisdiction | Yonkers resident tax. A share of another tax with a resident rule may already cover it; the item proves it with a test |
| E11 | Wages by place, residency by date, reciprocity, home state credit | All multi-state work |
| E12 | State of unemployment coverage; wages already taxed by another state for the same employer | All states |
| E13 | Employer facts that change a rate or a share: number of employees, private plan, exempt employee | Paid leave programs |
| E14 | Hours in the request; an amount per hour | Oregon and Washington |
| E15 | Contribution limits per week or per period | New York disability, Hawaii disability |
| E16 | Pay code treatment by jurisdiction | Pennsylvania, New Jersey |
| E17 | A second supplemental rate by kind of pay | California |
| E18 | Two local rates compared: the higher of the home's resident rate and the work place's nonresident rate; a home city's credit at its own percent. An exclusive group picks by priority, not by amount | Pennsylvania, Ohio cities |

Decision: E1 to E9 go into one new method, `UnitedStatesStateFormula`, whose steps are fixed and whose amounts are parameters. States whose formula does not fit after that get a small class of their own (expected: Alabama, California, Connecticut, New York, Oregon, Wisconsin). The existing `UnitedStatesStateCertificate` method stays as it is, because sites may have rules that use it.

Rejected: a formula language in the rule. The forms already have one, but a formula entered as text is harder to review, test and keep correct than a class with parameters, and state formulas change shape rarely while amounts change every year.

### 5.4 Every jurisdiction

The names of documents and the family of each state below come from general knowledge, checked only in part by search. **Each row is to be confirmed against the agency's current document by the builder of its item before any rule is written.** No figures are given here on purpose. In every row unemployment (SUI) is paid by the employer at its own assigned rate up to the state's wage base; only exceptions are noted.

Families: **N** no tax on wages. **F** flat rate. **B** annual brackets. **W4** reads the federal W-4 instead of, or as well as, a state form. **O** odd, own class or special step. "Item" is the work item that ships its income tax.

| Jurisdiction | Official withholding document (form the employee fills in) | Family, extensions | Item | Unemployment exceptions, disability, leave, other wage taxes | Local wage taxes | Reciprocity with |
| --- | --- | --- | --- | --- | --- | --- |
| Alabama | Withholding Tax Tables and Instructions (A-4) | O: E4, E5 | P3-9 | | Occupational taxes (Birmingham and others) | |
| Alaska | none | N | P4-1 | SUI also has an employee share | | |
| Arizona | Form A-4 and instructions (A-4) | F: E7 | P3-4 | | | No agreement. Residents of CA, IN, OR and VA can ask for no withholding (Form WEC, new each year), because of a tax credit; the wages stay taxable in Arizona |
| Arkansas | Withholding Tax Formula (AR4EC) | B: E2, E9 | P3-8 | | Residents of Texarkana are exempt (AR4EC(TX), to confirm) | |
| California | DE 44 and Method B schedules (DE 4) | O: E1, E2, E17 | P3-10 | Employment training tax (employer); SDI with paid family leave (employee); FUTA credit reduction | | |
| Colorado | DR 1098 (DR 0004) | W4: E1, E6. **Changes from flat to brackets on 2027-01-01** (Amendment 87, passed 2026-11-03 per news reports; a final 2027 DR 1098 dated 2026-11-17 is reported, and `tax.colorado.gov` is not reachable from here; check E2 too) | P3-4 | FAMLI (both) | Occupational privilege tax (Denver and others) | |
| Connecticut | Withholding Calculation Rules, TPG-211 (CT-W4) | O: E1, E4, E8 | P3-12 | Paid leave (employee) | | |
| Delaware | Withholding Regulations (state W-4) | B: E1, E2 | P3-8 | Paid leave (both, by size) | Wilmington wage tax | |
| District of Columbia | FR-230 (D-4) | B | P3-6 | Universal paid leave (employer) | | All states: residents only (D-4A) |
| Florida | none | N | P4-1 | | | |
| Georgia | Employer's Withholding Tax Guide (G-4) | F: E1 | P3-3 | | | |
| Hawaii | Booklet A (HW-4) | B: E1 | P3-5 | Temporary disability insurance: E15 | | |
| Idaho | Guide to Idaho Income Tax Withholding (ID W-4) | F: E1 | P3-3 | | | |
| Illinois | Booklet IL-700-T (IL-W-4) | F | P3-2 | | | IA, KY, MI, WI |
| Indiana | Departmental Notice #1 (WH-4) | F: two dependent amounts | P3-2 | | 92 counties, by the county of January 1. Reciprocity (WH-47) covers the state tax, not the county tax | KY, MI, OH, PA, WI |
| Iowa | Iowa Withholding Formula (IA W-4) | F: E1, E2 | P3-3 | | | IL |
| Kansas | KW-100 (K-4) | B: E1 | P3-5 | | | |
| Kentucky | Withholding Tax Formula, 42A003 (K-4) | F | P3-2 | | County, city and school occupational taxes | IL, IN, MI, OH, VA (daily commuters only, to confirm), WV, WI |
| Louisiana | R-1306 (L-4) | F: E1 | P3-3 | | | |
| Maine | Withholding Tables for Individual Income Tax (W-4ME) | B: E1, E4 | P3-7 | Paid leave (both, by size) | | |
| Maryland | Employer Withholding Guide (MW507) | O: E3 or E1, E4, with the county rate | P3-13 | Paid leave: contributions start 2027-01-01 | Counties and Baltimore City, inside the state tax | DC, PA, VA, WV |
| Massachusetts | Circular M (M-4) | F with a surtax; the current method fits | P3-15 | Paid family and medical leave (both, by size); medical assistance contribution (employer) | | |
| Michigan | 446 guide (MI-W4) | F; the current method fits | P3-1 | | 24 cities (list to confirm) | IL, IN, KY, MN, OH, WI |
| Minnesota | Withholding Tax Instructions and Tables (W-4MN) | B: E1 | P3-6 | Paid leave (both) | | MI, ND |
| Mississippi | Publication 89-700 (89-350) | F above an amount: E1 | P3-3 | | | |
| Missouri | Withholding Tax Formula (MO W-4) | B: E1, E9 | P3-6 | | Kansas City and St. Louis earnings taxes | |
| Montana | Withholding Tax Guide (MW-4) | B: E1 | P3-7 | | | ND |
| Nebraska | Circular EN (W-4N) | B: E1, E8 | P3-6 | | | |
| Nevada | none | N | P4-1 | Modified business tax (employer return, out of scope) | | |
| New Hampshire | none | N | P4-1 | | | |
| New Jersey | NJ-WT and rate tables (NJ-W4) | B: E1, E16 | P3-6 | SUI, workforce, disability and family leave, with employee shares | Newark and Jersey City payroll taxes (employer) | PA |
| New Mexico | FYI-104 (federal W-4) | W4: E1, E6 | P3-7 | Workers' compensation fee per quarter | | |
| New York | NYS-50-T-NYS, -NYC, -Y (IT-2104) | O: E1, E8, E10 | P3-11 | Disability benefits (E15) and paid family leave | New York City, Yonkers; commuter transportation tax (employer) | |
| North Carolina | NC-30 (NC-4) | F: E1, E9 | P3-2 | | | |
| North Dakota | Withholding Rates and Instructions (federal W-4) | W4: E1, E6 | P3-7 | | | MN, MT |
| Ohio | Employer withholding formula (IT 4) | B: small brackets, no status; the withholding rates are not the return's flat rate. New tables applied from 2026-08-01 | P3-4 | | School districts, municipalities | IN, KY, MI, PA, WV |
| Oklahoma | Packet OW-2 (OK-W-4) | B: E1, E9 | P3-5 | | | |
| Oregon | Withholding Tax Formulas, 150-206-436 (OR-W-4) | O: E1, E2, E5 | P3-9 | Paid leave (both, by size); statewide transit tax (employee); workers' benefit fund: E14 | TriMet and Lane transit (employer); Portland Metro and Multnomah income taxes; Eugene payroll tax (employer and employee) | |
| Pennsylvania | REV-415 (none; REV-419 for reciprocity) | F: E16 | P3-2 | SUI also has an employee share | Earned income tax and local services tax; Philadelphia and Pittsburgh | IN, MD, NJ, OH, VA, WV |
| Rhode Island | Withholding tax booklet (RI W-4) | B: E4 | P3-6 | Temporary disability with caregiver leave (employee); job development fund (employer) | | |
| South Carolina | WH-1603F (SC W-4) | B: E3. Rates and deductions change for 2027 (reported) | P3-8 | | | |
| South Dakota | none | N | P4-1 | | | |
| Tennessee | none | N | P4-1 | | | |
| Texas | none | N | P4-1 | | | |
| Utah | Publication 14 (federal W-4) | W4: E4, E6 | P3-4 | | | |
| Vermont | Withholding Instructions, GB-1210 (W-4VT) | B: E1 | P3-5 | Child care contribution (both); health care fund contribution (employer, by uncovered employees, to confirm) | | |
| Virginia | Withholding Guide for Employers (VA-4) | B; the current method fits | P3-15 | Paid leave: contributions start 2028-04-01 (Va. Code title 60.2, chapter 8) | | DC, KY, MD, PA, WV |
| Washington | none | N today. A tax on income over 1,000,000 starts 2028-01-01; whether employers withhold it is to be confirmed | P4-5 | Paid leave (both, by size); long-term care (employee, with exemption); workers' compensation per hour: E14 | | |
| West Virginia | IT-100.1A (WV/IT-104) | B: E1 | P3-5 | | City service fees per week | KY, MD, OH, PA, VA |
| Wisconsin | W-166 (WT-4) | O: E1, E4 | P3-8 | | | IL, IN, KY, MI |
| Wyoming | none | N | P4-1 | | | |
| Puerto Rico | Hacienda withholding instructions (499 R-4) | O: own brackets and deductions | P3-14 | Disability (SINOT), chauffeurs' insurance; FUTA applies | | |
| US Virgin Islands | Federal tables, paid to the territory | Mirror of federal | P3-14 | SUI; FUTA applies, and a credit reduction is possible | | |
| Guam | Federal tables, paid to the territory (to confirm) | Mirror of federal | P3-14 | No state unemployment program; FUTA does not apply (to confirm) | | |
| Northern Mariana Islands | The territory's withholding guidelines | O: its own wage and salary tax, plus a mirror of the federal tax reduced by a credit for the first | P3-14 | The same as Guam | | |
| American Samoa | The territory's own tables | O: its own tax, modelled on the federal law as it stood on 2000-12-31, so not this year's federal tables | P3-14 | The same as Guam | | |

The reciprocity column gives 30 pairs of states, each listed in both rows (DC, which taxes no nonresident's wages, is written as "all states"). An agreement covers wages only, and only the state tax unless the row says otherwise.

A rule for work done from home that counts as work at the employer's office ("convenience of the employer") exists in New York and, in different forms, in Connecticut, Delaware, Nebraska, New Jersey and Pennsylvania; sources disagree about Alabama and Arkansas. It is a per-state setting confirmed in 01-P2-7.

### 5.5 Places, states and credits

- `IncomeTaxRequest.Places`: a list of `IncomeTaxPlace { Jurisdictions, Share, Hours }`, whose shares add up to one. Empty means today's behavior (everything at `WorkJurisdictions`), so existing callers do not change.
- Payroll fills it from the site on each line's allocation; hours not tied to a site go to the profile's work site. Salaried people are split by the hours or days recorded, else all to the main site.
- Residency has dates: `EmployeePayProfile.Residences` (address, first day). The current `HomeAddress` stays as the latest one, and existing profiles read as one residence. Indiana reads January 1; others read the pay date.
- `IncomeTaxReciprocity` records (home, work, certificate name, first and last day) ship as data. A nonresident rule is skipped only when the pair exists **and** the person's election for the work state says the certificate is on file.
- A home state rule has `ResidentCredit`: none, or the work state's tax up to the home state's tax on the same wages. This runs after the work state's rule, so the provider orders rules by dependency instead of three fixed passes.
- When the employer is not registered where a person works or lives, the result has a warning naming the state. It is not a blocker: the employer may owe nothing there.
- `EmployeePayProfile.UnemploymentState`: suggested from where the work is done, kept as a choice, because the legal test (where the work is localized, the base of operations, where it is directed from) needs facts the system does not have.

### 5.6 Proof: official tables turned into tests

**What was tried.** With the 2027 Publication 15-T (72 pages, SHA-256 `5479773e0a48a8c68ccd435dd2bfb341bdbb94024fca07b3af07f273d22aed58`), a script read every row of the section 2 wage bracket tables and compared each cell with the worksheet 1A method at the middle of the wage range, rounded half up (to the dollar; to ten cents in the daily tables). 4,685 of 4,686 cells matched. The one that did not (monthly, head of household with step 2, 5,385 to 5,455: published 659, calculated 658.495) comes from the publication rounding half-dollar bracket limits: with 12,462.50, 21,587.50 and 47,287.50 the result is 658.50 and rounds to 659. With the shipped 2026 recipe and the 2026 publication, all 4,794 cells matched. So a cell-by-cell test is practical, and it finds even a half-dollar difference.

**Source register.** `tests/fixtures/tax/sources.json`: id, agency, title, edition, address, SHA-256, date fetched, page count, jurisdictions, effective dates. The PDF itself is not committed unless its terms allow it; the hash shows whether a later download is the same document.

**Fixtures.** `tests/fixtures/tax/<jurisdiction>/<year>/`: one CSV per table (`page`, `period`, `status`, `from`, `to`, `allowances`, `amount`), produced by a script in `utilities`, plus `examples.json` for worked examples with page and paragraph.

**Rules for a cell test:**

1. The wage used inside a bracket and the rounding are read from the publication's text, and written in the fixture's header with the page. They are never tuned until the test passes.
2. A difference is allowed only as an entry in `exceptions.json` with the calculated value and the reason. The count of exceptions is asserted.
3. The top open-ended row and any row the document says to calculate are tested by formula at five points.
4. Every fixture row is used. The test asserts the number of cells, so a parsing mistake cannot pass by dropping rows.

**Two independent readings.** The person or agent who writes the rule does not extract the fixture. When only a formula is published, two builders write it separately from the document, and a generator compares them on at least 500 cases, including one cent either side of every bracket edge.

**Held-back vectors.** S4 owns the place and the runner. For each jurisdiction, whoever writes sealed cases takes them from the agency's calculator, from wages inside and between table rows that no fixture row tests, or from examples in other documents (the public fixtures hold every published cell, so no table page is held back). Where an agency has neither calculator nor further examples, the cases are worked by hand from the text, and the status page says so. Builders see a score and the count, never the case.

**Evidence levels**, shown on each rule and on a status page:

| Level | Meaning |
| --- | --- |
| Entered | Figures typed in, source recorded, nothing compared |
| Compared | Every published cell or example matches |
| Checked | Held-back cases match as well |
| Reviewed | A payroll professional signed off, with name, date and scope |

A jurisdiction is **ready** when its income tax, unemployment, statewide programs and W-2 records are all at least Checked. A shipped recipe sets the level through a new `IncomeTaxRule.Evidence` field. It never sets `VerifiedBy`, which belongs to a person on the site.

**Shipping figures.** One recipe per jurisdiction and year (`income-tax-us-ca-2027.recipe.json`). A recipe never changes a rule of another year. A correction to a published figure changes the same rule, and the run page says which rules changed after statements were made.

## 6. Work

Sizes are S, M and L as changed lines including tests. Ids are used in "needs".

### Phase 0: before the first 2027 pay date, and the 2026 year end

- **Goal:** no pay date in 2027 pays without its taxes; the 2026 forms are right.
- **Dates that matter:** 2027-01-01 for the rules and the gate; 2027-02-01 for Form 940, for W-2s to employees and to the SSA, and for Form 1099-NEC (2026 instructions; January 31 is a Sunday).
- **Entry condition:** none. The first three start together and do not wait for each other.
- **Order to merge** (each one is useful alone):

| Merge | Item | Why then |
| --- | --- | --- |
| 1, at once | 01-P0-2 | Written and data only. A site can import the recipe before it updates |
| 2, next | 01-P0-1 | A site that updates and forgets the recipe stops instead of paying wrongly. It reacts only to a rule that ended, so no site without rules is touched |
| 3, when the sources can be read | 01-P0-3 | The way out for Canada |
| 4 | 01-P0-11, then 01-P0-9 | Exceptions and the other "not calculated" cases; then finding pay that went out without taxes |
| Before 2027-02-01 | 01-P0-7, 01-P0-5, 01-P0-13, 01-P0-12, 01-P0-6 | Form 940, W-2, 1099-NEC and the EFW2 file are due that day |
| Before 2027-02-16 | 01-P0-10 | Exempt forms have expired |
| After | 01-P0-14, 01-P0-8, 01-P0-4 | Next needed when rules end again: Canada's can change in July, the rest at the end of 2027 |

- **Exit check:** on a site upgraded from `main` with the 2026 recipes, a run paid 2027-01-01 is blocked with the tax codes named; after the 2027 recipes run, it calculates the amounts in section 2.2. 2026 W-2 and 940 figures match the worked examples below.

- **01-P0-1 An ended rule blocks the run** (size M; needs nothing)
  - Build: `IncomeTaxProblem`, `IncomeTaxResult.Problems`, `IIncomeTaxProvider.GetProblemsAsync` and `IncomeTaxRule.EndsForGood` in Taxation.Abstractions, with the recipe schema, editor field and deployment. Only the code `RuleEnded`, found as in section 5.2. `PayCalculationContext.Blockers`; mapping in `DefaultPayRunService.CalculateAsync`; the same check in `ProcessAsync` for every draft, before anything changes. The profile check for a missing certificate uses the run's pay date (a new optional parameter on `GetBlockersAsync`), not today. The preview page lists problems. The upgrade notes and both manuals say what the block means and how to clear it. The four existing "not worked out" warnings do not change here.
  - Checks: US 2026 rules only: 2026-12-31 has no problem; 2027-01-01 has one per tax code (7 for an employee, 1 for a contractor withheld on). Canada on 2027-01-01: 8 for an Ontario employee, 11 for a Quebec employee of an employer registered in `CA` and `CA-QC`. A hand-entered open-ended rule does not hide the others. `EndsForGood` gives none. A rule that starts 2027-01-01 does not block 2026-12-31. A gap between two versions blocks inside the gap. An ended resident city rule with a nonresident rule in effect still blocks. Every row of the site table in section 5.2, first column. A run approved before the check existed is refused by Process with nothing changed. The scheduled-run workflow takes its `Blocked` outcome. All existing Payroll and Taxation tests should pass unchanged, because their pay dates are in 2026 or their rules have no last day; one that does not is explained in the pull request.
  - Journey: `Payroll/ExpiredTaxRules` (calculate, see the blocker, follow its link to the rules, add a later version, calculate again, submit).
  - Built: an ended rule stops the run and names the tax, and the same check runs again when a run is processed.
- **01-P0-11 Other taxes that were not calculated, and exceptions** (size M; needs 01-P0-1)
  - Build: the other codes of section 5.2. The four existing warnings (no provider, table not in effect, no payer rate, no place of work) become problems. `AddIncomeTaxCoverage` for US and Canada. "No provider" is a blocker when the employer is registered in a covered jurisdiction. `Employer.TaxExceptions` with its card, handler rules, recipe schema and deployment. The warning for an employer with no registration (G27).
  - Checks: the second column of the site table. An exception turns the blocker into a warning until its last day, and blocks the day after. Tests that change on purpose, to be named in the pull request: the golden case `14-no-tax-provider.json`, and the warning checks in `IncomeTaxTests`, `CanadaIncomeTaxTests` and `PayEngineTests`. Journey: `Payroll/TaxException`.
  - Also: a person with no home address and no work site, whom a rule below the country would match only for that reason (G31), gets `NoPlaceOfWork` and no such line. Check: an employer registered in two states, a person with neither: a blocker and no state tax.
  - Built: the other problem codes, and `Employer.TaxExceptions` with a last day and a reason. An exception turns the stop into a warning until that day.
- **01-P0-2 Federal rules for 2027** (size S; needs nothing). Built in #1731.
  - Build: `income-tax-united-states-2027.recipe.json`, a copy of the 2026 file with new ids, dates 2027-01-01 to 2027-12-31 and these figures. Source: Publication 15-T (2027), dated December 2, 2026, page 12, and Publication 15 (2027), dated December 8, 2026, "What's New" and "Reminders". Every figure below was read a second time from both publications, downloaded again from `www.irs.gov` on 2026-12-28.
    - The recipe uses only fields that exist today, so a site can import it before it updates.
    - Standard tables, lower limits for 0, 10, 12, 22, 24, 32, 35 and 37%. Married filing jointly: 0; 20,300; 45,900; 124,350; 238,550; 436,950; 549,400; 813,950. Single: 0; 8,000; 20,800; 60,025; 117,125; 216,325; 272,550; 669,375. Head of household: 0; 16,325; 34,575; 85,975; 125,425; 224,625; 280,875; 677,675.
    - Step 2 tables. Married: 0; 16,600; 29,400; 68,625; 125,725; 224,925; 281,150; 413,425. Single: 0; 8,300; 14,700; 34,313; 62,863; 112,463; 140,575; 338,988. Head of household: 0; 12,463; 21,588; 47,288; 67,013; 116,613; 144,738; 343,138.
    - Unchanged: line 1g amounts 12,900 and 8,600 and the allowance of 4,300 (Publication 15-T, page 11); 22% and 37% over 1,000,000, Medicare 1.45% and backup withholding 24% (Publication 15, pages 1 and 3); Additional Medicare 0.9% over 200,000 (section 9); FUTA 0.6% on 7,000 after the full state credit (section 14). Changed: nonresident alien amount 16,600 (Publication 15-T, page 6, table 2, annual); Social Security 6.2% on a wage base of 192,300 (Publication 15, page 1).
    - The sample recipe points at 2027 as well, and its Texas unemployment rule is handled as section 11, question 5 says.
  - Checks: import through the real recipe step; 2,000.00 biweekly, single gives 153.54, 124.00, 29.00 and 12.00; Social Security stops at 11,922.60; every id is a valid 26-character id not used in the 2026 file; importing both years gives no overlap error. The reviewer opens the two publications and compares each figure.
- **01-P0-3 Canadian rules for 2027** (size M; needs nothing, but `www.canada.ca` and `www.revenuquebec.ca` must be reachable or the documents supplied)
  - Build: `income-tax-canada-2027.recipe.json` from T4127 (the January 2027 edition, reported as the 124th) and TP-1015.F for 2027. Every bracket, constant, basic amount, credit and maximum is read again, not copied.
  - **Every figure in this table is to confirm** against the named document before it enters a recipe. Neither host could be opened from this environment; the figures come from search excerpts.

    | Figure for 2027 | Reported | Confirm against |
    | --- | --- | --- |
    | CPP employee rate | 5.75%, down from 5.95% (the CRA's July 2026 T4127 page says the government announced a cut of the base rate, employer and employee together, from 9.90% to 9.50%) | T4127, January 2027 |
    | CPP ceilings; maximums | 76,700 and 87,400; 4,209.00 and 428.00 | T4127 |
    | EI rate, maximum insurable earnings, maximum | 1.64%; 70,800; 1,161.12 | T4127. The Quebec EI rate was not found |
    | QPP rate; ceilings; maximum | 6.30%, unchanged; 76,700 and 87,400; 4,611.60 | Revenu Québec, "Principal Changes for 2027", and TP-1015.F |
    | QPIP employee rate, maximum earnings, maximum | 0.430%; 106,000; 455.80 | The same. The employer rate was not found |
    | Quebec basic amount; top thresholds | 19,549; 112,105 and 136,410 | The same |
  - Built (2026-12-31): `income-tax-canada-2027.recipe.json`, 15 tables and 29 rules, from T4127 (124th edition, read as a page and as the CSV files of its tables) and TP-1015.F-V (2027-01, page references and SHA-256 in `tests/fixtures/tax/CA/2027/facts.json`). The figures of the table are confirmed; EI in Quebec is 1.29% and the employer's QPIP rate 0.602%.
  - For the reviewer: the calculator keeps the basic amount entered for a high income, while the rules lower it as T4127 says when no TD1 is on file. Three bonus cases differ from the calculator by one cent, where it seems to round the base share of CPP or QPP; T4127 doesn't, so the rule follows T4127.
  - Open: Revenu Québec's printed tables (TP-1015.TI-V) for 2027, its calculator WebRAS, and the credits for labour-sponsored funds.

  - CPP and QPP now have different base rates. If the CPP cut is confirmed, the parameters that split base and enhanced contributions (`CppRate`, `CppBaseRate`, `CppBaseMaximum`) change in the federal rule and in all twelve provincial and territorial rules, and `QppRate` stays.
  - British Columbia, Newfoundland and Labrador and Prince Edward Island each have one version for January, with full-year amounts from the January edition, not the July 2026 ones (G3).
  - Checks: the existing cases re-worked for 2027 by a second agent; 12 PDOC results (Ontario, British Columbia, Alberta, Nova Scotia; three pay levels) and 6 WebRAS results for Quebec, entered by a person if the calculators cannot be reached; maximums reached in the year.
- **01-P0-4 Tell people before the rules run out** (size S; needs 01-P0-1)
  - Build: a daily check (as an Orchard job once PR #1706 is merged, as a background task until then) that finds employers with a registered jurisdiction whose rules end within 45 days and have no later version. It sends a new notification type, `TaxRulesEnding`, to people who may manage income tax rules, and shows a banner on **Pay runs** and **Income tax rules** with a link to the recipe when one is shipped.
  - Checks: with a fake clock: 46 days before, nothing; 45 days, one notice; again next day, no second notice; a later version added, no banner. Journey: `Payroll/RulesEndingBanner`.
  - Built: a daily check, the `TaxRulesEnding` notification and the banner on **Pay runs** and **Income tax rules**.
- **01-P0-5 W-2 for 2026: codes TA and TP, box 14b, and new fields on existing sites** (size M; needs nothing)
  - Build: fields 12TA, 12TP and 12TT in the W-2 form (12TT stays empty until 01-P0-13, and can be typed). TP is the amount of pay codes of kind `Tips` (cash tips reported, including charged and shared tips; a mandatory service charge is not a tip and must not use that kind). TA comes from a pay code box `W2:12TA`.
  - Text boxes: `PayrollFilingPerson.Codes` (name to text) and `EmployeePayProfile.TippedOccupationCodes`, up to two of three digits, with "000" allowed. The W-2 filing notes a person with TP and no code.
  - A migration adds missing fields to a site's shipped W-2 form by field number, and changes nothing a site edited.
  - Checks: Tips 340.00 charged and 60.00 cash: TP 400.00, and boxes 1 and 5 unchanged. A site with an edited W-2 form keeps its edits. Journey: `Payroll/W2Tips`.
  - Built: codes TA, TP and TT, box 14b with the occupation codes, and the migration of existing W-2 forms.
- **01-P0-13 Qualified overtime, code TT** (size M; needs 01-P0-5)
  - Build: TT is only the part of overtime above the regular rate that section 7 of the Fair Labor Standards Act requires. Record `PayStatementLine.QualifiedOvertime` when overtime is calculated (the regular rate step already knows it). For 2026 statements made before this change, derive it from the hours, rate and multiplier of each week, with a list for a person to correct. Overtime owed only under state law or a contract is left out. A setting on the profile says a person is exempt from the federal rule.
  - Checks: 50 hours at 20.00 with 10 at time and a half: TT is 100.00, not 300.00. The same week with a bonus that raises the regular rate: the hand-worked half of the higher rate. Double time by contract over 8 hours a day but under 40 a week: TT is 0. Double time on hours over 40: only the half. Journey: `Payroll/W2Overtime`.
  - Built: `PayStatementLine.QualifiedOvertime`, worked out with the regular rate, and derived for earlier 2026 statements with a list to check.
- **01-P0-12 Form 1099-NEC for 2026: boxes 1b, 1c and 1d** (size S; needs 01-P0-5)
  - Build: the three boxes in the form record, from pay codes and text codes as on the W-2, added to existing sites by the same migration step. Source: Instructions for Forms 1099-MISC and 1099-NEC (Rev. December 2026), "What's New" and boxes 1b to 1d. A filing of ten or more information returns of any kind must be electronic, and from January 1, 2027 only through IRIS: the filing page says so and links to the IRS portal, where a person can type them until 01-P6-10.
  - Checks: a contractor with no tips or overtime has the same form as before; tips of 500.00 inside 3,000.00 show in 1b with a code in 1c, and box 1 stays 3,000.00; tips with no code are noted.
  - Built: boxes 1b, 1c and 1d. The qualified overtime of a contractor (1d) is typed.
- **01-P0-6 The EFW2 file for tax year 2026** (size M; needs 01-P0-5, and SSA Publication 42-007 for tax year 2026)
  - Build: every RW amount the W-2 form can hold, the RO and RU records, the fields for box 14b, and the optional employer signature PIN, all from the SSA document with a page reference per field. The retirement plan indicator also counts codes AA and BB.
  - Read first: what the document says about codes TA, TP and TT. Secondary sources disagree. Some say each has a field in RO and a total in RU; one says the SSA lists them among the amounts it does not keep. They also report that codes A and B, one field until now, are split. So each W-2 amount gets one of three marks: has a field; the SSA says not to send it (the file is written, with a note); unknown (the file is refused, as today). Refusing every tipped employee's file because an amount has no field would be wrong.
  - Checks: a field table test (record, start, length, kind) for every field against a fixture extracted from the SSA document; totals of RT and RU equal the sums; a file with codes D, W, DD, TP and TT; an amount of each mark. A person runs AccuWage Online (section 9). Until this ships, a person can type W-2s on the SSA's own site.
  - Built from SSA Publication 42-007 of December 7, 2026: every amount of RW and RO with its total in RT and RU, box 14b and the employer's contact, compared field by field with `tests/fixtures/tax/efw2-2026.json`. Codes TA, TP and TT, and A and B apart, each have a field. The retirement plan indicator was two positions too far to the right, where box 14b is now. Box 11 is reported as one of two kinds of plan, and the employer signature PIN is kept encrypted on the employer. Open: an AccuWage Online run.
- **01-P0-7 Form 940 credit reduction** (size M; needs nothing)
  - Build: Form 940 lines 9 to 11 and Schedule A. `VALUES` by state and year in the form (2026: California 0.015, all others 0), in the form record so a site can correct it. A function for FUTA wages by state, using the state of the statement's unemployment line, else the profile's work state at the time, with a note naming the people it guessed. Wages the state excludes from its unemployment tax do not count. The 7,000 limit is applied once per person, in pay date order across states. The liability list adds the credit reduction to the fourth quarter.
  - Checks: one California employee with 50,000: 7,000 of FUTA wages, 42.00 before adjustments, 105.00 credit reduction, 147.00 in total. An employee who moves from Texas (5,000) to California (6,000): 2,000 in California, 30.00. The two examples on page 2 of Schedule A: three people with 20,000 each give 21,000 of FUTA wages and 315.00; 4,000 in a state without a reduction and then 44,000 in one with it give 3,000 of wages there. No California staff: line 11 is 0.
  - Built: Form 940 lines 9 to 11 and Schedule A, with the credit reductions as values of the form.
- **01-P0-8 Form values for 2027, and a note when a value is old** (size S; the T4 values need the sources of 01-P0-3, the rest nothing)
  - Build: T4 maximum insurable and pensionable earnings for 2027 (from the source confirmed in 01-P0-3); the 1099-NEC threshold of 2,100 for 2027 (Publication 15 (2027), "What's New"). A `TaxFormValue.Yearly` flag: a yearly value older than the filing year adds a note to the filing, and "Mark as filed" asks to confirm.
  - Checks: a 2027 T4 with no 2027 value has the note; rates that really do not change (6.2%) do not.
  - Built: yearly values, the note and the confirmation, and the 2027 threshold of Form 1099-NEC. Open: the 2027 maximums of the T4, with 01-P0-3.
- **01-P0-9 Find pay that went out without its taxes** (size L; needs 01-P0-1 and 01-P0-2)
  - Build: a page under **Liabilities and filings** that recalculates final statements of a period with the rules in effect now and lists differences by person and tax. A new kind of run input, a **tax adjustment** (tax code, taxable wages, employee and employer amounts, the statement it corrects), because a Correction run pays salaries and pay items again and cannot carry a tax alone. For each person the employer chooses: take the employee's share from later pay, in one or more pays; or record the tax with the employer paying the employee's share. A statement is never made with net pay below zero. Nothing is corrected by itself.
  - The page quotes Publication 15 (2027), section 13: the employer owes the underpayment, may make it up from later pay, and must recover income tax and Additional Medicare before the end of the calendar year. An employee's share the employer pays can itself be taxable pay; the page sends the person to their adviser and does not calculate it.
  - Checks: a statement paid 2027-01-01 with no tax, then the recipe: the page shows 153.54, 124.00 and 29.00 for the employee and 124.00, 29.00 and 12.00 for the employer. After the adjustment in the next run the page is empty, 941 lines 3, 5a and 5c are right, and the wage base counts the first pay. An adjustment larger than the next net pay is split. In the next calendar year, income tax is no longer offered for recovery. Journey: `Payroll/FindMissingTaxes`.
  - Built: the page under **Liabilities and filings**, and the tax adjustment as a run input.
- **01-P0-10 Exempt claims end** (size S; needs 01-P0-1)
  - Build: an election field set can say that an "exempt" claim lasts for the year with a date in the next year. For Form W-4 that is February 15, whatever the weekday (section 9 and the calendar of Publication 15). From February 16 the method treats the form as single with no adjustments, and the profile has a warning from January 1. State certificates set their own rule in phase 3.
  - Checks: a form exempt from 2026-03-01: exempt on 2027-02-15, withheld on 2027-02-16. A new exempt form entered on 2027-02-10 stays exempt.
  - Built: an exempt claim ends on the day its form says, and each state sets its own day.
- **01-P0-14 Two federal rules the pack misses** (size S; needs 01-P0-2)
  - Build: the Publication 15-T table 1 amount for a nonresident alien first paid before 2020 with an older form (12,300 a year for 2027, page 6), as a second optional parameter (G28). A rule field for a yearly payment total below which nothing is withheld and from which the whole payment is, set on `US-BWH` for both years (G30). Read the exceptions first (26 U.S.C. 3406(b)(6): a return was owed for the payee for the year before, or withholding applied then) and let the profile say one applies.
  - Checks: the nonresident alien example on page 6. A contractor with no tax id paid 1,500.00 and then 700.00 in 2027: nothing, then 24% of the whole 700.00. With an exception recorded: 24% of the first payment.
  - Built: the amount of an older form of a nonresident alien, and backup withholding only from the yearly total.

### Phase 1: sources, proof and status

- **Goal:** a figure cannot ship without a source and a comparison.
- **Entry condition:** 01-P0-2 merged.
- **Exit check:** the federal and Canadian rules are at least "Compared", and the pattern a state builder follows is written down with one complete example.

- **01-P1-1 Source register and recipe guard** (size M; needs nothing)
  - Build: `sources.json`, `IncomeTaxRule.SourceId`, `SourcePage` and `Evidence`; the recipe schema; an architecture test for A10 over every income tax recipe; the income tax rules list shows the level; the decision table in [`payroll-plan.md`](../payroll/payroll-plan.md) updated. A skill, `.agents/skills/crestapps-payroll-tax-state`, that says how to add a state from start to finish.
  - Checks: the guard fails for a rule with no source, with no last day, and for a source whose edition is older than the rule's first day.
  - Built: `sources.json`, the source, page and evidence of each rule, the guard over every recipe and the skill.
- **01-P1-2 Table extraction and the cell test runner** (size L; needs 01-P1-1)
  - Build: a script in `utilities` that turns a table in a PDF into the fixture CSV, with the page and row it read. `TaxTableCellTests` that finds every fixture folder, loads the shipped recipe through the real step, and applies the rules in section 5.6. It prints the first 20 differences with page and row.
  - Checks: a changed cell in a copy of a fixture fails the test and names the page; a dropped row fails the count.
  - Built: `TaxTableCellTests` over the packed cells of each table, with the page in a failure. The cells were extracted with one-off scripts per document; the repository keeps the packer, not an extractor for every PDF.
- **01-P1-3 Federal proof** (size M; needs 01-P1-2)
  - Build: fixtures for Publication 15-T 2026 and 2027, sections 2 and 3 (allowances 0 to 10), and the worked examples in Publication 15 sections 6, 7 and 9.
  - Checks: section 2 cells 4,794 (2026) and 4,686 (2027) with one listed exception; section 3 counted and complete; supplemental examples match.
  - Built: Publication 15-T for 2026 and 2027, and the worked examples of Publication 15.
- **01-P1-4 Canada proof** (size M; needs 01-P1-2, 01-P0-3)
  - Build: fixtures from the T4032 tables for each province and Revenu Québec's TP-1015.TI, and the examples in T4127. Replace the unconfirmed figures listed in the payroll plan with confirmed ones.
  - Checks: every cell, or a listed exception; each previously unconfirmed figure now has a source id and page.
  - Partly built: 2026 is compared with results of the CRA's online calculator (PDOC). Open: the T4032 and TP-1015.TI tables, which couldn't be read, and 2027.
- **01-P1-5 Sealed checks for tax** (size S; needs S4 from project 02)
  - Build: the case format (request in, expected lines out), the adapter from the sealed runner to the provider, and the score output per jurisdiction.
  - Checks: a planted wrong bracket lowers the score; the output holds no case data.
  - Built: the case format, the adapter and the score per jurisdiction ([`tax-cases.md`](../payroll/tax-cases.md)). Open: the sealed cases, which a person who builds nothing here writes.
- **01-P1-6 Status page** (size M; needs 01-P1-1)
  - Build: **Commerce** > **Taxation** > **Payroll tax coverage**: each jurisdiction, its programs, evidence level, last day, source link and what is not supported, as an `<admin-list>`. The same data is generated into the documentation.
  - Checks: a jurisdiction with an "Entered" rule is never shown as ready. Journey: `Payroll/TaxCoverage`.
  - Built: **Payroll tax coverage** in the admin, and the same table in the manual.

### Phase 2: engine extensions

- **Goal:** everything in section 5.3 exists and is tested with made-up figures, before a state that needs it uses it.
- **Entry condition:** 01-P1-2. 01-P2-1 comes first; the first three states (phase 3) start as soon as it is merged.
- **Exit check:** all existing tax and payroll tests pass unchanged except those named in an item; requests that do not use the new fields give the same results.

- **01-P2-1 Keep zero tax lines with their wages** (size M; needs 01-P0-1)
  - Build: `IncomeTaxLine.SubjectIncome` and `PayStatementLine.SubjectWages` (before the wage base) beside the taxable wages. A tax that applied and came to zero is kept as a line. Stubs, checks and the journal hide zero lines; accumulators, forms and data sets read them. A new index column with a migration. The pay history import takes both, so a business that starts mid-year has right state wages on its W-2s.
  - Checks: state wages with no tax reach W-2 box 16; a 0% unemployment rate uses up the wage base; stub PDFs do not change for existing cases; golden files change only by added zero lines.
  - Built.
- **01-P2-2 The state formula method** (size L; needs 01-P2-1)
  - Build: `UnitedStatesStateFormula` with E1 to E4 and E6 to E9 as ordered steps: annualize, low-income test, deductions by status, percent deduction, allowances, phase-out, brackets, credits, recapture, minimum, divide, round. Tables and amounts by `{Key}.{Status}`. A `Rounding` setting per step. Ratios such as "tax over 26 pays" keep full precision until a named rounding step.
  - Checks: one worked case per step, alone and combined; every case of the existing state method written again with the new method gives the same result.
  - Built.
- **01-P2-3 Certificates per state** (size M; needs 01-P2-2)
  - Build: field sets for each state with its own form (section 5.4), as data in Taxation.Core `UnitedStates/Certificates`. The default when no form is on file, per state. A method can ask for the federal W-4 with `ElectionOf("US")` without taking its exempt or extra amounts. Old `US-*` elections keep reading. My Pay shows the state's own words.
  - Checks: each state's field set matches the list in its form (a fixture of field names); a person with an old generic election calculates as before. Journey: `Payroll/StateCertificates`.
  - Built.
- **01-P2-4 Federal tax as a deduction, and an order by dependency** (size S; needs 01-P2-2)
  - Build: E5. The provider orders rules by what they read (`DeductedTaxCodes`, `ShareOfTaxCode`, resident credit) instead of three passes. A cycle is refused when a rule is saved. `IncomeTaxToDate` also gains the period's earlier tax: a second pay in a period works the formula on the period's total, so it must deduct the federal tax and the named taxes of both pays, not only this one's.
  - Checks: Canada and Massachusetts results do not change; a cycle is refused with both tax codes named.
  - Built.
- **01-P2-5 Tax treatment of pay codes by state** (size M; needs nothing)
  - Build: E16. `PayrollPayCodeSettings.TaxTreatment` accepts a key `{Category}@{Jurisdiction}` before `{Category}`. Shipped defaults by benefit kind (retirement deferral, cafeteria health, dependent care, health savings account, group life) and state, each with a source. The pay code editor shows the federal answer and only the states that differ. The engine changes too: the request holds one wage figure per category, so Payroll sends a `{Category}@{Jurisdiction}` figure (regular, supplemental, year to date and regular pay per period) where any pay code differs, and `IncomeTaxRulesProvider` reads it before the category's. A code with no entry for the state uses its `{Category}` treatment, not the class default.
  - Checks: a 401(k) deferral lowers federal wages and not Pennsylvania's; existing pay codes give the same wages.
  - Built.
- **01-P2-6 Wages by place** (size L; needs 01-P2-1)
  - Build: `IncomeTaxRequest.Places` and Payroll's split (section 5.5). Hours in the request, for E14. Shares in one period add up to the whole with `Money.Allocate`.
  - Checks: 60 hours in one state and 20 in another: 75% and 25%, no cent lost; a bonus with no hours follows the period's split, or the main site; a request with no places gives the old result.
  - Built.
- **01-P2-7 Home state, work state, reciprocity and credit** (size L; needs 01-P2-3, 01-P2-4, 01-P2-6)
  - Build: residences with dates, reciprocity records with the list in section 5.4 confirmed state by state, the certificate on file, the resident credit, and the "convenience" setting per state. A warning when the employer is not registered in a state where a person lives or works.
  - Checks: the 60 pairs in section 7.2, including: lives in New Jersey and works in New York; lives in Pennsylvania and works in New Jersey with and without the certificate; lives in Virginia and works in DC; moves in the middle of a period. Journey: `Payroll/TwoStates`.
  - Built.
- **01-P2-8 Unemployment state, wage bases and disposable earnings** (size M; needs 01-P2-6)
  - Build: `UnemploymentState` on the profile, with a suggestion and the reason. Unemployment rules read it, not the address. Wages already taxed by the same employer in another state in the year count toward the new state's base, where the state allows it. Migration: existing hand-entered unemployment rules keep working and are listed once for review.
  - Checks: a mid-year move from a 7,000 to a 9,000 base after 6,000 of wages; one state charged, never two; garnishment cases with a state tax added give the hand-worked amounts.
  - Built.
- **01-P2-9 Contributions by size, plan, week and hour** (size M; needs 01-P2-6)
  - Build: E13 to E15. `Employer.Facts`, dated (headcount by state, private plan approvals), read by the rule through `PayerValue`-style keys; an employee exemption on the certificate; `PeriodMaximum` as an amount per week scaled to the pay period; a rate per hour with employee and employer shares.
  - Checks: an employer with 14, 15, 24, 25, 49 and 50 people; a weekly cap on a semi-monthly pay; an exempt employee; an hourly rate with 37.5 hours.
  - Built.
- **01-P2-10 Two supplemental rates and local codes** (size M; needs 01-P2-3)
  - Build: E17 by pay code kind. `TaxJurisdiction` gains `LocalCode` (school district number, political subdivision code, county code) and the home resolver gives those codes. A person can set the local code by hand, with a note when the address disagrees.
  - Checks: a stock option payment and a bonus in one run at two rates; a hand-set code wins and is reported.
  - Built.

### Phase 3: state income tax, in families

- **Goal:** the 42 jurisdictions with a tax on wages (41 states and DC), and the territories.
- **Entry condition:** 01-P1-1 and 01-P1-2 (not the rest of phase 1: the Canadian proof and the sealed checks of project 02 do not hold up a state), and the extensions named in each item. Families are in order of difficulty; items in different families can run at the same time.
- **The first states come early.** Michigan (01-P3-1), then Virginia and Massachusetts (01-P3-15), fit today's method, so they start right after 01-P1-2 and 01-P2-1, before the rest of phase 2. 01-P4-1 needs no state income tax and can run beside them. When 01-P2-2, 01-P2-3 and 01-P1-6 land, the three states move onto them with unchanged results.
- **Pull requests:** an item that names several jurisdictions is one pull request per jurisdiction, and its box in the issue is ticked when the last one merges. Five or six states with their tables, certificates and documents cannot be reviewed together. The same applies to 01-P4-3, 01-P6-6 and 01-P6-7.
- **Exit check for every item:** the recipe for the current year, the certificate, the default when no certificate is on file, supplemental treatment, residency versions, source register entries, all published cells and examples, held-back score, W-2 state wages, the jurisdiction's documentation page. A state's item is not merged with the evidence level "Entered".

- **01-P3-1 The pattern: Michigan** (size M; needs 01-P1-2, 01-P2-1)
  - Build: Michigan state tax for the current year, end to end, with the withholding tables as fixtures, on today's state method and today's state certificate fields (`UnitedStatesStateCertificateFields`). It is the example the skill in 01-P1-1 points at. Cities come in 01-P5-1.
  - Until 01-P2-7 exists, the state supports people who live and work in it. For a person with a home in one state and work in another, the coverage of 01-P0-11 reports "not calculated" as a problem that blocks the run, unless an exception is recorded. The documentation page says so.
  - Checks: every cell; the hand-worked 2025 case in the test project still passes with 2025 figures.
  - Built for 2026 from the 446 guide, which prints no tables to compare with, and for 2027 with the year's rate and exemption (4.25% and 6,100) from Treasury's calendar year page, because Michigan no longer publishes the guide.
- **01-P3-15 The other two that fit today's method: Virginia, Massachusetts** (size M; needs 01-P3-1)
  - Build: as 01-P3-1, one pull request each, with the same limit until 01-P2-7. Massachusetts deducts Social Security and Medicare and has a surtax.
  - Checks: every published cell or example of each guide; the hand-worked 2025 cases in the test project still pass with 2025 figures; the Massachusetts surtax above its threshold.
  - Virginia is built for both years, and Massachusetts for 2026 from the final Circular M. Open: Massachusetts 2027, a draft on 2026-12-31.
- **01-P3-2 Flat rate, simple: Illinois, Indiana, Kentucky, North Carolina, Pennsylvania** (size L; needs 01-P3-1, 01-P2-3, 01-P2-5)
  - Build: five recipes. Indiana needs two dependent amounts. North Carolina rounds to the dollar.
  - Checks: as the exit check; Pennsylvania wages include a retirement deferral.
  - Built for Illinois, Indiana, Kentucky and Pennsylvania in both years and North Carolina in 2027. Open: North Carolina in 2026.
- **01-P3-3 Flat rate with a status: Georgia, Idaho, Iowa, Louisiana, Mississippi** (size L; needs 01-P3-1, 01-P2-3)
  - Checks: as the exit check; each filing status of each state, and no certificate on file.
  - Built for both years.
- **01-P3-4 Flat or nearly flat, with a twist: Arizona, Colorado, Ohio, Utah** (size L; needs 01-P3-1, 01-P2-3)
  - Build: Arizona's chosen percent; Colorado from the final 2027 DR 1098, with brackets; Ohio's state tax only; Utah's credit that phases out.
  - Checks: Colorado on 2026-12-31 and 2027-01-01 with the old and new shape; no Arizona form on file uses the state's default.
  - Built for Arizona, Ohio and Colorado (both years; the results equal the department's own DR 1098 calculators), and Utah for pay dates from June 1, 2026. Utah's schedules of June 2026 also serve 2027 until the next edition, which has come in May of each year. Open: Utah from January to May 2026, whose edition isn't on its site any more.
- **01-P3-5 Brackets, allowances lower the income: Hawaii, Kansas, Oklahoma, Vermont, West Virginia** (size L; needs 01-P3-1, 01-P2-3)
  - Built for Hawaii, Kansas, Oklahoma, Vermont and West Virginia. Vermont's Married table is also used for married people who file separately, which its guide says only of civil unions: to confirm. The 2027 rule of Hawaii needs a second look: see the pull request.
- **01-P3-6 Brackets by status: District of Columbia, Minnesota, Missouri, Nebraska, New Jersey, Rhode Island** (size L; needs 01-P3-1, 01-P2-3, 01-P2-5)
  - Checks: Nebraska's minimum withholding check; New Jersey's rate table letter; Rhode Island's exemption at high income.
  - Built for Minnesota, Missouri, Nebraska, New Jersey and Rhode Island (both years; its 2027 tables have the one-year surtax over $1,000,000). The District of Columbia follows OTR Tax Notice 2022-08, its last guidance: the 2022 rate schedule, the federal allowance of 2022 and the steps of the 2018 booklet. A payroll professional has to confirm that reading.
- **01-P3-7 Brackets with federal W-4 answers or phase-outs: Maine, Montana, New Mexico, North Dakota** (size M; needs 01-P3-1, 01-P2-3)
  - Built for Maine, Montana and New Mexico in both years and North Dakota in 2026. For the reviewer: Maine's revised booklet of August 2026 has a higher standard deduction in its percentage method but still prints the wage bracket tables of the first edition; the percentage method ships. Open: North Dakota in 2027.
- **01-P3-8 Credits and rounding: Arkansas, Delaware, South Carolina, Wisconsin** (size L; needs 01-P3-1, 01-P2-3)
  - Checks: Arkansas income rounded to the middle of its range; Wisconsin on both sides of each deduction step.
  - Built for both years.
- **01-P3-9 Federal tax as a deduction: Alabama, Oregon** (size L; needs 01-P2-3, 01-P2-4, 01-P3-1)
  - Checks: a pay where federal tax is zero, at the cap, and past the phase-out; a second pay in the same period.
  - Built for both years.
- **01-P3-10 California** (size L; needs 01-P2-10, 01-P3-1)
  - Build: Method B with low-income exemption, estimated deductions, standard deduction, tax and exemption credits by status, plus the two supplemental rates.
  - Checks: Method A tables as cells against Method B, with the document's own statement of the expected difference; the worked examples in DE 44.
  - Built for both years.
- **01-P3-11 New York State, New York City, Yonkers** (size L; needs 01-P2-7, 01-P3-1)
  - Build: the exact calculation method with its top-income steps, the city tables, and Yonkers for residents and nonresidents.
  - Checks: residents of the city, of Yonkers and of neither; a nonresident working part of the period in the state.
  - Built for both years, with New York City and Yonkers.
- **01-P3-12 Connecticut** (size L; needs 01-P2-3, 01-P3-1)
  - Checks: each withholding code (A to F), at each step of every phase-out and recapture table.
  - Built for both years.
- **01-P3-13 Maryland with its counties** (size L; needs 01-P2-7, 01-P2-10, 01-P3-1)
  - Checks: every county and Baltimore City; a nonresident; a resident who works in Delaware.
  - Built for 2026, with the counties. Open: 2027.
- **01-P3-14 Puerto Rico, US Virgin Islands, Guam, American Samoa, Northern Mariana Islands** (size L; needs 01-P2-3, 01-P3-1)
  - Build: Puerto Rico's own formula; the US Virgin Islands and Guam from the federal tables, remitted to the territory (`CollectedBy`); the Northern Mariana Islands' own wage tax with its credit against the mirrored federal tax; American Samoa from its own tables. Social Security and Medicare stay federal. A territory whose documents cannot be read stays "not supported". Forms W-2AS, W-2CM, W-2GU, W-2VI and 499R-2/W-2PR are listed as not prepared until asked for.
  - Checks: FUTA charged for Puerto Rico and the US Virgin Islands and, once confirmed, not for the other three; no US federal income tax on the same wages.
  - Built for Puerto Rico, by the period and not cumulatively, and for Guam, the US Virgin Islands and the Northern Mariana Islands. The federal income tax leaves out the work whose employer is registered in a territory (26 U.S.C. 3401(a)(8)), and FUTA leaves out Guam, American Samoa and the Northern Mariana Islands (26 U.S.C. 3306(j)). Open: American Samoa, whose tax office publishes no current table online.

### Phase 4: unemployment, disability, leave

- **Goal:** employer and employee contributions in every jurisdiction.
- **Entry condition:** 01-P2-8, 01-P2-9, except 01-P4-1, which needs only 01-P1-1 and 01-P0-11 and can ship before any state income tax.
- **Exit check:** each program's own rate notice is a source; each has a case under, at and over its wage base.

- **01-P4-1 Unemployment in the states with no income tax: Alaska, Florida, Nevada, New Hampshire, South Dakota, Tennessee, Texas, Wyoming** (size M; needs 01-P1-1, 01-P0-11)
  - Build: a rule per state with the year's wage base, `PayerValue` rate, and the new-employer rate only as a hint in the editor, never as a silent default. Alaska's employee share. Surcharges on the same base as separate tax codes. With it an employer whose people all live and work in one of these states has every payroll tax it must calculate, so this is the first complete result for a user. An employer with people in two states waits for 01-P2-8, and the coverage page says so.
  - Checks: with no assigned rate the run is blocked; wages under, at and over each base; each base against the state's own notice; the sample recipe uses the shipped Texas rule.
  - Built for 2026, and for 2027 where the state has published its base (Alaska, Florida, South Dakota, Wyoming, Nevada, New Hampshire and Texas). Open: Tennessee in 2027.
- **01-P4-5 Unemployment in the other states, DC, Puerto Rico and the US Virgin Islands** (size L; needs 01-P4-1, 01-P2-8)
  - Build: the same for the rest. Employee shares in New Jersey and Pennsylvania. This includes Washington, whose other programs are in 01-P4-3 and 01-P4-4.
  - Checks: all 53 wage bases against the comparison published by the Department of Labor and each state's notice; one state charged for a person who lives in one and works in another.
  - Built. For New Mexico, Rhode Island, Vermont, West Virginia and Wisconsin, 2026 comes from the U.S. Department of Labor's July 2026 publication, without the state's own surcharges. Open: 2027 in the places the coverage page names.
- **01-P4-2 Disability programs: California, Hawaii, New Jersey, New York, Puerto Rico, Rhode Island** (size L; needs 01-P2-9, 01-P4-5)
  - Checks: Hawaii and New York weekly limits; no wage cap where the law removed it; New Jersey's separate employee and employer bases.
  - Built for California, Hawaii, New Jersey, New York, Puerto Rico and Rhode Island.
- **01-P4-3 Paid leave: Colorado, Connecticut, Delaware, District of Columbia, Maine, Maryland, Massachusetts, Minnesota, Oregon, Washington** (size L; needs 01-P2-9, 01-P4-5)
  - Build: with size thresholds, private plans and the employer's choice to pay the employee's share (an employer contribution, not a wage). Maryland from 2027-01-01 and Virginia from 2028-04-01, each once its rate is published.
  - Checks: each size boundary; the wage base where the state follows Social Security's; W-2 box 14a labels for the states that require them.
  - Built for Colorado, Connecticut, Delaware, the District of Columbia, Maine, Maryland, Massachusetts, Minnesota, Oregon and Washington. Open: Virginia, which starts in 2028.
- **01-P4-4 Other statewide wage taxes** (size M; needs 01-P4-5)
  - Build: California training tax; Oregon statewide transit tax and workers' benefit fund; Washington long-term care and workers' compensation per hour; Vermont child care contribution; New Mexico quarterly fee; Massachusetts medical assistance contribution; the New York commuter transportation tax.
  - Checks: per hour amounts; a quarterly fee taken once; the commuter tax by quarterly payroll size and zone.
  - Built, except the health care contribution of Vermont. Massachusetts' medical assistance contribution, COVID-19 recovery assessment and training fund are for 2026.

### Phase 5: local income taxes

- **Goal:** the local taxes an employer must withhold, resolved from an address or set by hand.
- **Entry condition:** 01-P2-10 and the state's phase 3 item.
- **Exit check:** for each family, 20 real public addresses (government buildings) resolve to the right code, and wrong ones say so.

- **01-P5-1 Cities with an earnings tax: Michigan cities, Kansas City, St. Louis, Wilmington** (size M; needs 01-P3-1, 01-P3-6, 01-P3-8)
  - Built for St. Louis, Kansas City, 18 cities of Michigan and, for 2026, Detroit. A resident who works in another taxing city of Michigan gets credit for its tax (`ResidentCreditMaximumShare`). Open: Detroit in 2027, until Treasury posts the year's guide; Big Rapids, Grayling, Lapeer, Hudson and Muskegon Heights, whose own documents don't give the exemption or the rates; Wilmington, whose own pages name no rate.
- **01-P5-2 Indiana counties** (size M; needs 01-P3-2, 01-P2-7)
  - Checks: residence and work county on January 1; a move in March changes nothing until next year; out-of-state residents, with county tax still withheld for one from a reciprocal state.
  - Built.
- **01-P5-3 Ohio school districts and municipalities** (size L; needs 01-P3-4)
  - Build: both school district bases; municipal tax by work place with the rule for occasional days (20 days, to confirm) and a credit choice for the home city. Rates are imported from the state's rate files, not typed.
  - Checks: day 20 and day 21 in one city; a district with the earned income base.
  - Built: school districts, both bases, and municipal tax by the code of the place of work, from the state's rate tables of December 31, 2026. Open: the rates that change on January 1, 2027, once the state lists them; the rule for occasional days and the credit of the home city.
- **01-P5-4 Pennsylvania local taxes** (size L; needs 01-P3-2, 01-P2-7)
  - Build: E18. Earned income tax as the higher of the home resident rate and the work nonresident rate; local services tax per period with its low-income exemption; Philadelphia and Pittsburgh. Rates imported from the state's register by subdivision code.
  - Checks: both directions of the higher-of rule; a services tax at its yearly maximum spread over 26 pays; Philadelphia's mid-year change.
  - Built from the state's register: earned income tax, local services tax, Philadelphia and Pittsburgh's payroll expense tax.
- **01-P5-5 Kentucky, Alabama and West Virginia local taxes** (size M; needs 01-P3-2, 01-P3-5, 01-P3-9)
  - Built for 31 places in Kentucky, and for Birmingham, and Charleston, Huntington, Morgantown, Parkersburg, Weirton and Wheeling in West Virginia. Open: Kentucky's other places and Alabama's other cities.
- **01-P5-6 Regional and employer local taxes: Oregon transit districts, Portland area income taxes and Eugene's payroll tax, Colorado occupational taxes, Newark and Jersey City** (size M; needs 01-P3-4, 01-P3-6, 01-P3-9)
  - Built for TriMet, Lane Transit, the Metro and Multnomah taxes, Denver, Greenwood Village, Newark and Jersey City, Eugene, Glendale, Sheridan and the weekly fees of West Virginia. Aurora's tax ended on January 1, 2025.

### Phase 6: deposits, returns and files (United States)

- **Goal:** every return has its figures, its due date and a file where the agency takes one. A person still files.
- **Entry condition:** 01-P2-1; state items need the states they cover.
- **Exit check:** the reconciliation of A8 passes on the reference company.

- **01-P6-1 Deposit rules and the tax calendar** (size L; needs 01-P0-1)
  - Build: `TaxAgency` on a tax code (who is paid) so a leave agency has its own liability row (G22). Lookback period suggestion for monthly or semiweekly, the 100,000 next-day rule, the 2,500 rule, the 500 FUTA rule, a semiweekly period cut at the quarter's end, federal and state holidays, and each state's deposit schedules as data. Due dates and filings appear on the existing Payroll calendar source and can remind people. Nothing is paid. The deposit form has the date, amount and confirmation number a person needs for EFTPS or the state's site.
  - Checks: the examples in Publication 15 (2027) section 11; a pay date on Friday, October 1, 2027 with a quarter's end inside the period; a holiday Monday. Journey: `Payroll/TaxCalendar`.
  - Built: deposit rules as data per agency, lookback, the next-day rule, holidays, and the due dates on the calendar.
- **01-P6-2 Forms 941 Schedule B, 943 and 944** (size M; needs 01-P6-1)
  - Checks: Schedule B's total equals line 12; a filer moved from 944 to 941; farm workers only on 943.
  - Built.
- **01-P6-3 Corrections: Forms W-2c, W-3c, 941-X and the EFW2C file** (size L; needs 01-P0-6)
  - Build: an amended W-2 filing gives previous and correct amounts per box. 941-X from the difference between two versions of a quarter.
  - Checks: only changed boxes on the W-2c; a changed name or number with no amounts; field table test against the SSA document.
  - Built: Forms W-2c, W-3c and 941-X. Open: the EFW2C file, with 01-P0-6.
- **01-P6-4 State and local W-2 records** (size L; needs 01-P0-6, 01-P2-1, 01-P3-1)
  - Build: the RS record, with a table of each state's variations as data (accepted, required fields, own trailer, due date), and a second W-2 for a third state or locality.
  - Checks: a field table test per state variation; boxes 16 and 17 equal the state's returns; states with no W-2 filing are skipped.
  - Built for the 29 states whose layout could be read, as fields over the RS record of the Social Security Administration, which tax year 2026 didn't change, with a second page of the W-2 for a third state or locality. Open: Arizona, Colorado, Delaware, Louisiana, Massachusetts and Utah (layout not readable), Michigan (takes the federal layout, and its guide doesn't say how the RS record is filled in), Oklahoma (account number format), Idaho, Maryland and West Virginia (the file also carries the yearly return), a file with more than one Ohio school district or Indiana county per person, Indiana's XML. Not sent to any state.
- **01-P6-5 Payroll filings as an e-filing document, and combined returns** (size M; needs nothing)
  - Build: an `IEFileTargetProvider` for payroll filings, with the manual channel first, so a file, its answer and its confirmation number are kept. An `ITaxReturnDataProvider` in Payroll that gives withholding figures to a state's combined return (for example Michigan's sales, use and withholding return). It adds only withholding lines; sales figures come from whoever owns sales.
  - Checks: accepting a submission marks the filing filed; a test submission does not; a combined return has withholding once. Journey: `Payroll/FileByHand`.
  - Built: a payroll filing can be sent through **E-filing** with the manual channel, and a state's combined return can take its withholding from Payroll.
- **01-P6-6 State withholding returns, first group: the states of 01-P3-1 to 01-P3-4** (size L; needs 01-P6-1, 01-P6-5)
  - Build: periodic return and yearly reconciliation as `TaxForm` records, one recipe per state, with a source.
  - Checks: quarterly boxes add up to the yearly form and the state W-2 totals.
  - Built as one recipe per state from the lines of the state's own form. Open: Georgia's G-1003, North Carolina's NC-5 and NC-5Q, and Michigan. A line the records can't tell is typed.
- **01-P6-7 State withholding returns, second group: the other states with an income tax** (size L; needs 01-P6-6, 01-P3-5, 01-P3-6, 01-P3-7, 01-P3-8, 01-P3-9, 01-P3-10, 01-P3-11, 01-P3-12, 01-P3-13)
  - Built the same way, 40 states and the District of Columbia with 01-P6-6 and 01-P6-9. Open: Massachusetts, New Jersey's NJ-927 (only a 2009 draft could be read), Maryland's MW506 and Wisconsin's WT-6 and WT-7.
- **01-P6-8 Unemployment wage files** (size L; needs 01-P4-5, 01-P6-5)
  - Build: two layouts, EFW2-style (RS) and ICESA/NASWA (S records), written as data file formats, with a table of state differences: hours, weeks, occupation code, county, plant. States that take only their own CSV are listed and done as CSV. Start with California, Texas, Florida, New York, Michigan and Washington.
  - Checks: a fixture per state from its document; wages above the base reported as total and excess; a person with no wages in the quarter left out.
  - Built for the six states named here, from each agency's field table. Not tried on any agency's site. Open: the layouts read for other states (their field tables are in `tests/fixtures/tax`).
- **01-P6-9 State unemployment and leave returns** (size L; needs 01-P6-8, 01-P4-3)
  - Built for the 16 states whose unemployment return could be read, alone or combined with withholding. Open: the other states, and the leave returns of Connecticut, Delaware, Maine and Washington.
- **01-P6-10 1099-NEC file for IRIS** (size M; needs 01-P6-5)
  - Build: the XML for the IRS's IRIS intake system from the schemas for the tax year, as a file to upload or a channel to send. The IRS page on its older system (FIRE), updated November 20, 2026, says it no longer accepts returns and that IRIS must be used from January 1, 2027, corrections included. A transmitter code issued for FIRE does not work there.
  - Checks: valid against the IRS schema and business rules; a correction; the IRS's own test scenarios for the year.
  - Built as the CSV file of the taxpayer portal, for tax year 2025. The XML schemas are given only to a signed-in developer, and the 2026 layout is only on the signed-in portal (checked 2027-01-02), so a 2026 file is refused with a message.
- **01-P6-11 Forms 940, 941, 943 and 944 for the IRS e-file system** (size L; needs 01-P6-2, 01-P6-5, and question 2 in section 11 answered yes)
  - Build: XML from the IRS schemas for the tax year, business rule checks, and a channel with test mode.
  - Checks: the IRS assurance test scenarios for the year (Publication 5078), run by the enrolled person.
  - Built through an IRS-authorized filing partner instead of the IRS's own schemas (question 2 in section 11): the TaxBandits module files the four forms through Tax E-Filing, in a feature of its own. All four were tried in TaxBandits' sandbox on 2026-12-31. Amended and final returns aren't covered; phase 10 has the other forms.
- **01-P6-12 New hires list** (size S; needs nothing)
  - Build: a report of hires and rehires with the fields federal law asks for and a due date by state, marked as reported by hand.
  - Checks: a rehire after 60 days is listed; no tax id is shown without the permission.
  - Built.

### Phase 7: Canada in depth

- **Entry condition:** 01-P0-3, 01-P1-4.
- **Exit check:** T4 and RL-1 totals equal the remittances of the year on the Canadian reference employer.

- **01-P7-1 Employees who change province, start late or stop contributing** (size M; needs 01-P1-4)
  - Build: CPP and QPP proration, and the T4127 factors for a person who moves between Quebec and another province.
  - Built (2026-12-30): dates on the `CA` election, the months the maximums are for, and the other plan's contributions counted. Checked against results of the CRA's online calculator (PDOC, version 2026-12-03; `tests/fixtures/tax/CA/2026/pdoc.json`), because T4127 couldn't be read. EI shared between Quebec and another province is our reading: PDOC has no such case.
- **01-P7-2 Commission employees and small bonuses** (size M; needs 01-P1-4)
  - Build: the TD1X and TP-1015.R.13.1 methods, and the special rate for a year's pay under the CRA's limit, once the exact test is read in T4127.
  - Built: TD1X and the small bonus rate, checked against PDOC. Open: TP-1015.R.13.1, which Revenu Québec's site refused, and the CPP exemption by days for a person paid only when they sell.
- **01-P7-3 Employer levies** (size M; needs 01-P1-4, 01-P2-9)
  - Build: Ontario, British Columbia, Manitoba and Newfoundland and Labrador employer health taxes with their exemptions; Quebec labour standards and training contributions.
  - Built: `CanadaLevies`, with every rate and exemption entered by the employer. Open: shipped figures for each province, once someone opens its guide.
- **01-P7-4 Remittance statement and deposit rules** (size S; needs 01-P6-1)
  - Build: the figures of a PD7A and of Revenu Québec's remittance slip, the remitter type suggestion, and due dates moved off weekends and public holidays.
  - Built: `CanadaRemittances`, `CanadaTaxAgencies` in the tax calendar's model. The remitter amounts, the public holidays and whether dates move are entered by the employer, because the T4001 guide couldn't be read. Open: those figures shipped, and the due dates of the provinces' levies.
- **01-P7-5 Record of Employment** (size L; needs 01-P1-4)
  - Build: insurable hours and earnings by period, the last day paid, reasons for separation, and the payroll extract XML version 2.0 for ROE Web.
  - Checks: valid against `PayrollExtractXmlV2.xsd`; weekly, two-weekly and semi-monthly pay; vacation pay paid out.
  - Built: the record, its screens and `RoeXml`. Open: the check against `PayrollExtractXmlV2.xsd`, which couldn't be downloaded. A site can add it under **File schemas**, and each file is then checked.
- **01-P7-6 RL-1 file and T4 corrections** (size L; needs 01-P0-8)
  - Build: RL-1 XML from Revenu Québec's documents; amended and cancelled T4 and RL-1 slips. The T4 file is checked against the CRA's schema.
  - Checks: Revenu Québec's certification cases, run by the registered person. Revenu Québec's site says more than 50 RL-1 slips must be sent online with authorized software.
  - Built: amended and cancelled T4 and RL-1 slips, and the T4 file's report types. Open: the T4 file's check against the CRA's schema (same screen), and the RL-1 file, which needs Revenu Québec's documents for developers, a transmitter number, slip number ranges and the certification.

### Phase 8: keeping it current

- **Goal:** a published change reaches a site before the first pay date it affects.
- **Entry condition:** 01-P1-2. 01-P8-1 can start with the federal and Canadian sources.
- **Exit check:** two rehearsals recorded (01-P8-2).

- **01-P8-1 The watch list** (size M; needs 01-P1-2)
  - Build: a scheduled job outside the product (a repository workflow) that fetches each address in the register, compares the hash, and opens an issue with the document, the text difference and the rules that use it. It runs daily from November to January and weekly otherwise. An address that cannot be reached is itself reported. It never changes a figure.
  - Checks: a changed local copy opens one issue, not two; a moved page is reported as unreachable.
  - Built: `utilities/payroll-tax/watch_sources.py` and its workflow.
- **01-P8-2 Year change and mid-year change, rehearsed** (size M; needs 01-P8-1, 01-P3-4)
  - Build: the written routine: change found, new document in the register, new recipe (or new dated versions for a mid-year change), fixtures extracted by a second agent, tests, review, merge, notice to sites. A script that creates next year's empty recipe with the right ids, dates and source slots.
  - Checks: run it for the 2027 to 2028 federal change with made-up figures, and for one real past mid-year change, such as Ohio's withholding tables of 2026-08-01.
  - Built: the routine in [`new-tax-year.md`](../payroll/new-tax-year.md), the script that starts a year, and the two rehearsals.
- **01-P8-3 Late and retroactive changes** (size M; needs 01-P0-9)
  - Build: when a rule for a past pay date is added or changed, the page of 01-P0-9 opens for the affected employers with the reason. The employer chooses: correct in the next run, a correction run, or leave it. The choice is recorded.
  - Checks: a rate change effective last month; the closed-year rule still refuses changes; a filed 941 shows that a 941-X may be needed.
  - Built.
- **01-P8-4 Delivery of new figures to a running site** (size M; needs 01-P0-4)
  - Build: with the new package installed, a person with the permission gets a page listing new figures per jurisdiction, with a difference to the rules in use, and adds them in one step. Figures a site edited are never overwritten: they are shown side by side.
  - Checks: an edited rate stays; a jurisdiction the employers do not use is not offered. Journey: `Payroll/AddNewYear`.
  - Built: **Payroll tax updates**, with the difference to the rules in use.

### Phase 9: every rule is a recipe

- **Goal:** no tax rule, rate, limit, date or list of an agency is written in C#. The maintainer asked for it on 2026-12-31. A figure or list then changes with a recipe, in the package or imported by a site, and never needs a code change.
- **Entry condition:** none. It touches the files phases 3 to 5 add to, so each item is merged between two states, not beside one.
- **Exit check:** the guard of 01-P9-1 has an empty allowlist, every test of phases 3 to 7 passes with unchanged amounts, and the upgrade rehearsal of 01-P9-9 passes.

What is still in code, checked at `5e9f7795`:

| What | Where | Item |
| --- | --- | --- |
| Fallback CPP and QPP rates | `CanadaWithholdingMethods.cs` | 01-P9-1 |
| Reciprocity agreements | `UnitedStatesReciprocity.cs` | 01-P9-2 |
| The taxes a payer must have a rule for, and the states with unlisted places | `UnitedStatesIncomeTaxCoverage.cs`, `UnitedStatesStateIncomeTax.cs`, `UnitedStatesStateWageTaxes.cs`, `UnitedStatesLocalTaxes.cs`, `CanadaIncomeTax.cs` | 01-P9-3 |
| The lines of each withholding certificate | `UnitedStatesFormW4.cs`, `UnitedStatesStateCertificate.cs`, `UnitedStatesStateCertificates.cs`, `CanadaIncomeTax.cs` | 01-P9-4 |
| Agencies, deposit schedules, lookbacks and holidays; the 2,500 and 100,000 deposit limits; the Canadian agencies and levies | `tax-agencies.json` (built into the assembly), `UnitedStatesTaxHolidays.cs`, `FederalLiabilitySchedule.cs`, `CanadaTaxAgencies.cs`, `CanadaLevies.cs` | 01-P9-5 |
| Garnishment limits and priorities, the 40 hours and the half-time premium of qualified overtime | `GarnishmentDefaults`, `QualifiedOvertime.cs` | 01-P9-6 |
| How a state treats a pay code, tipped occupations, new-hire reporting | `PayCodeStateTreatment.cs`, `UnitedStatesTippedOccupations.cs`, `new-hire-reporting.json` (built in) | 01-P9-7 |
| File layouts and the places of local taxes | `state-w2-files.json`, `state-wage-files.json` and `local-tax-places.csv` (built in), `IrisContractorCsv.cs`, `StateWageSums.cs`, `LocalTaxSuggestionService.cs` | 01-P9-8 |

What stays in code: the arithmetic (one shared formula per method, whose amounts are all parameters of the rule), the names a recipe refers to (tax codes a form reads, parameter keys, field names), and limits of the software itself, such as the longest file. A new kind of calculation is code; a new figure, list or date never is.

Rules for every item:

- Taxation owns 01-P9-2 to 01-P9-4 and Payroll owns the rest. Each concept is a catalog record with dates, a source id and page, a recipe step, a recipe schema, a deployment step and an admin page, built on the same base classes as `IncomeTaxRule`.
- The shipped recipe is the only copy. A migration runs it when the feature is turned on and when a site updates, so a site never has to import something to keep what it had.
- **Missing data stops pay, it never skips a tax.** With no record of the taxes to expect, a pay run stops and says so. An empty list must not read as "no taxes here".
- A record the site edited is never overwritten: it is shown side by side on **Payroll tax updates**.
- The move changes no amount. A test compares the records of the recipe with the C# list before the list is deleted.

- **01-P9-1 The guard and the fallback rates** (size S)
  - Build: a missing rate stops the calculation with the name of the parameter, in place of the 2026 CPP and QPP fallbacks. A test reads the C# of the payroll and taxation projects and fails on a state or province list, or a rate, that isn't on its allowlist. The allowlist starts with the table above and only shrinks.
  - Checks: the Canadian tests give the same amounts; a planted list and a planted rate each fail the guard.
  - Built: `HardCodedTaxRulesRatchetTests` and `CanadaPensionRates`. The guard goes by file, so a list that is still to be moved can get a line for a new state until its item is done. It doesn't see JSON built into an assembly.
- **01-P9-2 Reciprocity agreements** (size M; needs 01-P9-1)
  - Build: a dated agreement record (home, work, certificate, first and last day). The provider reads records in place of `IncomeTaxReciprocityOptions`.
  - Checks: the 60 two-state cases; an agreement that ends on a day applies to a pay date of that day and not the next.
  - Built: `IncomeTaxReciprocity` records, the recipe `payroll-tax-reciprocity-us.recipe.json` (the same 60 agreements as the C# list, compared before it was deleted) and `CatalogRecipeSeeder`, which the next items use to add their records.
- **01-P9-3 The taxes to expect** (size L; needs 01-P9-1)
  - Build: a record per tax with what `IncomeTaxCoverage` holds, plus dates, so a program that starts on a day is expected from that day. The gate, the coverage page, the missing taxes page and the employer's tax choices read records.
  - Checks: the gate's tests; no records stops a pay run; a tax with a future first day is not asked for before it.
  - Built: `IncomeTaxCoverage` records, with the recipes `payroll-tax-expected-us.recipe.json` (258 taxes) and `payroll-tax-expected-canada.recipe.json` (33), written from the C# lists before they were deleted. They have no source id of their own: the document is named on each tax's rules. Programs that started before 2026 have no first day yet.
- **01-P9-4 Withholding certificates** (size L; needs 01-P9-1)
  - Build: a dated certificate record with its fields, choices and labels. Labels in a recipe are translated through the recipe's localized strings. An election already on file keeps its field names.
  - Checks: every certificate shows the same fields in the same order; an election saved before the update reads the same. Journey: `Payroll/StateCertificates`.
  - Built: `IncomeTaxCertificate` records, with the recipes `payroll-tax-certificates-us.recipe.json` (42) and `payroll-tax-certificates-canada.recipe.json` (3), written from the C# field sets before they were deleted. The words of a form are translated with `IncomeTaxCertificate` as their context. A claim to be exempt with no certificate to say when it ends stops the pay (`NoCertificate`).
- **01-P9-5 Agencies, deposits and holidays** (size L; needs 01-P9-1)
  - Build: an agency record with its schedules, lookback, next-day and with-return limits. Holidays are records with a rule (a date, or the nth weekday of a month) and what happens on a weekend. The federal liability schedule and the filing partner read the limits from the IRS record.
  - Checks: the deposit tests; the holidays of 2024 to 2030 are the same days as before.
  - Built: `TaxAgency` and `TaxHoliday` records, the recipes `payroll-tax-agencies-us.recipe.json` (57 agencies, written by script from the JSON they replace, and 13 holidays) and `payroll-tax-agencies-canada.recipe.json` (8). `FederalLiabilitySchedule` and the TaxBandits file read the limits from the IRS record. An agency without a record doesn't stop a pay run, because no pay depends on it: the liabilities page and the federal returns say so. The records have no first or last day, so a changed rule also changes the due dates of past periods.
- **01-P9-6 Garnishments and overtime** (size M; needs 01-P9-1)
  - Build: dated limits per kind of order (percent, protected weekly amount, priority, the support steps), and the hours and premium of qualified overtime.
  - Checks: the garnishment tests; an order that has its own limits keeps them; a new minimum wage changes only orders added after it.
  - Built: `GarnishmentLimit` records and the recipe `payroll-garnishment-limits-us.recipe.json` (7 kinds, checked against the Department of Labor's Fact Sheet #30, except the 25% of a state tax levy, for which federal law sets no percent, and the order among the kinds). The overtime figures are the parameters `QualifiedOvertime.Hours` and `QualifiedOvertime.Premium` of the federal income tax rule, not a record of their own; `QualifiedOvertimeMigrations` adds them to the federal rules a site has.
- **01-P9-7 Pay code treatments, tipped occupations and new hires** (size M; needs 01-P9-1)
  - Build: records for the three lists.
  - Checks: the wage tests of California, New Jersey, Ohio and Pennsylvania; Form 1099-NEC and W-2 occupation codes.
  - Built: `PayCodeStateRule` (7 records, `payroll-state-pay-rules-us.recipe.json`), `TippedOccupation` (72, `payroll-tipped-occupations-us.recipe.json`) and `NewHireReportingRule` (the 12 states and the country's 60 days away, `payroll-new-hire-rules-us.recipe.json`), written by script from the lists they replace. Whether a state rule is also for what the employer puts in is a field of the rule; the code had it for box 12 code W only. A tipped occupation has no first or last day.
- **01-P9-8 File layouts and places** (size L; needs 01-P9-1)
  - Build: W-2, wage and IRIS layouts per year as records, and the places of local taxes as a data file a recipe imports.
  - Checks: every recorded sample file is the same byte for byte.
  - Built: `PayrollFileLayout` (51 records: 43 W-2, 7 wage and 1 Form 1099-NEC layout, in three `payroll-file-layouts-us-*.recipe.json`) and `LocalTaxCodeRule` of Local Tax Suggestions (6 states, 2,945 places, `payroll-local-tax-codes-us.recipe.json`). The sample files the tests write, 61 with the wage sums, were compared before and after the move and are the same byte for byte.
- **01-P9-9 Delivery and upgrade, rehearsed** (size M; needs 01-P9-2 to 01-P9-8)
  - Build: **Payroll tax updates** offers all of these records with their differences. `new-tax-year.md` says which recipe holds what.
  - Checks: a site made with the version before the update, with an employer, elections, an order and a finished pay run, is updated and pays the next period with the same amounts. An edited record stays. Journey: `Payroll/AddNewYear`.
  - Built: `IShippedTaxRecordSource`, registered with `AddShippedTaxRecords`, offers 14 lists on Payroll tax updates. The records a migration adds now keep the recipe's id, which the comparison and a second run of the recipe need. The upgrade was rehearsed on a site from before phase 9, with an employer, elections, two garnishment orders and a paid run: the next period pays the same line by line, and an edited record stays and shows as different. SQL Server was not tried.

### Phase 10: e-file every form a partner takes

- **Goal:** each payroll form this software makes is e-filed through TaxBandits where TaxBandits takes it, and the docs say plainly which ones aren't. The maintainer asked for it on 2026-12-31.
- **Entry condition:** 01-P6-11. The sandbox keys are in the project's cloud environment.
- **Exit check:** every form in the docs is either filed in the sandbox by this software or listed as not possible, with the reason.
- **Where it stands:** of 76 forms, 36 are filed, 9 are unclear and 31 aren't in its documentation. The list is [Which forms can be e-filed](../../../src/CrestApps.Docs/docs/modules/taxbandits.md#which-forms-can-be-e-filed).
- **Personal data:** Forms W-2 and 1099-NEC and the unemployment returns send names, addresses and Social Security numbers to TaxBandits. The file kept with a submission must not hold a full number, and the page says what is sent before a person sends it.
- **API version:** federal forms and New York use 1.7.3, and the other states' returns use 2.0.0. The same sign-in works for both. 1.7.3 can't take several states' returns right, such as Maine's with a balance, and 2.0.0 doesn't document New York's.

- **01-P10-1 The list of what can be e-filed** (size S)
  - Build: the tables in the docs, a test that fails when a shipped form isn't in them or when the first table differs from what the module files, and the same answer on the filing's page: e-file it here, or a link to the agency's site.
  - Checks: a form added without a row fails the test. Journey: `Payroll/TaxBanditsJourney`.
  - Built: the tables, the test, and a line on the **Electronic filing** card when no connected service sends the form. The link to the agency is on the card above it.
- **01-P10-2 Form 945** (size S; needs 01-P10-1)
  - Checks: accepted and rejected in the sandbox.
  - Built: the return by month, by day and below the deposit limit. The sandbox takes and sends all three. Its answers, accepted and rejected, are still to be seen: on January 1, 2027 it answered no return, a Form 941 included.
- **01-P10-3 Form 1099-NEC** (size L; needs 01-P10-1)
  - Build: the form with its state copies, and its corrections. The answer comes for each contractor, federal and state apart.
  - Checks: accepted, rejected for a wrong tax id, and accepted by the IRS but rejected by a state.
  - Built: the federal form, with its answer for each contractor. The sandbox accepted it, accepted it with errors, and rejected it and took it again. The form lists what each contractor was paid for the state of their work site, else of their home. 40 states and the District of Columbia get their copies from a page of their own, and the sandbox accepted each of them. An amended filing goes as corrections, federal and for each state, which the sandbox accepted for 2026, also a second one of the same form. Not sent: a correction of forms filed without TaxBandits, and an original form together with corrections. Still to be seen: a state that rejects a copy.
- **01-P10-4 Forms W-2 and W-3** (size L; needs 01-P10-1)
  - Build: the form with its state records, and the reconciliation TaxBandits files with them (Alabama, Connecticut, Idaho, Maryland, West Virginia). The unclear forms are asked of TaxBandits.
  - Checks: as 01-P10-3, with an employee in two states.
  - Built: the federal forms, with each state's amounts on them, and the kinds of employer and payer of Form W-3 on the employer. The sandbox accepted an employee in two states, and rejected a wrong tax id and a wrong employer number. The reconciliations of Alabama, Connecticut, Idaho, Maryland and West Virginia are filed from their own filing, each with the state's copies, and the sandbox accepted all five. The copies of 35 other states are sent from a page of their own for each state, and the sandbox accepted each of them. California and New York take none through TaxBandits. Not sent: the public retirement contributions of Kansas and Maine, which Payroll doesn't tell apart.
- **01-P10-5 Corrections: Forms 941-X and W-2c** (size L; needs 01-P10-4)
  - Build: from the amended filing Payroll already makes. Try 941-X for 2025 and 2026 first, because TaxBandits' pages disagree on the years.
  - Built: Form 941-X from an amended Form 941, with its questions on the **Electronic filing** card. The sandbox took and sent it for 2025 and 2026; its answers are still to be seen. Not sent: a correction of the employer's share alone, reclassified workers and an amended Schedule B. Form W-2c goes to the Social Security Administration from the amended Forms W-2, and to 18 states from a page for each. The sandbox took and sent those for 2025 and refused 2026, which TaxBandits doesn't take yet; its answers are still to be seen. Not sent: a changed social security number, and an original form for someone new.
- **01-P10-6 State withholding returns** (size L; needs 01-P10-1)
  - Build: Alabama, Arizona, Connecticut, District of Columbia, Georgia, Iowa, Maine, Minnesota, North Carolina, Oklahoma, Pennsylvania, South Carolina, Vermont, Virginia, and New York's combined return.
  - Checks: accepted, a wrong account number and a return already filed, for each.
  - Built: all 15, also Minnesota's yearly return and South Carolina's for the fourth quarter, each from its own filing. Liability by pay day and the amounts of each employee are read from the pay runs as the form is sent. The sandbox took and sent every shape, and each was read back, because 2.0.0 ignores unknown names without an error. Its answers are still to be seen. What TaxBandits can't take of a return, such as an overpayment of Alabama, is a problem on the page and in the docs.
- **01-P10-7 State unemployment returns with wages** (size L; needs 01-P10-6)
  - Build: Alaska, California (combined), Florida, Illinois, Maine, Pennsylvania and Vermont. Vermont needs the employer to approve TaxBandits first. TaxBandits also takes states whose form Payroll doesn't make yet; each is added with its form.
  - Checks: the sandbox takes each, with and without wages. Journey: `Payroll/TaxBanditsJourney`.
  - Built: all seven, from the filing and the pay runs. The pay profile got the occupation, work area and gender that Alaska and Vermont ask for, and the recipe of Pennsylvania's form the wages of a credit week. Vermont's approval is asked for when TaxBandits refuses to send. The sandbox took and sent each one; its answers are still to be seen. Not possible: Florida without wages, the lower contribution of a small employer in Illinois, and Maine without a payroll processor license.

**Count:** 93 items: 13 S, 39 M, 41 L. Phase 0: 14. Phase 1: 6. Phase 2: 10. Phase 3: 14. Phase 4: 5. Phase 5: 6. Phase 6: 12. Phase 7: 6. Phase 8: 4. Phase 9: 9. Phase 10: 7.

## 7. Tests

### 7.1 For every item

- Follow "Testing Practices" and "UX Review and Browser Testing" in [`AGENTS.md`](../../../AGENTS.md). An item with a screen ships its Playwright journey (named in the item, in a new `Payroll` folder of [`tests/CrestApps.OrchardCore.PlaywrightTests`](../../../tests/CrestApps.OrchardCore.PlaywrightTests)), the UX checklist, screenshots, and both manuals.
- Figures come from the shipped recipe, imported through the real recipe step. A test never repeats a rate in code beside the recipe it checks.
- Every tax test names its source id and page.

### 7.2 Scenarios across items

- **Dates:** the last pay of a year, the first pay of the next, a period that spans both, a pay date on a mid-year change and the day before.
- **Frequencies:** weekly, every two weeks (26 and 27 pays), twice a month, every four weeks, monthly, quarterly.
- **Year totals:** 200 generated people paid for a full year; for each tax, the sum of the pays against the tax on the year, within the rounding the method allows.
- **Same period twice:** a bonus paid alone, a correction, a void and a new pay.
- **Two states, 60 cases:** every reciprocal pair in one direction with and without the certificate (30 pairs, some covered in both), New York with New Jersey, Connecticut and Pennsylvania, DC with Maryland and Virginia, a no-tax state with a taxing one in both directions, a move, and two work states in one period.
- **Properties:** withholding never goes down when pay goes up, except where the published table does; never below zero; more allowances never raise the tax; a zero pay gives zero.

### 7.3 Checks builders do not see

- Held-back cases per jurisdiction (section 5.6), run by S4 on each merge to `main` and before a release.
- Planted defects, one per family: a bracket limit off by one, a credit applied before annualizing, last year's wage base, a reciprocity pair with no certificate, a zero-tax line dropped. The public tests must catch at least 95% of them. A defect that gets through becomes a new test class.
- A reviewer who built nothing in the item picks five random figures and finds them in the source document.

### 7.4 What tests cannot show

An agency's calculator can be wrong or late. A table cell proves the common case, not a rare rule in the text. Whether a person is covered by a state, exempt, or tipped in a listed occupation is a fact a person must supply.

## 8. Risks and the hardest part

**Hardest part:** multi-state work (01-P2-6 to 01-P2-8) and the local taxes of Pennsylvania and Ohio. State formulas are published and can be compared cell by cell. Where a wage is taxed depends on facts, law and certificates, with few official test cases.

| Risk | What we do |
| --- | --- |
| A wrong figure looks right | Two separate readings, all cells, held-back cases, and the level shown to the user |
| The yearly duty is larger than expected | The watch list and generated recipes; a jurisdiction can go back to "not supported" and block, which is honest |
| Agencies publish late (some in late December or after January 1) | The gate blocks. The employer may mark an exception, or keep last year's rule by extending its date with a reason. 01-P8-3 corrects later |
| The gate stops a real payday | It names the tax and links to the fix; an exception needs one form; the federal figures ship the same day, and old rules can be extended by hand |
| New fields change old results | Requests without them must give the same results; golden files are the guard |
| Documents move or have terms that forbid copies | Keep the hash and the figures, not the file; the watch list reports moved pages |
| Hosts cannot be reached from the build environment | Section 9 lists them; no figure is entered from a vendor's page |
| Size of data (thousands of local codes) | Imported from official files into `TaxJurisdiction`, not shipped as one recipe |

## 9. What needs a person

| What | Who | Blocks | What can go on without it |
| --- | --- | --- | --- |
| Allow the source hosts in the build environment (list below) | The maintainer | 01-P0-3, 01-P0-6, all of phases 3 to 5 | Federal work: `www.irs.gov` answers from this environment |
| Read the 2027 federal and Canadian figures against the publications before the first live pay | Someone who runs payroll | Trust in live 2027 pays, not the merge | Everything else |
| SSA Business Services Online account, and an AccuWage Online run of the EFW2 file | The employer who files | Filing the file; A9 | The file and its field tests |
| Review by a payroll professional for level "Reviewed" | A certified payroll professional or a tax adviser, per state | The "Reviewed" level only | "Checked" |
| IRS e-file application to become a software developer and transmitter (Publication 3112 says approval may take up to 45 days and includes a suitability check of the people named) and a software id per form family and year | The business that will transmit | 01-P6-11's last step | XML and business rule checks |
| IRIS transmitter control code | The business that files 1099s | Sending; not writing the file | 01-P6-10's file |
| Accounts at state agencies for test uploads (each state separate) | An employer in that state | Test upload of W-2 and wage files | Field tests from the documents |
| The January 2027 T4127 and the 2027 TP-1015.F as files (asked for; their hosts refuse this environment) | The maintainer | 01-P0-3, and with it Canadian pay dates in 2027 | The United States items; the gate |
| Revenu Québec partner registration and a certification number per tax year | The business that supplies the software | 01-P7-6's last step | The XML and its tests |
| Service Canada ROE Web account | A Canadian employer | A test upload | The schema check |
| Entering cases from PDOC, WebRAS and state calculators that need a browser | The person who writes sealed cases, not a builder | A5 for those jurisdictions | Cells and examples |
| Legal wording of the notice shown with tax features | The maintainer with a lawyer | A public claim of support | Development |

**Hosts a builder needs.** From this environment on 2026-12-28, `www.irs.gov` answered and the documents quoted here were downloaded from it. `www.ssa.gov` and `www.revenuquebec.ca` refused the request (403). All others tried were refused by the environment's network settings.

- Federal and shared: `www.irs.gov`, `www.ssa.gov`, `www.dol.gov`, `oui.doleta.gov`, `www.federalregister.gov`, `www.ecfr.gov`, `www.eftps.gov`.
- Canada: `www.canada.ca`, `apps.cra-arc.gc.ca`, `www.revenuquebec.ca`.
- Revenue agencies: `www.revenue.alabama.gov`, `azdor.gov`, `www.dfa.arkansas.gov`, `edd.ca.gov`, `tax.colorado.gov`, `portal.ct.gov`, `revenue.delaware.gov`, `otr.cfo.dc.gov`, `dor.georgia.gov`, `tax.hawaii.gov`, `tax.idaho.gov`, `tax.illinois.gov`, `www.in.gov`, `revenue.iowa.gov`, `www.ksrevenue.gov`, `revenue.ky.gov`, `revenue.louisiana.gov`, `www.maine.gov`, `www.marylandcomptroller.gov`, `www.marylandtaxes.gov`, `www.mass.gov`, `www.michigan.gov`, `www.revenue.state.mn.us`, `www.dor.ms.gov`, `dor.mo.gov`, `mtrevenue.gov`, `revenue.nebraska.gov`, `www.nj.gov`, `www.tax.newmexico.gov`, `www.tax.ny.gov`, `www.ncdor.gov`, `www.tax.nd.gov`, `tax.ohio.gov`, `oklahoma.gov`, `www.oregon.gov`, `www.pa.gov`, `tax.ri.gov`, `dor.sc.gov`, `tax.utah.gov`, `tax.vermont.gov`, `www.tax.virginia.gov`, `tax.wv.gov`, `www.revenue.wi.gov`, `hacienda.pr.gov`.
- Leave and unemployment agencies with their own site: `famli.colorado.gov`, `ctpaidleave.org`, `paidleave.maryland.gov`, `paidleave.mn.gov`, `paidleave.oregon.gov`, `esd.wa.gov`, `paidleave.wa.gov`, `www.lni.wa.gov`, `dol.ny.gov`, `www.twc.texas.gov`, `floridajobs.org`, `ui.mn.gov`, plus each remaining state's labor agency, added to the register in 01-P4-1.

Host names not listed in the check above are from memory and are confirmed when the register is filled. They are asked for per phase, not all at once.

## 10. Dependencies and shared work

- **S3 Reference company** (project 04): A8 needs staff in at least 12 states, one Quebec and one Ontario employee, a contractor, a tipped employee, one who moves state and one with a garnishment. Phase 6's exit check waits for it; its items do not.
- **S4 Sealed checks** (project 02): 01-P1-5 supplies the tax case format. Until S4 exists, held-back cases are kept by someone who builds nothing here, and only the score is written in the pull request.
- **S5 Dated legal rules:** the "ended means stop" pattern is built here first (01-P0-1 and 01-P0-11). Project 07 has its own rules in its own owner and shares only the pattern. No common type.
- **S6 Ledger feed** (project 10): payroll taxes reach the ledger through project 10's payroll source (10-P4-1), which reads statement lines by the same rule as the existing Payroll Journal data set, so this project adds no event type. New zero lines and new agencies must not create entries; 01-P2-1 and 01-P6-1 test that on the data set, and the result holds for the ledger.
- **S1 Databases:** the migrations of 01-P2-1 and 01-P2-8 run on all three databases and in the upgrade rehearsal.
- **PR #1711** (Canadian direct deposit) adds a bank file for Canadian net pay. It touches Payroll's payment startup, one line of its payment methods and the Canadian payroll manual, not taxes, slips or remittances. Nothing here plans it again.
- **PR #1706** moves background work to jobs, including Taxation's return startup. 01-P0-4 follows whichever is on `main` when it starts.
- **PR #1319 and PR #1558** edit some Payroll and Taxation views, controllers and startups. Rebase; no design conflict found. PR #1558 replaces the row repeater used by the employer cards; 01-P0-11 adds a card, so it uses whichever repeater is on `main`.

## 11. Open questions

| # | Decision needed | Recommendation | If nobody answers |
| --- | --- | --- | --- |
| 1 | May an employer continue when a rule is missing? | Yes, with a named exception, a reason and a last day (section 5.2) | Built as recommended |
| 2 | File 94x forms electronically from the software? | Not yet. Prepare the figures; most small employers can type them. Decide after one full year of correct figures, because it needs enrolment and yearly testing by a business | 01-P6-11 is not started |
| 3 | Which states first after the pattern? | 01-P4-1 first (eight states complete with one item), then Michigan, Virginia and Massachusetts (01-P3-1, 01-P3-15), then by family as in phase 3, since each family shares code and review. If real users wait on a state, move its item up | The recommended order |
| 4 | Is every local tax in scope? | Yes for the families in phase 5. A local tax with no official machine-readable rates stays manual entry | As recommended |
| 5 | The payroll sample: keep a Texas unemployment rule in it for 2027? | Yes. The Texas wage base of 9,000 is set by statute and does not change from year to year (Texas Workforce Commission), and the 01-P0-2 commit moves the rule's last day to 2027-12-31. 01-P4-1 still checks it against the agency's notice | The sample carries the rule through 2027 |
| 6 | Round federal withholding to whole dollars? | No. Publication 15-T allows it if used consistently; cents are exact and already used | Cents |
| 7 | Who is the named payroll professional for "Reviewed"? | Engage one before advertising any state | Level "Checked" is the highest shown |
| 8 | Who owns the yearly routine (phase 8) from November to January? | One named person, with agents doing the reading | The gate protects payroll, but new figures may arrive late |
| 9 | Block US and Canadian employers who never added the shipped rules? | Yes, in the second pull request, with an exception they can record. An employer who works out taxes elsewhere must act once after the update | Built as recommended |

### Answers of 2026-12-30

The maintainer answered the questions that were still open. Where an answer differs from the table above, the answer counts.

- **Merging.** The pull request waits until #1319 is merged, then takes `main` in. The remaining items go into the same pull request.
- **Proof of a figure.** Only the agency's own document, read twice and compared with its printed tables or examples. A vendor's page is only used to notice a mistake. A draft doesn't ship until it is final.
- **Two official documents disagree.** The law wins, then the newest document, then the formula over the printed table. Each case is recorded for the reviewer.
- **Electronic filing of 94x forms (question 2).** Yes, as an option, through an IRS-authorized partner and not as a transmitter of our own. Payroll talks to a general filing-partner contract. TaxBandits is the first implementation, in a feature of its own, so another partner can be added later without changing Payroll. Its support for Forms 943 and 944 still has to be checked.
- **Local taxes of an address.** The software suggests them from the full address, never from the ZIP code alone, and a person confirms. The lookup uses the U.S. Census geocoder, in a feature that is off by default because it sends home addresses outside the site. Built as **Local Tax Suggestions** for Ohio, Pennsylvania, Indiana and Maryland, and checked with 25 public buildings; city rules of their own are listed, not applied.
- **Order (question 3).** Canada 2027, Colorado, Massachusetts and Michigan, then the other missing income taxes, unemployment, and cities.
- **RL-1 file.** Waits for an employer in Quebec, because Revenu Québec certifies the software each year.
- **Reviewer and owner (questions 7 and 8).** A certified payroll professional signs off before any state is advertised. The maintainer owns the yearly update.

### Answer of 2026-12-31

- **Tax rules are data.** Nothing an agency decides stays hard-coded: it is replaced with recipes (phase 9).
- **E-filing.** Every supported form is e-filed through TaxBandits where that is possible. The docs list what can and what can't be e-filed (phase 10).

## 12. Assumptions and what was not verified

- Two things in section 2.2 were run (they are named there): the federal recipe on both days, and a pay run up to approval. The rest of this plan, including Canada, payment, forms and the Correct for 2027 column, comes from reading the code and from a script with the same arithmetic.
- The cell comparisons in section 5.6 used a script that repeats the method, not the shipped class.
- Opened and quoted: IRS Publications 15-T (2026 and 2027), 15 (2027), 3112, 5078 (Rev. 12-2025), 1474 (Rev. 4-2026), the 2026 General Instructions for Forms W-2 and W-3, the 2026 Schedule A (Form 940) and the 2026 Instructions for Form 940.
- Not opened: any state document, SSA's EFW2 specification, T4127 and TP-1015.F for 2027, Revenu Québec's page of 2027 changes, the Department of Labor's credit reduction notice, IRIS schemas and ROE specifications. What is said about them comes from search results and is marked "reported" or "to confirm".
- Section 5.4 is a planning map, not a reference. The reciprocity pairs, program lists, document names, local tax lists and families need confirmation row by row. Search results on the "convenience" rule disagree with each other.
- Colorado's change to brackets from 2027-01-01 (Amendment 87), Maryland's leave contributions from 2027-01-01, Virginia's from 2028-04-01, South Carolina's 2027 rates, Ohio's tables of August 2026 and Washington's income tax from 2028 are reported in search results, several from the agency's own site. None of the documents was opened.
- A second reader checked every 2027 federal figure in this plan against the IRS publications on 2026-12-28, ran the cell comparison again for both years with the same counts, and checked the table in section 5.4 for obvious errors only.
- The unconfirmed Canadian figures of 2026 listed in the payroll plan are still unconfirmed.
- A review on 2026-12-28 added G30, G31, E18 and 01-P0-14 from the code and IRS Publications 15, 15-T (2027) and 1099 (2026). 26 U.S.C. 3406(b)(6) was not opened.
- The number of items assumes six states need a class of their own. If the formula method covers fewer states than expected, items 01-P3-5 to 01-P3-8 split.
