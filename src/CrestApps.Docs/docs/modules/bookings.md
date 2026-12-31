---
sidebar_label: Bookings
title: Bookings
description: "Sell departures, nightly stays or time slots, with capacity per date, occupancy pricing, deposits, cancellation policies and waitlists."
user_manual: user-manual/commerce/bookings
---

| | |
| --- | --- |
| **Features** | `CrestApps.OrchardCore.Bookings` (Bookings) |
| **Abstractions** | `CrestApps.OrchardCore.Bookings.Abstractions` (the `Booking`, `BookingSlot` and `BookingBalance` records, `BookingPart`, the store interfaces, `IBookingHandler`, `IBookingSlotFilter`, `IBookingPaymentHandler`, `IBookingReservationHandler`, `IBookingPriceProvider` and their contexts, `BookingsConstants`, `BookingsPermissions`) |
| **Core** | `CrestApps.OrchardCore.Bookings.Core` (the stores and indexes, `BookingSchedule`, `BookingCapacityService`, `BookingPricing`) |
| **Category** | Commerce |
| **Depends on** | Commerce, Orders, Customers, Transactions; with Calendars (`CrestApps.OrchardCore.Calendars`) also on, bookings go on the calendar |
| **Seams it fills** | `ICartLineHandler` (Carts), `IOrderEventHandler` (Orders), `ICheckoutTenderProvider` and two `CheckoutFlowDisplayDriver`s (Checkout), `ICartActionProvider` (Carts); with Calendars on, a calendar type and `ICalendarAvailabilityService` (Calendars) |
| **Seams it offers** | `IBookingHandler`, `IBookingSlotFilter`, `IBookingReservationHandler`, `IBookingPriceProvider` |

<YouTube video="bookings" title="Narrated video overview of Bookings" />

The **Bookings** feature sells products by date. The attachable **Booking** part (`BookingPart`) makes a product a booking of one of three kinds (`BookingKind`):

- **Departure:** a fixed date with seats, such as a tour, an event or a class. The store adds its dates.
- **Nightly:** nights from a check-in to a check-out, such as a room or a rental.
- **TimeSlot:** a time on a day, such as an appointment, offered by opening hours.

Admin screens are described in the [User Manual](../user-manual/commerce/bookings.md). The **Bookings sample** recipe adds a tour, an appointment and a room.

## The Booking part

