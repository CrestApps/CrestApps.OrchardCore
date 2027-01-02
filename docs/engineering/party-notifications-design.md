# Notifying a person or a party: design note (DRY-5)

Status: a proposal to agree, written 2026-12-31 for issue #1802. Nothing here is built, and the review says not to build it yet. The item, its evidence and the first shape are in [`03-reuse-and-building-blocks.md`](review-2026-11/03-reuse-and-building-blocks.md) (DRY-5). This note checks them against today's code and lists what has to be decided first.

## The problem

Three contracts each "send this to that person over their channel":

| Contract | Owner | Reaches | Channels | Says what happened |
| --- | --- | --- | --- | --- |
| `IWorkforceNotificationChannel` | Workforce | A worker (`StaffMember`) | The My work inbox, web push, e-mail; each worker turns channels and topics off and sets quiet hours | Nothing |
| `IVisitNoticeSender` | Dispatch | The customer of a visit | SMS, e-mail | An error text, or `null` |
| `ICustomerOwnerNotifier` | Customers | A buyer with an account, or a guest | Orchard Notifications for an account, e-mail for a guest | Whether it reached the buyer |

A module that needs to tell a contact, an account or a worker something copies one of them, sends an e-mail itself, or can only reach site users.

## What changed since the review

- **Templates are a building block already.** `ITemplatedEmailSender` and `ITemplatedEmailOutbox` (`CrestApps.OrchardCore.Emails`) do what DRY-5 wanted to lift out of `ICommerceEmailSender`: a kind, named models, the recipient's culture and a site override per kind, with an outbox for an e-mail that must not be lost. `ICommerceEmailSender` is still a sender of its own beside it.
- **Site users are covered.** 19 projects send through Orchard's `INotificationService` (the review counted four), with notification types that modules register.
- **Parties can be reached.** `IPartyDirectory.GetContactInfoAsync` returns a party's name, e-mail address and phone number.
- **Direct senders are fewer than they look.** 18 files name `IEmailService`. Six are the shared senders and channels themselves, two are AI tools whose job is to send an e-mail, and one only checks whether e-mail is on. The other nine are account invitations, calendar invitations, booking confirmations, sign-in codes, AI alerts, two report mails, and the e-mail channels of Workforce and Dispatch.
- The ratchet DRY-5 asks for, on new uses of `IEmailService` and `ISmsService`, does not exist yet.

So what is missing is small: **one call that takes a party and a notice, and picks the way to reach them.**

## The proposed shape

```csharp
public interface IPartyNotifier
{
    Task<PartyNoticeResult> NotifyAsync(PartyRef party, PartyNotice notice, CancellationToken cancellationToken = default);
}

// PartyNotice: Kind (an open string a module registers), Models (named values for the template), Url, and an optional
// ContactInfo for a guest who has no record.

public interface IPartyNoticeChannel // e-mail, SMS, web push
{
    string Name { get; }

    Task<bool> CanReachAsync(ContactInfo contact, PartyNotice notice, CancellationToken cancellationToken);

    Task<PartyNoticeResult> SendAsync(ContactInfo contact, RenderedNotice notice, CancellationToken cancellationToken);
}
```

Rules that hold whatever is decided below:

1. A party of kind `User` goes through Orchard Notifications, so the user's own preferences apply.
2. Every other party goes through channels, after `IConsentService` was asked for that channel and address.
3. The building block names no consumer. A module registers its notice kinds and its channels.
4. `ContactInfo` (Addresses) and `PartyRef` (Parties) are used as they are. There is no new contact type.

## Decisions to make

Each has a recommendation; none is taken yet.

### 1. When to build it

| Option | For | Against |
| --- | --- | --- |
| **a. When a second module is about to add its own notifier (recommended; the review's answer)** | No unused abstraction; the second consumer tests the shape | Until then the three contracts stay |
| b. Now, with `ICustomerOwnerNotifier` as the first implementation | Later modules have it ready | A building block with one consumer |

Either way, add the ratchet on new uses of `IEmailService` and `ISmsService` first. It is small and stops a fourth contract from appearing unnoticed.

### 2. Where it lives

| Option | For | Against |
| --- | --- | --- |
| a. A new `PartyNotifications` building block, as DRY-5 proposed | Clear owner; optional feature | Two more projects and a feature for one service |
| **b. The contract in `Parties.Abstractions`, the implementation in `Parties.Core` (recommended)** | Who a party is and how to reach them stay together; no new project | Parties gets a dependency on Consent and on the e-mail building block |
| c. The solution-wide `CrestApps.OrchardCore.Abstractions` | Everyone can use it | The layering rules keep domain types out of it |

### 3. The My work inbox

| Option | For | Against |
| --- | --- | --- |
| **a. Keep it. Workforce stays a consumer of its own channels, and only its e-mail goes through the notifier (recommended)** | No data migration; quiet hours and topics keep working | Two inboxes for a worker who is also a site user |
| b. Move it onto Orchard Notifications | One inbox | A data migration of messages and preferences, and workers without a user account have no Orchard inbox |

### 4. Consent

| Option | For | Against |
| --- | --- | --- |
| **a. Each notice kind registers its purpose, and the notifier asks `IConsentService` for that purpose (recommended)** | The rule is in one place and is visible at registration | A wrong purpose on a kind affects every notice of that kind |
| b. The caller passes the purpose with each notice | Flexible | Easy to forget |
| c. The caller asks before it calls | No change to callers that ask today | The rule stays spread out, which is how it is now |

A notice about something the person asked for (a visit today, a receipt) and a marketing message are different purposes. Which kinds count as which is the owner's decision, not the code's.

### 5. Delivery

| Option | For | Against |
| --- | --- | --- |
| a. Try once and return the result | Simple; the caller knows at once | A provider's short outage loses the notice |
| **b. The kind says whether it must arrive; those go through the e-mail outbox (recommended)** | Uses `ITemplatedEmailOutbox` | That outbox is for e-mail only, so an SMS that must arrive needs one first |
| c. Everything through an outbox | One path | A row and a delay for messages nobody misses |

### 6. Templates

| Option | For | Against |
| --- | --- | --- |
| **a. `ITemplatedEmailSender` for e-mail, and a short text per kind for SMS and push (recommended)** | The building block exists | The store's templates (`ICommerceEmailSender`) stay beside it until they are moved |
| b. Move `ICommerceEmailSender` onto `ITemplatedEmailSender` first | One template store | A migration of the templates stores wrote, and it is useful without this item |

## Order, once agreed

1. The ratchet on new direct senders (S).
2. The contract, with `ICustomerOwnerNotifier` as a thin layer over it, and the module that needed it as the first new consumer (M).
3. Dispatch visit notices (M, tested with a real SMS provider).
4. The report mails and AI alerts, as their modules are touched (S each).
5. Workforce's e-mail channel (S), or its inbox (L) if option 3b is chosen.

## Not part of this

- Marketing campaigns, outreach and mailing lists, which have recipients, schedules and unsubscribe links of their own.
- Conversations over SMS or e-mail (Messaging).
- One log type for `ShiftReminderLog` and `CalendarReminderLog`: that is DRY-12i.
