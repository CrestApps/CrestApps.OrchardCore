# Rate precedence fixtures (`rates/`)

Written by an independent fixture agent, 2026-12-03, for WP03-T00 (plan M05, sections D business rules 1–6 and E; guide section 4.2). The agent that implements `IRateResolver` (WP03-T03) does not edit these files; if a case looks wrong it stops and asks.

| File | Cases | Used by |
| --- | --- | --- |
| `precedence.json` | 78 | `IRateResolver` golden test (WP03-T03) |

## How the expected values were obtained

Every case's expected value was computed by hand and typed into the generator. The generator, `build_precedence.py` (Python 3.12.2, standard library only: `decimal` with 50-digit precision and `ROUND_HALF_UP`, which rounds halves away from zero; `zoneinfo` with the IANA database for local dates), also contains an independent resolver written from plan M05 and the interpretations below. It recomputes every case and refuses to write the file if the hand value and the resolver disagree. No CrestApps code was run. The tool lives outside the repository (the fixture author's scratchpad, `fixture-tools/rates/build_precedence.py`); its algorithm is fully described by the interpretations below.

The first case, `agreement-beats-account`, is the guide's worked example, copied verbatim.

## Case schema

Each case follows the set conventions in `../README.md` (`id`, `description`, `timeZone`, `input`, `expected`).

### `input`

| Field | Type | Meaning |
| --- | --- | --- |
| `date` | pure date | The local work date in the case's `timeZone`. Exactly one of `date` and `workStart` is present. |
| `workStart` | instant (UTC) | When the work started. The work date is this instant's local date in the case's `timeZone` (Interpretation 9). |
| `workRole` | string or `null` | The entry's work role. `null` = no role: only stage-only lines and default rates can match. |
| `stage` | string or `null` | The entry's Time Tracker stage. `null` = no stage: only role-only lines and default rates can match. |
| `stageBillable` | boolean, optional | Whether the stage has the Billable category (rule 4). Absent means `true`. |
| `cards` | array | Every rate card the resolver may see, whatever its status, scope or dates (it must do the filtering). |
| `cards[].id` | string | Card ID, reported as `sourceCard`/`baseCard`. |
| `cards[].scope` | string | `Default`, `Party:<account>`, `Agreement:<agreement>` or `Project:<project>` (`ScopeKind:Scope`). |
| `cards[].currency` | ISO 4217 code | The card's currency; all its values are in it. |
| `cards[].status` | `Draft`, `Active`, `Retired`, optional | Absent means `Active`. |
| `cards[].effectiveFrom` | pure date, optional | First day the card is in force (inclusive). Absent = no lower bound. |
| `cards[].effectiveTo` | pure date, optional | Last day the card is in force (inclusive). Absent = open-ended. |
| `cards[].defaultRate` | decimal string, optional | The card's default rate (a Fixed amount used when no line matches). |
| `cards[].lines[]` | array | `{workRole?, stage?, kind, value}`. A missing `workRole` or `stage` means "any". `kind` is `Fixed` (value = an amount in the card currency) or `Multiplier` (value = a factor). A card holds at most one line per (`workRole`, `stage`) pair, as the role × stage grid editor allows one value per cell. |
| `account` | string or `null` | The request's party (account). Matches `Party:<account>` cards. |
| `agreement` | string or `null`, optional | Matches `Agreement:<agreement>` cards. Absent or `null` = no agreement scope. |
| `project` | string or `null`, optional | Matches `Project:<project>` cards. Absent or `null` = no project scope. |
| `currency` | ISO 4217 code, optional | The requested currency (`RateRequest.Currency`). Absent = answer in the deciding card's currency. |
| `entryOverride` | money, optional | An explicit rate typed on the entry (precedence level 1). |
| `exchangeRates` | array, optional | `{from, to, date, rate}`: one unit of `from` was worth `rate` units of `to` from `date` on. Stands in for Exchange Rates' `IExchangeRateService`. |

### `expected`

Either a resolved rate:

