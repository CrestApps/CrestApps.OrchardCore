# Payer-assigned tax values plan

Status: approved 2026-12-01 with every recommendation in section 7; built on the branch `ma/payroll-company-records-ui-d40989` (section 8).

## 1. Why

A company's tax registration carries one dated **Rate %** (`EmployerTaxRegistration.Rates`). Taxation reads it for a rule that has **Use the payer's own rate** (`IncomeTaxRule.RateFromRegistration`), through `IncomeTaxRegistration.Rate` on the request. The calculation stays in Taxation, which is right, but the value has three limits:

1. **Only a percent.** Agencies also give employers values that are not a percent. Canada's reduced EI employer rate for an approved wage-loss plan is a multiplier below 1.4, and today `ShareMultiplier` 1.4 is fixed on the `CA-EI-ER` rule, so such an employer can't be paid correctly.
2. **One value per registration.** `IncomeTaxRulesProvider.RegistrationFor` matches the collecting jurisdiction, then the category. Two employer-rated taxes with one agency and one category (unemployment and a separately rated surcharge, say) both read the same number.
3. **A Rate column on every registration.** Most registrations never feed a rate, such as a CRA withholding account or a state income tax account. That makes the Company page confusing.

## 2. Who owns what (building blocks)

| Concept | Owner | Why |
| --- | --- | --- |
| The tax, its method, its default rate or multiplier, and **whether each payer has its own value** | **Taxation Income Tax** (`IncomeTaxRule`) | Taxation already owns the rules and the calculation. It names no consumer: it says "payer", never "employer". |
| The value a payer was given, by tax code and date | **The payer's module**, here **Payroll** (`Employer`) | The value is the company's own data. It travels with the employer in recipes and deployments, follows the per-employer payroll permissions (a clerk of one company sets its unemployment rate), and doesn't need **Manage income tax rules**, which is security critical and admin-only. |
| Passing the values to the calculation | **Taxation**'s neutral `IncomeTaxRequest` | Any module that pays income can send them, the same way it sends elections today. |
| The account with the agency (jurisdiction, agency, account id, deposit schedule, taxes covered) | **Payroll** (`EmployerTaxRegistration`), unchanged | The filings read the account ids. |

Considered and not chosen:
- **A payer-value store in Taxation, keyed by `PayerId`.** It would split the employer's data across two exports and leave orphans when an employer is deleted. It would also need its own per-payer permissions, all for one consumer. The reuse ladder says to extract it when a second module pays income.
- **Reusing `MerchantTaxRegistration`.** It is the site's single merchant's sales tax nexus with its filing schedule. It is not a per-payer record.

## 3. The design

### 3.1 Taxation

- `IncomeTaxRule.PayerValue` is an open string, with constants in `IncomeTaxPayerValueKinds`:
  - empty: the rule's own amounts always apply (today's default)
  - `Rate`: the payer's percent replaces `Rate` (Percentage method)
  - `Multiplier`: the payer's multiplier replaces `ShareMultiplier` (ShareOfTax)
- `PayerValue` replaces `RateFromRegistration`. The kind is a string, so a per-hour kind can come later without a schema change (section 6).
- `IncomeTaxRequest.PayerValues` is a list of `IncomeTaxPayerValue { TaxCode, Value }`, already resolved to the pay date by the caller.
- The provider looks the value up by the rule's `TaxCode`:
  - when the payer has one, it replaces the rule's amount (`WithRate` / a new `WithShareMultiplier`)
  - when the payer has none, the rule's own amount applies
  - when the rule has no amount either, the rule is skipped with today's warning
  - the tax code stays the same across the yearly copies of a rule (`US-TX-SUI` in 2026 and 2027), so a value outlives the yearly recipe
- `IncomeTaxRegistration.Rate` and `RegistrationFor`'s rate use go away. `Registrations` stays for `RegisteredJurisdictions` and the account ids.
- Editors:
  - The Flat rate editor's checkbox becomes **Each payer has its own rate**. The rate field turns into the default for payers without one.
  - The Share of another tax editor gains **Each payer has its own multiplier**.
  - The rule list shows a "Payer's rate" or "Payer's multiplier" tag.
- Validation: a `Rate` kind needs the Percentage method, and a `Multiplier` kind needs ShareOfTax.
- Compatibility:
  - A Taxation data migration sets `PayerValue = Rate` on stored rules that have `RateFromRegistration`.
  - The `IncomeTaxRules` recipe step and its schema still accept `RateFromRegistration: true` and read it as `Rate`.
