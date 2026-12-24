---
sidebar_label: ACH library
title: ACH library
description: "The ACH building block: the Nacha file model, IAchFileWriter and IAchFileReader for credits and debits (PPD, CCD, WEB), return and notification of change records with their codes, IAchReturnClassifier, the Federal Reserve IBankingCalendar and IAchFileTransport."
---

The ACH library writes and reads Nacha ACH files for every module that sends or collects money by ACH. It is two libraries, not a feature, and references no module, so Banking's Direct Deposit, a bank debit feature or any other originator uses the same format code:

| Project | Holds |
| --- | --- |
| `CrestApps.OrchardCore.Ach.Abstractions` | The file model and the writer's request in `CrestApps.OrchardCore.Ach.Models`; the code tables `AchSecCodes`, `AchServiceClassCodes`, `AchTransactionCodes`, `AchReturnCodes`, `AchChangeCodes` and `AchWebPaymentTypes`; `AchFormat` and `AchTraceNumbers`; and the contracts `IAchFileWriter`, `IAchFileReader`, `IAchReturnClassifier`, `IBankingCalendar` and `IAchFileTransport` in `CrestApps.OrchardCore.Ach.Services`. |
| `CrestApps.OrchardCore.Ach.Core` | `AchFileWriter`, `AchFileReader`, `AchReturnClassifier`, `FederalReserveBankingCalendar`, `ManualAchFileTransport` and `AddAchCore()`. |

Never write or parse a Nacha record yourself: build an `AchFileRequest` and call the writer, or call the reader. [Banking](./banking.md) writes its Direct Deposit files and reads the bank's return files with this library.

## Registration

```csharp
services.AddAchCore();
```

`AddAchCore()` registers the writer, the reader, the return classifier and the banking calendar as singletons, and the manual transport, once however many modules call it. Register your own implementation of a contract before the call to replace it. Add a transport with `services.AddAchFileTransport<TTransport>()`.

## Writing a file

An `AchFileRequest` says who sends the file to whom and when; each `AchBatchRequest` holds the entries of one Standard Entry Class, company and effective date:

```csharp
var result = achFileWriter.Write(new AchFileRequest
{
    ImmediateDestination = "021000021",
    ImmediateDestinationName = "First Bank",
    ImmediateOrigin = "1123456789",
    ImmediateOriginName = "Contoso Ltd",
    CreatedLocal = createdLocal,
    FileIdModifier = AchFormat.FileIdModifier(filesAlreadyToday),
    TraceSequences = sequences,
    Batches =
    [
        new AchBatchRequest
        {
            SecCode = AchSecCodes.Ccd,
            CompanyName = "Contoso Ltd",
            CompanyIdentification = "1123456789",
            CompanyEntryDescription = "INVOICE",
            EffectiveDate = effectiveDate,
            OriginatingDfi = AchTraceNumbers.OriginatingDfiOf("021000021"),
            Entries =
            [
                new AchEntryRequest
                {
                    Key = invoiceId,
                    IsDebit = true,
                    AccountType = AchAccountType.Checking,
                    RoutingNumber = routingNumber,
                    AccountNumber = accountNumber,
                    AmountCents = 125050,
                    IndividualId = "SA-00042",
                    Name = "Fabrikam Inc",
                    PaymentRelatedInformation = "INV-00042",
                },
            ],
        },
    ],
});
```

`result.Text` is the file: 94-character records, each followed by `\r\n`, filled with lines of nines to a block of ten. `result.File` holds its records, `result.TraceNumbers` the trace number of each entry by its `Key`, and `TotalCreditCents` and `TotalDebitCents` the totals.

