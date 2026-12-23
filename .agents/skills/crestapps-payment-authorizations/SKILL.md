---
name: crestapps-payment-authorizations
description: How to ask a payer for a signed permission to charge a saved bank account or card, and how to check and count every charge against it, with the CrestApps Payment Authorizations building block (CrestApps.OrchardCore.PaymentAuthorizations) instead of an "autopay agreed" flag or an authorization text of your own. Use when a module charges a saved payment method without the payer present, needs an ACH debit or recurring card authorization, adds a payment rail with its own text, or reacts when an authorization is granted, revoked or expired. Covers IPaymentAuthorizationService (RequestAsync, RecordLinkShownAsync, ReserveAsync, ReleaseAsync, RevokeAsync, GetActiveForAsync), PaymentAuthorizationScope, PaymentAuthorizationQuery, AddPaymentAuthorizationRail, IPaymentAuthorizationObserver, the text templates and the retention rules.
license: Apache-2.0
metadata:
  author: CrestApps Team
  version: "1.0"
---

# Building on Payment Authorizations

Payment Authorizations owns a payer's signed permission to charge a saved method. It signs through Signatures and charges nothing. Never keep an "autopay agreed" flag, an authorization text or a count of charges on your own record. Module projects reference `CrestApps.OrchardCore.PaymentAuthorizations.Abstractions`; your feature depends on `PaymentAuthorizationsConstants.Features.PaymentAuthorizations`.

## Ask for one

1. Check the user's permission first; the service trusts its caller.
2. `RequestAsync(new PaymentAuthorizationCreate { Payer, Rail, MethodReference, MethodLabel, Last4, Scope, SignerName, SignerEmail, SignerUserId, SendEmail })`. `Payer` is a `PartyRef`. `MethodReference` is the opaque reference of the saved method (the `ItemId` when Checkout keeps it, the provider's ID otherwise; the charge must pass the same one), never an account or card number. It saves your session, like every call here that changes something: read a record of your own again before you change it after the call, or you save a second document.
3. Choose the narrowest scope that works: one record, then a kind of record, then anything owed. The site writes what the scope covers into the text and on every page; `SourceDescription` is only extra wording.
4. Show `result.SignUrl` once when no e-mail was sent, and call `RecordLinkShownAsync(authorizationId, userId)` before you show it to anyone but the signer. Never log it or put it on another page.
5. For staff, link to `Admin/payment-authorizations/request?payer=Kind:Id`; for the payer, to `~/payment-authorizations`.

## Charge with one

1. Call `ReserveAsync(charge, chargeKey)` right before you send the charge. Name every record the charge is for in `Sources`, such as the invoice and its agreement.
2. Don't charge unless `reservation.Succeeded`. `IsBusy` means try again later, never charge anyway.
3. Use a `chargeKey` that is the same for every retry of one charge and different for every new one.
4. Call `ReleaseAsync` only when the charge was certainly never sent. One that was refused, returned or refunded, or whose result is unknown, stays counted.
5. `GetActiveForAsync` is for showing a state. Nothing holds the last charge of a period between it and your charge.
6. With a payment method Checkout keeps, `Payer` is the party billed and `MethodReference` is the method's `ItemId`. The reference is opaque here, so check yourself that one of `IPaymentMethodOwnerResolver.GetOwnersAsync(payer)` keeps that method, when you ask and before each charge, and that its last four digits are the `Last4` of the authorization.

## React

`AddPaymentAuthorizationObserver<T>()` with `GrantedAsync`, `RevokedAsync` and `ExpiredAsync`. They run after the change is saved, in their own scope, from a queue. **Throw** when it fails (it is told again for about a week, then dropped with an error in the log), and **make it safe to run twice**. Stop your own schedule in `RevokedAsync`; `ReserveAsync` refuses the charge in any case.

## Rules

- Never set `Status`, `Text` or `Scope` of a stored authorization. Every change goes through the service, which holds the payer's lock. To change the terms, revoke it and ask for a new one.
- The terms at the end of every text come from `DefaultPaymentAuthorizationTextService.WriteTerms`. A new limit in the scope gets a line there and in `PaymentAuthorizationTerms.cshtml`, or payers sign less than is checked.
- Give a link to the payer's page only to someone who can open it (`PaymentAuthorizationRecipients`).
- A template change never touches an authorization already made. Raise `defaultTextVersion` when you change a built-in text.
- Built-in texts are drafts and say so. Don't write in docs or on screen that a text or a retention time meets a law or a network rule.
- Facts of a rail go on the authorization as an entity (`BankDebitAuthorizationDetails`), not as new properties of `PaymentAuthorization`.
- Logs name an authorization by its id only: no label, last four digits, name or e-mail.
- A payer page checks `IPartyMembershipService.IsMemberAsync(payer, userId, PartyAccess.Billing)` and answers 404 otherwise.

## Tests

`tests/CrestApps.OrchardCore.PaymentAuthorizations.IntegrationTests` runs the whole life of an authorization on a real site, four charges at once included. The rules that match a charge are in `PaymentAuthorizationMatcherTests`: a new rule gets a row in its list of refusals.

See `src/CrestApps.Docs/docs/modules/payment-authorizations.md` and `docs/engineering/building-blocks.md`.