- Recipes:
  - The Canada 2026 recipe gives the Quebec health services fund `PayerValue: Rate`, with 1.65 as the default.
  - `CA-EI-ER` and `CA-EI-QC-ER` get `PayerValue: Multiplier`, with 1.4 as the default.
  - The payroll sample's Texas SUI gets `PayerValue: Rate`.

### 3.2 Payroll

- `Employer.TaxValues` is a list of `EmployerTaxValue { TaxCode, Values: IList<DatedValue { EffectiveFrom, Value }> }`, with a `ValueOn(day)` helper. `EmployerTaxRegistration.Rates` and `DatedRate` go away.
- The employer handler checks:
  - one entry per tax code
  - a first day on every value
  - no two values on the same day
  - a value from 0 to 100 when the rule's kind is `Rate`, and more than 0 when it is `Multiplier`
  - a value for a tax code no rule knows is kept, but flagged on the page (section 3.3)
- The taxes step sends `PayerValues = TaxValues.Select(v => (v.TaxCode, v.ValueOn(PayDate)))` and stops setting `IncomeTaxRegistration.Rate`.
- Data migration: for each employer and each registration with `Rates`:
  - find the rules (any year) with `RateFromRegistration` that `RegistrationFor` would have matched to that registration, meaning the same collecting jurisdiction and its category or no category
  - copy the dated rates to `TaxValues` under each matching tax code
  - log what was moved
  - rates with no matching rule: see decision 2
- Recipes and deployments:
  - The `Employers` step and its schema gain `TaxValues`.
  - The step still accepts a registration's `Rates` and maps them the same way as the migration, so recipes exported before the change keep importing.
  - The deployment writes only the new shape.
  - The sample recipe moves the Texas 2.7 to `TaxValues` under `US-TX-SUI`.

### 3.3 The Company page

- The **Tax Registrations** table loses **Rate %** and **Rate from**. Its columns become Jurisdiction, Agency, Account id, Deposits, Taxes.
- A new **Assigned Rates** card lists the taxes the company is asked for. These are the rules that have a `PayerValue`, are in effect today or later, and are collected by one of the company's registered jurisdictions. Registering `US-TX` makes Texas SUI appear.
- Each tax shows:
  - its name and code, and the kind ("Rate %" or "Times")
  - the rule's default as a placeholder
  - the dated values, the latest first, with an **Add Rate Change** button
- A saved value whose rule no longer exists stays, with a sentence saying no tax rule uses it and a trash button.
- With no rule asking for a value, the card says so, with a link to the income tax rules for those allowed to manage them.
- The card shares the add and remove row script with the registrations table.

## 4. Slices (one branch and PR, a commit per slice)

1. **Taxation.** `PayerValue` and its kinds, `IncomeTaxRequest.PayerValues`, the provider lookup by tax code, both editors, validation, the rule tag, the migration and the recipe step compatibility, the Canada recipe, the public API baselines.
2. **Payroll model.** `Employer.TaxValues`, the handler, the taxes step, the migration, the recipe step, schema and deployment, the sample recipe.
3. **Company page.** The registrations table without rate columns, the **Assigned Rates** card, and the shared row script. This builds on the uncommitted Tax Registrations rework now in this worktree.
4. **Docs.** `modules/taxation.md` and `modules/payroll.md`, the user manuals (`income-tax.md`, `payroll-employers.md`), the 3.0.0 changelog, and the Payroll and Taxation skills.

## 5. Tests

