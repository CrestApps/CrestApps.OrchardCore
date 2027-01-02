# PSA golden fixtures

Expected values that prove the PSA business rules (plan decision D-18). They are written by a maintainer or by an agent that does not implement the rules they test, before the work package that uses them starts (its task T00). The implementing agent never edits a fixture: if one looks wrong, it stops and asks.

Every file is listed with its SHA-256 in [`MANIFEST.sha256`](MANIFEST.sha256). `PsaGoldenFixtureManifestTests` fails when a fixture changes, appears or disappears without a matching manifest change, so a change to expected values is always a visible, reviewed edit of two files. `.github/CODEOWNERS` assigns this folder to the maintainers; that protects it only when the branch protection of `main` requires code-owner review.

## Conventions

Every fixture set follows these rules, so the author and the implementer read it the same way.

- **File:** JSON, one file per topic, `{"schemaVersion": 1, "description": "...", "cases": [ ... ]}`.
- **Case:** `{"id": "kebab-case-id", "description": "one sentence", "timeZone": "America/New_York", "input": { ... }, "expected": { ... }}`.
- **Dates:** a pure date is `"YYYY-MM-DD"` in the case's `timeZone`; an instant is ISO 8601 UTC with `Z`. Periods are inclusive of their first day and exclusive of the day after their last.
- **Durations:** integer minutes.
- **Money:** `{"amount": "123.45", "currency": "USD"}`, the amount a decimal string rounded to the currency's `CurrencyScale` places with midpoint away from zero (as `Money` rounds).
- **IDs:** short readable strings (`"role-tech"`, `"agr-gold"`) that the test maps to real IDs.
- **Expected values** are written by hand or with an independent tool named in the set's README, never by running the code under test.

## Sets

Each set has its own `README.md` saying who wrote it, how the expected values were obtained, and the schema of its cases.

| Set | Folder | Used by | Status |
| --- | --- | --- | --- |
| Rate precedence | `rates/` | WP03 (Rates) | Written in WP03-T00 |
| Agreement coverage, balances, migration, profitability | `agreements/` | WP06 (Agreements) | Written in WP06-T00 |
| Time approval posting | `time/` | WP08 (Time approval) | Written in WP08-T00 |
| Scheduler networks | `projects/networks/` | WP09 (Projects) | Written in WP09-T00 |
| Capacity | `resource-planning/` | WP10 (Resource planning) | Written in WP10-T00 |
| Month-end billing | `billing/month-end/` | WP13 (Billing review) | Written in WP13-T00 |
| KPIs and AI evaluation sets | `analytics/` | WP15 (Analytics, AI) | Written in WP15-T00 |

## Worked examples

The implementation guide (`docs/engineering/psa/psa-implementation-guide.md`, section 4.2) gives one worked example per set. Each set includes that example as one of its cases.

## Updating the manifest

After a reviewed change to a fixture, regenerate the manifest from PowerShell:

```powershell
./tests/fixtures/psa/Update-Manifest.ps1
```

The manifest covers every `.json` file in this folder. Hashes are SHA-256 with CRLF line endings normalized to LF, so Windows and Linux checkouts agree.
