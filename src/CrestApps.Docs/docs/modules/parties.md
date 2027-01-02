---
sidebar_label: Parties
title: Parties
description: "One reference for users, customers, accounts, contacts and guests, the sources that find and name them, and their billing profiles."
---

A **party** is the person or organization a record belongs to: the owner of an asset, the customer of a work order. The same word "customer" has meant a user id in one module and a Customers record id in another, so records name parties with a kind and an id instead.

The contracts are in `CrestApps.OrchardCore.Parties.Abstractions`. There is no feature; the modules that keep parties register sources.

## PartyRef

`PartyRef { Kind, Id }` is a value type. `Kind` is an open string; `PartyKinds` names the well-known ones:

| Kind | The id is | Source | Registered by |
| --- | --- | --- | --- |
| `User` | An Orchard Core user id | `UserPartySource` (`IUserSearchService`, named by `IDisplayNameProvider`) | The CrestApps Users module, and Assets when `OrchardCore.Users` is on |
| `Customer` | A Customers module customer record id | `CustomerPartySource` | Customers |
| `Account` | An account content item id | `AccountPartySource` | Accounts |
| `Contact` | A CRM contact content item id | Assets' contact source | Assets, when Omnichannel Management is on |
| `Guest` | A guest's id | none yet | |

`PartyRef.ToString()` writes `Kind:Id`, and `PartyRef.TryParse` reads it back.

## Finding and naming parties

Inject `IPartyDirectory` (register it with `services.AddPartyDirectory()`):

- `Kinds` lists the kinds that have a source, and `GetSource(kind)` returns it (kinds compare without case; the first source registered for a kind answers).
- `SearchAsync(kind, query, count)` finds parties of a kind for a picker; each result is a `PartyOption { Id, Name }`.
- `GetNameAsync(party)` and `GetNamesAsync(parties)` name parties, with one lookup per kind.

## Adding a kind of party

Implement `IPartySource` (`Kind`, `SearchAsync`, `GetNamesAsync`) in the module that keeps the records, or its `.Core` project, and register it:

```csharp
services.AddPartySource<VendorPartySource>();
```

Pass the kind, its name and a permission as well when people may look for its parties in a picker or through the AI tools: `AddPartySource<VendorPartySource>(kind, displayName, searchPermission)`. A kind without a permission is never searched. When the permission opens only some of the parties, implement `SearchAsync(query, count, user)` and `CanFindAsync(id, user)` too. Accounts and contacts do: a user who may list one content type of accounts or contacts (`ListContent_Account`, for example) finds the records of that type and no others.

