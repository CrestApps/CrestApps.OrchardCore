---
name: crestapps-bank-debits
description: Collect money from a customer's bank account in CrestApps.OrchardCore. Use when a module makes, cancels, refunds or reacts to a bank debit, verifies an account by small deposits, or touches the Pay by Bank Account bridge between Checkout and Banking.
---

# Bank debits

The Bank Debits feature of Banking owns every debit of a customer's account. Read `src/CrestApps.Docs/docs/modules/bank-debits.md` first, and the `crestapps-ach-origination` and `crestapps-payment-authorizations` skills.

## Rules

- Make a debit only with `IBankDebitService.CreateAsync`, with a key that stays the same when the call is repeated. Look the key up before you decide anything else.
- `IsBusy` means nobody knows yet: answer unresolved and ask again with the same key. Never answer failed without a debit that ended.
- Never loosen `BankDebitRules`. It runs when a debit is made, when its file is made and before the file is sent: owner, verified account, active authorization, the last digits the payer signed for, numbers unchanged since, no stopping return.
- Fill an authorization's reference, label and last digits from the kept account, never from typed text.
- `AuthorizationMismatch` is for staff: tell them which authorization, and don't send the payer to sign again.
- Take the locks in this order: the ACH file, then `BankDebitLockKeys.Waiting`. Never call `IAchFileService.RejectAsync` while holding `Waiting`.
- Read a debit again (`ReloadAsync`) after any call that saves the session, and inside every lock.
- An observer runs in its own scope and is called again when it throws. Accept the same change twice.
- Cancel only a `Created` debit that was never presented. Anything else waits for the bank's answer.
- Refund only a cleared debit, under the lock of the debit, by `IDisbursementService`, and count every refund that is not surely dead.
- Never log, show or export an account number or the amounts of small deposits.
- Banking never references Checkout and Checkout never references Banking: connect them in `Checkout.BankDebits`.
- Return groups, limits, days and texts are not verified by a bank or an attorney. Keep them settings, and list them in the docs.

## Tests

Use `BankDebitsTestContext`. A change to a rule needs a test when the debit is made and one when the file is made.