- **Taxation:**
  - the payer's rate replaces the rule's rate
  - the payer's multiplier replaces 1.4
  - with no payer value the default applies
  - with neither, a warning
  - **two rated taxes in one jurisdiction and category each get their own value** (fails on today's code)
  - an old rule and recipe with `RateFromRegistration` reads as `Rate`
- **Payroll:**
  - the migration moves a registration rate to every matching tax code and handles an unmatched rate as decision 2 says
  - an old Employers recipe with `Rates` imports into `TaxValues`
  - recipe and deployment round trip
  - handler validation
  - a pay run with a reduced EI multiplier
  - `EmployerScopeTests` for a clerk editing a value
- **Browser, on a fresh site:** register `US-TX`, see Texas SUI in **Assigned Rates**, add 2.7 from January and 3.1 from July, run pay in each half, and check the line rates. Then Canada with a reduced EI multiplier.
- **Then once:** the full test run and the CI-style Release build.

## 6. Out of scope

- **A per-hour kind** (workers' compensation in cents per hour). Taxation's `IncomeTaxRequest` carries no hours, so it needs a new calculation input first. The string kind leaves room for it.
- **Different EI rates for several CRA payroll accounts** (RP0001, RP0002) of one company. That needs a value per account, not per tax.
- **Tax rates printed on forms.** Showing the payer's assigned rate on a filing (a state unemployment wage report) would need a new form function next to the rule's `RATE`.

## 7. Decisions for Mike

1. **Where the values live.** On the employer, with Taxation owning the kind and the calculation (recommended, section 2), or in a Taxation store keyed by payer.
2. **Rates the migration can't match to a rule.** No calculation reads them today. Drop them with a log line (recommended), or keep them as an unassigned list on the Company page until someone picks the tax.
3. **Kinds now.** `Rate` and `Multiplier` (recommended), with per-hour later.
4. **Which taxes the card lists.** Only rules collected by a registered jurisdiction (recommended), or every rule that asks for a payer value.
5. **Canada EI.** Make both employer EI shares ask for a payer multiplier with 1.4 as the default (recommended).

## 8. As built (2026-12-01)

- **Taxation:** `IncomeTaxPayerValueKinds` (`Rate`, `Multiplier`, `Find`); `IncomeTaxRule.PayerValue` and `WithPayerValue`; `RateFromRegistration` is `[Obsolete]`, never written, and `true` sets `PayerValue = Rate` when a stored rule loads; the handler also maps it from recipe and deployment data that has no `PayerValue`. `IncomeTaxRequest.PayerValues` (`IncomeTaxPayerValue`); `IncomeTaxRegistration.Rate` is removed. `IncomeTaxRulesProvider.PayerValueFor` looks a value up by tax code; a share uses the payer's multiplier. The handler validates the kind against the source and method. The editors have **Each payer has its own rate** and **Each payer has its own multiplier**, and the list shows a "Payer's rate" or "Payer's multiplier" tag. The `IncomeTaxRules` schema has `PayerValue`; the Canada recipe gives `CA-QC-HSF` the kind `Rate` and both employer EI shares the kind `Multiplier`. A site that ran the Canada recipe before gets the EI multipliers only when the recipe runs again.
- **Payroll:** `Employer.TaxValues` (`EmployerTaxValue`, reusing `DatedRate`); the registration's `Rates` is `[Obsolete]`, never written. `EmployerTaxValues` (Payroll.Core, internal) gives the values on a pay date, the kind a tax code takes, and `MoveLegacyRates`. Migration step 11 moves stored rates after the request ends; the handler moves them on import and save, and the editor on open and save. Validation: one entry per tax, a first day on each value, no two on one day, 0 to 100 for a rate, more than 0 for a multiplier. The `PayrollEmployers` schema has `TaxValues`; the sample recipe keeps Texas's 2.7 under `US-TX-SUI`.
- **Company page:** the registrations table has no rate columns; the **Assigned Rates** card lists the rules with a payer value collected by a registered jurisdiction and in effect today or later, plus saved codes (marked unused when no rule takes them). The add and remove script is the shared `_PayrollRowRepeater` partial, used by both cards.
- **Tests:** Taxation `IncomeTaxTests` (payer rate by tax code, two rated taxes of one agency and category, payer multiplier, legacy JSON and recipe, kind validation), `UnitedStatesStateWithholdingTests`, `CanadaIncomeTaxTests` (health services fund, reduced EI multiplier); Payroll `EmployerScopeTests` (rows, legacy move, legacy recipe import, validation), `CanadaPayrollFilingsTests` (request values on the pay date), `PayrollSampleRecipeTests` (the Texas SUI line still comes to 67.50).
- **Checked in the browser** on a fresh local site: the rule editor saved a Michigan SUI rule with **Each payer has its own rate**; the rule list showed the new tags; the Company page listed CA-EI-ER, CA-EI-QC-ER and US-MI-SUI with their defaults; two dated Michigan rates and a 1.162 EI multiplier saved, a removed row stayed removed, and a rate of 120 was refused. Migration step 11 dropped an old Michigan registration rate (no rule read it then) with its logged warning.
