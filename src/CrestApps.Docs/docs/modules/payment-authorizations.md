---
sidebar_label: Payment Authorizations
title: Payment Authorizations
user_manual: user-manual/administration/payment-authorizations
description: "A payer's signed permission to charge a saved bank account or card: ask for it, check it before a charge, count charges, revoke it and delete it in time."
---

**Payment Authorizations** keeps a payer's signed permission to charge a saved bank account or card: what it covers, the most one payment may take, how often, and until when. A module that charges asks it before every charge. It charges nothing itself, and it never holds an account or card number.

It is three projects:

| Project | Holds |
| --- | --- |
| `CrestApps.OrchardCore.PaymentAuthorizations.Abstractions` | `PaymentAuthorization`, `PaymentAuthorizationScope`, `PaymentAuthorizationQuery`, `PaymentAuthorizationReservation`, `IPaymentAuthorizationService`, `IPaymentAuthorizationTextService`, `IPaymentAuthorizationObserver`, `AddPaymentAuthorizationRail()`, `AddPaymentAuthorizationObserver<T>()`, the permissions and constants |
| `CrestApps.OrchardCore.PaymentAuthorizations.Core` | The YesSql stores and indexes, the service, the rules that match a charge, the built-in texts, the queue of observers, the retention policy, `AddPaymentAuthorizationsCore()` |
| `CrestApps.OrchardCore.PaymentAuthorizations` | The **Payment Authorizations** feature: the admin pages, the payer's pages, the settings, the copies, the background tasks, the workflow events and the recipe and deployment steps |

The feature depends on [Signatures](signatures.md), the templated e-mail outbox, **Email**, Resources and Users. Set up an e-mail provider: without one, the copies wait in the outbox and are given up after about 17 hours.

:::warning[Have a lawyer review the texts]

The built-in texts are drafts, not legal advice. What a debit or a recurring charge needs, and how long the proof has to be kept, depends on the payment method, on whether the account belongs to a person or a business, and on where you and the payer are. Review every text and the time to keep authorizations with your attorney before you ask anyone to sign.

:::

## Ask for an authorization

```csharp
var result = await authorizations.RequestAsync(new PaymentAuthorizationCreate
{
    Payer = new PartyRef("Account", account.ItemId),
    Rail = PaymentAuthorizationsConstants.Rails.BankDebit,
    MethodReference = savedMethod.ItemId,
    MethodLabel = "Contoso Bank checking",
    Last4 = "6789",
    HolderType = BankAccountHolderType.Business,
    Scope = new PaymentAuthorizationScope
    {
        SourceScope = PaymentAuthorizationSourceScope.Record,
        Source = new RecordRef("Agreement", agreement.ItemId),
        SourceDescription = "Invoices for your support plan",
        MaxAmount = 500m,
        Currency = "USD",
        Frequency = PaymentAuthorizationFrequency.Monthly,
    },
    SignerName = "Pat Payer",
    SignerEmail = "pat@example.com",
    SendEmail = true,
});
```

The text is written once, from the template of the rail, and kept with its version and SHA-256. Signatures sends it, gets it signed and keeps the evidence. The authorization is **Waiting to be signed** until then and allows nothing.