| What | How the writer does it |
| --- | --- |
| Classes | PPD, CCD and WEB (`AchSecCodes`). Any other class is refused. |
| Credits and debits | `IsDebit` and `AccountType` pick the transaction code: 22 and 32 for credits, 27 and 37 for debits. `IsPrenote` writes the test codes (23, 33, 28, 38) with a zero amount. |
| Service class | 220 for a batch of credits, 225 for debits, 200 for both. A bank that asks for 200 on every batch sets `ServiceClassCode`; a code that does not allow the batch's entries is refused. |
| Offset entry | `Offset` names the originator's own account. The writer adds one entry that debits it for the credits over the debits, or credits it for the debits over the credits, and leaves it out when the batch nets to zero. |
| Same day | `IsSameDay` refuses a batch whose effective date is not the day the file is made, or an entry over one million dollars (`AchFormat.SameDayEntryLimitCents`). `AchBatchRequest.SameDayDescriptiveDate(window)` gives the company descriptive date `SD1300` that some banks read as the settlement window. |
| WEB | Put the payment type in `DiscretionaryData`: `AchWebPaymentTypes.Recurring` (`R`) or `Single` (`S`). |
| Addenda | `PaymentRelatedInformation` adds one payment related addenda (type 05) after the entry; the controls count it. |
| Trace numbers | The eight digits of the originating bank and a seven-digit sequence (`AchTraceNumbers.Create`). Give `TraceSequences` from a series kept per originating bank, one per entry and offset entry in file order, so no two files reuse a number: fewer than the file needs are refused, and a sequence past 9999999 starts over at 1. Every feature that sends files through one bank takes its numbers from one series, `AchTraceNumbers.SeriesOf(originatingDfi)`, or two entries share a trace number and a return matches both. The writer refuses a file that uses a trace number twice. Leave `TraceSequences` empty only for a file that is never sent, such as in a test. |
| Text | Every field is cleaned to upper-case letters, digits, spaces and `- . , & / '` (`AchFormat.Clean`): accents are dropped and other characters become spaces. Payment related information keeps every printable ASCII character (`AchFormat.CleanPaymentInformation`), so the `*` and `\` separators of a tax payment or remittance record stay; a line break or a character of another alphabet still becomes a space. An account number, that of a written offset entry included, that is blank or longer than 17 characters is refused, never cut. |
| Controls | Entry and addenda counts, the entry hash (the first eight digits of each receiving routing number, its last ten digits), the totals and the block count. |

The writer throws `ArgumentException` for a routing number that is not nine digits, an account number of an entry or a written offset entry that is blank or too long, a missing company entry description, an unsupported class, a service class that does not fit, a same-day batch that breaks the same-day rules, a batch without entries, a `Key` or a trace number two entries share, or fewer trace sequences than entries. It does not check a routing number's check digit, a zero amount on an entry that is not a prenote, or that the effective date is a banking day: check those before you build the request. `IAchFileWriter.Format(file)` writes the records of an `AchFile` as they are, without computing anything.

## Reading files

`IAchFileReader.Read(text)` reads a whole file into an `AchFile` and checks it: records of the wrong length or type, records out of place, and batch and file controls whose counts, hashes, totals or block count do not match the entries are listed in `Problems`. It reads files with or without line breaks between records, also when a line break or an end-of-file mark follows the last record. A file this library wrote gives the same text when it is read back and formatted again; a file from another writer may not, such as when its fields hold other fill characters.

`IAchFileReader.ReadReturns(text)` reads a bank's return file. Each return addenda (type 99) gives an `AchReturn` and each notification of change addenda (type 98) an `AchNotificationOfChange`, both with the entry detail record they followed. `Problems` lists an addenda shorter than 79 characters, a missing batch or file control, and a batch or file control that counts other batches or records than the file holds. Each is an `AchReturnFileProblem`, whose `Describe(S)` gives its localized text. `Problems` keeps the first 100, and `MoreProblems` counts the rest. A problem means the file may be cut: the returns that were read are still given, so apply them and ask the bank for the whole file. Several files sent as one are each checked.

Only a `Return` says that the payment came back. A dishonored or contested return answers an earlier return, so never mark a payment returned, or pay it again, because of one: check `AchReturn.Kind` first. `AchReturnCodes.KindOf(code)` gives the kind of a code. It takes the whole ranges R61 to R70 and R71 to R79, with the codes `Describe` has no text for (R63 to R66, R78 and R79), so none of them is taken for a payment that came back.

| Return layout | Codes (`AchReturnKind`) | Fields read |
| --- | --- | --- |
| Return | Any other code: R01 to R53, R80 to R85 (`Return`) | Original trace number, return code, date of death, original receiving bank, addenda information, addenda trace number. |
| Dishonored return | R61 to R70 (`Dishonored`) | Also the trace number and code of the return it dishonors. |
| Contested dishonored return | R71 to R79 (`Contested`) | Also the trace number and code of the return and of the dishonored return it answers. |

`AchReturnCodes.Describe(code, S)` gives the localized text of each code from R01 to R85, and `AchChangeCodes.Describe(code, S)` of each change code from C01 to C13. Records keep the code; describe it where it is shown.

`IAchFileReader.ReadCorrection(code, correctedData)` reads the corrected data of a notification by its change code into an `AchChangeCorrection`: the routing number (C02, C03, C07), the account number (C01, C03, C06, C07), the transaction code and the account type it gives (C05, C06, C07), the name (C04), the foreign receiving bank (C08), the individual id (C09) and the company name and identification (C10, C11, C12). C13 corrects nothing, and an unknown code gives `null`. `ChangesAccount` says whether the correction changes the receiver's bank account.

## Classifying returns

`IAchReturnClassifier.Classify(code)` tells what a return means for the originator:

| Codes | `Action` | Also |
| --- | --- | --- |
| R01, R09 | `Retry` | `MaxRepresentments` is 2. |
| R02, R03, R04 | `AccountUnusable` | Ask the receiver for another account. |
| R05, R07, R10, R11, R29 | `AuthorizationRevoked` | `RequiresReview`: revoke the authorization, notify, stop automatic payments. |
| Any other code | `Other` | `RequiresReview`. |

Each classification also says whether the code counts toward the unauthorized return rate (`IsUnauthorized`: R05, R07, R10, R11, R29, R51) or the administrative return rate (`IsAdministrative`: R02, R03, R04), whether the code is a Nacha return code (`IsKnown`), and its `Kind`.

## Banking calendar

`IBankingCalendar` is the days the ACH network settles. `FederalReserveBankingCalendar` follows the Federal Reserve Banks: weekdays less New Year's Day, the birthday of Martin Luther King, Jr., Washington's Birthday, Memorial Day, Juneteenth (from 2021), Independence Day, Labor Day, Columbus Day, Veterans Day, Thanksgiving Day and Christmas Day. A holiday on a Sunday is observed the next Monday; a holiday on a Saturday is not moved, so the Friday before stays a business day.

| Member | Gives |
| --- | --- |
| `GetHolidays(year)` | Each `BankingHoliday` with its date and the day banks close for it. |
| `IsHoliday(date)`, `IsBusinessDay(date)` | Whether banks close for a holiday, and whether entries settle. |
| `NextBusinessDay(date)`, `AddBusinessDays(date, days)` | Business days after a day, or a number of them from it (back for a negative number). |
| `GetSettlementDate(effectiveDate)` | The effective date when it is a business day, otherwise the next business day. |

## File transport

`IAchFileTransport` moves files between the originator and its bank: `SendAsync` sends a file and says where it stands (`AchTransmissionResult`, `AchTransmissionStatus`), `ReceiveAsync` gives the files the bank sent back, and `AcknowledgeAsync` records that a received file was imported, so it is not given again. Each call names the originator (`AchTransportOriginator`) it is made for. The library ships only `ManualAchFileTransport`, which leaves both to a person: a file waits to be downloaded and uploaded to the bank's portal (`AwaitingManualUpload`), and return files are uploaded by hand.

## Rules to confirm with your bank

The credit file format is the one Direct Deposit already sent. These rules are not verified against the Nacha Operating Rules; confirm them with your originating bank before you send money with them:

| Rule | What the library does |
| --- | --- |
| Same-day limit | Refuses an entry over $1,000,000. Nacha has [announced a limit of $10,000,000](https://www.nacha.org/rules/increasing-same-day-ach-dollar-limit-10-million-0) from September 17, 2027, which the library does not apply. |
| Same-day batches | Requires the effective date to be the day the file is made, and offers `SD` and the window's time as the descriptive date. |
| WEB entries | Leaves the payment type (`R` or `S`) to the caller and does not require it. |
| Offset entries of debits | Credits the originator's account in the same batch, which makes its service class 200 rather than 225, in a WEB batch too. |
| Payment related addenda | Writes at most one type 05 addenda per entry. |
| Trace numbers in one batch | Follow the order of the entries, so a series that starts over at 1 inside a batch is no longer ascending there. |
| Totals of a return file | Counts the transaction codes 21 and 31 (returned credits) as credits, and 26 and 36 (returned debits) as debits. |
| Dishonored and contested returns | Reads the return trace number, the return codes and the dishonored return's trace number at the positions of the type 99 layouts above. Takes R63 to R66, R78 and R79 for dishonored or contested returns too. |
| Changes C04 and C08 to C12 | Reads the name, foreign bank, individual id and company fields at fixed positions of the corrected data. |
| Return code descriptions | Gives each code from R01 to R85 a short text in its own words. |
| Return rates | Counts R05, R07, R10, R11, R29 and R51 as unauthorized, and R02, R03 and R04 as administrative. |
| Retries | Allows two after R01 or R09. It does not know the time window in which an entry may be presented again. |
| Effective dates on a closed day | Takes the next business day as the settlement date. |
