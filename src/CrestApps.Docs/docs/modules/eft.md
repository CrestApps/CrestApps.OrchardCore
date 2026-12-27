---
sidebar_label: EFT (Canada)
title: EFT (Canada)
description: "Canadian direct deposit: the CPA Standard 005 file library, EFT originators, the Direct Deposit (EFT, Canada) feature, and how returned payments and refused files are recorded."
user_manual:
  - user-manual/finance/eft-files
---

EFT (electronic funds transfer) is how Canadian banks move payments between accounts, as ACH is in the United States. **Direct Deposit (EFT, Canada)** (`CrestApps.OrchardCore.Banking.EftDirectDeposit`) sends [disbursements](./banking.md#disbursements-and-direct-deposit) in Canadian dollars, pay included, in a bank file in the Payments Canada format (CPA Standard 005).

| Part | Project | Holds |
| --- | --- | --- |
| EFT library | `CrestApps.OrchardCore.Eft.Abstractions`, `CrestApps.OrchardCore.Eft.Core` | The file's model, `IEftFileWriter`, `EftTransactionCodes`, `CanadianInstitutionNumbers` and `AddEftCore()`. No module, and no reference to Banking. |
| EFT originators and the provider | `CrestApps.OrchardCore.Banking.Abstractions`, `.Core`, namespaces `.EftOrigination` and `.DirectDeposit` | `EftOriginatorProfile`, its rules, and `Cpa005DisbursementProvider`. |
| The feature | `CrestApps.OrchardCore.Banking` | The originators' pages, permissions, recipe and deployment steps. Depends on Disbursements. |

It works beside [Direct Deposit](./banking.md#providers) for US dollars (ACH). A site can have either or both on, and a payment goes by the one its bank accounts call for.

:::warning
Banks differ in what they accept within the standard. Send your bank a test file, and wait for its confirmation, before the first real payment.
:::

## Canadian bank accounts

A bank account whose country is `CA` is checked by `CanadianBankRoutingValidator`. Its routing number is the institution (three digits) and the branch's transit number (five digits). People type it as a cheque shows it (`12345-001`, transit first) or as a bank file has it (`000112345`, a zero, the institution and the transit); it is stored as the file has it. An account number is 5 to 12 digits.

`CanadianInstitutionNumbers.TryNormalize(value, out number)` reads both forms, digits only: clean the dash first. The check is of the form only: nothing says whether the branch exists.

## EFT originators

An `EftOriginatorProfile` (**Banking** → **EFT originators**, permission `ManageEftOriginators`) holds what the bank gave the business to send files from one of its own checking or savings accounts in Canadian dollars. One originator per account can be on.

| Property | Notes |
| --- | --- |
| `Name`, `IsEnabled`, `BankAccountId` | The business's account the money leaves from. Returned payments go back to it. |
| `OriginatorId` | Up to ten letters and digits. |
| `DestinationDataCentre` | The five digits of the data centre that receives the files. |
| `ShortName`, `LongName` | Up to 15 and 30 characters. The payee's statement shows the short one. |
| `DirectClearerUserId` | Only when the bank gave one. |
| `TransactionCode` | The code of payments that are not pay (default `450`). Pay statements are always sent as payroll (`200`). |
| `FirstFileCreationNumber` | The number of the first file, for a business that sent files from another system. |
| `MaxFileCredits` | A file that sends more is not made. |

The `EftOriginatorProfiles` recipe step, and the deployment step **EFT originators**, move them to another site. They hold the id of the bank account and no account number, so import the `BankAccounts` step first:

```json
{
  "steps": [
    {
      "name": "EftOriginatorProfiles",
      "Originators": [
        {
          "Name": "Contoso payroll",
          "IsEnabled": true,
          "BankAccountId": "4x8k2m0wq5n7r1tz3v6y9b0c1d",
          "OriginatorId": "CONTOSO001",
          "DestinationDataCentre": "00610",
          "ShortName": "CONTOSO",
          "LongName": "Contoso Ltd",
          "TransactionCode": "450",
          "FirstFileCreationNumber": 1,
          "MaxFileCredits": 50000.00
        }
      ]
    }
  ]
}
```

## Making a file

`Cpa005DisbursementProvider` (`DisbursementsConstants.Providers.Cpa005`, method `Ach`, shown as **Bank file (EFT, Canada)**) makes the file when a batch is released:

- Everything that can be refused is refused first: another currency, a source account without an originator, an arrival date in the past, a total over the limit, or a payee's account that is not Canadian. Only then are the account numbers revealed, each recorded as a Banking reveal.
- Files are numbered through `INumberSequence`, in one series for an originator ID and data centre, from 1 to 9999 and then from 1 again. A file that can't be made takes no number.
- Each payment has a reference, such as `0012-000003` (the file and the place in it), kept as the disbursement's `TraceNumber`. The bank names it when it returns the payment.
- The file is stored encrypted and downloaded from the batch by a person with `DownloadEftFiles`.

A Canadian bank's answer does not come back into the site as a file. The provider says so with `IDisbursementProvider.RecordsReturnsByHand`, and people with `ManageDisbursements` get **The bank returned it** on a disbursement and **The bank refused the file** on a batch. A returned pay deposit notifies the person, as with ACH.

## Permissions

| Permission | Allows |
| --- | --- |
| `ManageEftOriginators` | Add, change and delete EFT originators. |
| `DownloadEftFiles` | Download a bank file, which holds full account numbers. Security critical. |

Administrators get both.

## The file writer

```csharp
services.AddEftCore();
```

```csharp
var result = eftFileWriter.Write(new EftFileRequest
{
    OriginatorId = "CONTOSO001",
    DestinationDataCentre = "00610",
    FileCreationNumber = 12,
    CreationDate = today,
    ShortName = "CONTOSO",
    LongName = "Contoso Ltd",
    ReturnInstitutionNumber = "000112345",
    ReturnAccountNumber = "7654321",
    Payments =
    [
        new EftPayment
        {
            Direction = EftDirection.Credit,
            TransactionCode = EftTransactionCodes.Payroll,
            Amount = 1250.50m,
            FundsDate = payDate,
            InstitutionNumber = "000354321",
            AccountNumber = "1234567",
            Name = "Pat Doe",
            CrossReference = "0012-000001",
        },
    ],
});
```

The writer makes a header (A), credit (C) and debit (D) records of up to six payments each, and a trailer (Z) with the totals, every record 1,464 characters long. Accents and other characters the format can't hold are replaced by the nearest plain ones. When a value is missing or too long, `Succeeded` is `false` and `Errors` says why; no partial file is returned.

## Not covered

- Reading the bank's files of returned or refused payments. They are recorded by hand.
- Collecting money from customers' accounts (pre-authorized debits). The library writes debit records, but [Bank Debits](./bank-debits.md) collects US dollars only.
- Test entries without money. Verify a payee's account another way, such as a void cheque.
- The Canadian banking calendar. A batch without an arrival date takes the next weekday, so choose the date yourself around holidays.
- Delivery to the bank by a data pipeline.
- *Interac* e-Transfer.