| Field | Type | Meaning |
| --- | --- | --- |
| `billRate` | money | The bill rate per hour, in the requested currency (or the deciding card's currency when none is requested), rounded once to the currency's `CurrencyScale` places, midpoint away from zero (2 places for USD, EUR and GBP; 0 for JPY). |
| `sourceCard` | string or `null` | The card whose line or default rate decided (`RateSnapshot.SourceId`). `null` when the entry's explicit override decided, or for a non-billable entry no card matched (Interpretation 7). |
| `baseCard` | string, only when a Multiplier line decided | The card the multiplied role rate came from (Interpretation 4). Assert it when the resolver exposes it; `billRate` and `sourceCard` must always match. |

or a refusal: `{"error": "<code>"}` with one of

- `no-rate`: no card, line or default rate gives a rate (Interpretation 6),
- `no-exchange-rate`: the deciding rate's currency differs from the requested one and no rate converts it on the work date,
- `currency-required`: no currency was requested and the walk reached a scope whose applicable cards have more than one currency.

## Interpretations

The plan's rules are numbered as in M05 D. Where they leave a choice open, these fixtures settle it as follows.

1. **Applicable cards.** A card applies when its status is `Active`, its scope matches the request (`Default` always; `Party:X` when `account` is X; `Agreement:X` when `agreement` is X; `Project:X` when `project` is X) and `effectiveFrom ≤ work date ≤ effectiveTo` (both inclusive, either may be absent). Draft and retired cards and cards of other parties, agreements or projects are ignored.
2. **One card per scope.** When a requested currency is given, a scope is represented by its applicable card in that currency; if it has none, by its applicable card in another currency, the one whose currency code sorts first (ordinal) when there are several. Without a requested currency, a scope with applicable cards in more than one currency gives `currency-required`, but only if the walk reaches that scope. Rule 6 (no overlapping active cards of the same scope and currency) means there is never more than one card per scope and currency.
3. **Scope first, then the line (rules 1 and 2).** The resolver walks the scopes in precedence order: explicit override on the entry, project, agreement, party, default. The **deciding card** is the first card in that walk with at least one line matching the request or a default rate; a card that matches nothing is skipped. Scope precedence beats line specificity: a stage-only line on the agreement card beats a role+stage line on the party card (the guide's worked example). Inside the deciding card the answer comes from the first of:
    1. the line for the role and the stage (Fixed or Multiplier),
    2. a stage-only Multiplier line,
    3. the role-only Fixed line,
    4. a stage-only Fixed line,
    5. the card's default rate.

   Levels 1, 3, 4 and 5 are rule 2 as written. Level 2 is where rule 3 places a stage multiplier: a Multiplier line does not replace the role's rate, it scales it ("After hours × 1.5 multiplies the role's rate"), so a stage multiplier applies to a role that has a role-only rate on the same card. A stage-only **Fixed** line still loses to the role-only line (`stage-only-fixed-loses-to-role-line`).
4. **The base rate of a Multiplier (rule 3).** When the deciding line is a Multiplier, its base is "the rate found for the role" with stage lines ignored: walk from the deciding card (inclusive) down the remaining scopes of the same walk, and take the first card's role-only Fixed line for the role, else that card's default rate. Role+stage and stage-only lines (Fixed or Multiplier) on the lower cards are ignored, so multipliers never stack and a lower card's role+stage Fixed price is never multiplied. The result is base × factor; `baseCard` names the card the base came from, `sourceCard` the card holding the multiplier. When the multiplier sits on a more specific card than the role rate, the base therefore comes from the next less specific card that has a role-only rate or a default rate (`multiplier-base-from-party-card`, `multiplier-base-is-card-default-rate`). Cards above the deciding card cannot hold a base: they matched nothing, default rate included. A multiplier on a **less** specific card than the deciding one is not applied (`less-specific-multiplier-not-applied`). No base anywhere gives `no-rate`.
5. **Multiplier lines name a stage.** A Multiplier line is either role+stage or stage-only ("a multiplier line on a stage", M05 D); a role-only Multiplier has no meaning under rule 3 and the card editor should refuse it (suggested test for WP03-T02: `Line_MultiplierWithoutStage_Refused`). The fixture's precedence matrix is therefore 4 scopes × 6 in-card cases (role+stage Fixed, role+stage Multiplier, role-only Fixed, stage-only Multiplier, stage-only Fixed, default rate) plus the explicit override, instead of the plan's nominal 5 × 4 × 2.
6. **No rate.** When nothing gives a rate the resolver returns `{"error": "no-rate"}` rather than a zero or `null` rate, so a missing card is never billed as free. A Fixed line or override of `0.00` and a multiplier of `0` are real rates and stop the walk.
7. **Non-billable stages (rule 4).** Resolution still runs so the snapshot records its source, but `billRate` is `0` in the requested currency (or the deciding card's currency). No exchange rate is needed for a zero. A non-billable entry for which no card matches gets `0` and `sourceCard: null` instead of `no-rate` when a currency is requested. Non-billable beats an explicit override. (Cost rates are outside this fixture.)
8. **Currency (rule 5).** The rate is computed exactly in the currency of the card that supplied the amount (for a Multiplier, the base card; the factor has no currency), then converted to the requested currency on the work date, then rounded **once** to the target currency's `CurrencyScale`, midpoint away from zero. The conversion rate is Exchange Rates' rule: the latest rate of the pair dated on or before the work date, else the inverse (1 ÷ rate) of the latest rate of the opposite pair on or before it, else `no-exchange-rate`. An explicit override in another currency converts the same way.
9. **Work date.** Effective dates and exchange rates are evaluated on the local date of the work in the case's `timeZone`. When the input is `workStart`, that is the instant converted with the IANA rules of the time zone, daylight saving time included (`utc-date-differs-from-new-york`, `utc-date-before-tokyo-date`, `dst-end-day-local-date`, `dst-start-day-local-date`).

## Case index

| ID | What it proves |
| --- | --- |
| `agreement-beats-account` | Guide 4.2 worked example: the agreement card's stage-only line beats the account card's role line and the default card. |
| `project-role-stage-fixed` | Project scope: a role+stage Fixed line beats the same card's role, stage and default rates; less specific scopes hold role+stage lines that must lose (rule 1). |
| `project-role-stage-multiplier` | Project scope: a role+stage Multiplier (x1.75) multiplies the same card's role rate and beats its stage multiplier; less specific scopes hold role+stage lines that must lose (rule 1). |
| `project-role-only-fixed` | Project scope: a role-only Fixed line beats the same card's stage-only Fixed line and default rate; less specific scopes hold role+stage lines that must lose (rule 1). |
| `project-stage-only-multiplier` | Project scope: a stage-only Multiplier (x1.5) multiplies the same card's role rate (rule 3); less specific scopes hold role+stage lines that must lose (rule 1). |
| `project-stage-only-fixed` | Project scope: a stage-only Fixed line applies when the card has no line for the role; less specific scopes hold role+stage lines that must lose (rule 1). |
| `project-card-default-rate` | Project scope: the card's default rate applies when no line matches the role or the stage; less specific scopes hold role+stage lines that must lose (rule 1). |
| `agreement-role-stage-fixed` | Agreement scope: a role+stage Fixed line beats the same card's role, stage and default rates; the more specific scopes' cards match nothing and are skipped; less specific scopes hold role+stage lines that must lose (rule 1). |
| `agreement-role-stage-multiplier` | Agreement scope: a role+stage Multiplier (x1.75) multiplies the same card's role rate and beats its stage multiplier; the more specific scopes' cards match nothing and are skipped; less specific scopes hold role+stage lines that must lose (rule 1). |
| `agreement-role-only-fixed` | Agreement scope: a role-only Fixed line beats the same card's stage-only Fixed line and default rate; the more specific scopes' cards match nothing and are skipped; less specific scopes hold role+stage lines that must lose (rule 1). |
| `agreement-stage-only-multiplier` | Agreement scope: a stage-only Multiplier (x1.5) multiplies the same card's role rate (rule 3); the more specific scopes' cards match nothing and are skipped; less specific scopes hold role+stage lines that must lose (rule 1). |
| `agreement-stage-only-fixed` | Agreement scope: a stage-only Fixed line applies when the card has no line for the role; the more specific scopes' cards match nothing and are skipped; less specific scopes hold role+stage lines that must lose (rule 1). |
| `agreement-card-default-rate` | Agreement scope: the card's default rate applies when no line matches the role or the stage; the more specific scopes' cards match nothing and are skipped; less specific scopes hold role+stage lines that must lose (rule 1). |
| `party-role-stage-fixed` | Party scope: a role+stage Fixed line beats the same card's role, stage and default rates; the more specific scopes' cards match nothing and are skipped; less specific scopes hold role+stage lines that must lose (rule 1). |
| `party-role-stage-multiplier` | Party scope: a role+stage Multiplier (x1.75) multiplies the same card's role rate and beats its stage multiplier; the more specific scopes' cards match nothing and are skipped; less specific scopes hold role+stage lines that must lose (rule 1). |
| `party-role-only-fixed` | Party scope: a role-only Fixed line beats the same card's stage-only Fixed line and default rate; the more specific scopes' cards match nothing and are skipped; less specific scopes hold role+stage lines that must lose (rule 1). |
| `party-stage-only-multiplier` | Party scope: a stage-only Multiplier (x1.5) multiplies the same card's role rate (rule 3); the more specific scopes' cards match nothing and are skipped; less specific scopes hold role+stage lines that must lose (rule 1). |
| `party-stage-only-fixed` | Party scope: a stage-only Fixed line applies when the card has no line for the role; the more specific scopes' cards match nothing and are skipped; less specific scopes hold role+stage lines that must lose (rule 1). |
| `party-card-default-rate` | Party scope: the card's default rate applies when no line matches the role or the stage; the more specific scopes' cards match nothing and are skipped; less specific scopes hold role+stage lines that must lose (rule 1). |
| `default-role-stage-fixed` | Default scope: a role+stage Fixed line beats the same card's role, stage and default rates; the more specific scopes' cards match nothing and are skipped. |
| `default-role-stage-multiplier` | Default scope: a role+stage Multiplier (x1.75) multiplies the same card's role rate and beats its stage multiplier; the more specific scopes' cards match nothing and are skipped. |
| `default-role-only-fixed` | Default scope: a role-only Fixed line beats the same card's stage-only Fixed line and default rate; the more specific scopes' cards match nothing and are skipped. |
| `default-stage-only-multiplier` | Default scope: a stage-only Multiplier (x1.5) multiplies the same card's role rate (rule 3); the more specific scopes' cards match nothing and are skipped. |
| `default-stage-only-fixed` | Default scope: a stage-only Fixed line applies when the card has no line for the role; the more specific scopes' cards match nothing and are skipped. |
| `default-card-default-rate` | Default scope: the card's default rate applies when no line matches the role or the stage; the more specific scopes' cards match nothing and are skipped. |
| `entry-override-beats-project` | An explicit override on the entry beats every card, even a project role+stage line. |
| `entry-override-non-billable` | A non-billable stage bills 0 even when the entry carries an explicit override (rule 4). |
| `entry-override-zero` | An explicit override of 0.00 is a real rate (free work), not a missing one. |
| `entry-override-converted` | An override in EUR converts to the requested USD at the work date's rate (rule 5). |
| `multiplier-base-from-party-card` | An agreement stage multiplier with no role rate on its own card multiplies the role rate found on the party card (the next card down that has one). |
| `multiplier-base-ignores-role-stage-fixed` | The base search ignores stage lines: the default card's role+stage Fixed 260 is not the role's rate, its role line 150 is. |
| `multiplier-base-is-card-default-rate` | A project stage multiplier takes the agreement card's default rate as the role's rate, because it is reached before the party card's role line. |
| `multiplier-without-base-no-rate` | A multiplier with no role rate or default rate anywhere below it gives no rate. |
| `less-specific-multiplier-not-applied` | A multiplier on a less specific card does not apply when a more specific card decides with a role line. |
| `multiplier-non-billable` | A multiplier on a non-billable stage still resolves its source but bills 0. |
| `multiplier-midpoint-away-from-zero` | 125.31 x 1.5 = 187.965 rounds away from zero to 187.97 (banker's rounding would give 187.96). |
| `multiplier-below-one` | A multiplier below 1 discounts the role rate: 150.00 x 0.85 = 127.50. |
| `multipliers-never-stack` | Only the deciding card's multiplier applies: the default card's x1.5 is not stacked on the agreement's x1.25. |
| `role-stage-multiplier-beats-stage-multiplier` | On one card a role+stage multiplier (x1.25) beats the stage-only multiplier (x1.5). |
| `multiplier-no-role-uses-default-rate` | An entry without a work role: the stage multiplier multiplies the card's default rate. |
| `multiplier-base-in-other-currency` | An EUR agreement card's multiplier applied to the USD default card's role rate gives USD with no conversion. |
| `multiplier-base-converted` | 1.5 x the party card's 120.00 EUR = 180.00 EUR, converted at 1.10 = 198.00 USD. |
| `multiplier-zero` | A multiplier of 0 makes the stage free: the bill rate is 0.00 and does not fall through. |
| `no-cards-no-rate` | With no card at all the resolver reports no rate. |
| `no-matching-line-no-rate` | A default card with no line for the role or stage and no default rate gives no rate. |
| `non-billable-bills-zero` | A non-billable stage gives a bill rate of 0 with the source card still reported (rule 4). |
| `non-billable-without-card-zero` | A non-billable entry with no matching card bills 0 in the requested currency instead of failing. |
| `non-billable-foreign-card-no-rate-needed` | A non-billable entry needs no exchange rate: 0 is 0 in any currency. |
| `fixed-zero-line-does-not-fall-through` | A Fixed line of 0.00 is a rate; resolution stops at it. |
| `stage-only-fixed-loses-to-role-line` | On one card a role-only Fixed line beats a stage-only Fixed line (rule 2): onsite 175 does not apply to a technician with a role rate. |
| `no-stage-role-line` | An entry without a stage matches only role-only lines and the default rate. |
| `effective-from-inclusive` | A card applies on its EffectiveFrom day. |
| `day-before-effective-from` | A card does not apply the day before its EffectiveFrom. |
| `effective-to-inclusive` | A card applies on its EffectiveTo day (the last day it is in force). |
| `day-after-effective-to` | A card does not apply the day after its EffectiveTo. |
| `successive-cards-same-scope` | Two cards of one scope that follow each other: the work date picks the second. |
| `utc-date-differs-from-new-york` | Work started 2026-12-01T03:30Z is 2026-11-30 22:30 in New York, so the November card applies. |
| `utc-date-before-tokyo-date` | Work started 2026-11-30T16:00Z is 2026-12-01 01:00 in Tokyo, so the December card applies. |
| `dst-end-day-local-date` | 2026-11-01T04:30Z is 00:30 EDT on 1 November in New York (still daylight time; a fixed UTC-5 offset would give 31 October). |
| `dst-start-day-local-date` | 2026-03-08T04:30Z is 23:30 EST on 7 March in New York (daylight time starts at 07:00Z), so the earlier card applies. |
| `retired-card-ignored` | A retired agreement card is ignored; the party card applies. |
| `draft-card-ignored` | A draft agreement card is ignored; the party card applies. |
| `other-account-card-ignored` | A party card for another account never applies. |
| `other-agreement-card-ignored` | An agreement card for another agreement never applies. |
| `request-without-agreement-or-project` | Without an agreement or project on the request, project and agreement cards are skipped. |
| `non-matching-higher-card-falls-through` | An agreement card with lines for other roles and stages and no default rate is skipped. |
| `foreign-card-converted-on-work-date` | An EUR card converts to USD at the rate of the work date (1.0850 on 2026-12-01), not the day before or after. |
| `conversion-latest-rate-on-or-before` | On Sunday 2026-12-06 the latest rate on or before the day (Friday's 1.0900) applies, not Monday's. |
| `conversion-inverse-pair` | With only a USD to EUR rate (0.8000), EUR converts to USD by its inverse: 100.00 / 0.8 = 125.00. |
| `conversion-direct-before-inverse` | A direct EUR to USD rate is used before the inverse of a USD to EUR rate. |
| `no-exchange-rate` | No EUR/USD rate on or before the work date: the resolver reports the missing rate instead of guessing. |
| `request-currency-card-preferred` | A scope with a USD and an EUR card: the card in the requested currency (EUR) is used, unconverted. |
| `no-request-currency-card-currency` | Without a requested currency the rate stays in the card's currency. |
| `no-request-currency-ambiguous-scope` | Without a requested currency, reaching a scope with cards in two currencies is an error. |
| `no-request-currency-ambiguity-not-reached` | The ambiguous default scope is never reached because the agreement card decides. |
| `foreign-cards-only-ordinal-currency` | A scope with USD and EUR cards and GBP requested: the card whose currency sorts first (EUR) is converted. |
| `zero-decimal-currency` | 150.00 USD x 151.237 = 22685.55 JPY rounds to the yen's 0 decimal places: 22686. |
| `converted-midpoint-away-from-zero` | 50.00 EUR x 1.0849 = 54.245 rounds away from zero to 54.25 USD (banker's rounding would give 54.24). |
