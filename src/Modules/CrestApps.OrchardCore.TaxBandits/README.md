# TaxBandits

Files the federal payroll returns prepared in Payroll with the Internal Revenue Service, through the site's own [TaxBandits](https://www.taxbandits.com) account. It is one implementation of Tax E-Filing's contracts: Payroll and Taxation never name TaxBandits, and another filing provider is another module.

## Features

| Feature ID | Name | Depends on |
| --- | --- | --- |
| `CrestApps.OrchardCore.TaxBandits` | TaxBandits Payroll Filing | Payroll, Tax E-Filing |

- Forms 940, 941, 943 and 944, with Schedule B and Form 943-A when each day's taxes are owed.
- A return is saved at TaxBandits, sent, and its answer asked for every 15 minutes. An accepted return marks the filing as filed with the agency's number.
- Test submissions go to TaxBandits' sandbox, with keys of their own, and file nothing.
- A return that may have reached the agency is never sent twice.
- The client secret, the user token and each employer's signature PIN are stored protected or in an Orchard Core secret. The PIN is not in the file kept with a submission.

## Installation

Reference the module (it is in `CrestApps.OrchardCore.Cms.Core.Targets`) and enable **TaxBandits Payroll Filing** under **Tools > Features**.

## Configuration

1. Under **Settings > TaxBandits** (`ManageTaxBanditsSettings`), enter the client ID, client secret and user token of the live account, of the sandbox, or both. **Test the connection** signs in with them.
2. On each employer, on the **TaxBandits** card, choose the title of the person who signs and enter the signature PIN.

## Usage

Open a prepared filing and, on its **Electronic filing** card, choose **TaxBandits** in **File as**, then **File electronically**.

See the TaxBandits page of the Technical Manual (`src/CrestApps.Docs/docs/modules/taxbandits.md`) and the Liabilities and filings page of the User Manual.
