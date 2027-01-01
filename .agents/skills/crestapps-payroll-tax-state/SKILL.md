---
name: crestapps-payroll-tax-state
description: Skill for adding or updating payroll tax figures in CrestApps Orchard Core. Use when a state's, city's or program's withholding, unemployment, disability, leave or local tax rules are added, corrected or moved to a new year.
license: Apache-2.0
metadata:
  author: CrestApps Team
  version: "1.0"
---

# CrestApps Payroll Tax: States and Local Places

Figures decide people's pay. Every one comes from the agency's own document, and a missing one stops the pay run. Never enter a figure from memory, a vendor or a search result.

## Where things are

| What | Where |
|---|---|
| Recorded income tax figures, certificate, reciprocity | `tests/fixtures/tax/US-XX/facts.json` |
| Unemployment, disability, leave, other wage taxes | `tests/fixtures/tax/US-XX/programs.json` |
| Local taxes and their lists by code | `tests/fixtures/tax/US-XX/local.json`, `<year>/*.csv` |
| Printed tables and worked examples | `tests/fixtures/tax/US-XX/<year>/cells.csv`, `tables.json`, `examples.json` |
| The register of documents | `tests/fixtures/tax/sources.json` (generated) |
| Generators | `utilities/payroll-tax/build_state_recipes.py`, `state_programs.py`, `build_source_register.py` |
| Shipped rules (generated, never edited by hand) | `src/Modules/CrestApps.OrchardCore.Taxation/Recipes/income-tax-us-xx-<year>.recipe.json` |
| Who a tax is paid to, deposit due dates and limits | `src/Modules/CrestApps.OrchardCore.Payroll/Recipes/payroll-tax-agencies-us.recipe.json` |
| Garnishment limits | `src/Modules/CrestApps.OrchardCore.Payroll/Recipes/payroll-garnishment-limits-us.recipe.json` |
| Pay a state counts differently | `src/Modules/CrestApps.OrchardCore.Payroll/Recipes/payroll-state-pay-rules-us.recipe.json` |
| Days to report a new hire | `src/Modules/CrestApps.OrchardCore.Payroll/Recipes/payroll-new-hire-rules-us.recipe.json` |
| Layout of a state's W-2 file | `src/Modules/CrestApps.OrchardCore.Payroll/Recipes/payroll-file-layouts-us-w2.recipe.json` |
| Layout of a state's wage file (generated) | `src/Modules/CrestApps.OrchardCore.Payroll/Recipes/payroll-file-layouts-us-wages.recipe.json` |
| Local tax codes of an address (generated) | `src/Modules/CrestApps.OrchardCore.Payroll.LocalTaxes/Recipes/payroll-local-tax-codes-us.recipe.json` |
| Tipped occupations | `src/Modules/CrestApps.OrchardCore.Payroll/Recipes/payroll-tipped-occupations-us.recipe.json` |
| Certificate fields of each state | `src/Modules/CrestApps.OrchardCore.Taxation/Recipes/payroll-tax-certificates-us.recipe.json` |
| The state formula's steps and their names | `UnitedStatesStateFormulaKeys` |
| Taxes a site is expected to have | `src/Modules/CrestApps.OrchardCore.Taxation/Recipes/payroll-tax-expected-us.recipe.json`, with a first day for a tax that starts later |

## Steps

1. Read the document for the year (`pdftotext -layout`) and record its address, edition, pages and SHA-256.
2. Record the figures with their pages. A gap is written in `gaps`; it is not filled with last year's figure.
3. Map the document's steps to the state formula. Add a step to the formula only when no existing one does it, and never a branch on a state's name.
4. Run the generators. They fail when a rule names a document that isn't in the register.
5. Have someone who did not build the rule record the printed tables and examples. Run `TaxTableCellTests`, `StateWorkedExampleTests`, `StateWageTaxTests`, `StateLocalTaxTests` and `ShippedTaxRuleSourceTests`.
6. An amount that differs is explained in `cells.json` or `examples.json` with the page, or the rule is wrong.
7. Name the state, the year and what is missing in the changelog and `docs/modules/taxation.md`.

## Rules

- The employer's own rates (unemployment, assigned leave rates) are never shipped: `PayerValue` says the employer enters it, and `NewPayerValue` is only a hint on the employer's page.
- A tax with a surcharge or an employee's share has a tax code for each.
- Every shipped rule ends on December 31, so next year stops instead of using old figures.
- One rule holds a state's whole list of counties or districts, by code (`LocalRate.Code` and its relatives in `IncomeTaxLocalCodes`).
- The year change and the mid-year change follow `docs/engineering/payroll/new-tax-year.md`.
