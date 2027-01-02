---
sidebar_label: EFT
title: EFT
description: "EFT Origination: bank files in the standard of the account's country (Canada's CPA 005 first), originators, file numbers, test files, how a batch is sent and settled, and how to add another country's format."
user_manual:
  - user-manual/finance/eft-files
---

EFT (electronic funds transfer) moves money between bank accounts by bank file, as ACH does in the United States. Each country has its own file standard. **EFT Origination** (`CrestApps.OrchardCore.Banking.EftOrigination`) makes those files for any module. It depends on Bank Accounts only; with [Disbursements](./banking.md#disbursements-and-direct-deposit) on, batches are sent as EFT files.

The site makes the file, and a person uploads it to the bank. There is no connection to a bank, a vendor or an API. A payment company's API would be a provider of its own in its own module, as Plaid Transfer is.

| Part | Project | Holds |
| --- | --- | --- |
| Contracts | `CrestApps.OrchardCore.Banking.Abstractions`, namespace `.EftOrigination` | `EftOriginatorProfile`, `IEftFileService`, `IEftFileFormat` and its neutral payment model. |
| Services | `CrestApps.OrchardCore.Banking.Core` | `EftFileService`, `Cpa005FileFormat`, and `EftDisbursementProvider` for Disbursements. |
| File library | `CrestApps.OrchardCore.Eft.Abstractions`, `CrestApps.OrchardCore.Eft.Core` | `ICpa005FileWriter`, `Cpa005TransactionCodes`, `CanadianInstitutionNumbers` and `AddEftCore()`. No module, and no reference to Banking. |
| The feature | `CrestApps.OrchardCore.Banking` | The originators' pages, permissions, recipe and deployment steps. |

It works beside [Direct Deposit](./banking.md#providers) for US dollars (ACH). `IDisbursementService.FindBankTransferMethodAsync(account)` says which of the two sends from an account; Payroll uses it.

:::warning
No bank has accepted a file made here yet. Banks differ in what they accept within a standard. Send your bank a test file, and wait for its confirmation, before the first real payment.
:::

## Originators

An `EftOriginatorProfile` (**Banking** → **EFT originators**, permission `ManageEftOriginators`) says how the business appears on the files of one of its own checking or savings accounts. One originator per account can be on. The account's own page shows it under **Bank files (EFT)**.

| Property | Notes |
| --- | --- |
| `Name`, `IsEnabled`, `BankAccountId` | The business's account the money leaves from. Returned payments go back to it. |
| `Format` | The name of the file format, such as `Cpa005`. Chosen automatically when only one reaches the account, by its country and currency. |
| `MaxFileCredits` | A file that sends more is not made. |
| `Properties` | The format's own settings, under the name of their type. |

## Supported formats

### Canada (CPA 005)

`Cpa005` writes Payments Canada Standard 005 in Canadian dollars. Its settings are `Cpa005OriginatorSettings`:

| Property | Notes |
| --- | --- |
| `OriginatorId` | Up to ten letters and digits. |
| `DestinationDataCentre` | The five digits of the data centre that receives the files. |
| `ShortName`, `LongName` | Up to 15 and 30 characters. The payee's statement shows the short one. |
| `DirectClearerUserId` | Empty sends the originator ID, which the bank specifications we compared ask for. |
| `TransactionCode` | The code of payments whose purpose has none of its own (default `450`). |
| `FirstFileCreationNumber` | The number of the first file made on this site. |
| `FirstLine` | A line the bank asks for before the header. |
| `TestFileNumber` | What the bank asks for in place of a test file's number, such as `TEST`. |
| `MaxDaysAhead` | How far ahead the bank takes a payment. Empty for the standard's 173 days. |
| `IsOneDirection` | The bank takes credits and debits only in files of their own. |

The writer follows the standard. What a bank adds to it goes in these settings, never in code. No bank's settings are listed here yet, because none has confirmed a file.

The payment's purpose (`BankPaymentPurposes`) gives its code: `Payroll` 200, `Dividend` 250, `Rent` 400, `Bill` 430, `Expense` 452 and `Supplier` 460.

#### Canadian bank accounts

A bank account whose country is `CA` is checked by `CanadianBankRoutingValidator`. Its routing number is the institution (three digits) and the branch's transit number (five digits), typed with a dash between them in either order (`12345-001` or `001-12345`), or as the nine digits of a bank file (`000112345`). Eight digits without a dash are refused, because they could name two banks. The number is stored as the file has it, and the account page shows it as "Institution 001, transit 12345". An account number is 5 to 12 digits. The check is of the form only: nothing says whether the branch exists.

## Recipes

The `EftOriginatorProfiles` recipe step, and the deployment step **EFT originators**, move originators to another site. They hold the id of the bank account and no account number, so import the `BankAccounts` step first. **The number of the last file does not move.** On the new site, use **Set the next file number** before the first file.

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
          "Format": "Cpa005",
          "MaxFileCredits": 50000.00,
          "Properties": {
            "Cpa005OriginatorSettings": {
              "OriginatorId": "CONTOSO001",
              "DestinationDataCentre": "00610",
              "ShortName": "CONTOSO",
              "LongName": "Contoso Ltd",
              "TransactionCode": "450",
              "FirstFileCreationNumber": 1
            }
          }
        }
      ]
    }
  ]
}
```

## Making a file

`IEftFileService.CreateAsync` makes a file for any caller, so those who send and those who collect share its checks and its numbers:

- Everything that can be refused is refused before an account number is read: a currency the format doesn't hold, an account without an originator, a date in the past or too far ahead, a total over the limit, a name the file can't hold, a test entry without money, or a payee's account that is closed, not verified any more, not a deposit account, or out of the format's reach. Payee accounts are checked again here, because one can change after its payment was recorded.
- Files are numbered through `INumberSequence`, in the series the format gives. A file that can't be made takes no number. When another file is being made, the release is refused and the batch stays open.
- Each payment gets a reference that is unique on the site, whatever the originator, such as `0000000012-000003`. It is the disbursement's `TraceNumber`, and the bank names it when it returns the payment.

**Make a test file** (`CreateTestAsync`) writes one payment of 1.00 from the business's account to itself and takes no number. **Set the next file number** (`SetNextNumberAsync`) corrects the series, such as when the bank expects another number after a refused file.

## Sending and settling a batch

`EftDisbursementProvider` (`DisbursementsConstants.Providers.Eft`, method `Eft`, shown as **Bank file (EFT)**) hands a batch to the service. The file is stored encrypted.

- A download needs `DownloadEftFiles` and is recorded on the batch (`DownloadedUtc`, `DownloadedBy`). The next one warns that the bank may have the file.
- **Mark the file sent** records who sent it and when (`DeliveredUtc`, `DeliveredBy`). Until then the batch can't be marked paid, by a person or by the workflow task.
- The bank's answer does not come back into the site as a file. **The bank returned it** on a disbursement asks for the bank's code or reason, and **The bank refused the file** on a batch fails its payments. A returned pay deposit notifies the person, as with ACH.

## Permissions

| Permission | Allows |
| --- | --- |
| `ManageEftOriginators` | Add, change and delete EFT originators, and set the next file number. |
| `DownloadEftFiles` | Download a bank file, or make a test file, which hold full account numbers. Security critical. |

Administrators get both.

## Add a format for another country

Implement `IEftFileFormat` and register it. Originators, batches, pages and Payroll need no change.

```csharp
services.AddEftFileFormat<MyFileFormat>();
```

1. Give a `Name` you never change, a `DisplayName`, and the `Countries` and `Currencies` the files reach.
2. Keep the format's settings in a type of its own in the originator's `Properties` (`profile.Put(settings)`), with a `DisplayDriver<EftOriginatorProfile>` for its card and an `IEftFormatSettingsSchema` for the recipe schema. `ValidateOriginator` checks them and names the setting each problem is about.
3. Check everything in `Validate`. It runs before any account number is read, so the context's numbers are empty.
4. Return bytes, a file name and a content type from `Write`. The file need not be fixed-width text.
5. Override `GetNextArrivalDate` with the country's bank holidays. The default is the next weekday.
6. Add an `IBankRoutingValidator` when the country's numbers have a form to check.

`EftFileFormatSeamTests` is a small example, from an originator to a released batch.

## Not covered

- Automatic delivery. It needs one bank file transport shared with ACH, not a second copy.
- Reading the bank's files of returned or refused payments, and a full file history like ACH's.
- Collecting money through [Bank Debits](./bank-debits.md), which collects US dollars only. The Canadian writer can write debit records.
- The Canadian bank holiday calendar. A batch without an arrival date takes the next weekday, so choose the date yourself around holidays.
- Formats for other countries.
- Test entries without money. Verify a payee's account another way, such as a void cheque.
- *Interac* e-Transfer.
