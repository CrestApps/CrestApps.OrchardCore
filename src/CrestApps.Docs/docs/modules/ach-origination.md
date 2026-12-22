---
sidebar_label: ACH Origination
title: ACH Origination
description: "Originators, a record of every ACH bank file, returns and notices of change, for every module that sends or collects money by ACH."
user_manual:
  - user-manual/finance/ach-files
---

**ACH Origination** (`CrestApps.OrchardCore.Banking.AchOrigination`) is the part of [Banking](./banking.md) that every module goes through to send or collect US dollars by ACH bank file. It keeps the values the bank gave the business, makes each file with the [ACH library](./ach.md), records it, and matches what the bank sends back to the payment it is about. [Direct Deposit](./banking.md#providers) builds on it.

| | |
| --- | --- |
| **Feature ID** | `CrestApps.OrchardCore.Banking.AchOrigination` |
| **Depends on** | Bank Accounts. **Direct Deposit** depends on it. |
| **Namespaces** | `CrestApps.OrchardCore.Banking.AchOrigination`, with `.Models` and `.Services` (`Banking.Abstractions` and `Banking.Core`) |
| **Collection** | `AchOrigination` |

## Records

| Record | Holds |
| --- | --- |
| `AchOriginatorProfile` | One of the business's own checking or savings accounts, and what the bank gave to send files from it: immediate origin and destination, company name, identification and discretionary data, the originating bank (ODFI), the default entry description, the offset entry, same-day entries (off), the transport, the most a file and a day may send and collect, and the return rates the report alerts on. One profile per account can be on. |
| `AchOriginatedFile` | A bank file: profile, file name, file id modifier, business day, batches, counts and totals, entry hash, the SHA-256 of its bytes, who made, downloaded and sent it, when the bank first sent back something about it, and its status. Its content is stored encrypted, outside the database (`App_Data/Sites/{tenant}/AchFiles`). |
| `AchOriginatedEntry` | One payment of a file: owner kind and id, name, amount, debit or credit, trace number, the bank account and its last digits. |
| `AchReturnItem` | One line of a bank's return file: a return, a dishonored or contested return, or a notice of change, with its entry, code, status and who settled it, and the bank, amount and last four digits the line names. `IsAnswer` says that the line is about its payment beyond doubt; only then does it name the file. The corrected data of a notice is a `ProtectedValue`. |

No record, log line, event or audit entry holds a full account number. Only the stored file does, and `DownloadAchFiles` guards it.

`AchFileStatuses.Transitions`:

| From | To |
| --- | --- |
| `Created` | `Transmitting`, `Transmitted`, `Rejected` |
| `Transmitting` | `Created`, `Transmitted`, `Rejected` |
| `Transmitted` | `Acknowledged`, `Rejected` |
| `Acknowledged` | `Rejected` |
| `Rejected` | none |

## Making a file

```csharp
var profile = await achOriginatorProfileService.FindForAccountAsync(businessAccount);

var result = await achFileService.CreateAsync(new AchFileCreateRequest
{
    Profile = profile,
    OwnerKind = "InvoiceCollection",
    GroupId = collectionRun.ItemId,
    Batches =
    {
        new AchFileCreateBatch
        {
            SecCode = AchSecCodes.Ccd,
            EffectiveDate = collectOn,
            Entries =
            [
                new AchFileCreateEntry
                {
                    OwnerId = collection.ItemId,
                    BankAccountId = collection.BankAccountId,
                    Name = "Fabrikam Inc",
                    Amount = 1250.50m,
                    IsDebit = true,
                },
            ],
        },
    },
});
```

The module also registers an `IAchEntryHandler` for its `OwnerKind`, with `AddAchEntryHandler<T>()`. Without one the file is made but can't be sent: a file goes out only while something can answer for its payments, say that they may still go, and close the ones the bank returns.

`result.File` is the recorded file and `result.TraceNumbers` the trace number of each entry by its `OwnerId`. When `Succeeded` is `false`, `Errors` says why and nothing was recorded. The file, its entries and your own changes are saved in the same unit of work.

| Rule | How `IAchFileService` keeps it |
| --- | --- |
| A file is made once | `OwnerKind` and `GroupId` name the record the file is made for. Asking again returns the same file, and two requests at once make one. A payment that is in another file that was not rejected is refused, so each new attempt to collect or pay needs an `OwnerId` of its own. |
| Trace numbers never repeat | Every file of one originating bank takes its trace numbers from one number series, whichever module asks. Never take them yourself. |
| File id modifiers | `A` to `Z`, then `0` to `9`, for the files of one origin and destination on the business's day. A thirty-seventh file in a day is refused. |
| Numbers | Routing numbers must pass their check digit, and an amount must be more than zero unless the entry is a test entry. |
| Arrival day | A banking day of the Federal Reserve that is not past. The refusal names the next banking day. Today is accepted only when the profile allows same-day entries, and then no entry may be over the **Largest same-day entry** setting. |
| Limits | A file that passes the profile's limit for a file or a day is refused. |

### Sending it

Once a file may have left the site, only what the bank sends back or what a person says moves it. Each of these facts is kept on the file:

| Fact | Set when | Effect |
| --- | --- | --- |
| `DownloadedUtc`, `DownloadedBy` | Someone downloads the file | The file may be at the bank, so nothing sends it until a person marks it sent or says that it was not uploaded. |
| `ClaimToken`, `TransmissionStartedUtc` | Something starts to send the file | Only the holder of the token can end it. For 30 minutes (`AchFileStatuses.SendingTime`) nobody can let the file be sent again or reject it. |
| `ProcessedUtc` | A return or notice of change that fits one payment of the file is imported | The bank processed the file. It counts as sent, and is never sent again, reopened or rejected. |

| Member | Does |
| --- | --- |
| `CheckSendAsync` | Says why the site can't send the file now, or gives `null`: it was downloaded, the bank processed it, it is being sent, the day its money arrives has passed, or a line the bank sent back can be about one of its payments and nobody answered it yet. `TransmitAsync` and `ClaimAsync` refuse a file for the same reasons. Make the payments of a file that is too late again, once the file is marked not sent. |
| `MayBeAtBankAsync` | Says whether the bank may have the file, also when it is not recorded as sent: someone downloaded it, or a line of the bank can be about one of its payments. The pages ask before they give out such a file. |
| `ListWaitingAsync` | Lists the files of one owner kind that wait to be sent, however old they are. |
| `DownloadAsync` | Reads the content. Every download is recorded on the file before the content is given. A rejected file is not given: its payments may be in another file. |
| `ConfirmNotUploadedAsync` | Records that a downloaded file was not uploaded, so the site may send it. |
| `TransmitAsync` | Hands the file to the profile's `IAchFileTransport`. `Transmitting` is saved first, so a send that stops half way is never repeated by itself. A transport that waits for a person (`AwaitingManualUpload`) leaves the file `Created`: it was not sent. |
| `ClaimAsync` | Takes a file for something other than its transport, such as a data pipeline. The file is saved as `Transmitting` before anything leaves the site, and only one caller gets it. Keep the `ClaimToken` of the file it returns. |
| `CompleteClaimAsync` | Records that the one who took the file delivered it. It fails when the token no longer holds the file, because someone marked it sent, reopened or rejected it meanwhile. The bank may then have the file twice: tell a person. |
| `ReopenAsync` | Lets a `Transmitting` file be sent again, once a person asked the bank and it does not have the file. It is refused while something is still sending it, and when the bank processed the file. |
| `MarkTransmittedAsync` | Records that the file reached the bank. A second call changes nothing and raises no event. |
| `AcknowledgeAsync` | Records that the bank accepted the file. |
| `RegisterAsync` | Records a file that was made before files were recorded, from its content and its payments. Asking again, or at once, gives the same file. When the bank already sent back a return or a notice of change for one of its payments, someone uploaded the file, so it is recorded as sent. |
| `RejectAsync` | Records that the bank refused the file, or that it was never sent. It closes the payments through their `IAchEntryHandler`, and they may go in another file. Any file but a waiting one that nobody downloaded needs `notProcessed`: the person confirmed that the bank did not process it. It is refused while something is still sending the file, when the bank sent back anything about the file, which proves it was processed, and while the feature of the payments is off. |

A file left `Transmitting` waits for a person, who asks the bank and then marks it sent, lets it be sent again, or rejects it.

The library ships the manual transport. To deliver files another way, implement `IAchFileTransport`, register it with `AddAchFileTransport<T>()`, and choose it in the profile's **Files are sent**. Each call names the originator (`AchTransportOriginator`), so one transport can serve several banks. `ReceiveAsync` gives a file on every call until `AcknowledgeAsync` is called for it, which happens only after what the file changed is saved.

## Returns and notices of change

`IAchReturnService.ImportAsync` reads a bank's file and matches each line to an entry by its trace number. An entry that goes the other way than the one the bank sends back never matches: a returned debit leaves a credit with the same trace number as it is.

| Line | What happens |
| --- | --- |
| Return (`R01` to `R53`, `R80` to `R85`) | The payment is closed through its `IAchEntryHandler`, once. |
| Dishonored (`R61`...) and contested (`R71`...) return | Waits for a person (`NeedsReview`). It never marks a payment returned, settled or retryable. |
| Notice of change (`C01`, `C02`, `C03`, `C05`, `C06`, `C07`) | Waits to be applied (`Pending`), or is applied at once when the import asks for it. |
| Another change code, or a return of a payment that can't be returned | Waits for a person, with the reason. |
| A return while the feature of its payment is off | Waits for a person (`CanRetry`). Turn the feature on and choose **Try again** (`RetryAsync`). |
| A line for a file nobody sent, claimed or downloaded | Waits for a person (`CanRetry`), and leaves the file as it is. While it waits, the site does not send the file by itself: mark the file sent, reject it or answer the line. If the bank has the file, mark it sent, then choose **Try again** or import the bank's file again. When the bank also sent the same line before the payment was made, the note says both, and there is no **Try again**: a person asks the bank first. |
| A return that names another bank, amount or account than its payment, or a trace number several payments have | Waits for a person, who asks the bank and then chooses **Apply to this payment** (`ListPaymentsAsync`, `ApplyToPaymentAsync`). |
| A trace number no entry has, or only an entry that goes the other way or that was made after the line was received | Recorded as `Unmatched`; `Note` says when the entry goes the other way. Importing the file again looks once more, also after a person recorded it as reviewed, because that person may not have been allowed to see the payment. A line that has its payment is left as it is when someone who may not see the payment imports the file. While it can be about a payment of a file that is not recorded as sent, that file is not sent by itself, also when someone recorded the line as reviewed, until a person who may see the payment answers. |

Each line is known by its trace number, code, and the bank, amount and last four digits it names, so the same line is recorded and applied once, however often its file is imported, also when two people import it at the same time. A line that names something else is another line, and so is a return with another trace number of its own (`BankTraceNumber`). When a line has none and looks like one that was dealt with before the payment was made or sent, nobody can tell which it is: it is recorded by itself and waits for a person. The import holds the lock of each file its lines are about, so nobody sends or rejects one meanwhile.

The trace number finds the payment. The line counts as the bank's answer only when the rest of it fits too: one payment has the trace number, the receiving bank is the payment's, the amount of a return is the payment's, and so is the account number when the bank gives it. The account number is compared with the stored one (`IBankAccountService.HasNumbers`), or by its last four digits once the account has other numbers, and is never kept or shown. A bank may leave the number out or mask it; then it is not compared, or only by the digits that are left. A line that fits also records on its file that the bank processed it (`ProcessedUtc`), also when it changes no payment. A line that does not fit changes nothing on the file, and does not keep a later line that fits from being applied.

A return, dishonored or contested ones included, holds the payments with its trace number (`ListHeldPaymentsAsync`): they are not recorded as paid until the return is applied, or a person who may act on the payment says that it was not returned (`ConfirmNotReturnedAsync`, which keeps the payments in `AchReturnItem.NotReturned`). Recording the return as reviewed (`ReviewAsync`) ends no hold, because whoever does it may not have been allowed to see the payment. A reviewed return can still be applied to its payment. A line received before the payment's file was made, such as a return from an older payroll system that used the same trace numbers, is never about the payment: it holds nothing and is not offered. For a payment sent before files were recorded, the day it was submitted counts, not the day its file got a record.

What a person must look at (a cut file, control counts that do not match, a line that needs review) is in `AchReturnImportResult.Problems`, on the import page, in the log, and in `IAchEntryHandler.ImportedAsync`, also when the file returned no payment. Each of them gets the first 100, and `MoreProblems` counts the rest. Direct Deposit passes it on to its batch observers, which start **Disbursement returns applied**.

Applying a notice changes the bank account the entry was sent to, only while it still has the numbers the entry was sent with. When the numbers changed since, the notice waits for a person. A closed account is not changed. An account the business collects from, or that small deposits check, keeps its status, because its bank answers for the correction. See [When an account's numbers change](bank-debits.md#when-an-accounts-numbers-change). Any other corrected account becomes **Unverified**, also when only its type (checking or savings) was corrected. The item keeps the status the account has afterwards (`AccountStatus`) and whether it must be checked before money goes to it (`NeedsAccountCheck`), and the pages say so.

A file someone imports by hand is not proof that the bank wrote it. When such a notice corrects a number, the account gets `NeedsCheckBeforePayout`: it keeps its status, but `CanReceivePayments()` is `false`, so no refund or deposit goes there. A notice `ReceiveAsync` fetched from the bank does not set it, also when a person applies it later. To lift it, set the account to **Unverified** and verify it again.

 `AchReturnItem.DueDate` is the banking day to apply it by, counted from the day it was imported.

## Extension points

| Contract | For |
| --- | --- |
| `IAchEntryHandler` (`AddAchEntryHandler<T>()`) | Required for each kind of payment in the files, or they can't be sent. The module whose payments they are: `ReturnAsync` closes a returned payment, `RejectAsync` the payments of a rejected file, `FindUnregisteredAsync` finds a payment sent before files were recorded. It runs in the unit of work of the import. |
| `IAchOriginationObserver` (`AddAchOriginationObserver<T>()`) | Anything that follows files and returns. It runs in the unit of work of the change: start outside work, such as a workflow, after it commits. |
| `IAchFileTransport` (`AddAchFileTransport<T>()`) | A way to deliver files and fetch return files. |

## Permissions

| Permission | Allows |
| --- | --- |
| `ManageAchOriginators` | Originators, and **Settings** → **Banking**. |
| `TransmitAchFiles` | Send a file, mark it sent, accepted or rejected, say that it was not uploaded, or let it be sent again. Also needed to publish a data pipeline that reads bank files. |
| `DownloadAchFiles` | Download a file, with every account number in it, from its page or from its disbursement batch. Also needed to publish a data pipeline that reads bank files. Security critical. |
| `ManageAchReturns` | Import a file of returns, here or from the disbursement batches, try a line again, apply a return to a payment the person may act on or say that the payment was not returned, and record a line as reviewed. Applying a notice also needs `ManageBankAccounts`. |
| `ViewAchFiles` | Files, returns and the report. The other four imply it. |

A person who may not see the records of a source (see [who sees which disbursements](./banking.md#who-sees-which-disbursements)) does not see its files and returns either.

## Settings

**Settings** → **Banking** (`AchOriginationSettings`):

| Setting | Default |
| --- | --- |
| `SameDayEntryLimit` | 1,000,000 USD |
| `NoticeWindowDays` | 6 banking days |

## Report

**ACH return rates** (`ach-return-rates`) needs the Reports feature and `ViewAchFiles`. It counts the entries of the files sent in the period and those of them the bank returned, credits and debits apart, for each originator, with an alert when its debits pass one of the originator's limits. Test entries, and files that were not sent or were rejected, are not counted.

## Workflows

Category Banking:

| Activity | Starts or does |
| --- | --- |
| **ACH File Transmitted** (`AchFileTransmittedEvent`) | Once for each file sent. |
| **ACH Return Received** (`AchReturnReceivedEvent`) | Once for each return, dishonored and contested ones included (`Kind`). `Action` is what the code asks for: `Retry`, `AccountUnusable`, `AuthorizationRevoked` or `Other`. |
| **ACH Notice of Change Received** (`AchNocReceivedEvent`) | Once for each notice, with `DueDate`. |
| **Apply ACH Returns** (`ApplyAchReturnsTask`) | Imports the text its Liquid template gives, or, when it is empty, the files waiting at the originators' transports. `ApplyNotices` also applies the notices that wait. The outcomes are `Done`, `NeedsReview` and `Failed`; the output holds `Returned`, `Corrected`, `Pending`, `NeedsReview`, `Unmatched`, `AlreadyImported`, `Problems` (the first 100) and `MoreProblems` (how many more there are). |

Files, downloads, returns and settled lines are recorded in the Audit Trail in the category **ACH origination** when Audit Trail is on.

## Recipes and deployment

The `AchOriginatorProfiles` step imports originators, matched by id and then by name. The **ACH originators** deployment step exports them. Import the `BankAccounts` step first: a profile names its account by id.

```json
{
  "steps": [
    {
      "name": "AchOriginatorProfiles",
      "Originators": [
        {
          "ItemId": "4kq0w7x2d9n3b6m1v8c5z0t2yh",
          "Name": "Contoso payroll",
          "IsEnabled": true,
          "BankAccountId": "4hs2m8q1c7v3x9b5n0k6j4w2tr",
          "ImmediateOrigin": "1123456789",
          "ImmediateOriginName": "CONTOSO LTD",
          "CompanyName": "CONTOSO LTD",
          "CompanyIdentification": "1123456789",
          "CompanyEntryDescription": "PAYROLL",
          "AllowSameDay": false,
          "MaxFileCredits": 50000
        }
      ]
    }
  ]
}
```

Files and returns are not exported: they are a site's own history.

## Upgrading from bank file settings

Before this feature, the settings were kept on the bank account (`NachaOriginSettings` in its properties). They move to originators by themselves:

- A site with Direct Deposit on gets ACH Origination turned on when it starts.
- The resumable step `Banking.NachaOriginSettingsToProfiles` moves the accounts in groups of 25 and carries on where it stopped after a restart. Each account and its originator are saved together, and running it again adds nothing.
- An account not moved yet is moved the first time its originator is needed, and an account an older recipe imports is moved when it is saved.

Payments sent before the upgrade have no recorded file. Their returns are still matched by trace number.

A Direct Deposit batch that was released but not delivered before the upgrade gets its file recorded when a pipeline or a person takes it, and then has the same page, actions and rules as any other. The site can't tell whether someone uploaded such a file by hand. Before you turn on a pipeline that sends bank files, open each of these batches, download its file, and mark the ones the bank already has as sent.

## Confirm with your bank

These values follow the Nacha Operating Rules as commonly published and are **not verified against them**. Confirm each with your originating bank, and change the setting when it answers otherwise:

| What | Default | Where to change it |
| --- | --- | --- |
| Most a same-day entry may be | 1,000,000 USD. Nacha has announced a higher limit from September 2027. The ACH library itself refuses more than 1,000,000 USD, so a higher setting has no effect yet. | **Settings** → **Banking** |
| Banking days to apply a notice of change | 6, counted from the day it was imported. The bank may count from the day it received the notice. | **Settings** → **Banking** |
| Return rate alerts | 0.5% unauthorized, 3% administrative, 15% overall, over the period of the report. The rules measure a set number of days. | The originator |
| Codes that count as unauthorized | R05, R07, R10, R11, R29, R51 | `IAchReturnClassifier` |
| Codes that count as administrative | R02, R03, R04 | `IAchReturnClassifier` |
| Whether same-day entries are allowed, and until when | Off. The site does not know the bank's cut-off times. | The originator |
| Whether the bank wants an offset entry | Off | The originator |
