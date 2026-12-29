---
sidebar_label: Memberships
title: Memberships
description: "Sell memberships that grant roles, visit packs and drop-ins, with member card check-in, renewal reminders, extensions and refunds."
user_manual: user-manual/commerce/memberships
---

| | |
| --- | --- |
| **Feature** | `CrestApps.OrchardCore.Memberships` (Memberships) |
| **Category** | Commerce |
| **Depends on** | Commerce, Orders, Roles, CrestApps Resources |
| **Libraries** | `CrestApps.OrchardCore.Memberships.Abstractions`, `CrestApps.OrchardCore.Memberships.Core` |
| **Seams it fills** | `IOrderEventHandler` (Orders), `ICartLineHandler` (Carts), `IPersonalDataContributor` (Users) |
| **Seams it adds** | `IMembershipObserver` |

The **Memberships** feature sells access. The attachable **Membership** part makes a product a membership. `MembershipPart` holds:

- `RoleNames`: the roles its people are put in. It may be empty for a visit pack that gives no access.
- `DurationDays`: how long it lasts, 0 for one that doesn't end.
- `MaxPeople`: how many people it covers, the buyer included (1 to 20). A family or household pack covers more than one.
- `Visits`: the visits each unit bought gives, used one per check-in; 0 doesn't count visits. A drop-in pass is 1.
- `ReminderDays`: how many days before it ends the buyer is reminded to renew; 0 sends no reminder.

A part needs roles or visits, or it would sell nothing. Buying it puts the buyer in its roles, so whatever those roles gate opens to them, such as content restricted with Content Access Control. Admin screens are described in the [User Manual](../user-manual/commerce/memberships.md). The **Memberships sample** recipe adds a Member role, a members' article and an annual membership.

<YouTube video="memberships" title="Narrated video overview of memberships" />

## Memberships

This video shows the Membership part and the Memberships list:

<YouTube video="subscriptions" title="Video overview of subscriptions and memberships" />

`Membership` (collection `Memberships`, store `IMembershipStore`) holds the following:

