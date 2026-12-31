---
sidebar_label: Bookings
title: Bookings
description: "Sell tours, classes, rooms and appointments by date or time, with capacity, deposits, cancellation policies and a calendar."
technical_manual:
  - modules/bookings
  - modules/calendars
---

Sell what's booked for a date: a tour or a class with seats, a room or a rental by the night, or an appointment at a time. Each date has its own capacity, and a date that's full can't be bought.

| | |
| --- | --- |
| **Menu** | **Commerce** → **Bookings** |
| **Permission** | Manage bookings |
| **Feature** | Bookings (it needs Orders, Customers and Transactions) |

<AskYourAdmin />

This video shows the three kinds of booking, the rules of a product, what buyers see, and the bookings list and calendar:

<YouTube video="bookings" title="Narrated video overview of Bookings" />

To try it, run the **Bookings sample** recipe under **Configuration** → **Recipes**. It adds three products:

- An Alpine Lakes Tour with four departures and a deposit.
- A massage booked by the hour.
- A lakeside room booked by the night.

## Make a product a booking

<YouTube video="bookings" title="Video of making a product a booking" start={100} end={147} />

Add the **Booking** part to a product's content type, then on the product, under **Booking**, choose **What's booked**:

- **A date with seats**, such as a tour, an event or a class. Choose **Manage dates** to add its departures, each with its seats and, if you like, its own price, such as a higher one in high season. Each date shows how many are paid and held, and **Closed** takes a date off sale.
- **Nights**, such as a room or a rental. The buyer picks a check-in and a check-out, from the fewest to the most nights you allow. Friday and Saturday nights can have their own price.
- **A time**, such as an appointment. Tick the days you're open, when the first slot starts and the last one ends, and how long a slot is.

<YouTube video="bookings" title="Video of managing a tour's dates" start={147} end={179} />

<YouTube video="bookings" title="Video of nights and times" start={179} end={213} />

**Capacity** is how much each date holds: seats on a departure, rooms a night, or bookings in a time slot. **Days ahead** is how far ahead nights and times can be booked.

Tick **The price is per person** for a price such as a tour's, charged for everyone in the booking. Leave it unticked for a price per room, whoever is in it.

Under **Options**, add what a unit can be, such as a **Double room** for 2 people and a **Single room** for 1. Each option can add to the price once or take off it, such as a single supplement of 300 or a child's price of -150. A double room on a tour takes two seats.

An add-on can be priced **per person**, such as meals for each traveler, or as a **percent of the price**, such as travel insurance. Choose it under the product's **Add-ons**.

A developer can add rules that change the price of a date, night or time for whoever books it, such as more at peak hours or on weekends, or less for members. The product page shows a date's or a time's price beside it when it isn't the product's price, and the cart and checkout charge the same price.

## Times that repeat

A time can be booked to repeat, such as a field every Tuesday at 18:00 for a season. On a product that offers **A time**, enter **Repeats up to**, such as 26. On the product's page, the buyer then chooses **Repeats** (every week, or every 2, 3 or 4 weeks) and either how many **Times** or the last date (**Or until**).

Every time is checked before the series goes in the cart: each one must be open, within **Days ahead**, and free, the resource included when the product reserves one. When a time is taken, the cart says which, so the buyer can choose another time or end the series before then. The series is one cart line priced for all of its times, and one order. Its times are in your site's time zone, so 18:00 stays 18:00 when the clocks change.

Each time is a booking of its own under **Commerce** → **Bookings**. Its page shows the whole series. **Cancel this time** cancels that one time and refunds its share. **Cancel the rest of the series** cancels that time and every later one, with one refund and one email. Times already past stay as they are. With a deposit, canceling some times lets go of only their part of what's still owed.

## Deposits

<YouTube video="bookings" title="Video of deposits, cancellation policies and requests" start={213} end={263} />