- **`MethodReference`** is an opaque reference to the saved method: the `ItemId` of a payment method [Checkout keeps](#use-it-with-a-saved-payment-method), or the provider's ID of one it doesn't keep. The authorization and the charge must name the same one. Something that looks like an account or card number is refused, a whole IBAN included, also with a prefix in front of it, and the message doesn't repeat it. The same goes for the name of the method, the name of the signer and the description. A number like that in the payer's name or in the title of the record the payments are for is masked down to its last four digits instead, because whoever asks can't always change them. [What counts as such a number](#what-counts-as-an-account-or-card-number) is below.
- **`SourceDescription`** is extra wording for the payer. It never changes what is allowed: the text and every page say what the scope really covers and show the description beside it.
- **Before you show `SignUrl`** to anyone but the signer, call `RecordLinkShownAsync`. Whoever has the link can sign, so the authorization keeps who saw it and its page shows it.
- **`RequestAsync` saves your session**, like Signatures does, before the e-mail goes out. So do `ReserveAsync`, `ReleaseAsync`, `RevokeAsync` and `RecordLinkShownAsync`. Make your own changes first, and read a record of yours again before you change it after the call: the session no longer knows what it read before, and saving that would add a second document.
- **Check the user's permission before you call**: the service trusts its caller.

### What counts as an account or card number

In a name, a title, a message or a reason, these are masked down to the last four digits, and refused in the description:

- Eight digits or more in a row, and twelve or more in groups, such as `4242 4242 4242 4242`.
- Eight to eleven digits in groups near a word for an account or a card, such as `routing 021 000 021`, and five or more right behind one, such as `account 1234 567`. A whole amount right behind **debit** or **credit**, such as `ACH debit 25000`, stays. Without such a word, eight to eleven digits in groups stay on purpose: they are mostly phone numbers and record numbers.

- An IBAN, also in groups, such as `NL91 ABNA 0417 1643 00`. One in groups needs the length its country uses, or a word for an account near it, so ordinary text such as `FY26 2027 2028 plan` stays. Its check digits don't matter, so a mistyped one is masked too, also right behind another one.

These stay:

- Dates, such as `2026-12-31` and `12/31/2026`, months such as `12/2026`, and ranges such as `2026 - 2027`. With more digits right beside it, a month or a range with spaces counts as a part of the number.
- A phone number in groups, such as `702-555-0100`, and one with a plus sign and its country code, such as `+17025550100`, unless a word for an account is near. Up to thirteen digits in a row stay behind a plus sign, such as `+4915123456789`. More than that must be in groups, and thirteen or more that are a valid card number are masked. One without groups or a plus sign, such as `7025550100`, is masked: nothing tells it from an account number.
- In the title of a record only, up to twelve digits behind a usual word for a record or the prefix one of our modules gives its numbers, such as `INV-2026120001`, `SA-2026120001` or `WO#20261222`. Behind any other word, eight digits in a row are masked, because it may be the name of a bank. Dates right behind the number stay too, as in `SA-00012 2026 - 2027 Support`.
- Eight to eleven digits in groups near a word for an account, when a prefix is joined to them with a dash or a number sign, such as `INV-1234-5678 on my card`. With a space, as in `Santander SA 1234 5678`, it may be the end of a bank's name, so they are masked.

A reason to revoke is kept up to 500 characters.

The name of the payment method and the name of the signer hold no number at all: five digits in a row, or eight in groups, are refused.

## Check and count a charge

The caller charges; this block counts. Call `ReserveAsync` right before you send the charge, with a key that stays the same when you retry it:

```csharp
var reservation = await authorizations.ReserveAsync(new PaymentAuthorizationQuery
{
    Payer = invoice.Payer,
    Rail = PaymentAuthorizationsConstants.Rails.BankDebit,
    MethodReference = savedMethod.ItemId,
    Amount = invoice.Balance,
    Currency = invoice.Currency,
    Sources = [new RecordRef("Invoice", invoice.ItemId), new RecordRef("Agreement", invoice.AgreementId)],
}, chargeKey: $"invoice:{invoice.ItemId}:1");

if (!reservation.Succeeded)
{
    // Don't charge. IsBusy says to try again in a moment; otherwise no authorization allows this charge.
}
```

- **Everything must fit.** The payer, the rail, the method and the currency are the same, the amount is at most the largest allowed, one of the sources is covered, today is within the first and last day, the authorization is active, and the period has a charge left. What is missing or unknown says no.
- **Two charges at once can't both use the last one.** Reservations of one payer run one at a time under Orchard Core's distributed lock and are saved before the lock is released. The store also checks the authorization's version, so two servers without a shared lock can't both win: one gets an error. Turn on **Redis Lock** when the site runs on several servers.
- **The same key counts once.** A retry gets the same reservation back, as long as the authorization still allows it. A retry in a later period takes one of that period's charges instead, and is refused when none is left.
- **`ReleaseAsync`** gives back a charge that was certainly never sent. One that was refused, returned or refunded, or whose result you don't know, still counts.
- **`GetActiveForAsync`** only looks: use it to show whether a charge would be allowed, never to decide to charge.

### Use it with a saved payment method

A payment method kept by [Checkout](checkout.md) belongs to a `PartyRef`, like the payer of an authorization, and its `ItemId` is the `MethodReference`, never the ID the provider gave it. Four things are yours to check, because the reference is opaque here:

- **The payer is the party you bill**, not always the party that keeps the method. A customer's invoice can be paid with a method their user keeps: the payer is then the customer, in the authorization and in the charge.
- **The method may pay for that payer.** Get the owners from `IPaymentMethodOwnerResolver.GetOwnersAsync(payer)` and find the method with `ISavedPaymentMethodStore.FindAsync(owner, id)` for one of them, when you ask for the authorization and again before each charge.
- **The last four digits match.** Compare those of the kept method with `Last4` of the authorization before you charge: that is the account or card the payer read about when they signed.
- **You name the rail.** A saved method doesn't say whether it is a card or a bank account that is debited.

Staff who fill in **Request a payment authorization** can't pick a kept method there. They copy its **Saved payment method ID** from the **Saved payment methods** source of the [Report Builder](report-builder/index.md), which needs **Manage payments and refunds**. A module that asks for the authorization passes the `ItemId` itself.

The same card kept by a user and by an account is two saved methods. An authorization for one doesn't allow a charge to the other.

Periods follow the calendar in the site's time zone: a week runs from Monday to Sunday, two weeks are fixed blocks that count from the week of the first day, and months, quarters and years are calendar ones. `Once` allows one charge ever. `AsNeeded` has no limit on the number, only on the amount of each.

## When it changes

```csharp
services.AddPaymentAuthorizationObserver<PlanAuthorizationObserver>();
```

`GrantedAsync`, `RevokedAsync` and `ExpiredAsync` run after the change is saved, each observer in a scope of its own. Throw when it fails: it is told again later, less and less often, up to 35 times in about a week, as often as the observers of Signatures. After that it isn't told again, and the log has the error. Make it safe to run twice. An observer whose feature is off when the change is made isn't told, so never rely on being told to stop charging: `ReserveAsync` is what refuses.

| Status | Meaning |
| --- | --- |
| `Pending` | Waits for the signature |
| `Active` | Signed, and not past its last day |
| `Revoked` | The payer or staff took it back |
| `Expired` | Past its last day |
| `Cancelled` | Never signed: declined, withdrawn, or left unsigned for 30 days after its link expired |

Only a waiting authorization can become active, so a signature that is reported twice grants once, and one reported late never revives an authorization that was revoked. An authorization also refuses to be granted when the text that was signed isn't the text it keeps.

With **Workflows** on, there are the events **Payment Authorization Granted** and **Payment Authorization Revoked**. Their input has the authorization, the payer, the rail, the source and the limits, and nothing about the payment method.

## Add a payment rail

```csharp
services.AddPaymentAuthorizationRail(
    "SepaDebit",
    LocalizationSource.Create<Startup>("SEPA direct debit"),
    defaultText: SepaText,
    defaultTextVersion: 1);
```

The rail then has its own text in the settings and shows on the request form. Raise the version when you change the built-in text. Facts of your rail go on the authorization with `Initialize = authorization => authorization.Put(new SepaDetails())`, as the bank debit rail keeps the type of account and the standard entry class (`BankDebitAuthorizationDetails`).

## Texts and merge fields

The site adds **What this authorization allows** at the end of every text, a text of your own included: the payer, the payment method, what is covered with the reference of the record, the most one payment may take, how often, the first and last day, and the description. It is written from the rules charges are checked with, and says that those terms decide. A text can't leave it out or change it, so it doesn't have to repeat it.

A text is Liquid, written as plain text. It can use `Payer.Name`, `Signer.Name`, `Company.Name`, `Method.Label`, `Method.Last4`, `MaxAmount`, `Currency`, `Frequency`, `Covers`, `Description`, `StartDate`, `EndDate`, `IsBusiness`, `StandardEntryClass` and `RevocationInstructions`.

A changed text gets the next version, and a version is never used again. The version of a built-in text starts with `default-`. Authorizations already sent or signed keep the text they were made with.

## Withdraw one that waits

`RevokeAsync` on a waiting authorization closes its signature request first, so a withdrawn authorization never has a link that works. When that fails, the result has an error and the authorization still waits: try again. When it was signed at that very moment, it is revoked instead. A background task closes those left unsigned and tells the authorization of an answer it missed; one that fails is logged and tried again an hour later, and the others go on.

## Copies

The person who signed gets the full text when it is granted and a confirmation when it is revoked. When it is granted, the payer's billing contact and the people who manage its billing (up to 50) get a copy too, with the name of who signed: a link can reach the wrong person, and the payer should hear of it. Each address gets one message. They always go by e-mail, because a person must be able to keep them. Someone who has an account is also notified, as an Orchard Core notification of the type **Payment authorizations**, while **Notifications** is on. The notification never takes the place of the e-mail: Orchard Core doesn't say which way a notification was sent, and it holds only what was signed or revoked and a link, so it is short enough for a text message. So someone who gets notifications by e-mail gets two messages, with different subjects: **Your copy:** or **Revoked:** for the e-mail, **You signed:** or **No longer in force:** for the notification. For the people who look after the payer's billing they are **Signed for** the payer, with the title, for the e-mail and **Authorization signed for** the payer for the notification. No subject has the name of who signed, because whoever has the link types it. It says that a copy comes by e-mail only when the e-mail service took the e-mail. A notification that fails is logged and doesn't hold back the e-mail. Someone who signs with their account and gave no address gets it at the address of the account. When the site turned one of these e-mails off, the log names the authorization. The e-mails are the kinds `PaymentAuthorizationCopy`, `PaymentAuthorizationPayerCopy` and `PaymentAuthorizationRevoked` of the `Payment authorizations` group. Only someone who can open the payer's page gets a link to it. The others read how to revoke: your **How to revoke** text, or to contact the business. A copy may arrive twice when the server stops while it is sent.

The signed copy to download is the certificate PDF of Signatures. There is none when a name or the text can't be written as a PDF without losing a character: the authorization is granted all the same, its page tells staff why, and the payer reads that the text on their page is what was signed. The copies that are sent hold the text itself, so they never depend on the PDF. See [the certificate](signatures.md#the-certificate).

## Pages

| Page | Address | Permission |
| --- | --- | --- |
| The payer's authorizations | `/payment-authorizations` | **Grant and revoke own payment authorizations** |
| One of them: sign, revoke, signed copy | `/payment-authorizations/{id}` | The same, for a party whose billing the user may manage |
| **Content** → **Payment authorizations** | `/Admin/payment-authorizations` | **View payment authorizations and their evidence** |
| **Request authorization** | `/Admin/payment-authorizations/request` | **Manage payment authorizations** |
| An authorization with its evidence | `/Admin/payment-authorizations/{id}` | **View payment authorizations and their evidence**; **Manage payment authorizations** to revoke it and send a new link |
| **Settings** → **Payment authorizations** | `/Admin/Settings/payment-authorizations` | **Manage payment authorizations** |

The payer's pages ask `IPartyMembershipService` for `PartyAccess.Billing`: a person sees their own and those of the accounts they manage the billing of. Any other answers 404. Only the person who was asked can sign. `?payer=Kind:Id` on the request page fills in the payer, and `?Options.Payer=Kind:Id` limits the list to one.

The signature request of an authorization is also listed under **Signature requests**. Revoking it or making a new link there needs **Manage payment authorizations** too.

There is no HTTP API and no workflow task: other modules use the service.

## How long they are kept

When an authorization ends, it gets the date it is kept until: two years later, unless **Years to keep an authorization** says otherwise. A later change of the setting doesn't move that date. After it, the retention task deletes the authorization, its signature request with the signed copy, its timeline, and its counted charges. An audit row stays with the payer's reference, the rail, the version and SHA-256 of the text, the dates and the number of charges. An authorization that waits or is in force is never deleted.

An erasure of personal data finds what a person signed, and what they pay for as a user or as a contact or customer record of theirs, also when someone else signed. It keeps authorizations that were signed, for the same reason signed documents are kept, and says how many in its result. One that waits is withdrawn and its link stops working. One that was never granted loses the names, addresses and text of the person, and its signature request and timeline are deleted. The payer's name goes too when the payer is the person erased or has the same name as the signer erased; the name of a payer who is someone else stays.

## Recipes and deployment

Authorizations are evidence of this site, so no step moves them. The **Payment authorization settings** deployment step exports the texts and settings as this recipe step:

```json
{
  "name": "PaymentAuthorizationSettings",
  "RetentionYears": 2,
  "CompanyName": "Contoso Services",
  "RevocationInstructions": "Write to us three business days before the next payment.",
  "Templates": [
    { "Rail": "BankDebit", "Text": "{{ Payer.Name }} authorizes {{ Company.Name }} ..." }
  ]
}
```

What the step leaves out stays as it is, and an empty value goes back to the built-in one. A text that differs becomes a new version; running the step again changes nothing.
