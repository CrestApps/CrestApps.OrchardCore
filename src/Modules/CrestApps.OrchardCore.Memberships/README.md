# Memberships

Sells memberships: a product whose purchase puts the buyer, and the family or household it covers, in roles for a year, a month or for good, so content gated by those roles with Content Access Control opens to them. Visit packs and drop-in passes count visits, used at a front-desk check-in with each person's member card. Buyers are reminded to renew; a refund, a cancellation or the end date takes them out again, and buying again adds time.

## Features

| Feature | Id | Description |
| --- | --- | --- |
| Memberships | `CrestApps.OrchardCore.Memberships` | Sells memberships: a product whose purchase puts the buyer, and the family or household it covers, in roles for a year, a month or for good, so content gated by those roles with Content Access Control opens to them. Visit packs and drop-in passes count visits, used at a front-desk check-in with each person's member card. Buyers are reminded to renew; a refund, a cancellation or the end date takes them out again, and buying again adds time. |

Enable a feature under **Configuration > Features**, or with the `Feature` step of a recipe.

## Dependencies

Enabling a feature of this module enables the features it depends on:

- [`CrestApps.OrchardCore.Commerce`](../CrestApps.OrchardCore.Commerce/README.md)
- [`CrestApps.OrchardCore.Orders`](../CrestApps.OrchardCore.Orders/README.md)
- `OrchardCore.Roles`
- [`CrestApps.OrchardCore.Resources`](../CrestApps.OrchardCore.Resources/README.md)

## Libraries

- `CrestApps.OrchardCore.Memberships.Abstractions`: the models (`Membership`, `MembershipMember`, `MembershipVisit`, `MembershipPart`), permissions, `IMembershipStore`, `IMembershipVisitStore` and `IMembershipObserver`.
- `CrestApps.OrchardCore.Memberships.Core`: the indexes, the stores, `MembershipService`, `MembershipCheckInService` and `MembershipCards`.

## Documentation

See [Memberships](../../CrestApps.Docs/docs/modules/memberships.md) in the technical manual.