| Property | Meaning |
| --- | --- |
| `Kind` | Departure, Nightly or TimeSlot. |
| `Capacity` | How much of each date can be booked: seats on a departure, units a night, bookings in a time slot. A departure's own date can say otherwise. |
| `PricePerPerson` | Whether the product's price is per person (a tour) rather than per unit (a room). |
| `Occupancies` | `BookingOccupancy` (`Id`, `Label`, `People`, `PriceAdjustment`): what a unit holds, such as a double room for two, and what it adds or takes off the price once, such as a single supplement. |
| `MinNights`, `MaxNights`, `WeekendPrice` | A stay's length, and the price of a Friday or Saturday night. |
| `Hours`, `SlotMinutes` | When time slots run, by day of the week (`BookingOpeningHours`), and their length. |
| `MaxOccurrences` | For time slots: the most times a buyer can book a time to repeat, every week or every few weeks. 0, the default, means one time at a time. See [Times that repeat](#times-that-repeat). |
| `DaysAhead` | How far ahead stays and time slots can be booked. |
| `DepositPercent`, `BalanceDueDaysBefore` | The share paid now, and how many days before the date the rest is due. |
| `CancellationTiers` | `BookingCancellationTier` (`DaysBefore`, `FeePercent`): what canceling costs, by how long before the date. |
| `RequestToBook` | Whether the store confirms each booking before it's paid. |
| `AskForTravelers` | Whether checkout asks each person's details from the `Traveler` content type. |
| `Waitlist`, `WaitlistOfferHours` | For departures: whether a full date keeps a waitlist, and how many hours places offered from it are kept (24 by default, at most 720). See [Waitlist](#waitlist). |

`CartOptions.ChooseOnProductPageParts` holds `BookingPart`, so a product card links to the product's page, where the date is chosen. The part's display for the `ProductAction` display type is the `BookingPicker` shape on the product's own page. Its fields post with the *Add to cart* form through the `form` attribute, as `details[booking.date]`, `details[booking.end]` and `details[booking.occupancy]`, and for a time that repeats `details[booking.repeat.every]`, `details[booking.repeat.times]` and `details[booking.repeat.until]`. `?date=` and `?end=` on the page choose them.

## Dates and capacity

`BookingSlot` (collection `Bookings`, store `IBookingSlotStore`, checked for concurrency) is one date of a product: `SlotKey` (`yyyy-MM-dd`, or `yyyy-MM-ddTHH:mm` for a time slot, in the site's time zone), `StartsUtc`, `Capacity`, `Held`, `Sold`, an optional `Price` in the product's currency, and `Closed`.

A departure is booked only on the dates the store added. A night or a time slot is made the first time it's held, at the part's capacity, so every date the rules offer can be booked. `BookingSchedule` holds the rules as pure functions:

- `GetSlotKeys` gives the dates a booking takes: the departure, every night of the stay, or the time.
- `Check` says why dates can't be booked: past, beyond `DaysAhead`, outside the stay length, or not an opening time.
- `GetTimes` lists a day's time slots.
- `GetUnitPrice` adds each date's price, for each person when the price is per person, and the occupancy's adjustment.
- `GetSeatsPerUnit` counts a departure's seats per person and other kinds' per unit.
- `GetCancellationFeePercent` and `GetRefund` work out a cancellation.

`BookingCapacityService` holds a booking's dates all or none (`HoldAsync`). It works under a distributed lock per product and writes before letting go, so the next checkout sees the hold. It turns a hold into seats taken when the order is paid (`CommitAsync`) and gives them back (`ReleaseAsync`). `GetRemainingAsync` counts what the cart's own unpaid orders hold as available to it, the way stock does.

## The cart line

`BookingCartLineHandler` is an `ICartLineHandler` (order 10, before add-ons):

- **Prepare:** keeps the date (and check-out and occupancy) after `BookingSchedule.Check`, or refuses the line.
- **Evaluate:** prices one unit from each date's own price, the weekend price or the product's price, converted from the product's currency with `CartLineEvaluateContext.ConvertAsync`, then changed by the [booking price providers](#booking-prices). It sets `PeoplePerUnit`, so add-ons priced per person charge each one. It limits `MaxQuantity` to what's left on the fullest date, and describes the line ("Date: Wednesday, 9 December 2026", "Double room (2 people)").

## Times that repeat

A time slot whose product allows it (`MaxOccurrences` of 2 or more) can be booked to repeat, such as a field every Tuesday at 18:00 for a season. Bookings reuses the Calendars recurrence rule (`RecurrenceRule` and `RecurrenceExpander` in Calendars.Abstractions) rather than its own:

- **The rule:** `BookingSchedule.GetRepeatRule` makes an RFC 5545 weekly rule from every how many weeks (1 to `MaxRepeatWeeks`, 52) and a number of times or a last date, such as `FREQ=WEEKLY;INTERVAL=2;COUNT=10`. `TryParseRepeat` takes only such a rule: weekly on the first time's day, finite, without `BYDAY`, `BYMONTH`, `BYMONTHDAY` or `BYSETPOS`, and with no UTC `UNTIL`.
- **The times:** `GetSeries` expands the rule in wall-clock time, so each time is a `yyyy-MM-ddTHH:mm` key in the site's time zone and keeps its time of day across a daylight-saving change; `GetStartUtc` converts each one, moving a time the spring change skips forward by the gap. It refuses a rule that makes one time (`once`) or more than `MaxOccurrences` (`many`).
- **Adding it:** `BookingCartLineHandler.PrepareAsync` turns the posted `booking.repeat.every`, `booking.repeat.times` and `booking.repeat.until` (or a posted `booking.repeat` rule) into the `booking.repeat` detail, after `CheckSeries` runs `Check` on every time: one beyond `DaysAhead`, for one, refuses the line and names the date.
- **Pricing it:** `EvaluateAsync` prices one unit as every time's price added up, with an occupancy's adjustment once a time, and limits `MaxQuantity` to what's left on the fullest time. `BookingCapacityService.GetRemainingByKeyAsync` gives what's left on each time, through the slot filters, so a time that's full or that the reserved resource is taken at is named in the line's problem. The line reads "Repeats: Every week, 10 times, until Tue 6 Apr 2027".
- **Booking it:** `BookingService.BookAsync` makes a `Booking` for each time, with the same `SeriesId`, `SeriesRule`, `SeriesIndex` (from 1) and `SeriesCount`, and holds them one by one, all or none. A time that's taken by then, here or on the resource calendar, gives back what the series held and refuses the order, naming the time. The line's total is split across the times by each one's own price or the product's, so each booking's `Total` is its share. Each time is a calendar event of its own, and reserves the resource of its own.
- **Canceling it:** `CancelAsync` cancels one time; `CancelRestOfSeriesAsync` cancels a time and every later one still booked (`ListRestOfSeriesAsync`), with one refund, one order note and one email (`BookingEmailSender.SendCanceledAsync` with the bookings). `QuoteCancellationAsync` takes a list of bookings and adds up each one's refund under its own date's fee. While other bookings of the order are still booked, the balance isn't canceled: only the canceled bookings' share of it is waived on its transaction.

The admin booking page lists the series, with **Cancel this time** and **Cancel the rest of the series**. The `getBooking` AI tool reports `seriesIndex`, `seriesCount`, `repeats` and `restOfSeriesCancellation`, and `cancelBooking` takes `restOfSeries`.

## Orders and bookings

`BookingOrderEventHandler`, through `BookingService`, does the following:

- **Created:** makes a `Booking` of each booking line and holds its dates. The order is refused when they're gone, or when a product that's booked by request is checked out without a quote.
- **Paid:** confirms the bookings, takes their seats and emails the buyer (`BookingEmailSender`). A booking whose hold expired is held again; when its dates are full by then, it's still confirmed, since the buyer paid, and its seats are counted as sold over capacity (`BookingCapacityService.SellOverCapacityAsync`). It's reported with `OrderPaidContext.ReportOversold`, so Orders notes the order and tells staff.
- **Canceled:** gives the dates back.
- **LinesChanged:** books the changed lines again.

`Booking` keeps the order and line, the dates (`SlotKeys`, `StartsUtc`, `EndsUtc`), `Units`, `People`, `Seats`, the occupancy, the buyer, the price, the travelers' details and the cancellation policy as it was. `BookingStatus` is one of:

- **Held:** an unpaid order, released after `BookingService.HoldTime` (60 minutes).
- **Requested:** held until the quote is declined or expires.
- **Confirmed**, **Completed** or **NoShow**.
- **Canceled** or **Expired**.

**Before the buyer pays**, `BookingHoldPaymentGate` (an `ICheckoutPaymentGate`) calls `BookingService.RenewHoldsAsync(order)`: held bookings last another `HoldTime`, and expired ones are held again. When their dates are full by then, the payment is refused, before any provider is charged, with *The time we held City tour for ran out, and those dates are full now. You weren't charged.*

`BookingsBackgroundTask` runs every five minutes. It releases expired holds and charges balances that are due.

The handler resolves `BookingService` when an order changes rather than when it's built, since the booking service writes notes through `IOrderService`, which is built with the handlers.

## Deposits and the balance

`BookingDepositService.GetOfferAsync` works out a checkout's deposit. The balance is each booking line's total less its deposit. It's due at 09:00 local `BalanceDueDaysBefore` days before the earliest booking that takes a deposit, and a booking whose due date has come is paid in full.

`BookingDepositCheckoutFlowDisplayDriver` shows **Pay a deposit** on the Payment step. Applying it chooses the `booking-balance` tender and sets `CheckoutSession.SavePaymentMethod`, so the card is kept. `ICheckoutTenderProvider.PaysWithSavedPaymentMethod` lets this tender alone pay toward a checkout that keeps the card.

`BookingBalanceTenderProvider.DebitAsync` puts the balance on an outstanding ledger transaction, with the transactions' reminders and pay link, due on that date. It keeps a `BookingBalance` record of the transaction and the deposit's checkout session. `CreditAsync` takes refunds off what's owed.

The balance's transaction carries its charge from the start (`DeferredBalanceDebit.AutoCharge`, from `BookingBalanceCharger.NewAutoCharge`): the card the deposit's checkout kept (`SourceSessionId`), on the due date, retried a day later twice (`RetryDays` `[1, 1]`, three charges in all). The Transactions feature's saved card charge service charges it without the buyer present, as it does invoices and installment plan payments; see [Charging on a schedule](transactions.md#charging-on-a-schedule-with-retries). `BookingBalanceChargeHandler` keeps the `BookingBalance` in step with its events: a decline records the attempt, the failure and the next attempt and reports a failure that isn't final; a charge no longer retried marks the balance `Failed` and reports a final one. While the payment is being processed the balance stays `Scheduled`, and a payment the bank returns makes a paid balance `Failed` and owed again. `BookingBalancePaymentHandler` marks it `Paid` once its invoice is paid. The bookings background task hands a due balance whose invoice carries no charge (one made before) to the service, and settles one paid or canceled meanwhile. Staff's **Charge the card now** on the booking charges it now through the same service (`BookingBalanceCharger.ChargeAsync`). It returns a `BookingBalanceChargeResult`, whose status tells a payment that was taken from one that is being processed, one that was refused, and a balance that isn't owed any more. When the balance was paid, waived or canceled before that charge or while it waited for its turn, nothing is charged, the balance is settled at once, and staff read that instead of that the card was charged.

## Ask an assistant

<YouTube video="ai-agents-orders-payments-and-fulfillment" title="Video of asking the Bookings Agent about bookings" start={245} end={271} />

The **Bookings agent** lists the coming bookings with the balance still owed, and the dates of a tour with their capacity and price. Tick it on the profile; the role needs **Access AI agent - Bookings Agent**.

## Cancellation

`BookingService.QuoteCancellationAsync` works out a cancellation:

- **Fee:** the policy's percent for the days left before the date.
- **Paid:** the booking's share, by its price, of what was paid for the order, never more than can still be refunded. The share is of what was paid before any refund, so canceling a series' times one by one gives each the same share. The balance tender's amount isn't counted, since it was never paid.
- **Refund:** what was paid less the fee.

While a payment of the balance is being processed (`IsBalanceBeingPaidAsync`), `CancelAsync` refuses and changes nothing, and the booking's page says so in place of **Cancel**: the money can't be stopped, and would pay a balance that was let go of. It holds the lock a charge is made under (`TransactionsConstants.ChargeLockPrefix`) from that check until the balance is waived, so no charge of the balance starts while the refund is made. When a charge holds that lock already, it refuses at once and says to try again in a moment. Otherwise it does the cancellation:

1. Refunds through `IOrderRefunder` (Orders.Core, provided by the Orders feature), or staff's own amount. When nothing goes back, the booking stays booked and the errors say why. When only part of it goes back, the booking is canceled with that part, and the errors say why the refund stopped.
2. Waives what's still owed on the balance: all of it when nothing else on the order is still booked, otherwise the canceled bookings' share of it.
3. Gives the dates back, notes the order and emails the buyer.

## Requests to book

`BookingCartActionProvider` adds **Request to book** to a cart holding a booking that `RequestToBook` marks. `BookingsController` (`bookings/request`) calls `IOrderRequestService` (Orders.Core). It makes the same quote as a quote request, taken whether or not the store takes quote requests. The booking is held as *Requested*. The store confirms it by sending the quote from the draft order, which re-prices the lines with their details, and the buyer pays from its link. A request counts as a checkout against the `checkout-start-network` attempt policy; over the limit, the form comes back with the buyer's message and when to try again.

## Travelers

`BookingTravelersCheckoutFlowDisplayDriver` adds editors to the Contact step: one `Traveler` content item for each person of each booking whose part asks for travelers, when the type has fields. Only the items' field zones show. Their content is kept on `Booking.Travelers` once the step is valid, and shown on the booking's admin page.

## Attendees

`Booking.Attendees` links each person of a booking (`BookingAttendee.Person`, from 0) to the party they are, as a `PartyRef` from Parties: a user, a contact, a customer or any other kind a module registers. The booking keeps the reference, never a copy of the person, so a youth club's camp bookings stay on the child's own record. `BookingAttendeeIndex` has a row for each party a booking attends, and `IBookingStore.ListByAttendeeAsync(party, take)` returns the bookings a party attends, the latest first.

- On the travelers step, a signed-in buyer says who each traveler is among the parties they speak for (`UserParties.GetAsync` over every `IUserPartySource`, such as a parent's children). Only one of those can be chosen.
- On the booking's admin page, **Attendees** has a `PartyPicker` (Resources) for each person.
- A booking made from a waitlist offer takes the attendees the person named when they joined.

## Waitlist

When `Waitlist` is on, a departure date with no places left shows **Join the waitlist** under the date picker. `BookingWaitlistController` (`bookings/waitlist`) calls `BookingWaitlistService.JoinAsync` (Bookings.Core), which keeps a `BookingWaitlistEntry` (name, email or account, how many places, and optionally who they are for) only while the date is full, once per person and date. Entries are stored through `IBookingWaitlistStore` and indexed by `BookingWaitlistEntryIndex`. A guest can give any address, so joining counts against the `booking-waitlist-join-network` attempt policy (60 an hour per network, or per account for a signed-in customer, apart from the checkouts the network starts), and with Orchard Core's Rate Limits feature on it is in the `booking-waitlist` request group: 10 per 10 minutes per network. A private or loopback address can be that of a proxy whose forwarded address no one applied, and so every guest's: guests there count together against `booking-waitlist-join-proxy`, 300 an hour, and the request group takes 50 per 10 minutes ([behind a proxy](commerce-rate-limits.md#behind-a-proxy-a-load-balancer-or-a-cdn)). Over the attempt policy, the form's script shows when to try again under the form, from the `errorMessage` of the problem+json answer; without scripts the shopper gets a page (the `BookingWaitlistRefused` shape) with the same message and a link back.

- **Offers.** When places free up (a canceled or released booking, a hold that expired unpaid, a date given more capacity or reopened), `OfferAsync` offers them to the people waiting in the order they joined. A party that doesn't fit yet keeps its place in line, so nobody jumps it. Offered places are counted in `BookingSlot.Offered` and taken off `Remaining`: nobody else can book them.
- **The offer link.** `IBookingWaitlistHandler.OfferedAsync` sends the email with a signed link (`SignedTokenService`, purpose `CrestApps.Bookings.WaitlistOffer`) to `bookings/waitlist/offer`, which opens the product's page on the offered date. The picker posts the token as `details[booking.offer]`; the cart line keeps the entry's id, and `BookingCapacityService.HoldAsync` turns the offered places into the booking's hold and marks the entry *Booked*. Places the booking doesn't use pass to the next person.
- **Expiry.** An offer lasts `WaitlistOfferHours`, never past the date's start. The background task ends offers that ran out and passes their places on, and closes entries whose date has passed. A hold rolled back from an offer reopens it.
- **Admin.** **Commerce** → **Booking waitlist** lists entries by status, product and date, and **Remove** takes someone off the list. Each departure's **Dates** page shows who is waiting and offered on each date.
- **Hooks.** `IBookingWaitlistHandler` (`JoinedAsync`, `OfferedAsync`, `OfferExpiredAsync`) follows the waitlist.

Waitlist entries are exported and erased with a person's other booking data.

## Search and the calendar

`bookings` (`BookingSearch`) finds what has room for a number of people between two dates:

- Departures on those days.
- Stays of those nights, as rooms enough for the people.
- Times on the first day.

Each result links to the product with its date. **Commerce** → **Bookings** → **Calendar** shows each day's dates with what's taken.

## Booking hooks

Another module integrates with Bookings through `CrestApps.OrchardCore.Bookings.Abstractions`: a handler, a slot filter, a payment or reservation handler, a price provider, and reading bookings and dates through `IBookingStore`, `IBookingSlotStore` and `IBookingBalanceStore`. Reference `CrestApps.OrchardCore.Bookings.Core` only for an implementation, such as `BookingSchedule` to read slot keys or `BookingCapacityService` for places left. Declare `BookingsConstants.Feature` as a dependency of your feature (or gate the integration with `[RequireFeatures(BookingsConstants.Feature)]`); a module project may still reference the Bookings module so its package comes along, but its code never uses a type from the module assembly. The types keep their namespaces (`CrestApps.OrchardCore.Bookings`, `.Models`, `.Services` and `.Indexes`). The data layer stores a document's type with its assembly, so on upgrade a Bookings migration step points the bookings, dates and balances saved before the move at `CrestApps.OrchardCore.Bookings.Abstractions` (`DocumentTypeAssemblyMove` in `YesSql.Core`).

`IBookingHandler` lets other features follow bookings. `BookingStore` runs every handler when a `Booking` is about to be saved (`SavingAsync(BookingSavingContext)`) or deleted (`DeletingAsync(Booking)`). A handler runs inside the save, so what it writes is committed with the booking; for work that must only happen after the commit, add a `ShellScope` deferred task, as the workflow handler does.

`BookingSavingContext` holds the `Booking`, `IsNew`, and what it was when it was last saved: `PreviousStatus`, `PreviousStartsUtc` and `PreviousEndsUtc`, with `StatusChanged` and `Rescheduled` worked out from them. The store keeps that snapshot on the booking itself (`BookingChangeMarker` in its properties) after each save. A booking saved before the hooks existed has no snapshot, so its previous values are `null` on its first save.

The store resolves the handlers on first use, so a handler may depend on services that depend on the store.

```csharp
internal sealed class BookingAuditHandler : IBookingHandler
{
    public Task SavingAsync(BookingSavingContext context, CancellationToken cancellationToken = default)
    {
        if (context.StatusChanged && context.Booking.Status == BookingStatus.Canceled)
        {
            // React to a cancellation, inside the same session.
        }

        return Task.CompletedTask;
    }

    public Task DeletingAsync(Booking booking, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}

// In a startup:
services.AddScoped<IBookingHandler, BookingAuditHandler>();
```

`IBookingPaymentHandler` hears about money moving for bookings. Each method gets a `BookingPaymentContext` with the order's `Bookings` the money is for, `OrderId`, `OrderNumber`, `PaymentKind` (`FullPayment`, `Deposit` or `Balance`; `null` for a refund), `Amount` and `Currency` (for the whole order, not for each booking), `Reason`, `IsFinal` and `Reference`.

| Method | Called by | When |
| --- | --- | --- |
| `PaymentReceivedAsync` | `BookingService.ConfirmPaidAsync` | An order with bookings is paid: `FullPayment`, or `Deposit` when a balance is owed later. `Amount` is what was paid now; `Reference` is the order's checkout session. |
| `PaymentReceivedAsync` | `BookingBalancePaymentHandler` (an `ITransactionPaymentHandler`) | A payment is applied to a balance's ledger invoice, however it was paid: the kept card charged when it's due, the buyer's pay link, or staff recording a payment. `PaymentKind` is `Balance`; `Reference` is the ledger transaction. |
| `PaymentFailedAsync` | `BookingBalanceCharger` (from the saved card charge service's events) | Charging the balance to the kept card fails. `IsFinal` is `true` when it isn't tried again (after the last attempt, when the card's bank asks the buyer to approve it, or when no card or invoice can be found). |
| `RefundedAsync` | `BookingOrderEventHandler.RefundedAsync` | A refund is recorded on an order with confirmed bookings, whether a booking was canceled with a refund or staff refunded the order. `Reference` is the refund's id. |

Each is reported once. An order reported paid again confirms no booking twice, so it reports nothing new; the ledger applies a payment and an order records a refund only once; and a balance that already failed for good, was paid or was let go of reports no further failure. Each try of a declined charge reports its own failure. Only bookings that were confirmed are included in a balance payment, a failed charge or a refund. The handlers run inside the unit of work that records the money; a handler that throws is logged and doesn't undo it.

`IBookingSlotFilter` closes some of a product's dates or times for a reason Bookings doesn't track itself. `GetClosedSlotKeysAsync(contentItemId, part, slotKeys, timeZone)` returns which of the slot keys (`yyyy-MM-dd` or `yyyy-MM-ddTHH:mm`, in the given time zone) are closed. `BookingCapacityService` asks every filter in `GetRemainingAsync`, so a closed date shows as full, and again in `HoldAsync`, so it can't be held. A date or time the cart's own unpaid order already holds stays its own in `GetRemainingAsync`, even when a filter now closes it.

`IBookingReservationHandler` reserves what a booking takes outside Bookings, such as a resource calendar. `HoldAsync` calls every handler's `ReserveAsync(booking, part)` last, still under the product's capacity lock (`BOOKING_SLOTS_{contentItemId}`) and after its own capacity check; a handler returns why it refuses, or `null`. When one refuses, the hold fails, nothing is held, and what the handlers before it reserved is let go with `CancelAsync(booking)`. `BookingCapacityService.CancelHoldAsync(booking)` gives back the dates and reservations of a booking that was never saved, as `BookingService.BookAsync` does when another line of the order can't be booked. A saved booking lets go of what it reserved through its `IBookingHandler`s when it is canceled, expires or is deleted.

## Booking prices

`IBookingPriceProvider` changes or replaces the price of a date, night or time for the buyer, such as a peak-hour or weekend rate, or a lower price for members. `BookingPricing` prices each date of a booking: its own price (`BookingSlot.Price`), a weekend night's price (`WeekendPrice`), or else the product's, then runs every provider's `PriceAsync(BookingPriceContext)` in `Order`, lowest first; providers of the same order run in the order they were registered, and each sees the price the ones before it left. It runs:

- **In the cart:** `BookingCartLineHandler.EvaluateAsync` prices each night of a stay and each time of a series on its own, in the line's currency, so the cart and checkout total are the providers' prices.
- **On the product page:** the picker prices each departure date and each free time on its own, in the product's currency, and shows a price beside it, in the shopper's currency, when it isn't the product's price ("18:00 ($45.00)").
- **When a series is booked:** `BookingService.BookAsync` splits the line's total across its times by the same prices, so each booking's `Total` is what its time cost.

`BookingPriceContext` carries `ContentItem`, `Part`, `SlotKey`, `LocalStart` (the start as the site's clock reads it), `Slot` (the stored date, or `null` for a night or time no one has held yet), `Index` and `Count` (where the date is among the nights of a stay or the times of a series), `Occupancy` and `People` (no occupancy on the product page before one is chosen, unless the product has only one), `User` (the buyer, from the request), `Currency`, `DefaultPrice` and the settable `Price`. `ConvertAsync(amount)` converts an amount in the product's own currency into `Currency`. A price is for each person when the product is priced per person, else for each unit; an option's `PriceAdjustment` is added once a booking afterwards, and a price below zero is taken as free.

```csharp
internal sealed class MemberPriceProvider : IBookingPriceProvider
{
    // After a peak-hour provider of order 0, so members get their rate off the peak price.
    public int Order
        => 100;

    public async Task PriceAsync(BookingPriceContext context, CancellationToken cancellationToken = default)
    {
        if (context.User?.IsInRole("Member") == true)
        {
            // A member rate kept in the store's currency replaces the price; or change it, such as 20% off.
            context.Price = Math.Min(context.Price, await context.ConvertAsync(40m, cancellationToken));
        }
    }
}

// In a startup:
services.AddScoped<IBookingPriceProvider, MemberPriceProvider>();
```

The product's price a provider starts from in the cart is the one the Products price resolver gave the line, buyer prices (`IBuyerPriceProvider`) and volume prices included. On the product page it is the product's price or sale price.

## Workflow events

<YouTube video="bookings-workflows" title="Video of the booking events in the workflow editor and a workflow for paid bookings" />

With `OrchardCore.Workflows` enabled, Bookings adds these events in the **Commerce** category. `BookingWorkflowHandler` (an `IBookingHandler`) picks them when a booking is saved and triggers them in a deferred task once the session commits, correlated by the booking id. A save can raise more than one, such as **Booking created** and **Booking confirmed** for a booking paid at once. The payment events come from `BookingPaymentWorkflowHandler` (an `IBookingPaymentHandler`), one for each booking the money is for, also in a deferred task once the session commits.

| Event | Raised when |
| --- | --- |
| Booking Created (`BookingCreatedEvent`) | A booking is made (held, requested or confirmed). |
| Booking Confirmed (`BookingConfirmedEvent`) | A booking becomes `Confirmed`, such as when its order is paid. |
| Booking Rescheduled (`BookingRescheduledEvent`) | A booking moves to other dates. |
| Booking Canceled (`BookingCanceledEvent`) | A booking becomes `Canceled`. |
| Booking Completed (`BookingCompletedEvent`) | A booking is marked complete. |
| Booking No-Show (`BookingNoShowEvent`) | A booking is marked as a no-show. |
| Booking Expired (`BookingExpiredEvent`) | A hold or request runs out. |
| Booking Payment Received (`BookingPaymentReceivedEvent`) | An order with bookings is paid in full or by deposit, or a payment is applied to a booking balance. |
| Booking Payment Failed (`BookingPaymentFailedEvent`) | Charging a booking balance to the card kept from the deposit fails. |
| Booking Refunded (`BookingRefundedEvent`) | A refund is recorded on an order with confirmed bookings. |

The input of every event:

| Key | Value |
| --- | --- |
| `Booking` | The `Booking` record. |
| `BookingId` | Its id. |
| `OrderId`, `OrderNumber` | The order it belongs to. |
| `ContentItemId`, `Title` | The product. |
| `StartsUtc`, `EndsUtc` | When it starts and ends. |
| `Status`, `PreviousStatus` | Its status now and at its last save. |
| `CustomerName`, `CustomerEmail` | The buyer. |

The payment events add:

| Key | Value |
| --- | --- |
| `Amount`, `Currency` | What was paid, charged or refunded, for the whole order. An order with two bookings raises the event twice, each with the same amount. |
| `PaymentKind` | `FullPayment`, `Deposit` or `Balance`; empty for **Booking refunded**. |
| `Reason` | Why the charge failed, or the refund's reason. |
| `IsFinal` | For **Booking payment failed**, `true` when the charge isn't tried again and the buyer pays from the invoice's pay link. |
| `PaymentReference` | The order's checkout session, the balance's ledger transaction, or the refund's id. |

## Bookings on the calendar

The video shows these screens:

<YouTube video="bookings-on-the-calendar" title="Video of bookings on the calendar" />

Whenever Bookings and Calendars (`CrestApps.OrchardCore.Calendars`) are both on, Bookings puts bookings on the shared [calendar](./calendars.md) and lets a calendar close booking dates. There is no separate feature to enable: `CalendarStartup` belongs to the Bookings feature and carries `[RequireFeatures(CalendarsConstants.Features.Calendars)]`, so it runs only while Calendars is on.

**One calendar for every booking.** Bookings registers the `Bookings` calendar type, managed by code (`ManagedByCode()`, so it isn't in **Add calendar**), with one event type, `Booking`. `BookingCalendarHandler` is an `IBookingHandler`: on every booking save it creates, moves or cancels the booking's calendar event on the **Bookings** calendar, which it creates the first time (`Source = Bookings`, `SourceId = Bookings`, found again with `ICalendarService.FindBySourceAsync`). The event:

- has `Source = Bookings`, `SourceId` = the booking id and `Editable = false`, so it can only be changed by Bookings;
- is titled with the product and the buyer's name, starts and ends with the booking, is busy, and names the buyer as an attendee;
- is `Tentative` while the booking is held or requested, `Confirmed` once booked, and `Cancelled` when the booking is canceled or expires;
- is deleted with the booking.

The handler writes with `SkipConflictCheck` (Bookings checks capacity itself) and `SendInvitations = false`, inside the booking's session. The calendar is private by default, so only calendar administrators and the people it is shared with see it.

**Sync to calendar.** `BookingCalendarController.Sync` (`bookings-calendar/sync` in the admin, **Manage bookings**) adds or updates the event of every booking from today on, held ones included, for bookings made before Calendars was on. It answers `404` while Calendars is off. It changes only what differs, so running it again is harmless. **Commerce** → **Bookings** → **Calendar** shows a **Sync to calendar** button, and **Open in calendar** (the calendar view on the Bookings calendar, same month) once the calendar exists.

**Block with calendar.** With Calendars on, Bookings adds a **Block with calendar** setting to the Booking part (`BookingPart.BlockingCalendarId`, edited by `BookingPartCalendarDisplayDriver`), listing every calendar except the Bookings calendar itself. `BookingCalendarSlotFilter` is its `IBookingSlotFilter`: it reads busy time on that calendar through `ICalendarAvailabilityService.GetBusyAsync`, tentative events included and busy-time sources left out. A time slot is closed when anything busy overlaps it; a departure date or a night is closed when anything busy falls on that day. Use it to keep a room, a guide or a vehicle from being sold twice across products, or to close dates that a team calendar marks as out of office.

**Reserve resource.** A time slot product can name a resource calendar to reserve (`BookingPart.ResourceCalendarId`, **Reserve resource** in the same editor, which lists only resource calendars), such as a field's or a court's. A booking copies it to `Booking.ResourceCalendarId` when it is made, and its event on the Bookings calendar invites that resource (`CalendarAttendee.ResourceCalendarId`, role `Resource`). `BookingCalendarHandler` is also an `IBookingReservationHandler`: when the time is held, it takes the resource calendar's lock (`CalendarLockKeys.Calendar`, `CALENDAR_{id}`, the one the calendar event manager takes for the calendar's own events), creates or revives the event through `ICalendarEventManager` with `CalendarLocksHeld` (so the calendar's overlap check runs without taking the lock again), and flushes it before it lets the lock go. When the resource limits overlapping events and is already taken, by another product's booking or by an event added in the calendar, the calendar refuses the event and the booking is refused: the buyer sees that the time is no longer available. An event added in the calendar at a booked time is refused the same way. The event is cancelled with the booking, which frees the resource. `BookingCalendarSlotFilter` also shows a time slot as full when as many busy events overlap it on the resource as the resource's `Capacity` (**Events that may overlap**), so buyers don't pick it. A resource that lets events overlap refuses nothing. Bookings made before the setting, or put on the calendar by **Sync to calendar**, invite the resource without the check.

## Recipes

The `BookingDates` recipe step adds dates to booking products: each with `ContentItemId`, `Date` (or `DaysFromToday`), an optional `Time`, `Capacity` and `Price`. A date the product has already is left as it is.

The **Booking dates** deployment step (`BookingDatesDeploymentStep`, *Commerce*) writes the upcoming open dates in that shape, so they import into another site with the same products. Past and closed dates, and the places held or sold on a date, stay on the site.

```json
{
  "name": "BookingDates",
  "Dates": [
    { "ContentItemId": "4tour00000000000000000001", "Date": "2026-11-02", "Capacity": 12, "Price": 89.5 },
    { "ContentItemId": "4class0000000000000000001", "Date": "2026-11-03", "Time": "09:30", "Capacity": 6 }
  ]
}
```

## Report Builder data source

With **Data Pipelines Core** (`OrchardCore.DataPipelines.Core`) on, which the Report Builder needs, Bookings adds the **Bookings** data source (`Bookings`) to the Report Builder and to Orchard Core data pipelines. Its data sets need **Manage bookings** (`ManageBookings`), the permission of **Commerce** → **Bookings**. The travelers' details, the reason a booking was canceled, the cancellation policy, the card a balance is charged to and the payment provider's error messages are never exposed.

The **Bookings** data set (`Bookings`) has one row per booking, newest first by when it was booked, which is its default date. Date ranges on that date, joins on the booking, order, product and cart IDs, and status filters are applied in the database, and simple groups and totals of those fields and of the start date are counted there too. Money is in the booking's currency, which the `Currency` field names.

| Field | Display name | Notes |
| --- | --- | --- |
| `ItemId` | Booking ID | Identifies the booking. |
| `Status` | Status | `Held`, `Requested`, `Confirmed`, `Completed`, `NoShow`, `Canceled` or `Expired`. |
| `Kind` | Kind | `Departure`, `Nightly` or `TimeSlot`. |
| `ProductId` | Product ID | References the product (`Products` > `Products` > `ContentItemId`). |
| `Title` | Product | |
| `OccupancyLabel` | Occupancy | Such as a double room. |
| `Units` | Units | Such as rooms. |
| `People` | People | |
| `Seats` | Seats | How much of each date it takes: seats for a departure, units otherwise. |
| `DateCount` | Dates taken | One for a departure or a time slot, one per night of a stay. |
| `TravelerCount` | Travelers named | How many travelers' details the buyer gave. |
| `OrderId` | Order ID | References `Orders` > `Orders`. |
| `OrderNumber` | Order number | |
| `LineId` | Order line ID | References `Orders` > `OrderLines` > `LineId`. |
| `CartId` | Cart ID | References `Carts` > `Carts`. |
| `UserId` | User ID | References the user (`Users`). |
| `Currency` | Currency | |
| `Total` | Price | |
| `CancellationFee` | Cancellation fee | What the cancellation policy kept; empty unless it was canceled. |
| `Refunded` | Refunded | What was refunded when it was canceled. |
| `CreatedUtc` | Booked | The default date. |
| `StartsUtc` | Starts | |
| `EndsUtc` | Ends | A stay's check-out. |
| `HoldExpiresUtc` | Hold ends | |
| `ConfirmedUtc`, `CompletedUtc`, `CanceledUtc` | Confirmed, Completed, Canceled | |
| `ModifiedUtc` | Last changed | |

The **Booking dates** data set (`BookingSlots`) has one row per date of a booking product (a departure, a night or a time slot), newest first by when it starts, which is its default date. Date ranges on that date and joins on the date and product IDs are applied in the database, and simple groups and totals of the product, date, start, places left and closed fields are counted there too. A date's own price is in the product's currency, which the date doesn't record, so only whether it has one is exposed.

| Field | Display name | Notes |
| --- | --- | --- |
| `ItemId` | Date ID | Identifies the date. |
| `ProductId` | Product ID | References the product (`Products` > `Products` > `ContentItemId`). |
| `SlotKey` | Date or time | The date (`yyyy-MM-dd`) or the time (`yyyy-MM-ddTHH:mm`) in the site's time zone. |
| `StartsUtc` | Starts | The default date. |
| `Capacity` | Capacity | |
| `Held` | Held | How much unpaid orders hold. |
| `Sold` | Sold | How much paid bookings take. |
| `Remaining` | Left | |
| `Closed` | Closed | |
| `HasOwnPrice` | Has its own price | |
| `ModifiedUtc` | Last changed | |

The **Booking balances** data set (`BookingBalances`) has one row per balance left to pay on an order whose bookings were paid by deposit, newest first by when it is due, which is its default date. Date ranges on that date, joins on the balance and order IDs, and status filters are applied in the database, and simple groups and totals of those fields are counted there too. Money is in the balance's currency, which the `Currency` field names.

| Field | Display name | Notes |
| --- | --- | --- |
| `ItemId` | Balance ID | Identifies the balance. |
| `Status` | Status | `Scheduled`, `Paid`, `Failed` or `Canceled`. |
| `Currency` | Currency | |
| `Amount` | Amount | |
| `Attempts` | Charge attempts | |
| `OrderId` | Order ID | References `Orders` > `Orders`. |
| `OrderNumber` | Order number | |
| `TransactionId` | Transaction ID | The ledger transaction the balance is owed on; references `Transactions` > `Transactions`. |
| `DepositSessionId` | Deposit checkout ID | The checkout that paid the deposit; references `Checkout` > `CheckoutSessions`. |
| `UserId` | User ID | References the user (`Users`). |
| `DueUtc` | Due | The default date. |
| `LastAttemptUtc` | Last charge attempt | |
| `NextAttemptUtc` | Next charge attempt | |
| `CreatedUtc` | Created | |