- The buyer (`UserId`, `UserName`), the product and its title.
- `CardNumber`, the buyer's member card, and `Members`: the other people it covers (`MembershipMember`: `MemberId`, `Name`, an optional `Party` such as a user or a contact, and their own `CardNumber`). `MaxPeople` caps them, the buyer included.
- `VisitsLeft` (`null` when visits aren't counted) and `LastVisitUtc`.
- `ReminderDays`, and `ReminderSentUtc`: when the buyer was reminded for the current end date.
- `RoleNames`, and `AddedRoleNames`: the roles a membership made before role grants were recorded put the member in. New memberships leave `AddedRoleNames` empty, because the role grants record it.
- The orders that bought or extended it.
- `StartsUtc`, and `EndsUtc` (`null` for one that doesn't end).
- `MembershipStatus`: Active, Expired or Revoked.

`MembershipService` does the work:

- **`GrantAsync`** runs when a paid order has membership lines. It makes a membership, or extends the member's active one for that product, by `MembershipPeriods.Extend`: the part's days for each unit, from the current end when it hasn't passed, else from now. It adds the part's visits for each unit, gives the buyer a card, and clears `ReminderSentUtc`, so the new end date is reminded again. A guest's order makes none.
- **`AddMemberAsync`** and **`RemoveMemberAsync`** add and remove the people it covers. A person gets their own card; one who is a user is put in the roles, and taken out when removed, unless the buyer or another listed person is that user. A record the membership already covers isn't added again (`MembershipService.Covers`).
- **`RemindAsync`** finds active memberships whose reminder is due (`MembershipIndex.RemindAfterUtc`: `ReminderDays` before the end, and after the start), records the reminder, then calls every `IMembershipObserver.RenewalDueAsync`. With the Notifications feature on, `MembershipRenewalNotifier` sends the buyer a notification of the **Membership renewals** type, linking to their memberships.
- **`EndAsync`** revokes the membership's role grants, for the buyer and every person on it who is a user. A person leaves a role only when the membership put them in it and nothing else, such as another membership or a subscription, still grants it. Their security stamp is then updated, so a sign-in that still carries the role is checked again.

Roles go through `IRoleGrantService` (`CrestApps.OrchardCore.Users.Abstractions`, registered with `services.AddRoleGrants()` from `CrestApps.OrchardCore.Users.Core`), which records each grant on the user by source (`Membership`) and source ID (the membership). `MembershipRoleGrantSource` reports the grants of memberships made before grants were recorded, the first time the service touches a member, so their roles are kept and removed as before.
- **`ExpireAsync`** ends memberships past their end date. `MembershipsBackgroundTask` calls it, and `RemindAsync`, hourly.

`MembershipOrderEventHandler` derives from `OrderLineGrantHandlerBase<MembershipPart>` (Orders.Core), which reads each line's roles and length from the product version the order bought, and does the following on each order event:

- **Paid:** grants the memberships. When the buyer is the one signed in on the request, it refreshes their sign-in, so the roles apply at once.
- **Canceled:** ends the memberships the order bought.
- **Refunded:** ends them only when the order is refunded in full.

`MembershipCartLineHandler` refuses a membership line to a guest, since it's for an account.

## Which roles a membership may grant

A purchase never makes anyone an administrator. `IRoleGrantPolicy` (`CrestApps.OrchardCore.Users.Abstractions`, registered by `AddRoleGrants()`) refuses Orchard Core's system roles, Anonymous, Authenticated and the tenant's administrator role whatever the tenant named it (`ISystemRoleProvider`), and `IRoleGrantService` refuses them for every source, memberships and subscriptions alike. `MembershipService.GrantLineAsync`, where every way of granting a membership ends, also drops any role outside **Settings > Commerce > Memberships > Roles a membership may grant** (`MembershipSettings.GrantableRoles`) when that list names any; when it names none, it drops every role that holds a permission Orchard Core marks as security critical, such as **Manage security settings and all users**, **Assign any role to users** (or the permission to assign one role) or **Manage Roles**, and every role that holds a permission Orchard Core doesn't mark but that still leads to the whole site: **Access admin panel**, managing OpenID applications, scopes or server settings, remote deployment clients and instances, deployment plans, import and export, tenants, features, settings, secrets, recipes, workflows, SQL queries, email settings and templates (`IRoleGrantPolicy.IsSecurityCriticalAsync`). To sell such a role, name it in the allowlist. A subscription plan never grants one. The roles are checked again on every save of a product, not only in its editor: `MembershipPartRolesHandler` fails the validation of a save through the content API, an import, a restored version or an AI tool that adds a role the product's latest stored version didn't grant, when the signed-in user can't manage memberships and assign roles to users. It checks the product whether or not its type has the Membership part, since a sale grants what the product carries. Saves with no signed-in user (setup, background work, a remote deployment) are trusted.

A product whose roles may none be granted any more, and that has no visits, would give its buyer nothing, so it can't be added to a cart or checked out (`MembershipService.GivesNothingAsync`), and a warning is logged. When only some of its roles may be granted it still sells, and a warning is logged for each order. A subscription plan still sells, since a plan can give more than a role; a warning is logged when its role isn't granted.

The Membership part's roles are changed only by someone with both **Manage memberships** and Orchard Core's **Assign roles to users**; anyone else who edits the product keeps the roles it has. The settings page asks for the same two permissions.

## Member cards and check-in

Every person on a membership has a card: a number of 10 characters from `ReadableCodes.Alphabet` (A to Z and 2 to 9, without I, O, 0 and 1), shown in groups of five and as a QR code. `MembershipCards` generates, normalizes (spaces and dashes dropped, upper-cased) and formats them. `MembershipPersonIndex` maps each card, person and user to their membership, so cards are found and searched.

`MembershipCheckInService.CheckInAsync(card)` records a visit at the front desk, and returns a `MembershipCheckInResult` whose `MembershipCheckInStatus` is one of these:

- **CheckedIn**: one visit was used, when visits are counted, and a `MembershipVisit` (collection `MembershipVisits`, store `IMembershipVisitStore`) was saved. Every `IMembershipObserver.CheckedInAsync` is called.
- **AlreadyCheckedIn**: the person checked in earlier the same day, in the site's time zone, so no visit is used.
- **UnknownCard**, **Ended** (the status or the end date), **NoVisitsLeft**.

## Gating content

Content Access Control restricts a content type's items to the roles chosen on their **RolePickerPart**, when the part's settings restrict content. `RoleBasedContentItemAuthorizationHandler` refuses **View content** on such an item to whoever isn't in one of its roles, even when the permission was granted to everyone, anonymous visitors included. Administrators see every item.

## Recipes and deployment

The `Memberships` recipe step (`MembershipsStep`) creates or updates memberships, with their cards, people, visits left and reminder settings. The member is named by `UserName`, which must exist on the site; the member's id there is stored with the membership. A membership is matched by its `ItemId`, then by its member, its product (`ContentItemId`) and `StartsUtc`, so running a recipe twice changes nothing. An active membership grants its `RoleNames` through the role grants, as a bought one does. The **Memberships** deployment step (`MembershipsDeploymentStep`, *Commerce*) writes every membership; the member's user id and the roles a membership put its member in (`AddedRoleNames`) belong to the site, so they are left out.

```json
{
  "name": "Memberships",
  "Memberships": [
    { "ItemId": "4ms00000000000000000000001", "UserName": "ana", "ContentItemId": "4gold0000000000000000000001", "Title": "Gold", "RoleNames": [ "Member" ], "StartsUtc": "2026-01-01T00:00:00Z", "EndsUtc": "2027-01-01T00:00:00Z", "Status": "Active" }
  ]
}
```

## Pages

- **Commerce** → **Memberships** (`ManageMemberships`) lists memberships with their buyer, people, visits left, roles and end date, filtered by status and searched by member or card. **End now** ends one without a refund. A membership's page shows its people and cards, adds a person by name or record (the `PartyPicker`), removes one, and lists its latest check-ins.
- **Commerce** → **Member check-in** (`CheckInMembers`, which `ManageMemberships` implies) takes a scanned or typed card.
- The storefront account's **Memberships** page (`account/memberships`, the `AccountMemberships` shape) lists the memberships a user bought and those that cover them. **Cards and people** (`account/memberships/{itemId}/card`) shows the buyer every card, adds and removes people by name; a covered person sees their own card.

## Personal data

`MembershipPersonalDataContributor` exports a user's memberships, cards, people and visits, and covers the memberships that list them as a person too. Erasing a buyer clears their name and their people's names; erasing a covered person clears only their own entry.
