---
sidebar_label: Banking
title: Banking
description: "Bank accounts, check printing and the check register, batched disbursements, ACH bank files with their returns, and direct deposit in the United States and Canada, in one module."
user_manual:
  - user-manual/finance/bank-accounts
  - user-manual/finance/checks
  - user-manual/finance/disbursements
  - user-manual/finance/ach-files
  - user-manual/finance/eft-files
---

The **Banking** module (`CrestApps.OrchardCore.Banking`) is everything about banking: the bank accounts money is paid from and to, printed checks, the money the business sends out, and direct deposit by bank file. Modules that pay people or businesses (Payroll, Marketplace) build on its features instead of keeping their own account numbers, checks or payouts.

| Feature ID | Name | Depends on |
| --- | --- | --- |
| `CrestApps.OrchardCore.Banking` | Bank Accounts | CrestApps Resources |
| `CrestApps.OrchardCore.Banking.Checks` | Checks | Bank Accounts |
| `CrestApps.OrchardCore.Banking.Disbursements` | Disbursements | Bank Accounts |
| `CrestApps.OrchardCore.Banking.AchOrigination` | [ACH Origination](./ach-origination.md) | Bank Accounts |
| `CrestApps.OrchardCore.Banking.DirectDeposit` | Direct Deposit | Disbursements, ACH Origination |
| `CrestApps.OrchardCore.Banking.EftOrigination` | [EFT Origination](./eft.md) | Bank Accounts |

All of them are in the Finance category and under the **Banking** admin menu. Projects: `CrestApps.OrchardCore.Banking.Abstractions` (models and contracts), `CrestApps.OrchardCore.Banking.Core` (stores, rules, the United States routing check and check line, English amounts in words, the PDF printer on [`CrestApps.OrchardCore.Pdf.Core`](./reports.md), the manual and check providers, the bank file provider, the prenote verifier, the encrypted file stores) and `CrestApps.OrchardCore.Banking` (the module). Direct Deposit writes and reads its bank files with the [ACH library](./ach.md) (`CrestApps.OrchardCore.Ach.Abstractions` and `.Core`), which Banking.Core references and registers. The namespaces are `CrestApps.OrchardCore.Banking` (bank accounts), `.Checks`, `.Disbursements`, `.AchOrigination`, `.EftOrigination` and `.DirectDeposit`.

Direct Deposit writes ACH files for US dollar accounts, and [EFT Origination](./eft.md) writes files in the standard of the account's country, Canada's first. Another country's format is a further [`IEftFileFormat`](./eft.md#add-a-format-for-another-country).

## Bank Accounts

The **Banking** module keeps one record for a bank account: one of the business's own, such as the account payroll is paid from, or one of a person or organization the business pays, such as an employee's pay account. Modules that send money by bank (Checks, Disbursements, Payroll) build on it instead of keeping their own account numbers.

### The bank account

<YouTube video="banking-bank-accounts" title="Video overview of bank accounts: adding the business own account and a payee account, verifying, seeing a full number, removing and My Bank Accounts" />

| Field | Notes |
| --- | --- |
| `Name` | The name the account is listed by, such as "Payroll funding". |
| `Owner` | A `PartyRef` (see [Parties](./parties.md)): a staff member, a user, an account or any kind a module adds. Empty for the business's own accounts. |
| `HolderName`, `BankName` | The name on the account as the bank knows it, and the bank's name. |
| `Kind` | `Checking`, `Savings`, `CreditCard`, `LineOfCredit`, `Cash` or `Other` (stored as numbers; the last four were added after the first two, so stored values keep their meaning). `BankAccountKinds.IsDeposit(kind)` is true for checking and savings only: a bank file (ACH) sends money only from and to a deposit account, and checks are drawn only on one (`BankAccountKinds.CanDrawChecks`). The other kinds name accounts a business keeps books for, such as a credit card or petty cash. |
| `Country`, `Currency` | Two-letter and three-letter ISO codes. The country decides how the numbers are checked. |
| `RoutingNumber` | The bank's number, without spaces or dashes. It names the bank, not the account, and is printed on every check. |
| `AccountNumber` | A `ProtectedValue`: the number protected with the tenant's Data Protection keys (purpose `Banking.AccountNumber`), with at most its last four characters kept in clear text as the hint. Screens show it as `••••6789`. |
| `AccountNumberLastFour` | The last digits (one to four letters or digits) of an account number the site doesn't hold, such as an account imported from another system that knew only them. It only tells people which account it is; nothing is paid or printed from it, and the site never makes up the rest. Storing the full number with `ApplyNumbers` clears it. `BankAccountNumbers.Masked` and `LastDigits` show either one. |
| `Status`, `StatusChangedUtc`, `StatusReason`, `VerifiedUtc`, `VerificationMethod` | Where the account is in its verification. |
| `NumberChangedUtc`, `CreatedUtc`, `ModifiedUtc` | When the numbers last changed, and the record's stamps. |
| `Properties` | Other modules' data on the account. |

Each account is a YesSql document in the `Banking` collection, with `BankAccountIndex` (name, owner kind and id, status, country, currency, created). The index holds no number.

#### Status

`BankAccountStatuses.Transitions` (a `TransitionTable<BankAccountStatus>`) allows these moves:

| From | To |
| --- | --- |
| `Unverified` | `VerificationSent`, `Verified`, `Failed`, `Closed` |
| `VerificationSent` | `Unverified`, `Verified`, `Failed`, `Closed` |
| `Verified` | `Unverified`, `Failed`, `Closed` |
| `Failed` | `Unverified`, `VerificationSent`, `Verified`, `Closed` |
| `Closed` | none: a closed account never opens again |