Enter a **Deposit (%)**, such as 15, and **Rest due (days before)**, such as 45. At checkout, the buyer can choose **Pay a deposit**: they pay that share now, and the rest is charged to the same card on its date. They can also pay it sooner from **Balances and invoices** in their account. A booking closer to its date than that is paid in full.

The booking's page shows the balance and when it's charged. **Charge the card now** charges it early. If the balance was paid or canceled meanwhile, the page says so and nothing is charged. If the card is declined, it's tried again the next day, three times, and the buyer can always pay from the reminder's link.

## Cancellation policy

Under **Cancellation policy**, add a rule for each step (**Canceled at least (days before)** and **Fee (%)**), such as a 10% fee when canceled at least 60 days before, and 50% at least 30 days before. Closer than the last rule, nothing is refunded. With no rules, a booking can be canceled for a full refund.

<YouTube video="bookings" title="Video of managing a booking" start={331} end={375} />

Buyers see the policy on the product's page. To cancel a booking, open it under **Commerce** → **Bookings**. **Cancel** shows how many days before the date it is, what the policy keeps, and what's refunded of what was paid. Change the refund to give back more or less, add a reason, and choose **Cancel the booking**. Here's what happens:

- The money goes back to how they paid.
- What's still owed is let go.
- The date is free again.
- The buyer gets an email.

When a card declines the refund, the page says why. If nothing was refunded, the booking stays booked. If only part of it was, the booking is canceled and the page says how much went back; refund the rest from its order.

While a payment of the balance is still being processed, the booking can't be canceled, and its page says so. Wait until the payment clears or fails.

## Confirm each booking first

Tick **Confirm each booking before it's paid** for bookings you accept one by one. The buyer's cart then offers **Request to book** instead of checkout. They send a message, their dates are held, and the request shows under **Commerce** → **Bookings** as *Requested*. To accept it, open its order and choose **Send quote**. The buyer gets a link to pay, and the booking is confirmed when they do.

## Travelers

Tick **Ask for each traveler's details at checkout** to ask for each person's details, such as their name as it is on their passport. Add the fields to the **Traveler** content type under **Content Definition** → **Content Types**. The details show on the booking's page.

## Attendees

A booking can say who each person is: a user, a contact or a customer, such as the child going to camp. A signed-in buyer chooses who each traveler is at checkout, among the people they look after. On the booking's page, **Attendees** lets you choose each person yourself. The booking stays linked to the person's record.

## Waitlist

Tick **Keep a waitlist for full dates** on a departure to let shoppers join a waitlist when a date is full. They give their name and email, how many places they need and, when signed in, who the places are for. A shopper who asks too often in an hour reads when to try again.

When places free up, the first person waiting is sent an email with a link to book them. The places are kept for them for the **Offer hours** you set (24 by default). If they don't book in time, the places go to the next person.

**Commerce** → **Booking waitlist** shows who is waiting and who was offered places. Choose **Remove** to take someone off the list. A departure's **Dates** page shows how many people wait for each date.

## Bookings

<YouTube video="bookings" title="Video of the bookings list and calendar" start={305} end={331} />

**Commerce** → **Bookings** lists bookings from today on. Filter by status, show any date, or search by buyer or product. **Calendar** shows each day's dates with what's taken.

A paid booking is **Confirmed**, and the buyer gets an email with what they booked and when the rest is due. After the date, mark it **Complete**, or **No-show** if they didn't come.

## Find a date

<YouTube video="bookings" title="Video of what buyers see, and the Find a date page" start={263} end={305} />

The **Find a date** page (*/bookings* on your site) lets shoppers enter dates and how many people. It lists what has room then: tours on those days, rooms for those nights, and times on the first day. Each links to its product with the date chosen. Add it to your menu to offer it.

## Bookings on the calendar

A video shows the Bookings calendar, **Sync to calendar** and **Block with calendar**:

<YouTube video="bookings-on-the-calendar" title="Video of bookings on the calendar" />

When the **Calendars** feature is on too, every booking also goes on a **Bookings** calendar, next to the rest of your calendars:

