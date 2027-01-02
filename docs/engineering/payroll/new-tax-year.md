# When payroll tax figures change

What to do when an agency publishes new figures: for the next year, or in the middle of one. Two people do it: one enters the figures, another records the agency's own tables and examples. Neither sees the other's work until the tests compare them.

## 1. A change is found

- The **Payroll Tax Sources** workflow (`.github/workflows/payroll_tax_sources.yml`) reads the documents of the register daily from November to January and weekly otherwise. It opens an issue labeled `payroll-tax-source` for each changed document, with the difference and the rules that use it.
- Documents it can't read are listed in one issue. Open those by hand in November, December and January, and in June for July 1 changes.
- Only the agency's own document counts. A vendor's page or a news article is a reason to look, not a source.

## 2. Record the document

1. Download it and note its address, edition, pages and SHA-256 (`sha256sum`). The file itself is not committed.
2. A state or city: add the document to `sources` in `tests/fixtures/tax/<jurisdiction>/facts.json` (income tax) or `programs.json` (unemployment, disability, leave and other wage taxes), and the figures with the page of each. The old version gets the day before the new one as its `effectiveTo`.
3. Never copy a figure forward because it did not change last time. If the document for the year is not out, record nothing: the pay run stops and says which rule is missing, which is what should happen.
4. Run `python3 utilities/payroll-tax/build_source_register.py`.

## 3. Make the recipe

- **A state:** add the year to `YEARS` in `utilities/payroll-tax/build_state_recipes.py` and run it. A mid-year change gives two versions of the rule in the same recipe, each with its own id and dates.
- **The federal rules or Canada:** `python3 utilities/payroll-tax/start_year.py united-states 2028` writes a recipe with the same taxes, new ids and dates, and every figure empty. It lists what to fill in. An empty figure is refused on import. A tax that changed within the year keeps a rule for each part of it: when the new year has no such change, keep one rule for the whole year.
- **Everything else an agency decides** is in one of the recipes below. When it changes, give the record its last day or year and add a new record with an id of its own. Edit the record only when it was wrong, or has no dates.

| What changes | Recipe, under `src/Modules` |
|---|---|
| A withholding certificate's lines | `CrestApps.OrchardCore.Taxation/Recipes/payroll-tax-certificates-us` or `-canada` |
| A tax that starts or ends | `CrestApps.OrchardCore.Taxation/Recipes/payroll-tax-expected-us` or `-canada` |
| An agreement between states | `CrestApps.OrchardCore.Taxation/Recipes/payroll-tax-reciprocity-us` |
| An agency, its due dates and deposit limits, a legal holiday | `CrestApps.OrchardCore.Payroll/Recipes/payroll-tax-agencies-us` or `-canada` |
| A garnishment limit | `CrestApps.OrchardCore.Payroll/Recipes/payroll-garnishment-limits-us` |
| Pay a state counts differently | `CrestApps.OrchardCore.Payroll/Recipes/payroll-state-pay-rules-us` |
| Days to report a new hire | `CrestApps.OrchardCore.Payroll/Recipes/payroll-new-hire-rules-us` |
| A tipped occupation | `CrestApps.OrchardCore.Payroll/Recipes/payroll-tipped-occupations-us` |
| The layout of a W-2, wage or 1099 file | `CrestApps.OrchardCore.Payroll/Recipes/payroll-file-layouts-us-w2`, `-wages` (generated) or `-1099` |
| Places and codes of local taxes | `CrestApps.OrchardCore.Payroll.LocalTaxes/Recipes/payroll-local-tax-codes-us` (generated) |

- Never edit the figures of a recipe that shipped, except to correct a mistake. A correction keeps the rule's id, so sites get it as a difference to accept.

## 4. Prove it

1. Someone else records the tables the agency prints (`<year>/cells.csv`, `tables.json`) and its worked examples (`<year>/examples.json`), by script, and counts them.
2. Run the tests named `*Tax*` in `tests/CrestApps.OrchardCore.Tests`. Every printed amount must match, or be listed with its reason in `tests/fixtures/tax/cells.json` or `examples.json`. Never change a rounding rule to make an amount match without the document saying so.
3. `python3 -m unittest discover -s utilities/payroll-tax/tests` checks the tools.
4. The rule's evidence says what was done: `Entered`, `Compared` when tables or examples match, `Checked` when cases kept from the builder match too, `Reviewed` when a payroll professional signed it off.

## 5. Tell the sites

- The changelog names each jurisdiction and year, and what is still missing.
- A site gets the figures with the new package. **Commerce > Taxation > Payroll tax updates** offers them for the places its employers use, and the lists of the other recipes above. A rule the site changed itself is shown side by side and never replaced on its own.
- A change for a pay date in the past: the site's **Payroll > Missing taxes** page lists who was affected.

## Rehearsals

`utilities/payroll-tax/tests/test_start_year.py` runs both on every build:

| Rehearsal | What it does |
|---|---|
| The federal change from 2027 to 2028, with made-up figures | Starts the year, checks that no 2027 figure or source is left, fills every figure and compares the result with the year before |
| Ohio's withholding tables of August 1, 2026 | Builds 2026 and checks that the first version ends on July 31 and the second starts the next day |
