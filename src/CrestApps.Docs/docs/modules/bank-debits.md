---
sidebar_label: Bank Debits
title: Bank Debits
description: "Collect money from customers' US bank accounts by ACH debit: verified accounts, signed authorizations, bank files, returns, and payment of invoices in Checkout."
user_manual:
  - user-manual/finance/bank-debits
---

The **Bank Debits** feature of [Banking](banking.md) collects US dollars from a customer's bank account. It makes one debit for each payment, only from a verified account and only within an active [payment authorization](payment-authorizations.md), and sends the debits to the business's own bank in files of [ACH Origination](ach-origination.md).

| Feature | Feature ID | Purpose |
| --- | --- | --- |
| Bank Debits | `CrestApps.OrchardCore.Banking.BankDebits` | The debits, their rules, bank files, returns and the check of an account by two small deposits. |
| Pay by Bank Account | `CrestApps.OrchardCore.Checkout.BankDebits` | Pays Checkout balances with bank debits. See [Paying in Checkout](#paying-in-checkout). |

:::warning Confirm with your bank and your attorney
No bank has accepted a debit file made by this feature yet, and nothing here is legal advice. Before you collect money, go through [what others must confirm](#what-your-bank-and-your-attorney-must-confirm).
:::

## The debit

`BankDebit` names its payer (`PartyRef`), its bank account, the record it pays (`RecordRef`), its authorization and one stable idempotency key. It keeps the last digits of the account, never the number.

| Status | Means | Who moves it |
| --- | --- | --- |
| `Created` | It waits for a bank file. | `IBankDebitService.CreateAsync`, or a return for missing funds that is presented again |
| `Batched` | It is in a file that was not sent yet. | `CreateFileAsync` |
| `Transmitted` | The file was sent to the bank. | The file, when it is marked sent |
| `Settling` | The money moved, and the bank can still return it. | The clearing task, on the effective date |
| `Cleared` | It counts as paid. | The clearing task, after the clearing time |
| `Returned` | It ended without the money, also after it cleared. | The bank's return |
| `Canceled` | It ended before it was presented. | Staff, the module that asked for it, or a check that failed |

## Asking for a debit

```csharp
var result = await bankDebitService.CreateAsync(new BankDebitRequest
{
    IdempotencyKey = "my-module:" + record.ItemId,
    Payer = payer,
    AccountOwners = [payer],
    Amount = 125.50m,
    Currency = "USD",
    BankAccountId = account.ItemId,
    MethodReference = savedPaymentMethodId,
    Source = new RecordRef("MyRecord", record.ItemId),
}, cancellationToken);
```

- The same key always gives the same debit. While a debit of a record is open, a second one for that record is refused.
- When `IsBusy` is set, nothing was made and asking again can succeed. For any other refusal, `Errors` says why and `Failure` says what would help.
- `CheckAsync` answers the same questions without making a debit.
- Call it outside a unit of work you still need: it saves the session.

A debit is made only when all of this is true. The same checks run again when the file is made, and once more before the file leaves the site:

1. The account belongs to one of `AccountOwners`, is **Verified**, and is a US dollar checking or savings account.
2. An active authorization of the payer, or of the account's owner, covers the amount, the day and the record for this `MethodReference`.
3. The account has the last digits that the authorization shows. See [below](#an-authorization-for-another-account).
4. The account's numbers did not change after the authorization was signed.
5. No earlier return stopped the account or the authorization.
6. The amount is still owed. This one is asked only for the file. See [below](#is-the-amount-still-owed).

The entry class comes from the authorization: `CCD` for a business's account, `WEB` for a consumer's.

### Is the amount still owed?

Days can pass between a debit and its file, and the balance can be paid by check, credited or written off meanwhile. So a module that asks for debits also says what is still owed:

```csharp
internal sealed class MyRecordDebitSource : IBankDebitSource
{
    public string SourceKind => "MyRecord";

    public Task<decimal?> GetOwedAsync(BankDebit debit, CancellationToken cancellationToken = default)
        => /* what is still owed, 0 when nothing is, or null when nobody can tell now */;
}
```

Register it with `AddBankDebitSource<MyRecordDebitSource>()`. **Pay by Bank Account** does it for Checkout's balances.

| Answer | What happens |
| --- | --- |
| The amount of the debit or more | The debit goes on. |
| Less, or nothing | The debit ends with `BankDebitFailure.NoLongerOwed` and is marked for a person. A debit is never made smaller. |
| `null`, or no source is registered | The debit waits, and a file that holds it is not sent. |

Whoever asked for the debit decides about the rest. With **Pay by Bank Account**, a [scheduled charge](transactions.md#charging-on-a-schedule-with-retries) goes on:

- Nothing counts as declined. The payer keeps their payment method and automatic collection.
- The next run, an hour later or on the day the charge was planned for, asks for a new debit of what the invoice says it owes then. When nothing is owed, the charge ends.
- The new debit needs an active authorization that covers it, like any other. When there is none, the balance is left to the payer, and a payment issue tells staff why.
- When the bank had already returned the debit once, no new one is made: the payer is asked to pay, and a payment issue says so.

A payer who authorized a fixed amount may have to be told before another amount is taken. Ask your bank or attorney whether your authorization text covers it.

A debit the bank returned for missing funds is asked again before it is presented again. A debit the bank already has can't be stopped this way: Checkout records a payment issue when both payments arrive.

### When a debit waits

These keep a debit waiting instead of ending it: the authorization's charges for this period are used up, the authorization doesn't cover the day of the file but covers today, nobody can say what is owed, or the account is being checked again. A debit the last file had no room for waits too. **Make a bank file** lists each with its reason. The last reason is kept in `BankDebit.WaitingReason` and shown on the debit and in the list, until the debit is in a file or ends. A debit that is presented again takes no further charge of the period. A file is made for a day within the next 30 days.

### When an account's numbers change

| Who changed them | The account | The authorization | Debits the bank has |
| --- | --- | --- | --- |
| A person, on this site | **Unverified** | A new one is needed. | Marked for a person |
| The payer's own bank, with a notice of change about a debit or a small deposit | Stays as it is. A check that runs goes on. | A new one is needed, unless **Keep authorizations after the bank corrects an account** is on. That setting counts only for a notice the site fetched from the bank itself. | Go on |

The payer's bank warrants that a corrected number is the same account, and Nacha's [account validation FAQ](https://www.nacha.org/system/files/2023-04/Account-Validation-FAQs-Oct-19-2020.pdf) says it need not be validated again. We found no rule that says whether the authorization goes on, so that setting is off. A file that was not sent yet is given up after a correction, and its debits go in a new one with the corrected numbers. When only the kind of account was corrected, the authorization stays.

The site knows that a notice comes from the bank only when it fetched the file itself, with an `IAchFileTransport`. Anyone who imports a file by hand could have written it. So after a number was corrected by a hand import the payer always signs a new authorization, whatever the setting says, and nothing is taken from the new number before that. The account stays **Verified** for debits, but no refund, deposit or other credit goes to it (`BankAccount.NeedsCheckBeforePayout`) until it is checked again. Staff set it to **Unverified** to check it. See [Returns and notices of change](ach-origination.md#returns-and-notices-of-change).

An account that receives direct deposit becomes **Unverified** after a correction about such a deposit. Debits of the same account wait until it is verified again, and a file that was not sent yet is given up. When the authorization has to be renewed because of the correction, they end instead, so that the payer is asked at once.

### When an account is checked again

Staff can set a verified account to **Unverified** only to check it again. As long as nobody enters other numbers, it stays the account the payer signed for:

- Its debits wait. A file with one of them that was not sent or downloaded yet is given up, and its other debits go in the next file. What the bank has goes on.
- Its saved payment method stays, with the same ID and still the default if it was, but it is [suspended](checkout.md#kept-payment-methods): it can't be chosen at checkout, and a scheduled charge waits for it.
- The authorizations stay. They can't be used before the account is verified, and no new one can be asked for on the payer's page.

When the account is verified, all of it goes on, and the payer signs nothing. When the check fails, or the account is closed, the payment method is removed and its debits end. Other numbers entered by a person also remove it: once the account is verified it gets a new one, which needs a new authorization. When a correction makes a new authorization necessary, the payment method gets a new ID instead, and stays the default if it was.

Waiting is only right while nothing is known against the account. A module that learns that a number no longer works, such as [Plaid](plaid.md#webhooks) after the account holder took back its access, sets the account to **Failed**, never to **Unverified**.

Two things are looked after every hour by the **Bank account checks** background task:

- A payment method whose account changed while **Pay by Bank Account** was off is brought in line with it. When the account got other numbers, that includes a new ID, so what the payer signed for the old numbers no longer counts and a new authorization is found.
- A debit whose account got no further in its check for a week is recorded as a payment issue, once for each debit. A scheduled charge that waits for a suspended payment method has [its own](transactions.md).

### An authorization for another account

Staff can request an authorization by hand and type the reference of a payment method. When that reference stands for another account than the last digits the payer signed for, nothing is collected. The failure is `BankDebitFailure.AuthorizationMismatch`, and `AuthorizationId` says which authorization to correct. A debit that already waits ends when its file is made and is marked for a person. Checkout records one payment issue for each such authorization.

An authorization for a single record is used before a broader one. A wrong one therefore blocks a right one that is broader, until staff revoke it.

## Bank files

`CreateFileAsync`, the **Make a bank file** page and the **Create Bank Debit Batch** workflow task put waiting debits in one file, the oldest first. The file takes as many as the originator's limits for one file and one day allow, and at most 1,000. The others wait. Same-day entries are off unless the originator allows them.

If a debit may no longer be made after the file was made, a file that surely never left the site is given up and its other debits wait for a new one. If the bank may have the file, the debit is marked for a person, who asks the bank to stop it.

While **Bank Debits** is off, its files can't be downloaded for the first time or sent, because nobody can check their debits. A file marked sent meanwhile is caught up with when the feature is on again: its debits clear from the day the file was sent.

## Returns

| Return | What happens |
| --- | --- |
| Missing funds (R01, R09) | It is presented again, at most twice and within 180 days of the first time, by the same originator. After that it ends. |
| The account can't be debited (R02, R03, R04 and others) | The debit ends and the account becomes **Failed**. The payer needs another account. |
| The customer did not allow it (R05, R07, R10, R11, R29) | The debit ends, its authorization is revoked, the other open debits under it stop, and a person is asked to look. |
| Any other code | The debit ends and a person is asked to look. |
| After it cleared | As above, but it is never presented again. What it paid is owed again. |

The codes come from the [ACH library](ach.md). A return is applied once. A new debit reads the returns themselves, so it is refused from the moment a return is saved.

## Checking an account by two small deposits

The `SmallDeposits` verifier sends two deposits below one dollar by [Direct Deposit](banking.md#disbursements-and-direct-deposit). The account holder reads the amounts on their statement and enters them.

- The amounts are stored encrypted. No screen, log, export, event or audit entry shows them. The bank file has to hold them, so whoever may download ACH files can read them there: give that permission to few people.
- Each check has a few tries, counted before the answer is given, and a time limit. The limit counts from the day the deposits were sent, or from the start when they never are. When the bank refuses one deposit, the other is canceled if it has not gone out. After the last wrong try the account is **Failed**.
- The number of checks of one account number in 30 days is limited too, whoever adds the account.
- The deposits to a business account go in a CCD batch of the bank file, those to a person's account in a PPD batch. An account is mostly checked before its owner says whose it is, so then an account that belongs to an organization (a party of the kind `Account`) counts as a business account, and any other as a person's. An `Account` can also be a household, and nothing on it says so: its first deposits still go in the CCD batch. Checked again later, it goes by what the owner chose when they last signed an authorization for that bank account, also after the bank corrected its number. When someone enters another number, the choice no longer counts. An authorization knows a bank account by the last four digits, so for two accounts of one owner with the same last four digits, the last choice counts for both. Your bank must accept CCD credits: ask when you set up the originator.

## Settings, recipe and deployment

**Settings** → **Bank debits** holds the settings. The recipe step `BankDebitSettings` and the deployment step of the same settings carry them to another site. No debit and no bank account is exported.

```json
{
  "name": "BankDebitSettings",
  "ClearingDays": 5,
  "MaxRepresentments": 2,
  "RepresentmentDelayDays": 2,
  "MaxAmount": 5000,
  "EntryDescription": "PAYMENT",
  "KeepAuthorizationAfterCorrection": false,
  "CheckTries": 3,
  "CheckDays": 14,
  "MaxChecksPerAccount": 3
}
```

`MaxAmount` is more than zero, or `null` for no limit. The step is refused for zero or less.

## Permissions, workflows and reports

- **Manage bank debits and their settings** (`ManageBankDebits`) and **View bank debits** (`ViewBankDebits`). Making a file needs the first. Downloading and sending it need the permissions of [ACH Origination](ach-origination.md).
- Events: **Bank Debit Created**, **Bank Debit Transmitted**, **Bank Debit Cleared** and **Bank Debit Returned**. Task: **Create Bank Debit Batch**.
- The **Bank debits** data set for reports and data pipelines, and Audit Trail events.
- `IBankDebitObserver` (`AddBankDebitObserver<T>()`) hears of every change. Each observer runs in a scope of its own and is called again when it throws, so it must accept the same change twice.

## Paying in Checkout

The **Pay by Bank Account** feature adds the **Bank account** payment method to balances in US dollars, such as invoices. It implements Checkout's seams with bank debits:

| Bank debit | Payment |
| --- | --- |
| Created to settling | Processing. The balance is not paid, and no second payment starts. |
| Cleared | Succeeded, with a receipt |
| Returned or canceled before it cleared | Failed. The balance is owed again. |
| Returned after it cleared | Returned. The balance is open again and a payment issue is recorded. |

- A payer sees and uses only the accounts of the parties whose bills they pay. A charge without a person, such as an automatic payment, uses only the payer's own saved accounts.
- Only an account its owner chose to pay from becomes a saved payment method. A payroll or vendor account never does by itself.
- A payment is canceled only while its debit is in no bank file, also while it waits to be presented again.
- The payer's authorization is prepared from the kept account: its payment method and last digits are never typed.
- A refund is an ACH credit to the account that was debited. It is refused before the debit cleared, and all refunds together never exceed the debit. It is also refused while a return of the debit waits for a person, and after a person changed the account's numbers: send that money back another way. A refund the bank returns after it was recorded as paid becomes a payment issue.

:::caution
A consumer's bank can return an unauthorized debit about 60 days after it settled. If you refund a debit soon after it cleared and it is returned later, you pay twice.
:::

## What your bank and your attorney must confirm

Your bank:

- your origination agreement, the entry classes and limits it allows, and whether it accepts these files, with a test file first
- the clearing time, how often and when a debit may be presented again, and its return rate limits
- how it wants to be told to stop a debit or reverse a file
- whether an authorization goes on after a notice of change corrected the account's numbers

Your attorney or an ACH adviser:

- the authorization texts, the copy the payer gets, and how long to keep authorizations
- notice before a debit of a different amount, and the rights of consumers
- fraud screening and account checks for debits authorized online, and how account numbers are protected
- fees and interest after a returned payment, and the yearly audit of the Nacha rules
