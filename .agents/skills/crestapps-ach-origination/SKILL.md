---
name: crestapps-ach-origination
description: Send or collect US dollars by ACH bank file in CrestApps.OrchardCore. Use when a module makes a Nacha file, collects a bank debit, reacts to an ACH return or a notice of change, adds a way to deliver bank files, or touches originator profiles, trace numbers or return rates.
---

# ACH origination

The ACH Origination feature of Banking owns every ACH file the site makes. Read `src/CrestApps.Docs/docs/modules/ach-origination.md` first.

## Rules

- Make a file only with `IAchFileService.CreateAsync`. Never call `IAchFileWriter` from a module, and never take trace numbers or file id modifiers yourself: every file of one originating bank shares one series, or a return matches two payments.
- Set `OwnerKind` to a constant of your module and `GroupId` to the record the file is made for. Calling again returns the same file.
- Release your own record and create the file in one unit of work. The file, its entries and your changes are saved together.
- Never treat `AchTransmissionResult.Succeeded` as sent: it is also true for `AwaitingManualUpload`. A file is sent when its status is `Transmitted`.
- Anything that delivers a file without its transport calls `ClaimAsync` first, keeps the `ClaimToken`, and calls `CompleteClaimAsync` with it after. When that fails, tell a person: the bank may have the file twice. Never send a `Transmitting` file by yourself: the bank may have it, so a person decides.
- Once a file may have left the site, only the bank's answer or a person's statement moves it. Keep every such fact on the file record, never in a log or a watermark alone, and save it with `CancellationToken.None` once the bank has answered.
- A line of the bank is its answer about a file only when its trace number, bank, amount and account number fit one payment, and the file may have left the site. Anything else goes to a person and changes nothing on the file (`AchReturnItem.IsAnswer`).
- Hold a payment back from being recorded as paid while a return names it. A person who may act on the payment ends the hold by applying the return or by `ConfirmNotReturnedAsync`; recording the return as reviewed never does. Settle under the file's lock on records read again inside it.
- A page that downloads a file posts (`data-url-af="UnsafeUrl"`): the download changes the file. Pass names to `data-message` as they are (`@T["Cancel {0}?", name]`): the confirm dialog shows them as text, and encoding them again shows the codes.
- Never give out a file's content when recording it was refused: show the reason instead. Nothing would keep a pipeline from sending it again.
- A data pipeline delivered a file only when a step uploaded it to a server or sent it to a web API. Media, e-mail and share links leave it for a person to confirm. The address must be the bank's own, final one: an archive or a redirected post counts as sent.
- Ask before a page gives out a file `MayBeAtBankAsync` says yes to, also one nobody downloaded.
- A line received before the payment's file was made is never about it. Give `AchOriginatedEntry.CreatedUtc` the time the payment was sent, not the time it was recorded.
- Keep a refusal of `RegisterAsync` or `CreateAsync` out of logs: it can name a payee and an amount.
- Find files to deliver with `ListWaitingAsync`, not only by date: a person may let an old file go out again.
- A file may be recorded as paid or settled only after it was sent.
- Register an `IAchEntryHandler` for your `OwnerKind`. `ReturnAsync` runs once per return and gets plain returns only: dishonored and contested ones wait for a person. Return the reason when your record can't be returned.
- Do not call `SaveChangesAsync` in a handler or an observer: the import saves everything together.
- Never log, show, or put in an exception, event or audit entry a full account number or the content of a file. Show `AchOriginatedEntry.AccountNumberLastFour`.
- Return code groups, thresholds, the same-day limit and the notice window are not verified against the Nacha Operating Rules. Keep them settings, and list what the bank must confirm in the docs.

## Checklist for a new kind of payment

1. Depend on `AchOriginationConstants.Features.AchOrigination`.
2. Find the profile with `IAchOriginatorProfileService.FindForAccountAsync`, and check the arrival day with `CheckArrivalDateAsync` before you save a batch.
3. Create the file, and keep each `TraceNumbers` value on your record. A new attempt after a return needs a new `OwnerId`.
4. Add the `IAchEntryHandler`.
5. Test: the same group twice gives one file, the same return twice closes the payment once, a dishonored return changes nothing.
