# Local Tax Suggestions

Suggests the local tax codes of a pay profile's tax elections from the home and work address: an Ohio municipality or school district, a Pennsylvania political subdivision, an Indiana county or a Maryland county. A person confirms each code before payroll uses it.

## Features

| Feature ID | Name | Depends on |
| --- | --- | --- |
| `CrestApps.OrchardCore.Payroll.LocalTaxes` | Local Tax Suggestions | United States Payroll Filings, Census Address Lookup |

The feature is off until you enable it, because the addresses looked up are sent to the U.S. Census Bureau's geocoder. The person's name isn't.

## Installation

Reference the module (it is in `CrestApps.OrchardCore.Cms.Core.Targets`) and enable **Local Tax Suggestions** under **Tools > Features**. How each state's codes are found is under **Payroll > Management > Local tax codes**.

## Usage

Open a pay profile, choose **Suggest local tax codes** and then **Look up the addresses**. Mark the codes to use and choose **Use the marked codes**. It needs the **Manage pay profiles** permission.

`Recipes/payroll-local-tax-codes-us.recipe.json` pairs each code with the names of the state's own list, and is added when the feature is enabled or updated. `utilities/payroll-tax/build_local_tax_places.py` writes it from the files under `tests/fixtures/tax`.

See the Payroll page of the Technical Manual (`src/CrestApps.Docs/docs/modules/payroll.md`) and the Income tax page of the User Manual.