Only a `Verified` account can receive payments (`BankAccount.CanReceivePayments()`), and not while `NeedsCheckBeforePayout` is set: a [notice of change someone imported by hand](ach-origination.md#returns-and-notices-of-change) corrected its number, and it was not checked since. Ask `CanReceivePayments()`, not the status, before money goes to an account. A new routing or account number a person enters always takes the account back to `Unverified`, so money never goes to a number nobody checked. The admin editor refuses to verify an account in the save that changes its numbers. It changes the status only when somebody chose another one than the page showed, and refuses that while the account has a different status by then. It also refuses **Verified** when the numbers changed since the page was opened, and takes the routing number the page showed as not changed. A recipe step verifies an account only when it gives both numbers. An account may be stored without numbers (an import without sensitive data writes it that way); it can then be neither checked nor paid until someone enters them.

The admin editor requires the routing and account numbers when a payee's account (one with an `Owner`) is added, and on a person's own account page. One of the business's own accounts can be saved without them, known by its last four digits or by nothing, until something needs them: printing the check line on blank stock (`CheckPrinter` refuses it and names the account), a bank file, or a disbursement from or to the account (`IDisbursementService.CreateAsync` refuses it). Checks can be issued on it, queued for pre-printed stock or recorded as written by hand.

### The rules: `IBankAccountService`

Write numbers and status through `IBankAccountService`, never by setting the fields:

| Member | Does |
| --- | --- |
| `ApplyNumbers(account, routingNumber, accountNumber)` | Checks both numbers for the account's country, normalizes them and protects the account number. A blank value keeps the stored one; a number equal to the stored one changes nothing. Other numbers, and the first ones of an account that had none, leave it `Unverified`. Returns the refused numbers and why. |
| `ApplyCorrection(account, routingNumber, accountNumber, kind)` | Writes a correction the account's own bank sent. The status and the verification stay, and `BankAccount.Corrections` remembers the last digits before it. Use it only for what the bank said, such as a notice of change. |
| `TrySetStatus(account, status, reason, verificationMethod)` | Moves an unsaved account when the table allows it. |
| `ChangeStatusAsync(...)` | The same, and saves. |
| `StartVerificationAsync(account, verifierName)` | Asks a verifier to check the account and saves the status it returns. |
| `RevealAccountNumberAsync(account, reason)` | Reads the full number, writes a log entry (the account id, who read it and why, never the number) and tells the observers. The log entry is written whether or not the Audit Trail is on; keep the Audit Trail on so each read is also an event people can search. Call it only for a user with **Reveal bank account numbers**, or for a file a payment needs. |
| `GetUsagesAsync(account)` | Why records of other modules point to the account, such as checks drawn on it. |
| `ApplyLink(account, providerName, result)` | Writes what a link provider read from the bank on an unsaved account: the numbers go through `ApplyNumbers` (so a different number is recorded as `NumberChanged`), then the account moves to the result's status (usually `Verified`) with the provider as `VerificationMethod`. Fills `Kind` and an empty `BankName`. Refuses a closed account, a refused result and a result without numbers. |
| `Verifiers` | The verifiers the enabled features registered. |
| `LinkProviders` | The link providers the enabled features registered. Ask each `IsAvailableAsync` before showing it. |

The service checks no permission; the caller does. `IBankAccountManager` (a catalog manager) stores the accounts and lists them by owner with `ListByOwnersAsync`.

### Extension points

| Contract | Register with | Use |
| --- | --- | --- |
| `IBankRoutingValidator` | `AddBankRoutingValidator<T>()` | The routing and account number checks of one country. The United States check (nine-digit ABA number with its 3-7-1 check digit, account numbers of up to 17 letters and digits) and the [Canadian one](./eft.md#canadian-bank-accounts) (transit and institution number, account numbers of 5 to 12 digits) are built in. A country without one gets letters and digits, up to 34 characters. |
| `IBankAccountVerifier` | `AddBankAccountVerifier<T>()` | A way to check an account, such as a zero-amount test entry. The account page offers one **Check with** button per verifier. |
| `IBankAccountLinkProvider` | `AddBankAccountLinkProvider<T>()` | A way for a person to link their bank in the browser so the account is saved with the bank's own numbers, usually verified at once. [Plaid](plaid.md) is the first. See [Linking a bank](#linking-a-bank). |
| `IBankAccountObserver` | `AddBankAccountObserver<T>()` | Told after each save (`Created`, `Updated`, `NumberChanged`, `StatusChanged`, `Deleted`) and after each reveal (`NumberRevealed`), with who did it and why. It never receives the number in clear text. Payroll uses it to send a security notice when a pay account changes. |
| `IBankAccountUsage` | `AddBankAccountUsage<T>()` | Tells that a module's records point to an account. An account in use can't be deleted: the handler refuses (`DeletingAsync` throws with the reasons) and the admin page says why and offers to close it instead. Checks registers one for the accounts checks are drawn on. |
| `IUserPartySource` (Parties) | `AddUserPartySource<T>()` | Tells which parties a signed-in user is. Staff registers one, so a person's staff record owns their pay accounts on **My bank accounts**. |

### Linking a bank

A link provider lets a person sign in to their bank in the browser and choose the account, so nobody types the numbers and the account is verified at once. Banking owns the pages; the provider never adds routes to them and Banking never names a vendor.

| Page | Route | Permission |
| --- | --- | --- |
| **My bank accounts** → **Add** shows **Link your bank with \{provider\}** per available provider; linking makes a new account | `banking/my-accounts/link/{provider}` | `ManageOwnBankAccounts` |
| **My bank accounts** → **Edit** shows **Link your bank with \{provider\} instead**; the bank's numbers replace the stored ones | `banking/my-accounts/link/{provider}/{id}` | `ManageOwnBankAccounts`, own accounts only |
| The admin account page shows **Link with \{provider\}** in the action bar's secondary buttons | `banking/accounts/link/{id}/{provider}` | `ManageBankAccounts` |

The flow (`BankAccountLinkFlow` in the module):

1. `StartAsync(context)` returns a `BankAccountLinkStart`: the shape to render and a client payload, such as a short-lived token. Banking renders the shape inside a form that has a hidden `clientResult` field and a `[data-bank-account-link-open]` button.
2. The shape's script opens the provider when the button is clicked (after the form's own checks pass, such as the holder's name of a new account), writes what the provider returned into `clientResult` and submits the form.
3. Banking calls `CompleteAsync(context, clientResult)`, which returns a `BankAccountLinkResult` with the numbers in clear text (in memory only), the kind, the bank's name, the last digits and the status.
4. Banking applies it with `IBankAccountService.ApplyLink`, validates and saves the account. A new account is named from the bank and the last digits unless the person names it.
5. Banking calls `FinishAsync(context, result, saved)` either way, so the provider keeps or lets go of what it holds (for Plaid, the item and its access token).

A closed account can't be linked. A changed number fires `NumberChanged` as a typed one does, so consumers such as Payroll still send their security notice.

### Admin screens and permissions

| Permission | Allows |
| --- | --- |
| `ManageBankAccounts` | **Banking** → **Bank Accounts**: add, change, verify, close and delete every account that nothing points to. Full numbers stay hidden. |
| `ManageOwnBankAccounts` | **Banking** → **My bank accounts**: add, change and close one's own accounts (owned by the user or a party the user is). No status, no reveal, nobody else's. |
| `RevealBankAccountNumbers` | **Show the full number** on the account page. Security critical; every reveal is an Audit Trail event. |

Administrators get all three. The owner picker searches every party kind the enabled features offer, through `{admin prefix}/api/banking/owners/search` (route name `CrestApps.Banking.OwnerSearch`, under the site's admin URL prefix, requires `ManageBankAccounts`). The editor saves an owner only of a kind a module provides and that exists. On **My bank accounts** a person can own an account only as one of the parties they are, never sets its status, and can't change a closed account. The reveal page is sent with `Cache-Control: no-store`.

### Recipes and deployment

<YouTube video="banking-automation-and-deployment" title="Video of moving banking to another site with a deployment plan" start={289} end={360} />

The `BankAccounts` recipe step creates accounts, or updates them by `ItemId`:

```json
{
  "name": "BankAccounts",
  "Accounts": [
    {
      "Name": "Payroll funding",
      "HolderName": "Contoso Ltd",
      "Kind": "Checking",
      "Country": "US",
      "Currency": "USD",
      "BankName": "First Bank",
      "RoutingNumber": "021000021",
      "AccountNumber": "123456789",
      "Status": "Verified"
    }
  ]
}
```

`OwnerKind` and `OwnerId` set the owner. Numbers are read in clear text and protected with the importing site's keys, since protected values can't be read on another site. A status is kept only when the numbers come with it; an account without numbers is imported as unverified. `Properties` carries what other features keep on the account, by the name of each settings object, such as the **Bank file (ACH)** settings of a business account (`"NachaOriginSettings": { "Enabled": true, "ImmediateOrigin": "1123456789", "CompanyName": "CONTOSO INC", "CompanyIdentification": "1123456789", "CompanyEntryDescription": "PAYROLL" }`); each one given replaces the stored one.

The **Bank accounts** deployment step exports every account, with its `Properties`, without its numbers or status. Run from a request, it needs `ManageBankAccounts`: without it the plan leaves the accounts out and says so, and the step can't be added to a plan. Its **Include the account numbers** option (`IncludeSensitiveData`) writes them in clear text; only a user with `RevealBankAccountNumbers` can turn it on or run a plan that uses it, and each exported number is recorded in the Audit Trail as a reveal. Both steps have schemas for CrestApps Recipes.

### Reports and data pipelines

With Data Pipelines on, the **Banking** data source has a **Bank accounts** data set (requires `ManageBankAccounts`): owner, holder, bank, type, country, currency, status, dates and the last digits of the account number. The routing and account numbers are never columns.

### Workflows and Audit Trail

<YouTube video="banking-automation-and-deployment" title="Video of the banking events of the Audit Trail" start={236} end={289} />

<YouTube video="banking-automation-and-deployment" title="Video of starting workflows on banking events" start={184} end={236} />

- **Bank Account Changed** (event, category Banking): input `BankAccountId`, `Name`, `OwnerKind`, `OwnerId`, `Status`, `PreviousStatus`, `Reason`, `Changes`, `Actor`. A reveal does not start it, and the input holds no number.
- **Bank Account Status Changed** (event, category Banking): starts with Bank Account Changed when the status moves, such as when an account is verified, fails, is closed, or goes back to unverified after a number change. Its **Status** setting limits it to one new status (`Verified`, `Closed`...). Same input.
- Audit Trail category **Banking**: Bank account added, changed, number changed, status changed, removed, and number shown, with the user id and name of who did it. Each event records the masked number only.

## Checks

The **Checks** module prints checks for any module that pays by check: paychecks first, then agency and vendor payments or refunds. It keeps a check register numbered per bank account and never writes a bank file itself: the bank's positive pay file is a data pipeline over the **Check register** data set.

### Check layouts

<YouTube video="banking-check-layouts" title="Video overview of check layouts: adding a layout, the Check Designer, the payer, the check line, calibration and the default layout" />

A `CheckLayout` (a named catalog record, kept in a document) says how checks print:

| Field | Notes |
| --- | --- |
| `Stock` | `Blank` (the layout prints the payer, the bank and the check line) or `PrePrinted`. |
| `Form` | `CheckOnTop`, `CheckInMiddle`, `CheckOnBottom` (one check and two vouchers on a letter sheet) or `ThreePerPage`. |
| `Fields` | The place of each field (`CheckFieldNames`: Date, Payee, PayeeAddress, Amount, AmountInWords, Memo, Number, Payer, Bank, Signature, SecondSignature) in points from the top left of the check: `X`, `Y`, `Width`, `FontSize`, `Hidden`. A new layout starts with places that stay above the check line's clear band (`CheckLayoutDefaults`). |
| `OffsetX`, `OffsetY` | Calibration in points (at most 72 either way). |
| `PrintMicr`, `MicrCountry`, `UseAuxiliaryOnUs`, `MicrFontSize`, `MicrSymbolCharacters` | The check line: on or off, the country format, business (check number in the auxiliary on-us field) or personal format, the font size, and the four characters the font draws the transit, amount, on-us and dash symbols on (`ABCD` in most fonts). |
| `PayerName`, `PayerAddress` | Printed on blank stock. The address is entered with the shared address editor of the Addresses module (`IAddressEditorService`), in its country's format; the designer previews it. |
| `SecondSignatureAbove` | The amount above which a second signature line prints. |
| `HasSignature`, `HasSecondSignature`, `HasMicrFont` | Whether the files are stored. |

The editor's **Check designer** draws the check at 612 by 264 points with sample values and puts each field where it prints. A field is dragged to move it, its right edge to change its width, and the chosen field is edited in a bar above the check (place, width, text size, left off) or moved with the arrow keys. It shades the check line's clear band and outlines a field that enters it in red, and it follows the paper, payer, check line and calibration as they are typed. The script (`check-layout-designer`, registered by `ChecksResourceManagementOptionsConfiguration`) reads and writes the form's own `Fields[i]` inputs, which stay under **Exact positions**, so the form posts what the designer shows and works without the script.

The signature images (PNG or JPEG, up to 1 MB) and the check line font (TrueType, up to 2 MB) are uploaded on the layout and kept in an encrypted tenant file store (`ICheckFileStore`, `EncryptedFileStore` with the purpose `Checks.Files`, under `App_Data/Sites/{tenant}/Checks`), never in the media library, which serves files to anyone with the URL.

**No check line font ships with the module.** A site uploads a MICR E-13B TrueType font it is licensed to use. Until it does, a layout with **Print the check line** on refuses to print and says why, and the layout list flags it.

### The check register

<YouTube video="banking-check-register" title="Video overview of the check register: reading it, clearing, voiding, stop payment and reissue, stale checks, positive pay and permissions" />

<YouTube video="banking-writing-and-printing-checks" title="Video overview of writing and printing checks: check numbers, writing a check, editing, printing and reprinting" />

A `CheckRecord` is one check: `BankAccountId` (one of the business's own accounts, `Owner` empty), `BankAccountName`, `Number`, `Numbering`, `Payee` (a `PartyRef`), `PayeeName`, `PayeeAddress` (`Address`), `Amount`, `Currency` (the account's), `CheckDate` (a pure date), `Memo`, `SourceKind` and `SourceId` (what it pays, such as `PayStatement`), `AccessScope` (who within the source may see it, such as the pay group of a paycheck), `Status`, the dates of each change (`VoidedOn` is the void date in the business's calendar, `ClearedOn` the date the bank paid it, `ClearedFrom` the status it cleared from), `ReissuedById`/`ReissueOfId`, `IsSpoiled`/`SpoiledForId` for a misprinted sheet, and `IsHistorical` for imported checks. It never holds an account number. Checks are YesSql documents in the `Checks` collection with `CheckRecordIndex`, which also holds `AccessKey` (the source kind and access scope) and `ModifiedUtc` (when the check last changed, stamped when it is issued too). The fields added for print runs, recorded checks and void dates are new document properties only: existing checks read as numbered from the series (`Numbering` `Next`), with no void date, and no index or data migration is needed.

`CheckStatuses.Transitions`:

| From | To |
| --- | --- |
| `Queued` | `Printed` (only by a print run, which numbers it), `Voided` |
| `Issued` | `Printed`, `Voided`, `Reissued` |
| `Printed` | `Voided`, `StopPayment`, `Cleared`, `Reissued`, `Stale` |
| `StopPayment`, `Stale` | `Voided`, `Reissued`, `Cleared` |
| `Reissued` | `Cleared`: the bank paid the replaced check anyway; the register flags it **Paid after reissue** |
| `Voided`, `Cleared` | none. `UnclearAsync` is not a move of the table: it returns a cleared check to `ClearedFrom` (`Printed` for a check cleared before it was kept). |

#### How a check gets its number

<YouTube video="banking-writing-and-printing-checks" title="Video of a print run with a misprinted sheet and a reprint" start={292} end={373} />

`CheckIssueRequest.Numbering` (`CheckNumbering`, stored on the check):

| Value | Means |
| --- | --- |
| `Next` (the default) | The next number of the account's series, from `INumberSequence`, one series per bank account (`Checks:{bankAccountId}`), starting at 1001. A number a check written by hand already took is skipped. The check is `Issued` until it prints. **Banking** → **Checks** → **Next numbers** sets the next number when new stock is loaded and refuses a number a check of the account already has. |
| `AtPrint` | For pre-printed stock, whose sheets carry their own numbers: the check is `Queued` with `Number` 0 and takes no number of the series. A print run numbers it (below). |
| `Handwritten` | A check already written by hand, with `CheckIssueRequest.Number`: refused when another check of the account has that number; recorded as `Printed` (with `PrintedUtc`), never printed or reprinted by the site. |

A print run of queued checks: `ICheckService.ValidatePrintRunAsync(checks, firstNumber)` checks that all are queued and not history, all are drawn on one bank account, and no check of the account has any number of the run. `ICheckPrinter.PrintAsync(layout, checks, printRunId, firstNumber)` prints them with the numbers of their sheets (the first check gets `firstNumber`, the next one more), without saving anything. Once the person says which sheets misprinted, `ConfirmPrintRunAsync(CheckPrintRunRequest)` (`Checks` in print order, `FirstNumber`, `MisprintedCheckIds`, `PrintRunId`) saves each check with its sheet's number as `Printed` (change kind `Printed`, previous status `Queued`), keeps the number of each misprinted sheet as a new voided check (`IsSpoiled`, `SpoiledForId`, `VoidedOn` today, no `SourceId`, so it pays nothing and the source's lists leave it out; the source kind and access scope stay for who may see it; change kind `Spoiled`) while its check stays queued for the next run, and moves the account's series past the run. It returns a `CheckPrintRunResult` (`Printed`, `Spoiled`, `Errors`) and saves nothing when it refuses. One run of a bank account is confirmed at a time: the service holds the distributed lock `CheckService.NumbersLockKey(bankAccountId)` from the check of the numbers to the commit (through `ICheckCommitter`), and refuses a second confirmation that cannot get the lock within 10 seconds. A voided check keeps its number; a reissue writes a new check (queued again for a check numbered at print, otherwise with the next number) and links both.

### Rules and extension points

`ICheckService` (no permission checks; the caller checks): `IssueAsync`, `UpdateAsync` (below), `GetNextNumberAsync`, `SetNextNumberAsync`, `ValidatePrintRunAsync`, `ConfirmPrintRunAsync`, `MarkPrintedAsync` (issued checks only), `MarkReprintedAsync` (a check the site printed, printed again with a reason; change kind `Reprinted`), `VoidAsync(check, reason)` (today in the site's time zone, or the check date of a check dated later), `VoidAsync(check, reason, voidedOn)` (returns a `CheckResult`; a date before the check date is refused), `ReissueAsync` (the new check is dated today in the site's time zone), `StopPaymentAsync`, `MarkClearedAsync` and `ClearAsync` (the same, returning a `CheckResult`), `UnclearAsync(check, reason)`, `MarkStaleAsync` and `MarkStaleChecksAsync(ageInDays)` (every printed check dated more than that many days before today, in the site's time zone). Issuing refuses an account another party owns, a closed or failed account, an account that is not checking or savings, another currency and an amount that is not more than zero; an account without numbers is fine. A historical check is never printed or reissued, but can still be voided, stopped, cleared or go stale.

Before a void, a reissue, a clear or an un-clear is saved, `CheckService` asks every `ICheckChangeHandler` with a `CheckChangingContext` (`Check` as it is, `Kind`, `NewStatus`, `VoidedOn`, `ClearedOn`, `Reason`). A handler calls `Refuse(error)` to stop it: nothing is saved, no observer is told, and the error comes back in the `CheckResult` (the bool methods return `false`). This is where the module a check pays reverses its payment on the void date, or refuses a date in a closed accounting period. The `ICheckObserver`s are told after the change is saved, with `CheckChange.VoidedOn` and `ClearedOn`.

#### Taking part in writing a check

Every `IssueAsync` (from **Write a check**, from a module that pays its own records by check such as Payroll, and from a reissue) goes through the `ICheckWriteHandler`s (`AddCheckWriteHandler<T>()`; derive from `CheckWriteHandlerBase` to override one step):

1. `WritingAsync(CheckWritingContext)` runs first, before Banking checks the request. A handler may change `context.Request` (give it its own `SourceKind`, `SourceId` and `AccessScope`, set the amount from its lines, read the extension data in `Request.Properties`) or call `Refuse(error)`. Its reasons are returned together with Banking's own, and nothing is saved. `context.ReissueOf` is the check a reissue replaces, so the module that booked that check's payment moves it to the new check instead of booking it again. Do nothing here that can't be undone.
2. Banking checks the request and saves the check. `CheckIssueRequest.Properties` is copied onto the check's `Properties`; a reissue carries the replaced check's.
3. `WrittenAsync(CheckWrittenContext)` runs after the check is saved (it has its id, and its number unless it waits for a print run), in the same unit of work and before the `ICheckObserver`s are told. This is where a module posts the payment in its books. An exception here fails the request and the unit of work is not committed.

A replayed idempotent request (same `SourceKind`, `SourceId` and `IdempotencyKey`) returns the check already written and asks no handler. A handler looks at the request's source kind and leaves the checks of other modules alone.

**Write a check** is built from the display drivers of `CheckRecord` (`IDisplayManager<CheckRecord>`, `isNew: true`). A module adds its own fields with a `DisplayDriver<CheckRecord>`, such as expense lines and the account each one posts to: in `UpdateAsync` it validates its fields (model errors stop the page) and keeps them on the draft check, in `Properties` (`check.Put(...)`), and it may set the draft's `Payee`, `SourceKind`, `SourceId` and `AccessScope`. The page passes all of them to `IssueAsync`, so the module's `ICheckWriteHandler` sees them in `Request.Properties` and the request, and the check keeps them. A draft with a source kind the user may not manage (`ISourceAccess`) is forbidden. A module that books a check's payment therefore needs no page of its own: it adds a driver and a write handler.

```csharp
public sealed class ExpenseLinesCheckWriteHandler : CheckWriteHandlerBase
{
    public override Task WritingAsync(CheckWritingContext context, CancellationToken cancellationToken = default)
    {
        var request = context.Request;

        // Checks of other modules, such as paychecks, are left alone.
        if (!string.IsNullOrEmpty(request.SourceKind) && request.SourceKind != "WrittenCheck")
        {
            return Task.CompletedTask;
        }

        // A reissue moves the existing entry to the new check in WrittenAsync instead of posting again.
        if (context.ReissueOf is null && IsInClosedPeriod(request.CheckDate))
        {
            context.Refuse("The books are closed for that date.");
        }

        request.SourceKind = "WrittenCheck";
        request.SourceId ??= IdGenerator.GenerateId();

        return Task.CompletedTask;
    }

    public override Task WrittenAsync(CheckWrittenContext context, CancellationToken cancellationToken = default)
        => PostAsync(context.Check, context.ReissueOf, cancellationToken);
}
```

#### Editing a check waiting to print

`UpdateAsync(check, CheckDetails, reason)` edits a check that has not printed yet: `CheckStatuses.CanEdit(check)` is true for a `Queued` or `Issued` check that is neither history nor a spoiled sheet. `CheckDetails` holds what may change: `Payee`, `PayeeName`, `PayeeAddress`, `Amount` (rounded to the currency), `CheckDate`, `Memo` and `Properties` (the whole set; `null` keeps the check's). The bank account, the number, the numbering and the source never change: void the check and write a new one instead. A printed check, an amount that is not more than zero, an empty payee and a missing date are refused. The `ICheckChangeHandler`s are asked first with `Kind` `Updated`, `NewStatus` the check's own status and the new values in `CheckChangingContext.Details` (`Check` still holds what it was), so the module the check pays can refuse, such as a bill payment that would pay more than the bill. After the check is saved the `ICheckObserver`s are told with `CheckChange.Kind` `Updated` and `PreviousDetails` (what it was), so that module can follow, such as re-posting the payment. A voucher is built by the source's `ICheckVoucherSource` when the check prints, so a change to the source's data in `Properties` shows on the voucher.

#### Who sees which checks

A check written by another module carries its `SourceKind` and an `AccessScope`. The module registers an `ISourceAccess` for its source kind (`AddSourceAccess<T>()`, the shared seam in `CrestApps.OrchardCore.Abstractions` that Disbursements applies too), which returns, for a person and a level (`View` or `Manage`), all of its records, none, or those of some access scopes (`SourceAccessScope`). `ISourceAccessService` applies every source access in one place: the register page (`ICheckRecordStore.ListPageAsync` with the person's `SourceAccessFilter`, run as a condition on `CheckRecordIndex` through `SourceAccessExpressions`), the Check Register data set (`RestrictAsync`), the register deployment step (which, run without a signed-in person, writes only the checks no source restricts), and every action on a check by its id (print, reprint, void, stop, cleared, reissue), which answers not found for a check the person may not act on. Checks written by hand, and those of a source kind without a source access, are visible to anyone the permissions allow. Payroll implements it for paychecks.

| Contract | Register with | Use |
| --- | --- | --- |
| `ISourceAccess` | `AddSourceAccess<T>()` | Who may see and act on the checks (and disbursements) of one source kind. |
| `ICheckVoucherSource` | `AddCheckVoucherSource<T>()` | The voucher (stub) of the checks of one source kind: a title and either one table (`Columns`, `Lines`) or `Sections` (`CheckVoucherSection`: its own `Title`, `Columns` and `Lines`), such as a pay stub's earnings (hours, rate, current, year to date), taxes and deductions (current, year to date) and totals. Up to six value columns fit; a stub with many rows prints smaller to fit its third of the sheet. Payroll supplies the pay stub. Without one, the voucher shows the payee, amount and memo. |
| `ICheckWriteHandler` | `AddCheckWriteHandler<T>()` | Takes part in writing every check: completes or refuses the request before it is saved (`WritingAsync`) and does its own work, such as posting the payment, after it is saved in the same unit of work (`WrittenAsync`). |
| `ICheckChangeHandler` | `AddCheckChangeHandler<T>()` | Asked before a void, reissue, clear, un-clear or edit is saved; may refuse it. |
| `ICheckObserver` | `AddCheckObserver<T>()` | Told after each issue, edit, print, void, stop, clear, un-clear, reissue, stale change or spoiled sheet. |
| `ICheckMicrFormat` | `AddCheckMicrFormat<T>()` | The check line of one country. The United States format is built in. |
| `IAmountInWords` | `AddAmountInWords<T>()` | The legal line in one language, with the currency's name. English is built in ("One thousand two hundred thirty-four and 56/100 Dollars"). |
| `ICheckPrinter` | built in | Prints checks with a layout to one PDF, or queued checks with the numbers of the sheets they print on. A run on pre-printed stock prints one bank account's checks only, a check written by hand never prints, and the check line needs the account's routing and account numbers. |

#### The United States check line

`UnitedStatesCheckMicrFormat` places characters by position, counted in 1/8 inch from the right edge of the check, position 1 starting 5/16 inch from the edge (`MicrLine.LeftOf`): the amount field (1 to 12) is left blank for the bank to encode; the account number ends at 15 with the on-us symbol at 14; the routing number sits between transit symbols at 43 and 33; position 44 stays blank; on a business check the check number, on at least six digits, sits between on-us symbols from 45. On a personal check the check number follows the on-us symbol after the account number. The baseline is 1/4 inch above the bottom of the check, inside the 5/8 inch clear band.

A print run lays out the check line of every check before it draws anything, so a routing or account number the line can't hold stops the run with the name of the bank account. Reading the account number is a Banking reveal, done once per bank account per print run: the Audit Trail entry names the check numbers and the print run, whose id the controller creates before printing and stores on the checks (`PrintRunId`).

### Admin screens and permissions

| Permission | Allows |
| --- | --- |
| `ManageCheckLayouts` | **Banking** → **Check layouts**. Security critical. |
| `ManageChecks` | **Write a check** (the payee's optional address uses the shared address editor, in its country's format, so Checks depends on the Addresses feature; **Check number** picks the account's next number, numbering at print or a check already written by hand; other modules add fields with their own drivers), **Edit** of a check waiting to print (`banking/checks/edit/{id}`), print (the list's bulk actions **Print with the account's default layout** and **Print with** a layout's name), **Print queued checks**, reprint, void (with the void date), reissue, stop payment, mark cleared, mark not cleared, **Next numbers**. Security critical. |
| `ViewCheckRegister` | **Banking** → **Checks**, the register, filtered by bank account and status and searched by payee or number. |

A print returns one PDF (`Cache-Control: no-store`) and records the checks as printed in one print run (`PrintRunId`). The bulk print refuses a check already printed: **Reprint** in its menu asks for the layout and a reason, prints it, and records a `Reprinted` change. A spoiled sheet can also be reissued from the check's menu. A new check is dated today in the site's time zone, and **Mark cleared** records today's date in that zone. Bulk printing only queued checks of one account opens its print run.

**Print queued checks** (`banking/checks/print-run`) lists an account's queued checks, oldest first, with the layout (the account's default) and the account's next number as the first sheet's number. **Continue** checks the run and shows the confirm page: **Download the checks** prints the PDF in a new tab (`PrintRunPdf`, nothing saved), and **Record as printed** (`ConfirmPrintRun`) records the run with the sheets ticked as misprinted. **Void** asks for the void date (today in the site's time zone by default, never before the check date) and a reason; **Mark not cleared** calls `UnclearAsync`. A handler's refusal is shown as an error.

**Edit** in the menu of a check waiting to print (`CheckStatuses.CanEdit`) opens the check's editor (`IDisplayManager<CheckRecord>`, `isNew: false`) with an optional reason. The bank account and number are shown but can't change, and the party paid is kept; other modules' drivers edit their own fields too. The editors change a copy of the check, and **Save** calls `UpdateAsync` with it, so a refused or invalid edit changes nothing. It needs `ManageChecks` and the source's manage access, like the other actions. With the Audit Trail on, each edit is recorded as **Check edited** (category Checks) with the payee, amount, date and memo before and after, whether the address changed, and the reason.

The default layout of a bank account is `BankAccountCheckSettings.DefaultLayoutId`, kept in the account's `Properties` (a **Checks** card on the editor of the business's own accounts, `BankAccountCheckSettingsDisplayDriver`) and carried by the Bank accounts recipe and deployment steps.

### Positive pay and reports

With Data Pipelines on, the **Checks** data source has a **Check register** data set (requires `ViewCheckRegister`): bank account, number, payee, amount, currency, memo, status, a **Void** flag (voided, stopped or reissued), numbering, a **Spoiled** flag, source, and the check, issue, print, closed, void and cleared dates. The data set's date column is the indexed `ModifiedUtc`, so a date filter on **Changed** narrows the read itself. The **Checks: positive pay file** recipe (`ChecksPositivePay`) adds a draft pipeline that reads the checks changed since the last successful run (**Read only new rows** on `ModifiedUtc`), leaving out checks still `Queued` (they have no number until they print), and writes a CSV; add the bank's SFTP or web API step, publish it and schedule it with a workflow timer. A bank whose positive pay layout is fixed-width registers an `IDataFileFormat`; the module writes no file itself.

### Recipes and deployment

- `CheckLayouts` (step and deployment step **Check layouts**): layouts by id or name, without files.
- `CheckRegister` (opt-in deployment step **Check register**): every check the person running the plan may see; run from a request it needs `ViewCheckRegister`, and without it the plan leaves the register out and says so. Imported checks are history (`IsHistorical`): they keep their numbers (with their `Numbering`, `VoidedOn` and `IsSpoiled`) and are never printed or reissued. A check whose bank account and number already exist is skipped; a `Queued` check is refused, since it has no number.

Both steps have schemas for CrestApps Recipes.

### Workflows

<YouTube video="banking-automation-and-deployment" title="Video of the workflow that marks stale checks every day" start={87} end={132} />

Events (category Checks): **Check issued** (also a queued or recorded check), **Check edited** (a check waiting to print was edited), **Check printed** (also a reprint, `Change` = `Reprinted`, and each check of a print run), **Check voided** (also a spoiled sheet of a print run, `Change` = `Spoiled`), **Check stop payment** and **Check reissued** (`ReplacedById` is the new check), **Check stale** (by hand or by Mark Stale Checks), **Check cleared** and **Check uncleared**. Input: `CheckId`, `Number`, `BankAccountId`, `PayeeName`, `Amount`, `Currency`, `CheckDate`, `SourceKind`, `SourceId`, `Status`, `Change`, `ReplacedById`, `Reason`, `Actor`, `VoidedOn` and `ClearedOn` (`yyyy-MM-dd`).

Task: **Mark Stale Checks** (`AgeInDays`, 180 by default) marks stale every printed check dated more than that many days before today, in the site's time zone, and writes the count to the workflow output `StaleChecks`. Run it from a Timer Event once a day.

A bank account checks are drawn on can't be deleted (`CheckBankAccountUsage`, an `IBankAccountUsage`): close it instead.

## Disbursements and Direct Deposit

The **Disbursements** module records the money the business sends out and sends it in batches through a provider. Payroll net pay and Marketplace vendor payouts (through the Stripe Connect transfer provider) both send money through it. It never holds the business's money: it writes the bank file, issues the checks or records a payment made elsewhere.

### The disbursement

<YouTube video="banking-disbursements" title="Video overview of disbursements: recording a payment, the list, batching, releasing a batch and who sees which payments" />

A `Disbursement` (YesSql document in the `Disbursements` collection, `DisbursementIndex`) is one payment: `Payee` (a `PartyRef`), `PayeeName`, `IsBusinessPayee`, `Amount`, `Currency`, `Method` (open string: `Ach`, `Check`, `Manual`, or a provider's own), `Provider`, `SourceBankAccountId` (one of the business's accounts), `DestinationBankAccountId` (the payee's account, for a bank file), `SourceKind`, `SourceId` and `AccessScope` (the record it pays and who may see it), `Memo`, `IdempotencyKey`, `IsPrenote`, `Status`, `BatchId`, `EffectiveDate`, `TraceNumber`, `CheckId`, `FailureCode`, `FailureReason`, the dates of each change and `IsHistorical` for imported ones. It never holds an account number; the index holds no amount.

`DisbursementStatuses.Transitions`:

| From | To |
| --- | --- |
| `Pending` | `Batched`, `Submitted`, `Settled`, `Failed`, `Canceled` |
| `Batched` | `Pending` (its batch was cancelled), `Submitted`, `Settled`, `Failed`, `Canceled` |
| `Submitted` | `Settled`, `Returned`, `Failed`, `Canceled` |
| `Settled` | `Returned`, `Reversed` |
| `Returned`, `Failed`, `Canceled`, `Reversed` | none |

A `DisbursementBatch` holds the disbursements sent together: provider, source account, effective date, ids, count, total, currency, status (`Open`, `Released`, `Settled`, `Canceled`), the stored file, who made and released it, and `Sources` (the source kind and scope of each disbursement, so it is shown only to people who may see all of them).

### The rules: `IDisbursementService`

| Member | Does |
| --- | --- |
| `CreateAsync(DisbursementRequest)` | Records a disbursement, or returns the one its idempotency key already gave (`AlreadyExisted`). The key is the request's, or `SourceKind:SourceId:Method:DestinationBankAccountId`. Refuses: an unknown method, no payee name, an amount not more than zero (a prenote carries zero), a source account that is not the business's, closed, failed or without numbers, and for a bank file a payee account without numbers, not verified (a prenote may go to an unverified one) or in another currency. One request at a time per key (an Orchard distributed lock from the read to the commit), so two at once never both create. The key is the attempt: the same key with another payee, amount, currency, method or destination is refused, and once its disbursement failed, was cancelled, returned or reversed a new attempt needs a new key (the error says so). |
| `CancelAsync` | Cancels a pending disbursement. |
| `CreateBatchAsync(provider, ids, effectiveDate[, entryDescription])` | Batches pending disbursements of the provider's method from one source account, currency, source kind and access scope (so who may see a batch is one rule the list queries); the others are listed as problems. The arrival date can't be in the past (the site's day). The provider checks the batch too (`CheckBatchAsync`): a bank file needs an ACH originator that is on and an arrival date that is a banking day, and accepts today only when the originator allows same-day entries. The entry description, such as PAYROLL, is what a bank file prints for the batch instead of the originator's own. |
| `ReleaseBatchAsync` | Hands the batch to its provider: the file is stored encrypted (`IDisbursementFileStore`, purpose `Disbursements.Files`), trace numbers and check ids are kept, statuses move. One release at a time per batch (a lock, and the batch read again inside it); the batch is saved as `Releasing` before the provider is called, and a provider uses the batch id (or each disbursement's key) as its idempotency key. A refusal reopens the batch; a throw leaves it `Releasing`, which is never sent again until someone checks with the provider and reopens it (`ReopenReleasingBatchAsync`, **Reopen after checking** on the batch list). |
| `CancelBatchAsync`, `SettleBatchAsync`, `SettleReleasedBatchesAsync(ageInDays)` | Cancel an open batch (its disbursements are pending again, reported as `Unbatched`); record a released batch as paid; settle every released batch whose age, counted in the site's days from the latest of its arrival date, its release and the day it was sent, is reached. A batch is settled only when its provider allows it: a batch paid by a bank file waits until the file is recorded as sent, and one whose provider's feature is off waits until the feature is on. The disbursements the provider holds back (`ListHeldAsync`), such as those a return names and nobody said yet whether they came back, stay submitted, and the batch stays released until they are settled. It is done under the locks of the batch and its bank file, on records read again inside them, and saved there, so a return or a rejection made at the same moment is never written over. Read your own records again after the call. The task writes the reason to the log. |
| `CheckSettleAsync` | Says why a batch, or a part of it, can't be recorded as paid yet, or gives `null`. |
| `MarkSettledAsync`, `MarkClosedAsync` | Move one disbursement. |
| `RejectBatchAsync` | Fails the disbursements of a released batch whose bank file the bank refused, or that was never sent. ACH Origination calls it when a person records it. |

Each bank file is recorded by [ACH Origination](./ach-origination.md#records), with its downloads and when it was sent. A file downloaded from the batch list, or read by the **Read a disbursement batch file** step, is also recorded with the batch and who (never a number) in the log and, with Audit Trail on, as a **Bank file sent** event. Marking the file sent, on its page or by the step when its pipeline succeeds, stamps the batch with when and by whom, shown on the batch list. The batch keeps its own encrypted copy of the file too. A batch released before files were recorded gets its record from `DisbursementBatchFileRegistrar` the moment its file is downloaded or read by the step. When it can't be recorded, such as when one of its payments is in another file, the page says why and nothing is downloaded.

The step delivers every file that waits to be sent, also one that was let go out again long after its release. It leaves a file someone downloaded, one whose arrival day has passed, one the bank answered, one a returned line waits about and one something else is sending, and says so in the run's log. A batch whose file can't be read is tried again on the next run. When a run ends and no longer holds the file it delivered, or no step uploaded it to a server or sent it to a web API, the person who published the pipeline is notified and an error is logged. Whoever publishes the pipeline needs `ManageDisbursements`, `TransmitAchFiles` and `DownloadAchFiles`.

The service checks no permission; the caller does. Observers (`IDisbursementObserver`, `AddDisbursementObserver<T>()`) are told every change with who made it.

### Providers

<YouTube video="banking-direct-deposit" title="Video overview of direct deposit: bank files, test entries, release, a data pipeline and returns" />

| Provider | Feature | Does |
| --- | --- | --- |
| **Bank file (ACH)** (`Nacha`, method `Ach`) | Direct Deposit | Makes the file with [ACH Origination](./ach-origination.md#making-a-file)'s `IAchFileService`, which records it and refuses to make it twice: a PPD batch for people and a CCD batch for businesses, prenotes (codes 23 and 33, no amount), an optional offset debit per batch, entry hashes, totals, trace numbers (originating bank and a sequence, one number of the series for every entry and every offset entry), and lines of nines to fill the block of ten. The file id modifier letters the files of the business's day (A, B...). United States dollars only. Each account number is read once per file, as a Banking reveal the Audit Trail records. |
| **Bank file (EFT)** (`Eft`, method `Eft`) | EFT Origination | Makes a file in the format of the account's EFT originator, numbered, with a reference per payment that is unique on the site. A person uploads it and marks it sent; returned payments and refused files are recorded by hand. See [EFT](./eft.md). |
| **Printed check** (`Check`) | Disbursements, when Checks is on | Issues one check per disbursement for the same record and access scope, dated the effective date. A cleared check settles the disbursement, a voided or stopped one cancels it, and a reissue moves it onto the new check. |
| **Paid outside the system** (`Manual`) | Disbursements | Releasing records the payments as settled. |

A module adds a provider with `AddDisbursementProvider<T>()` (`IDisbursementProvider`: name, display name, method, `SubmitAsync`, and the optional `CheckBatchAsync` and `CheckSettleAsync`, which say why a batch can't be made or recorded as paid, `ListHeldAsync`, which names the disbursements to leave as they are, and `RecordsReturnsByHand`, which offers **The bank returned it** and **The bank refused the file** when the bank's answer does not come back into the site). `SendsToBankAccounts`, `CanSendFromAsync`, `GetNextArrivalDateAsync`, `DownloadPermission` and `IsSentByHand` tell the pages and the callers what they would otherwise have to know about the provider. `CheckSettleAsync` gives a `DisbursementSettleCheck`, which also says when the batch was sent and which lock guards what the bank answers about it.

What the bank gave to send the files (immediate origin and destination, company name and identification, entry description, offset) is an ACH originator of the business's bank account: **Banking** → **ACH originators**. Settings kept on the account by an earlier version [move there by themselves](./ach-origination.md#upgrading-from-bank-file-settings).

#### Prenotes

With Direct Deposit on, Banking's **Check with** offers **Test entry (prenote)** (`NachaPrenoteVerifier`, an `IBankAccountVerifier`). It records a zero-amount disbursement from the first business account with an ACH originator that is on and puts the account in **Verification sent**. When the batch settles without a return the account is **Verified**; when the bank returns the entry it is **Failed** (`NachaPrenoteObserver`). A new number gets a new test entry. The entry goes in the CCD batch for a business account and in the PPD batch for a person's. What the owner chose when they last signed a [payment authorization](./payment-authorizations.md) for the account decides which it is. Only when nobody signed one, an account that belongs to an organization (a party of the kind `Account`) counts as a business account and any other as a person's.

#### Return and change files

**Disbursement batches** → **Import a return file**, and **Banking** → **ACH returns**, import the bank's file through [ACH Origination](./ach-origination.md#returns-and-notices-of-change): each return marks its disbursement returned, once, with its code (the text is localized where it shows, `AchReturnCodes.Describe`), and each notice of change corrects the payee's account, at once from the batch page when the person may manage bank accounts, or when someone applies it on the returns page. A dishonored (R61 to R70) or contested (R71 to R79) return changes no disbursement and waits for a person. The page also lists a missing control and counts that don't match, which mean the file may be cut; the returns that were read are applied. All problems are logged, and **Disbursement returns applied** starts with them, even when the file holds no return to apply. Direct Deposit's part is `DisbursementAchEntryHandler`, an `IAchEntryHandler`, which also finds disbursements sent before files were recorded.

### Who sees which disbursements

Like Checks, Disbursements applies the shared source access seam (`ISourceAccess` with `AddSourceAccess<T>()`, `ISourceAccessService`, in `CrestApps.OrchardCore.Abstractions` and `.Core`): the module that writes disbursements, such as Payroll for its pay statements, decides who may see (`View`) or act on (`Manage`) the disbursements of each access scope. It applies to the list (`IDisbursementStore.ListPageAsync`, a condition on `DisbursementIndex.AccessKey`), the data set, the export, every action by id (not found) and the batches (a batch is listed and acted on only when every one of its disbursements is allowed). Disbursements written by hand, and source kinds without a source access, are visible to anyone the permissions allow.

### Admin screens and permissions

| Permission | Allows |
| --- | --- |
| `ManageDisbursements` | **Record a disbursement**, batch (the list's bulk action **Batch to send by** and the provider's name, with the arrival date), cancel, **Banking** → **Disbursement batches** (release, mark paid, cancel). Without an arrival date, a batch arrives on its payments' own date, never before tomorrow, or before the next banking day when it is sent by ACH, or the next weekday when it is sent by EFT. Security critical. |
| `ManageAchReturns` | Also needed to import a return file from the batches. |
| `DownloadAchFiles` | Also needed to download a batch's bank file. See the [permissions of ACH Origination](./ach-origination.md#permissions). |
| `DownloadEftFiles` | Also needed to download a batch's EFT file. See [EFT](./eft.md#permissions). |
| `ViewDisbursements` | **Banking** → **Disbursements**, filtered by method and status and searched by payee or trace number. |

A bank file is downloaded by a post with the antiforgery token, never by a link, because the download is recorded and keeps the site from sending the file. It is sent with `Cache-Control: no-store`. A bank account money was sent from or to can't be deleted (`DisbursementBankAccountUsage`), nor can one an ACH originator sends files from.

### Data pipelines and reports

With Data Pipelines on, the **Disbursements** data source has a **Disbursements** data set (requires `ViewDisbursements`, restricted by source access, date column the indexed `ModifiedUtc`): payee, amount, currency, method, provider, status, test entry, accounts' ids, source, batch, trace number, return code, memo and dates. No account number is a column.

The Direct Deposit feature adds one pipeline step, **Read a disbursement batch file** (`ReadDisbursementBatchFile`, a source of files): the bank files of the batches released since the last successful run, for Orchard's **Upload to an SFTP server**, FTP or web API steps. The publisher needs `ManageDisbursements`, and a batch is read only when the publisher may act on all its disbursements. The step reads only the files that wait to be sent. It takes each one before the pipeline delivers it (**Being sent**), and marks it sent when the run succeeds and one of its steps recorded a delivery with the file's name to an `sftp`, `ftp`, `ftps`, `https` or `http` address, as the upload and web API steps do.

Connect the step straight to the one that sends the files. A file that a run saved to the media library, e-mailed or shared with a link, or that was put in a ZIP file or renamed on the way, is not known to be at the bank. It stays **Being sent**, and the publisher is asked to check with the bank and mark it sent. When nothing is connected to the step, it takes no file and says so in the run's log.

The address in the upload or web API step must be the bank's own, final one. The site sees only that a file went to a server, so an upload to an archive, or a post to another web API, marks the file sent although the bank never got it. A web API address that redirects can lose the file and still answer `200`: ask the bank for the address that takes the file itself. To keep a copy, download the file from its page once it was sent.

A file is never delivered twice by itself. When a run fails, its files stay **Being sent**, because the bank may have them: someone asks the bank and then chooses **Mark sent**, **Let it be sent again** (the next run delivers it) or **Mark rejected or not sent**. When a run delivered a file and could not record it as sent, or no step uploaded it to a server or sent it to a web API, the pipeline's publisher gets a notification (type **AchFileUnconfirmed**) and the log an error.

### Recipes and deployment

- `Disbursements` (recipe step, and opt-in deployment step **Disbursements**): imported disbursements are history (`IsHistorical`), never batched or changed; one whose idempotency key exists is skipped. The export needs `ViewDisbursements` when run from a request and writes only what the person may see; run without a signed-in person it writes only the disbursements no source restricts. No account number is written.

Both steps have schemas for CrestApps Recipes.

### Workflows

<YouTube video="banking-automation-and-deployment" title="Video of the workflow that settles bank file batches every day" start={132} end={184} />

Events (category Disbursements): **Disbursement created**, **Disbursement added to batch**, **Disbursement removed from batch** (its open batch was cancelled or reopened), **Disbursement submitted**, **Settled**, **Returned**, **Failed**, **Disbursement canceled** (such as when its check is voided or stopped) and **Disbursement reversed**. Each change starts exactly one event. Input: `DisbursementId`, `PayeeName`, `Amount`, `Currency`, `Method`, `Status`, `Change`, `SourceKind`, `SourceId`, `BatchId`, `TraceNumber`, `FailureCode`, `FailureReason`, `IsPrenote`, `EffectiveDate`, `Actor`. Never an account number.

Batch events (category Disbursements, from `IDisbursementBatchObserver`): **Disbursement batch created**, **Released** (a release the provider paid in full starts Settled too), **Reopened** (a batch stuck in sending; `Reason` says why), **Canceled** and **Settled**. Input: `BatchId`, `Provider`, `SourceBankAccountId`, `SourceBankAccountName`, `EffectiveDate`, `Count`, `TotalAmount`, `Currency`, `Status`, `PreviousStatus`, `SourceKind`, `AccessScope`, `FileName`, `ProviderReference`, `Change`, `Reason`, `Settled` (how many it paid), `Actor`. Never the file or an account number. **Disbursement returns applied** starts when a returns file marks a disbursement returned or has problems, such as a dishonored return or a missing control, with `Returned`, `Problems` (a count of lines that could not be applied, dishonored or contested returns, and controls that do not match the file), `ProblemMessages` (the first 100) and `Actor`; each returned disbursement also starts Disbursement Returned.

Task: **Settle Disbursement Batches** (`AgeInDays`, 3 by default) records as paid the released batches older than the age that the bank did not return, which also verifies the accounts of their test entries. Run it from a Timer Event once a day; it writes the count to the workflow output `SettledDisbursements`.
