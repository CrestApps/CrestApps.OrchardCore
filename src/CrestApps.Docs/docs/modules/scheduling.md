---
sidebar_label: Scheduling
title: Scheduling
description: "Appointment types, staff, rooms and equipment, availability, safe booking, holds, waitlists, public booking pages, workflows and an API."
user_manual:
  - user-manual/calendars/scheduling
---

The **Scheduling** module books appointments with staff, rooms and equipment. It works out open times from each resource's working hours (or its shifts on a calendar that holds **Shift** events, such as one a workforce management module provides) less its busy time on the shared [calendar](./calendars.md), books them so a resource can never be taken twice, and puts every appointment on the resource's calendar. The admin screens are described in the [User Manual](../user-manual/calendars/scheduling.md).

| | |
| --- | --- |
| **Module** | `CrestApps.OrchardCore.Scheduling` |
| **Abstractions** | `CrestApps.OrchardCore.Scheduling.Abstractions` (models, `IAppointmentService`, `ISchedulingAvailabilityService`, `IAppointmentObserver`, permissions) |
| **Core** | `CrestApps.OrchardCore.Scheduling.Core` (stores, availability, booking) |
| **Category** | Calendar |
| **YesSql collection** | `Scheduling` |

## Features

| Feature | ID | Depends on | Adds |
| --- | --- | --- | --- |
| Scheduling | `CrestApps.OrchardCore.Scheduling` | `CrestApps.OrchardCore.Calendars` | Appointment types, resources, availability, appointments, holds, the waitlist, the **Appointments** calendar type and the admin screens under **Calendars** |
| Scheduling Self-Service | `CrestApps.OrchardCore.Scheduling.SelfService` | Scheduling | Public booking pages (`book/{slug}`) and manage links (`book/manage/{id}/{token}`) |
| Scheduling API | `CrestApps.OrchardCore.Scheduling.Api` | Scheduling | The `/api/scheduling/v1` endpoints |