- A held or requested booking shows as *Tentative*, and a booked one as *Confirmed*.
- When a booking moves to other dates, its event moves too. When it's canceled or its hold runs out, the event is cancelled.
- Each event shows the product and the buyer's name. It can't be changed on the calendar: change the booking under **Commerce** → **Bookings** instead.

The Bookings calendar is created with the first booking after Calendars is turned on. It's private: calendar administrators see it, and they can share it with your staff under **Calendars** → **Manage calendars**. See [Calendars](../calendars/calendars.md) for how to share and view calendars.

On **Commerce** → **Bookings** → **Calendar**:

- **Sync to calendar** adds every booking from today on to the Bookings calendar, or updates its event there. Use it once after turning Calendars on, for bookings made before. Running it again does no harm.
- **Open in calendar** opens the Bookings calendar in the calendar view, on the same month. It appears once the Bookings calendar exists.

### Block dates with a calendar

With Calendars on, a booking product's **Booking** settings have **Block with calendar**. Choose a calendar, such as a room's, a guide's or a vehicle's, and dates and times that are busy on it can't be booked: they show as full on the product's page and in **Find a date**. Tentative events count as busy.

- A time slot is closed when anything busy on the calendar overlaps it.
- A departure date or a night is closed when anything busy falls on that day.

For example, two tours that use the same boat can both be blocked with the boat's calendar, and a team's **Out of office** days close the dates its guide is away. The Bookings calendar itself isn't offered, since every booking is busy on it.

### Reserve a resource with each time slot

A time slot product's **Booking** settings also have **Reserve resource**, which lists your resource calendars, such as a field's, a court's or a room's. Choose one, and each booking of the product reserves that resource on its calendar:

- The booking's event on the Bookings calendar invites the resource, so the time shows as taken on the resource's calendar too.
- A time the resource can't take shows as full on the product's page. When two buyers check out the last time at once, only one gets it; the other is told the time is no longer available.
- Other products that reserve the same resource, and events added to the resource's calendar, can't take a time that is booked, and a booking can't take a time those already took.
- Canceling the booking, or its hold running out, frees the resource.

The resource calendar decides how many bookings it takes at once: tick **Limit overlapping events** on it and set **Events that may overlap** (see [Overlaps](../calendars/calendars.md#overlaps)). Room and equipment calendars start with a limit of 1. A resource calendar that allows overlaps doesn't refuse anything.

## Workflows

With the **Workflows** feature on, the **Commerce** category of the workflow editor has these booking events:

<YouTube video="bookings-workflows" title="Video of the booking events in the workflow editor and a workflow for paid bookings" />

| Event | Starts when |
| --- | --- |
| **Booking created** | A booking is made, whether it's held, requested or paid. |
| **Booking confirmed** | A booking is booked, such as when its order is paid. |
| **Booking rescheduled** | A booking moves to other dates. |
| **Booking canceled** | A booking is canceled. |
| **Booking completed** | A booking is marked **Complete**. |
| **Booking no-show** | A booking is marked **No-show**. |
| **Booking expired** | A hold or a request runs out. |
| **Booking payment received** | An order with bookings is paid in full or by deposit, or a payment is made on a booking's balance. An order with two bookings starts it twice, once for each booking, and the amount it hands over is the amount of the whole order. |
| **Booking payment failed** | Charging a booking's balance to the kept card fails. The event says whether the charge is tried again. |
| **Booking refunded** | Money is refunded on an order with confirmed bookings, including a refund made from the order. |

The booking events have no settings of their own, so a workflow that starts on one cannot be limited to a single product. To act on only some products, add an **If/Else** task after the event that checks the product.

For example: text the buyer the meeting point the day a booking is confirmed, alert the guide when a booking is canceled, or email the buyer when their balance can't be charged. The values each event hands to the next steps are listed in the [Technical Manual](../../modules/bookings.md#workflow-events).
