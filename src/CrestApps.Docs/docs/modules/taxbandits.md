---
sidebar_label: TaxBandits
title: TaxBandits
description: "File Forms 940, 941, 943 and 944 with the IRS through TaxBandits: keys, signature PINs, tests, answers and what isn't covered."
user_manual:
  - user-manual/finance/payroll-filings
---

The **TaxBandits** module files the federal payroll returns of [Payroll](payroll.md) with the Internal Revenue Service, through the site's own [TaxBandits](https://www.taxbandits.com) account. It adds a format and a channel to [Tax E-Filing](taxation.md#e-filing); Payroll and Taxation never name it, and a second provider is another module with its own `IEFileFormat` and `IEFileTransport`.

| Feature ID | Name | Depends on |
| --- | --- | --- |
| `CrestApps.OrchardCore.TaxBandits` | TaxBandits Payroll Filing | Payroll, Tax E-Filing |

## Set it up

1. In the TaxBandits console, under **Settings** → **API credentials**, copy the client ID, the client secret and the user token. The sandbox is a separate, free account with keys of its own.
2. Under **Settings** → **TaxBandits**, enter the keys of the live account, of the sandbox, or both. Each key can be typed, and is then stored protected, or come from an Orchard Core [secret](credentials-and-secrets.md). `ManageTaxBanditsSettings` (security critical) guards the page.
3. **Test the connection** signs in with the saved keys. It files nothing.
4. On each employer's **TaxBandits** card, choose the title of the person who signs, how returns are signed (the employer's online signature PIN or a reporting agent's PIN), and enter the PIN. The employer also needs its employer identification number, a complete address in the United States, a contact name, phone and email, and the name of the person who signs.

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

1. `TaxBanditsEFileFormat` writes the filing's boxes as TaxBandits' JSON (API version 1.7.3). What is missing is listed on the page, and nothing is sent.
2. `TaxBanditsEFileTransport` adds the signature PIN, saves the return (`Create`) and sends it (`Transmit`). The file kept with the submission has no PIN.
3. The **Tax e-filing acknowledgements** background task asks for the answer (`Status`) every 15 minutes. An accepted return marks the filing as filed, with the agency's reference number when TaxBandits gives one, or else TaxBandits' record ID.
4. A rejected return shows the agency's reasons. After the draft is corrected, filing it again replaces the same return at TaxBandits (`Update`) instead of making another.

When sending gets no clear answer, the submission counts as sent and is asked about later, so a return is never sent twice. If TaxBandits says an hour or more later that it never sent it, the submission fails and can be filed again.

Test submissions go to the sandbox only, with the sandbox's keys. A test that is accepted leaves the filing a draft.

The last digits of the employer's identification number choose the sandbox's answer, which comes a minute or two after the return is sent: `200` accepts Form 941, `201` Form 940, `202` Form 943 and `203` Form 944, and `303` or `306` rejects any of them. Use a made-up employer for it. TaxBandits lists every number under [Form status simulation](https://developer.taxbandits.com/docs/Simulation/FormStatusSimulation).

TaxBandits knows an employer by its identification number alone. The site sends no reference of its own (`PayerRef`), because TaxBandits ties one to the first number it came with, and would refuse the employer's returns after that number is corrected.

The return isn't offered to **Download and file by hand** (`IEFileFormat.CanFileByHand` is false): the file is only for TaxBandits.

## What isn't covered

- Amended returns, such as Form 941-X.
- A final return, a business that was sold, and a seasonal employer.
- Payment by debit from a bank account, and an overpayment refunded by direct deposit. Filing a return doesn't pay it.
- An employer with an address outside the United States.
- Signing with Form 8453-EMP.
- TaxBandits' webhooks. The site asks for answers instead.

TaxBandits' API documentation lists tax years 2024 to 2026 for these forms. A return of another year is sent as it is, and TaxBandits answers whether it takes it.
