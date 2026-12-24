# Bookings

Sells bookings: fixed departures such as tours and classes, nightly stays such as rooms and rentals, and time slots such as appointments, each with its capacity per date, prices per person or per room, a deposit with the balance charged to the saved card later, cancellation policies, requests the store confirms before the buyer pays, travelers' details, attendees linked to a person's record, a waitlist for full departure dates, and a calendar of what's booked.

## Features

| Feature | Id | Description |
| --- | --- | --- |
| Bookings | `CrestApps.OrchardCore.Bookings` | Sells bookings: fixed departures such as tours and classes, nightly stays such as rooms and rentals, and time slots such as appointments, each with its capacity per date, prices per person or per room, a deposit with the balance charged to the saved card later, cancellation policies, requests the store confirms before the buyer pays, travelers' details, and a calendar of what's booked. |

Enable a feature under **Configuration > Features**, or with the `Feature` step of a recipe.

## Dependencies

Enabling a feature of this module enables the features it depends on:

- [`CrestApps.OrchardCore.Commerce`](../CrestApps.OrchardCore.Commerce/README.md)
- [`CrestApps.OrchardCore.Orders`](../CrestApps.OrchardCore.Orders/README.md)
- [`CrestApps.OrchardCore.Customers`](../CrestApps.OrchardCore.Customers/README.md)
- [`CrestApps.OrchardCore.Transactions`](../CrestApps.OrchardCore.Transactions/README.md)
- [`CrestApps.OrchardCore.Resources`](../CrestApps.OrchardCore.Resources/README.md)

## Projects

- `CrestApps.OrchardCore.Bookings.Abstractions`: the records, `BookingPart`, the store interfaces, the extension points (`IBookingHandler`, `IBookingSlotFilter`, `IBookingPaymentHandler`, `IBookingReservationHandler`, `IBookingPriceProvider`, `IBookingWaitlistHandler`), constants and permissions. Reference it to integrate with Bookings.
- `CrestApps.OrchardCore.Bookings.Core`: the stores and indexes, `BookingSchedule`, `BookingCapacityService`, `BookingWaitlistService` and `BookingPricing`.
- `CrestApps.OrchardCore.Bookings`: the module (startups, drivers, controllers, views, migrations, recipes, workflows, AI tools).

## Documentation

See [Bookings](../../CrestApps.Docs/docs/modules/bookings.md) in the technical manual.