Workflow activities are registered when `OrchardCore.Workflows` is enabled; **Appointment starting soon** also needs Calendar Reminders (`CrestApps.OrchardCore.Calendars.Reminders`). The [AI tools](#ai-tools) are registered when `CrestApps.OrchardCore.AI` is enabled.

## Permissions

| Permission | Key | Default roles | Grants |
| --- | --- | --- | --- |
| Manage scheduling | `ManageScheduling` | Administrator | Set up appointment types and resources. |
| Manage appointments | `ManageAppointments` | Administrator, Editor | Book, change and cancel appointments for anyone; manage the waitlist. |
| View appointments | `ViewAppointments` | Administrator, Editor | See appointments. |

`ManageScheduling` implies `ManageAppointments`, which implies `ViewAppointments`.

## Model

All records live in the `Scheduling` collection.

- **`SchedulingResource`**: `Name`, `Kind` (`Staff`, `Room`, `Equipment`, `Other`), `UserId` (a staff member's user, whose own calendars also make them busy), `CalendarId` (the calendar appointments go on, and whose events make the resource busy), `TimeZoneId`, `AvailabilityMode` (`WorkingHours` or `Shifts`), `ShiftCalendarIds` (and `ShiftCalendarId`, the single calendar of resources saved earlier, still read), `WorkingHours` (`SchedulingWorkingHours`: `Day`, `Start`, `End` as `HH:mm`; several per day, so breaks are the gaps), `DateOverrides` (`SchedulingDateOverride`: `Date`, `Closed`, `Start`, `End`), `Enabled` and `BookingVersion`. Saving a resource without a calendar creates one of the `Appointments` type with `Source = Scheduling` and `SourceId` set to the resource.
- **`AppointmentType`**: `Name`, `Description`, `Slug` (the booking page address), `DurationMinutes` (30), `SlotIntervalMinutes` (30), `BufferBeforeMinutes`, `BufferAfterMinutes`, `MinimumNoticeMinutes` (60), `HorizonDays` (60), `MaxPerDay` (0 for no limit), `MaxPerWeek` (0 for no limit), `MaxUpcomingPerCustomer` (0 for no limit), `CancelNoticeMinutes` (0 for any time), `RescheduleNoticeMinutes` (0 for any time), `Capacity` (1; more makes a group session), `ResourceIds`, `Assignment`, `ResourceRequirements`, `RequiresConfirmation`, `HoldMinutes` (10), `AllowSelfService`, `Location`, `Color`, `Enabled`.
- **`AppointmentAssignment`**: `AnyAvailable` (the first free resource in the list), `RoundRobin` (the free resource with the fewest recent appointments for its weight) or `AllTogether` (every resource of the list at once, such as a doctor and a nurse).
- **`AppointmentResourceRequirement`**: one group of resources each appointment needs: `Name` (such as `Staff` or `Room`), `ResourceIds` (in order of preference), `Assignment` and `Weights` (round-robin weight by resource id; 1 when not listed). See [Resource requirements](#resource-requirements).
- **`Appointment`**: `AppointmentTypeId`, `ResourceIds`, `StartUtc`, `EndUtc`, `TimeZoneId`, `Status`, `HoldExpiresUtc`, `CustomerName`, `CustomerEmail`, `CustomerPhone`, `UserId`, `Notes`, `CalendarEventId`, `ManageToken` (the secret in the manage link), `Source` (`Admin`, `SelfService`, `Api`, `AI` or `Workflow`), `CancelReason`, created and modified stamps.
- **`AppointmentStatus`**: `Held`, `Requested`, `Confirmed`, `Completed`, `NoShow`, `Cancelled`, `Expired`.
- **`WaitlistEntry`**: `AppointmentTypeId`, `FromUtc`, `ToUtc`, `CustomerName`, `CustomerEmail`, `CustomerPhone`, `Status` (`Waiting`, `Notified`, `Booked`, `Removed`), `CreatedUtc`, `NotifiedUtc`.

## Availability

The video shows the rules on screen:

<YouTube video="scheduling-open-times" title="Video of how open times are worked out" start={20} end={212} />

`ISchedulingAvailabilityService.FindSlotsAsync(type, fromUtc, toUtc, resourceId)` returns `AppointmentSlot`s (`StartUtc`, `EndUtc`, the free `ResourceIds`, and `Remaining` places for a group session):

1. The window is cut to the type's minimum notice and booking horizon.
2. For each eligible resource, the open hours are its weekly working hours less its date overrides, in the resource's time zone, or in `Shifts` mode the **Shift** events on its shift calendars (`ShiftCalendarIds`, any calendars that hold a `Shift` event type, such as one per team that a workforce management module registers, so a staff member on two teams gets hours from both) that name its user as an attendee.
3. Busy time comes from `ICalendarAvailabilityService.GetBusyAsync` for the resource's calendar and its user, which includes every [busy-time source](./calendars.md#extension-points). Each busy interval is widened by the type's buffers. An appointment already booked also keeps the free time its own type asks for before and after it, so a time that falls in it isn't offered (a group session's own start still is, while it has places).
4. Start times step by `SlotIntervalMinutes`, from the start of each open range. A time is offered when the appointment itself fits inside the open hours (its free time before and after only has to be clear of busy time, so it may run outside them), the resource's daily (`MaxPerDay`) and weekly (`MaxPerWeek`, Monday to Sunday in the resource's time zone) limits for the type aren't reached, and, for a group session, the session has places left.
5. A time is offered only when every resource requirement can be met: a free resource in each group, or with `AllTogether` every resource of that group. A booked appointment makes each of its resources busy, not only the one whose calendar holds its event.

## Resource requirements

The video shows the resource groups and the booking rules on the appointment type screen.

<YouTube video="scheduling-booking-policies-and-resource-groups" title="Video of resource groups, shares of appointments and the booking rules for customers" />

An appointment can need more than one kind of resource, such as one person from the staff and one room. `AppointmentType.ResourceRequirements` lists the groups, each with its own way of picking:

```json
"resourceRequirements": [
  { "name": "Staff", "resourceIds": [ "drsmith00000001", "drjones00000001" ], "assignment": "RoundRobin", "weights": { "drsmith00000001": 2 } },
  { "name": "Room", "resourceIds": [ "room1000000001", "room2000000001" ], "assignment": "AnyAvailable" }
]
```

- **Availability** is the intersection of the groups: a time is offered only when every group can be met at that time. `AppointmentSlot.ResourceIds` lists the free resources of every group.
- **Picking** runs group by group and never takes the same resource twice: `AnyAvailable` takes the first free resource in the group's list, `RoundRobin` the free one with the fewest appointments in the last 30 days divided by its weight (ties go to the one listed first), and `AllTogether` every resource of the group. The appointment's `ResourceIds` hold the picks in group order, and its calendar event goes on the first one's calendar.
- **A chosen resource** (`AppointmentRequest.ResourceId`, `resourceId` on the slots endpoint) narrows only the group it belongs to, so a customer can pick their staff member and still get any free room.
- **Moving** an appointment keeps its resources when they are all free at the new time and still meet every group (and no group takes all its resources); otherwise it picks again.
- **Compatibility**: a type with no `ResourceRequirements` has one requirement made of its `ResourceIds` and `Assignment`, so types saved before requirements existed work as they did; nothing is migrated. `AppointmentTypeExtensions.GetResourceRequirements()` returns the requirements either way, and `GetAllResourceIds()` every resource they can take. The editor saves one unnamed group without weights the old way, and several groups as `ResourceRequirements`, with every resource in `ResourceIds` too and the first group's assignment in `Assignment`.

A resource should be in only one group of a type; the editor refuses to save one in two groups.

## Booking and concurrency

`IAppointmentService` is the one way to change appointments. `BookAsync(AppointmentRequest)` books (or with `Hold = true` holds for the type's `HoldMinutes`), `ConfirmAsync` confirms a held or requested appointment, `RescheduleAsync` moves one, `CancelAsync` cancels one, `CompleteAsync(appointment, noShow)` records that it took place or that the customer didn't come, and `ExpireHoldsAsync` ends holds that ran out. Results are `AppointmentResult` (`Succeeded`, `Errors`, and `Conflict` when the time was taken).

A request sent twice takes effect once. `BookAsync` refuses, with `Conflict`, a booking for a customer (same email, phone or user) who already has an appointment of that type at that time, so a retried request can't take a second place in a group session. Confirming or cancelling twice fails the second time, and `CompleteAsync` with the outcome the appointment already has succeeds without raising a second change.

Every booking and reschedule:

1. Takes a distributed lock `SCHEDULING_RESOURCE_{id}` on every resource it could take, from every resource requirement (narrowed by a chosen resource), in ordinal key order so two requests never deadlock. The calendars of those resources are locked too, under the name Calendars uses (`CalendarLockKeys.Calendar`), so an event added to a linked calendar such as a room can't take the time meanwhile. With a per-customer limit, the customer's `SCHEDULING_CUSTOMER_...` keys join the same ordered set.
2. Checks availability again under the locks.
3. Picks a resource (or all of them) from each requirement.
4. Raises the `BookingVersion` of every resource it took, in every group, and saves them with YesSql's concurrency check, so two nodes can't book the same staff member, room or piece of equipment for the same time even when their bookings share only one resource.
5. Writes the appointment and its calendar event (`Source = Scheduling`, `SourceId` = the appointment; tentative while held or requested, confirmed once booked) in the same session. The calendar write sets `CalendarLocksHeld`, so a calendar that limits overlapping events (a room) runs its own overlap check, under the locks Scheduling already holds, and refuses a time taken there.

## Booking policies

An appointment type can hold customers who book for themselves to stricter rules than staff. These rules are enforced inside `IAppointmentService`, so every caller that marks its call as self-service gets the same answer; they apply only when the call is marked as self-service: `AppointmentRequest.SelfService = true` for a booking, and `selfService: true` on `CancelAsync` and `RescheduleAsync`.

| Property | Self-service rule | Error |
| --- | --- | --- |
| `CustomerEmail` | A customer who books for themselves gives an email address. Staff may book with only a phone number. | "Your email address is required." |
| `MaxUpcomingPerCustomer` | A customer can hold at most this many held, requested or confirmed appointments of the type that haven't started yet. Customers are matched by user id, email (in any case) or phone number. The check runs under a lock on the customer (`SCHEDULING_CUSTOMER_{typeId}_{identifier}`), so two bookings at once can't both slip under the limit. | Not a conflict; the message says how many the customer already has. |
| `CancelNoticeMinutes` | A customer can't cancel within this many minutes of the start. | The message says how much notice is needed. |
| `RescheduleNoticeMinutes` | A customer can't move the appointment once it is within this many minutes of its start. The new time still has to be open. | The message says how much notice is needed. |

Who counts as self-service:

| Caller | Self-service |
| --- | --- |
| Public booking page and manage link | Always |
| AI tools | For a caller without **Manage appointments**, such as a visitor; never for staff with it |
| Admin screens, HTTP API (which needs **Manage appointments**) and workflows | Never: staff and automations aren't held to these rules |

`AppointmentTypeExtensions.CustomerCanCancel` and `CustomerCanReschedule` tell a page whether to offer those actions; the manage page hides them, with a note, once the notice has passed.

`MinimumNoticeMinutes`, `HorizonDays`, `MaxPerDay` and `MaxPerWeek` shape the open times themselves, so they apply to everyone.

A group session (`Capacity` > 1) shares one calendar event per time, with `SourceId = session:...`. A new booking is `Confirmed`, or `Requested` when the type asks for confirmation. Cancelling or moving an appointment frees its time: the oldest waiting `WaitlistEntry` whose range covers that time is marked `Notified` and the **Waitlist slot available** change is raised.

`AppointmentHoldsBackgroundTask` runs every minute and calls `ExpireHoldsAsync`: each expired hold is set to `Expired` and its calendar event is cancelled (for a group session, the customer is taken off the shared event).

## Dated sessions

A **session** (`SchedulingSession`) is a dated occurrence of an appointment type that several people register for, such as a class: one or more meetings, its own capacity, a location or a meeting link, a registration window and a waitlist. Scheduling owns the sessions, their places, the waitlist and its offers, so a module that needs sessions (a course's class, a workshop, a webinar) builds on them instead of keeping seats of its own. [Learning Classes](learning-classes.md) is the first: a class item's sessions are Scheduling sessions with the source `Learning.Class`.

`SchedulingSession` (a catalog item in the `Scheduling` collection) holds:

| Property | Meaning |
| --- | --- |
| `AppointmentTypeId` | The appointment type whose rules (confirmation, cancel notice) the registrations follow. |
| `Title` | The name shown. |
| `Meetings` | `SchedulingSessionMeeting` rows (`StartUtc`, `EndUtc`), in order. `StartUtc`, `EndUtc` and `TotalMinutes` are read from them. |
| `Capacity` | How many people may register (1 by default). |
| `Location`, `MeetingUrl` | Where it takes place, and a meeting link pasted by the organizer. |
| `ResourceIds` | The resources it uses, such as instructors and rooms. The first one's calendar holds its event (`CalendarEventId`), with the registered people as attendees. |
| `RegistrationOpensUtc`, `RegistrationClosesUtc` | The registration window. Empty opens it at once and closes it when the first meeting starts. |
| `WaitlistMode` | What happens when a place frees up: `AutoPromote` (the default: the next person is offered the place, held for `OfferHours`, then it passes on), `Notify` (the next person is told and registers themselves) or `None` (a full session refuses). |
| `OfferHours` | How many hours an offered place is held (24 by default). |
| `Status` | `SchedulingSessionStatus`: it takes place, or it was cancelled. |
| `Source`, `SourceId` | What made it, such as `Learning.Class` and the class item. |

A registration is an `Appointment` with `SessionId` set; one registration covers every meeting. Its `Attendance` (`AppointmentAttendance`: `Unmarked`, `Attended`, `Partial` or `Absent`) and `MinutesAttended` record how the person attended. A person waiting is a `WaitlistEntry` with `SessionId` set.

### ISchedulingSessionService

`ISchedulingSessionService` (Scheduling.Abstractions, registered by `AddSchedulingCore()` as `DefaultSchedulingSessionService`) keeps the sessions and their registrations. Registering, cancelling, accepting an offer and passing an offer on all run under one distributed lock per session, on fresh counts, so a session never takes more people than its capacity.

| Method | What it does |
| --- | --- |
| `SaveAsync(session, actor)` | Creates or updates a session and its calendar event; returns the errors, if any. Moving the meetings tells the registrations' observers (`Rescheduled`). |
| `FindByIdAsync`, `ListBySourceAsync(source, sourceId)`, `ListAsync(fromUtc, toUtc)` | Read sessions. |
| `CancelAsync(sessionId, reason, actor)` | Cancels the session and every registration and wait of it. |
| `RegisterAsync(SessionRegistrationRequest)` | Registers a person (`SessionId`, `UserId` or `CustomerName` and `CustomerEmail`, `Source`, `SourceId`, `Actor`), or puts them on the waitlist when the session is full and `JoinWaitlistWhenFull` is set. `IgnoreWindow` skips the registration window, as when staff register someone. The `SessionRegistrationResult` has the `Appointment` or the `WaitlistEntry` (`Waitlisted`), or the `Error`. |
| `AcceptOfferAsync(appointmentId, actor)` | Confirms a place offered from the waitlist while it is still held. |
| `CancelRegistrationAsync(appointmentId, reason, actor)` | Cancels a registration and offers the place to the next person waiting. |
| `LeaveWaitlistAsync(waitlistEntryId)` | Leaves the waitlist. |
| `ListRegistrationsAsync(sessionId)`, `ListRegistrationsForUserAsync(userId)`, `ListWaitlistAsync(sessionId)`, `CountTakenAsync(sessionId)` | Read the registrations (cancelled ones included), the waitlist (first come first) and the places taken (held offers included). |
| `RecordAttendanceAsync(sessionId, marks, actor)` | Marks the attendance of several registrations at once (`SessionAttendanceMark`: the appointment, the attendance and the minutes), as from a roster. Saving the same marks again changes nothing. |
| `ExpireOffersAsync()` | Passes the offers that ran out to the next people waiting. The appointment holds background task calls it every minute. |

Changes reach `IAppointmentObserver` after they commit, as for any appointment, with `WaitlistSlotAvailable` when a place frees up for someone waiting; a module reacts there (Learning Classes completes the class item on attendance and sends its notices).

## Extension points

| Contract | Use |
| --- | --- |
| `IAppointmentService` | Book, confirm, reschedule, cancel and complete appointments from another module. |
| `ISchedulingSessionService` | Keep dated sessions, their registrations, waitlist and attendance (see [Dated sessions](#dated-sessions)). |
| `ISchedulingAvailabilityService` | Find open times for an appointment type. |
| `IAppointmentSlotFilter` | `FilterAsync(AppointmentSlotFilterContext, slots)` narrows the open times the resources' hours give: it can drop slots or lower `Remaining`, never add any. The context has the `AppointmentType` and the `ExcludeAppointmentId` of a booking being moved. Booking and rescheduling check the time against the same slots, so a time a filter drops can't be booked. Dispatch uses it for technicians' capacity. |
| `IAppointmentObserver` | `OnChangedAsync(AppointmentChange)` after the change commits: `Kind` (`Held`, `Requested`, `Confirmed`, `Rescheduled`, `Cancelled`, `Completed`, `NoShow`, `HoldExpired`, `WaitlistSlotAvailable`), `Appointment`, `AppointmentType`, `PreviousStartUtc`, `WaitlistEntry`, `Actor`. The workflow integration listens here. |
| `DisplayDriver<SchedulingResource>`, `DisplayDriver<AppointmentType>` | Add a section to the resource editor (`scheduling/resources/edit/{id?}`) or the appointment type editor (`scheduling/types/edit/{id?}`), which are built with `IDisplayManager<T>`. The built-in fields are one driver each (`SchedulingResourceFields_Edit` and `AppointmentTypeFields_Edit`, at `Content:1`). Register yours with `services.AddDisplayDriver<T, TDriver>()`, bind your own view model with the driver's `Prefix`, and report errors under it (`$"{Prefix}.Field"`): any error keeps the record from being saved, and the editor cancels the session. |
| Calendar seams | Appointments are calendar events, so `ICalendarEventObserver`, the calendar workflows and free/busy all see them. Busy time from an `ICalendarBusyTimeSource` closes slots. |

## Self-service

With Scheduling Self-Service on, an appointment type with **Customers can book it themselves** (`AllowSelfService`) and a slug gets a public page at `/book/{slug}`: pick a day, pick an open time (shown in the site's time zone), enter a name, email, phone and notes, and book. The customer lands on their manage page, `/book/manage/{id}/{token}`, whose secret `ManageToken` lets them move the appointment to another open time or cancel it without signing in. A disabled type, or one without self-service, returns `404`.

Scheduling sends no email of its own, except the confirmation link below. To send the confirmation and the manage link, add a workflow on **Appointment confirmed** (or **Appointment requested**) with a **Send Email** task; the input has `AppointmentId` and `ManageToken` to build the link.

The booking post is guarded against scripts that would book every open time:

- **A few bookings per visitor, always.** The attempt policy `scheduling-booking-network` holds each network (an IPv4 address or an IPv6 /64) to 10 bookings an hour across every booking page, whether or not Orchard Core's **Rate Limits** feature is on. A private or loopback address, or none (a proxy that connects over a Unix socket), can be that of a proxy whose forwarded address no one applied, and then every visitor has it. There the policy counts signed-in customers only, each by their account, and `scheduling-booking-proxy` counts every booking: 120 an hour for the address. Where the forwarded address isn't applied, everybody behind the proxy shares that number, so apply it ([behind a proxy](commerce-rate-limits.md#behind-a-proxy-a-load-balancer-or-a-cdn)): each visitor then counts on their own. Over either policy's limit the post answers `429` with `Retry-After` and shows the booking page again, with what the visitor typed: it says that the time isn't booked and when to try again. Choosing another day with **Show times** opens an empty form. Override either policy under `CrestApps_Throttling:AttemptPolicies`; `scheduling-booking-proxy` is never stricter than `scheduling-booking-network`, unless you configure it itself. A booking a customer makes through the `bookAppointment` [AI tool](#ai-tools) counts under the same policies: in a chat, also one with a browser API key, by the visitor's network, or by the account where the page counts by it (once the page is closed, the chat counts apart from the pages: 10 an hour for the network it was started from, which is the proxy's where the forwarded address isn't applied, and 10 for all chats together whose session keeps neither the address nor a hash of it, such as with the [**Remote address storage mode**](../ai/chat.md#anonymous-visitor-identity) set to **Disabled**); on the phone by the call, and in a text or e-mail conversation by the sender's number or address, 10 an hour each; and for a client that speaks for many customers (MCP, A2A, a server API key, or an AI task in a workflow) by the client's address, 120 an hour, apart from the page's visitors. Over the limit the tool answers that the time isn't booked and when to try again. A booking by a caller with **Manage appointments**, or in a [simulated conversation](../ai/conversation-quality.md), isn't counted.
- **A rate-limit group.** The booking post is in the `scheduling-booking` group (`SchedulingConstants.RateLimitGroups.Booking`), and the posts that confirm, move or cancel a booking are in `scheduling-booking-manage` (`ManageBooking`). With **Rate Limits** on, built-in limits hold each network to 20 booking posts and 60 of the others in ten minutes, and a private or loopback address, or none, to 240 and 720. A post over these broader limits doesn't get the booking page: it gets Orchard Core's own `429` page when the **Diagnostics** feature is on, and an empty `429` without it. The limits show read-only under **Tools > Rate Limits**, where a Group policy can add stricter limits.
- **reCAPTCHA.** With Orchard Core's **reCAPTCHA** feature on and set up, the booking form shows the challenge and the post refuses a booking without a valid answer.
- **E-mail confirmation.** An appointment type with **Customers confirm their booking from an email** (`RequireEmailConfirmation`) only holds a booking made on the public booking page (status `Held`, for the type's **Hold a time for** minutes) and e-mails the customer a confirmation link, `book/confirm/{id}/{token}` (a `SignedTokenService` token that lasts as long as the hold), built from the site's **Base URL** (`SiteUrlGenerator`), never from the request's host, so set the Base URL under **Settings** → **General**; without one no e-mail is sent and the time isn't booked. Opening the link shows a **Confirm** button; confirming calls `IAppointmentService.ConfirmContactAsync`, which confirms the appointment, or makes it `Requested` when the type waits for staff, and opens the manage page. An unconfirmed hold expires with the other holds and frees the time. The page shows the manage link only after confirmation. The setting needs an email service and a Base URL: without either one the page refuses the booking rather than holding it.

## Workflows

The video builds a workflow from the Scheduling events and tasks:

<YouTube video="scheduling-workflows-and-ai" title="Video of the Scheduling workflow events and tasks" start={48} end={122} />

Activities are in the **Scheduling** category.

| Event | Raised when |
| --- | --- |
| Appointment Requested (`AppointmentRequestedEvent`) | A booking waits for confirmation. |
| Appointment Confirmed (`AppointmentConfirmedEvent`) | An appointment is booked or confirmed. |
| Appointment Rescheduled (`AppointmentRescheduledEvent`) | An appointment moves. `PreviousStartUtc` holds the old start. |
| Appointment Cancelled (`AppointmentCancelledEvent`) | An appointment is cancelled. |
| Appointment Completed (`AppointmentCompletedEvent`) | An appointment is marked as having taken place. |
| Appointment Marked No-Show (`AppointmentNoShowEvent`) | The customer didn't come. |
| Reservation Hold Expired (`AppointmentHoldExpiredEvent`) | A hold ran out. |
| Waitlist Slot Available (`WaitlistSlotAvailableEvent`) | A freed time matched a waiting customer. |
| Appointment Starting Soon (`AppointmentStartingSoonEvent`) | An appointment starts within **Minutes before the start**. Needs Calendar Reminders. |

Each event can be limited to some appointment types (`AppointmentTypeIds`, empty for all). The input holds `Appointment` (the appointment's fields), `AppointmentId`, `Id`, `AppointmentTypeId`, `AppointmentTypeName`, `ResourceIds`, `StartUtc`, `EndUtc`, `Status`, `CustomerName`, `CustomerEmail`, `CustomerPhone`, `UserId`, `Notes`, `CalendarEventId`, `ManageToken`, `Source`, `CancelReason`, `Actor` and `PreviousStartUtc`. **Waitlist slot available** holds `AppointmentTypeId`, `AppointmentTypeName`, `WaitlistEntryId`, `CustomerName`, `CustomerEmail`, `CustomerPhone` and `StartUtc` (the freed time). Times are ISO 8601 UTC.

Tasks take Liquid fields; each can rename its output with **OutputName**.

| Task | Fields | Outcomes | Output |
| --- | --- | --- | --- |
| Find Appointment Slots | `AppointmentTypeId`, `From`, `To` | Found, None | `AppointmentSlots` |
| Book Appointment | `AppointmentTypeId`, `Start`, `CustomerName`, `CustomerEmail`, `CustomerPhone`, `Notes` | Done, Taken, Failed | `Appointment` |
| Confirm Appointment | `AppointmentId` | Done, Failed | `Appointment` |
| Reschedule Appointment | `AppointmentId`, `Start` | Done, Taken, Failed | `Appointment` |
| Cancel Appointment | `AppointmentId`, `Reason` | Done, Failed | `Appointment` |
| Get Appointment | `AppointmentId` | Found, NotFound | `Appointment` |
| Add to Waitlist | `AppointmentTypeId`, `From`, `To`, `CustomerName`, `CustomerEmail`, `CustomerPhone` | Done, Failed | |

Appointments booked by a workflow have `Source = Workflow`.

## Recipes and deployment

The video builds a deployment plan with the Calendars and Scheduling steps:

<YouTube video="scheduling-workflows-and-ai" title="Video of copying scheduling to another site with a deployment plan" start={210} end={260} />

The **Scheduling** deployment step exports the scheduling resources and appointment types, with **Include appointments** every appointment (with the customer's name, email and phone, but without its manage link), and with **Include the waitlist** the waitlist. Add the **Calendars** step too (with events when appointments are included), so the resources' calendars and the appointments' calendar events come along.

The `Scheduling` recipe step reads the same shape back: `Resources`, `AppointmentTypes`, `Appointments` and `Waitlist`, each created or, when its `itemId` matches a stored one, replaced in place. Run it after the `Calendars` step. An imported appointment keeps the manage link it already had on the site, or gets a new one. Property names are camelCase and enums are written by name (a number is read too).

```json
{
  "steps": [
    {
      "name": "Scheduling",
      "Resources": [
        { "itemId": "drsmith00000001", "name": "Dr. Smith", "kind": "Staff", "calendarId": "drsmithcal00001", "timeZoneId": "America/New_York",
          "availabilityMode": "WorkingHours", "workingHours": [ { "day": "Monday", "start": "09:00", "end": "17:00" } ], "enabled": true }
      ],
      "AppointmentTypes": [
        { "itemId": "consultation001", "name": "Consultation", "slug": "consultation", "durationMinutes": 30, "slotIntervalMinutes": 30,
          "resourceIds": [ "drsmith00000001" ], "assignment": "AnyAvailable", "allowSelfService": true, "enabled": true }
      ]
    }
  ]
}
```

With the **CrestApps Recipes** feature on, the module describes the `Scheduling` recipe step (`SchedulingRecipeStepSchema`) and the deployment step's settings (`SchedulingDeploymentStepSchema`) to it.

## Report Builder data source

With **Data Pipelines Core** (`OrchardCore.DataPipelines.Core`) on, which the Report Builder needs, Scheduling adds the **Scheduling** data source (`Scheduling`) to the Report Builder and to Orchard Core data pipelines. **Appointments**, **Appointment resources**, **Appointment types** and **Scheduling resources** need **View appointments** (`ViewAppointments`); **Waitlist** needs **Manage appointments** (`ManageAppointments`), as the waitlist screen does. The customer's notes, the reason an appointment was canceled, the link that lets a customer change it, and resources' working hours are never exposed.

| Data set | Rows | Fields |
| --- | --- | --- |
| `Appointments` (**Appointments**) | One per appointment, newest first by **Starts**, the default date | `ItemId`, `Status` (`Held`, `Requested`, `Confirmed`, `Completed`, `NoShow`, `Cancelled`, `Expired`), `IsCancelled`, `IsNoShow`, `AppointmentTypeId` (references `AppointmentTypes`), `ResourceIds` (comma separated), `ResourceCount`, `Source` (`Admin`, `SelfService`, `Api`, `AI` or `Workflow`), `CalendarEventId` (references `Calendars` > `CalendarEvents`), `CustomerName`, `CustomerEmail`, `CustomerPhone`, `UserId` (references `Users`), `StartUtc`, `EndUtc`, `DurationMinutes`, `TimeZoneId`, `CreatedUtc` (booked), `LeadTimeMinutes` (from booking to start), `HoldExpiresUtc`, `ModifiedUtc` |
| `AppointmentResources` (**Appointment resources**) | One per resource an appointment books, so appointments can be counted by staff member or room | `AppointmentId` (references `Appointments`), `ResourceId` (references `SchedulingResources`), `Position`, `AppointmentTypeId`, `Status`, `StartUtc`, `EndUtc`, `DurationMinutes` |
| `AppointmentTypes` (**Appointment types**) | One per appointment type | `ItemId`, `Name`, `Slug`, `Location`, `Enabled`, `AllowSelfService`, `RequiresConfirmation`, `Assignment`, `ResourceIds`, `ResourceCount`, `DurationMinutes`, `SlotIntervalMinutes`, `BufferBeforeMinutes`, `BufferAfterMinutes`, `MinimumNoticeMinutes`, `HorizonDays`, `MaxPerDay`, `Capacity`, `HoldMinutes` |
| `SchedulingResources` (**Scheduling resources**) | One per staff member, room, piece of equipment or other resource | `ItemId`, `Name`, `Kind`, `UserId` (references `Users`), `CalendarId` and `ShiftCalendarId` (reference `Calendars` > `Calendars`), `AvailabilityMode`, `TimeZoneId`, `Enabled` |
| `WaitlistEntries` (**Waitlist**) | One per waitlist entry, newest first by when the customer joined | `ItemId`, `Status` (`Waiting`, `Notified`, `Booked`, `Removed`), `AppointmentTypeId`, `CustomerName`, `CustomerEmail`, `CustomerPhone`, `CreatedUtc`, `FromUtc`, `ToUtc`, `NotifiedUtc` |

Date ranges on the default date, joins on the record, appointment type and customer user IDs, and status filters are applied in the database. Simple groups and totals of appointments are counted there too, except by the customer's name, email address or phone number, which the index does not keep exactly. Appointments do not record how many times they were moved or when they were canceled, so neither is reported; **Last changed** is the last change of any kind.

The `UpdateFrom1Async` migration step adds the database indexes appointments (`StartUtc`, `Id`) and waitlist entries (`CreatedUtc`, `Id`) are read through.

## HTTP API

The Scheduling API feature maps `/api/scheduling/v1`, authenticated with Orchard Core's `Api` scheme.

| Method and route | Does | Permission |
| --- | --- | --- |
| `GET types` | The appointment types: `id`, `name`, `description`, `durationMinutes`, `capacity`, `requiresConfirmation`, `enabled`, and `resourceRequirements` (`name`, `resourceIds`, `assignment`, `weights`; one entry for a type with a single resource list). | View appointments |
| `GET types/{id}/slots?from=&to=&resourceId=` | Open times between two ISO 8601 times (at most 31 days): `startUtc`, `endUtc`, `resourceIds` (the free resources of every requirement), `remaining`. `resourceId` narrows the requirement it belongs to. | View appointments |
| `POST appointments` | Book from an `AppointmentRequest` (`appointmentTypeId`, `startUtc`, `resourceId`, `customerName`, `customerEmail`, `customerPhone`, `userId`, `notes`, `timeZoneId`, `hold`). `resourceId` picks the resource of its own requirement; the others are picked by their assignment. Returns `201`. | Manage appointments |
| `GET appointments/{id}` | One appointment. | View appointments |
| `POST appointments/{id}/confirm` | Confirm a held or requested appointment. | Manage appointments |
| `POST appointments/{id}/reschedule` | Move it: `{ "startUtc": "...", "resourceId": null }`. | Manage appointments |
| `POST appointments/{id}/cancel` | Cancel it: `{ "reason": "..." }`. | Manage appointments |

A time that was taken, or a booking the customer already has, returns `409 Conflict` as Problem Details. A missing body, or a slot range whose end is not after its start, returns `400`.

## AI tools

<YouTube video="ai-agents-calendars-and-appointments" title="Video of the Calendar Agent working with appointments" start={187} end={231} />

<YouTube video="ai-agents-calendars-and-appointments" title="Video of the Visitor Help Agent letting a visitor book" start={282} end={311} />

The **Appointments agent** (`appointments-agent`) works with appointments for staff: it finds one by the customer's name, finds open times, books, moves, cancels, confirms, and manages the waitlist. The **Calendar agent** keeps to events on staff calendars, so a profile that should work with appointments needs the Appointments agent. The **Visitor help agent** lets a visitor who is not signed in find a time and book. It is open to anyone, so it needs no permission of its own.

The video shows the Scheduling tools in an AI profile:

<YouTube video="scheduling-workflows-and-ai" title="Video of the Scheduling AI tools and an assistant booking in a chat" start={122} end={210} />

With `CrestApps.OrchardCore.AI` enabled, Scheduling registers these tools in the **Scheduling** category (an `AIToolsStartup` with `[RequireFeatures("CrestApps.OrchardCore.AI")]`). They are meant for customer-facing assistants. Anyone may call them, visitors included, and a customer gets what the public booking pages allow: only the appointment types that customers may book themselves (**Allow self-service**), the per-customer limit of upcoming appointments, the [bookings an hour](#self-service) of one visitor, a booking only with the customer's email address, and a cancel or move only with the manage code the booking gave, inside the type's cancel and reschedule notice. A caller with **Manage appointments** works as the admin pages do: every enabled type, no self-service limits, and a change without any proof.

| Function | Title | Description |
| --- | --- | --- |
| `listAppointmentTypes` | List appointment types | Lists the kinds of appointments that can be booked. |
| `findAppointmentSlots` | Find appointment slots | Finds open times for an appointment. `from` and `to` are days or times in the site's time zone; a last day counts to its end. It looks up to fourteen days after `from`. |
| `bookAppointment` | Book appointment | Books an appointment for the customer at a `startUtc` that `findAppointmentSlots` returned. The result names the staff, rooms and equipment it is `with`. |
| `changeAppointment` | Change appointment | Cancels or moves a customer's appointment. A customer proves it is theirs with the manage code. Staff with **Manage appointments** need no proof, as on the appointment's page. They may give the customer's email or phone number to make sure that the appointment is theirs (a phone number only when the saved one has digits); a wrong one is refused. The answer says the new time. |

For a customer, the tools mark their calls as self-service, so the per-customer limit and the cancel and reschedule notice of the type's [booking policies](#booking-policies) apply, as on the public pages. For staff with **Manage appointments** they do not. The minimum notice, horizon and daily and weekly limits, which shape the open times, apply to everyone.

A second set of tools is for staff: `listAppointments`, `getAppointment`, `setAppointmentStatus`, `getAppointmentType`, `saveAppointmentType`, `deleteAppointmentType`, `listAppointmentWaitlist`, `addToAppointmentWaitlist` and `removeFromAppointmentWaitlist` (registered by `SchedulingAdminAIToolsStartup`). Listing and reading appointments needs **View appointments**, setting a status and the waitlist tools need **Manage appointments**, and the appointment type tools need **Manage scheduling**. They apply the same editor rules as the pages. `setAppointmentStatus` (confirm, completed, no-show) asks for approval and stays apart from `changeAppointment`: approval is set per tool, and a customer's cancel or move through `changeAppointment` does not ask.

The same startup registers the scheduling resources as the `schedulingResource` kind of the [generic record tools](../ai/tools.md#generic-record-tools) (`listRecords`, `getRecord`, `saveRecord` and `deleteRecord`), with **Manage scheduling**, the permission of its admin page. `saveRecord` replays the resource editor (`SchedulingResourceFields_Edit` and any section another module adds), so the editor's checks apply, and then does what the Scheduling Resources page does: a new resource starts with weekday hours from 09:00 to 17:00, and a resource without a calendar (or whose calendar no longer exists) gets its own `Appointments` calendar before it is stored. `WorkingHours` and `DateOverrides` take the editor's text form, one line per day (`Monday 09:00-12:00, 13:00-17:00`) or per date (`2026-12-24 closed`, `2026-12-31 08:00-12:00`). Deleting a resource keeps its calendar and appointments, as the page does. Appointment types keep their own tools, because their editor's resource groups are a list of objects the record tools cannot post.

See [AI Tools](../ai/tools.md#scheduling-tools).
