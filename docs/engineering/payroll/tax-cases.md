# Held-back tax cases

The tables and worked examples in `tests/fixtures/tax` can be read by whoever writes the rules. A second check uses cases that person never sees: pays someone else entered in an agency's own calculator. The cases stay outside the repository; only the score is written down.

## A case

A file is a list of cases. `request` is the `IncomeTaxRequest` Payroll sends a tax provider, and `expected` the amount of each tax code.

```json
[
  {
    "jurisdiction": "US",
    "request": {
      "registeredJurisdictions": ["US"], "homeJurisdictions": ["US"], "workJurisdictions": ["US"],
      "payDate": "2027-03-05", "periodsPerYear": 52, "currency": "USD",
      "elections": [{ "jurisdiction": "US", "values": { "FormYear": "2020", "FilingStatus": "Single" } }],
      "income": { "IncomeTax": 1000, "SocialInsurance": 1000, "Unemployment": 1000 }
    },
    "expected": { "US-SS-EE": 62.00, "US-MED-EE": 14.50 },
    "tolerance": 0
  }
]
```

- Name every tax the calculator gives, and give 0 for one that must not be taken. A tax the rules can't work out fails the case, even when 0 was expected.
- Set `tolerance` only where the calculator rounds differently, such as 0.50 for one that gives whole dollars.
- Never use a real person's pay.

## Score them

```bash
PAYROLL_TAX_CASES=/path/to/cases dotnet test tests/CrestApps.OrchardCore.Tests --filter "FullyQualifiedName~TaxCaseScorerTests"
```

The output is one line for each jurisdiction, such as `US-PA: 48 of 50`, and never a case's figures. Give that line to whoever builds the rules, not the case.