Implement `FindIdsByEmailAsync(email)` too when a party of the kind is a person with an e-mail address of their own, comparing addresses with `EmailAddresses.Normalize`. A [personal data request](personal-data.md) finds the records kept for a party this way, such as the [follow-ups](follow-ups.md#personal-data) for a customer without an account. The default finds nothing.

## Billing a party

A business document billed to a party, such as an invoice, needs the party's billing details without a checkout. `IPartyBillingProfileService.GetAsync(party)` returns a `PartyBillingProfile`:

| Property | |
| --- | --- |
| `Party` | The party. |
| `Contact` | A `ContactInfo` (name, e-mail, E.164 phone and billing address); never `null`. |
| `ShippingAddress` | Where goods go, or `null` when it is the billing address. |
| `TaxId`, `TaxExempt` | The tax or VAT number, and whether the party pays no tax. |
| `Currency`, `Culture` | The ISO 4217 currency and the culture of its documents, or `null` for the site's. |
| `PaymentTermId`, `NetDays` | The id of a payment term record, or the days a document is due in where the owner keeps only a day count. |
| `CreditLimit` | The most the party may owe at once, or `null`. |
| `RemindersPaused` | Whether the party is sent no payment reminders (kept by Transactions). |
| `LateFeesExempt` | Whether the party is charged no late fees (kept by Transactions). |
| `CopyTo` | Extra e-mail addresses that get its billing documents; `AddCopyTo(email)` leaves out blanks, repeats and the contact's own address. |
| `PaymentMethodOwner` | Another party whose [kept payment methods](checkout.md#who-pays-payer-resolution) may pay what this party owes, such as the user a customer record belongs to; empty when only the party's own are used. |

Every `IPartyBillingProfileSource` of the party's kind, and every source of kind `PartyKinds.Any` (`*`), adds what it knows, in registration order: a later source fills or overrides what an earlier one set. When no source names the party, the name comes from `IPartyDirectory`. The service returns a profile for any party with a kind and an id, even when nothing is known about it, and `null` for an empty reference.

| Kind | Sources, in order | Registered by |
| --- | --- | --- |
| `User` | `UserBillingProfileSource`: the display name from `IDisplayNameProvider`, the e-mail, and the user's phone in E.164 form (a phone typed another way, such as with spaces, is normalized when the Phone Numbers feature is on) | The CrestApps Users module |
| `Customer` | `CustomerBillingProfileSource`: the record's name, e-mail, phone (normalized to E.164 with the billing address's country when the Phone Numbers feature is on), default billing address, default shipping address when it is another place, tax id and exemption, and the record's user as `PaymentMethodOwner` | [Customers](customers.md) |
| `Account` | `AccountBillingProfileSource`: the account's name and its [billing location](accounts.md#account-locations); then `B2BAccountBillingProfileSource`: the tax number, the billing e-mail and the terms | [Accounts](accounts.md), then [Accounts B2B](accounts-b2b.md#billing-profile) |
| `Contact` | `ContactBillingProfileSource`: the contact's name, first e-mail, the number it is called on and the first address field on its type that holds an address, in editor order (part position, then field position, then stored order) | Omnichannel Management |

A module that keeps more about a kind registers a source in its own startup:

```csharp
services.AddPartyBillingProfileSource<VendorBillingProfileSource>();
```

`AddPartyBillingProfileSource<T>()` also registers the service; `services.AddPartyBillingProfiles()` registers it alone, for a feature that reads profiles without keeping parties. The [tax profile of a party](taxation.md#tax-profile-of-a-party) is built from the billing profile.

## Who may act for a party

`IPartyMembershipService` answers who may act for a party, across every kind, through the `IPartyMemberSource` of each kind:

- `GetMemberUserIdsAsync(party)` returns the user ids of the party's members, each once.
- `IsMemberAsync(party, userId)` tells whether a user is one of them.
- `GetPartiesAsync(userId)` returns the parties a user may act for, always starting with the user themselves as `PartyRef(User, userId)`.

A user acts for themselves even when no source of users is registered.

| Kind | Members | Source | Registered by |
| --- | --- | --- | --- |
| `User` | The user, with billing access | `UserPartyMemberSource` | The CrestApps Users module |
| `Customer` | The user the record belongs to, with billing access; a guest's record has none | `CustomerPartyMemberSource` | Customers |
| `Account` | The account's members; billing access for its admins only | `AccountPartyMemberSource` (`IAccountMemberService.GetMemberUserIdsAsync` and `GetMembersAsync`) | Account Members |
| `Contact` | None | | |

Register a source with `services.AddPartyMemberSource<T>()`, or the service alone with `services.AddPartyMembership()`.

### Access levels: member and billing

Membership has levels (`PartyAccess`), and each method above has an overload that takes one. The overloads without a level answer for `PartyAccess.Member`.

- `Member` acts for the party in what they do themselves, such as an order placed in its name. Every member of an account, a plain buyer too, has it.
- `Billing` also sees and settles the party's money: everything it owes (invoices, balances, statements), its receipts, paying for it and the payment methods it keeps. A user has it for their own user party and for their customer record; of an account, **only its admins** (`AccountMemberRole.Admin`) have it.

**The rule for money:** anything that shows or settles a party's money asks for `PartyAccess.Billing`, never for plain membership. The Transactions customer pages do so through `ITransactionVisibilityService`, so a plain member of a business account sees the transactions they own, also those billed to the account, while an admin of the account sees all of the account's. The same holds for the invoice portal, paying several invoices at once and saved payment methods.

A source says who has billing access by overriding `GetMemberUserIdsAsync(party, access)` and `GetPartiesAsync(userId, access)`. Their default implementations grant it to no one, so a source that does not override them never opens a party's money to its members by mistake.

## Consumers

- **Assets** reads an asset's owner through the party sources. The stored `AssetOwnerKind` keeps its values: `Customer` holds a user id and maps to the `User` party kind (`AssetOwners.ToPartyKind`, `asset.ToParty()`).
- **Work orders** picks and names a work order's customer, account and contact through `IPartyDirectory`. `WorkOrder.CustomerId` and `WorkOrderAgreementTerms.CustomerId` keep their stored name and hold a **user id** (party kind `User`).
