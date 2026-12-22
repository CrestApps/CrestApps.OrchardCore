# Follow-ups

The `CrestApps.OrchardCore.FollowUps` feature follows up on any record on a schedule: a proposal nobody signed after 2, 5 and 10 days, a payment setup that is missing, a renewal that is coming up. A module registers a kind of follow-up and schedules it about its records; the site decides when each kind is sent. The module registers no kind of its own.

## What it gives other modules

In `CrestApps.OrchardCore.FollowUps.Abstractions`:

- `services.AddFollowUpKind<THandler>(name, ...)`: a kind with a default schedule and send window, and the `IFollowUpKindHandler` that sends one step. Without a handler, the steps start the Follow-up Due workflow event, and wait while Workflows is off.
- `IFollowUpService`: schedule, pause, resume and cancel in the caller's unit of work, one kind or everything about a record that is deleted, and the follow-ups of a record.
- `IFollowUpNoticeSender`: tells the recipient, a site user through Orchard Core notifications and anyone else by e-mail.
- `IFollowUpObserver`, registered with `services.AddFollowUpObserver<T>()`: hears every change.
- The `FollowUpTimeline` view component: a record's follow-ups on any admin page, with Pause, Resume and Cancel.

## What the site gets

- **Settings > Follow-ups**: each kind on or off, its schedule, its send window in the site's time zone and, with Business Hours on, a business hours schedule in its own time zone. Ended follow-ups are removed after a year, or as long as the site says.
- **Content > Follow-ups**: the list, with filters for kind, state and due time.
- Personal data requests: a person's follow-ups in the export, and an erasure that cancels the open ones and removes the recipient, values, reasons and notes.
- The permissions View follow-ups, Manage follow-ups and Manage follow-up settings.
- With Workflows on: the Follow-up Due Event and the Schedule Follow-up and Cancel Follow-up tasks.
- With Deployment on: the Follow-up settings step. The settings are imported with the `Settings` recipe step.

## Dependencies

Timeline, whose access providers say who may see a record and so its follow-ups; nobody sees those of a kind of record without one. Business Hours, Notifications, Workflows, Deployment and CrestApps Recipes are used when they are on. Steps run every minute on the leased work queue of `CrestApps.OrchardCore.YesSql.Core`.

A step that was sent is recorded, even when the follow-up is paused or canceled while it goes out, and is not sent again. A site that stops between sending a step and recording it, a handler that runs over its five-minute claim, or one that fails after it sent can send it again. When several steps are overdue, only the latest is sent. The follow-ups of a deleted record are canceled: at once for a content item, and before the next step for any record with an `IRecordSource`.

Follow-ups doesn't check who asked not to be contacted. A kind that writes to people who may opt out asks `IContactOptOutResolver` in its handler.

## Documentation

[Follow-ups](https://orchardcore.crestapps.com/docs/modules/follow-ups) (technical) and [Follow-ups](https://orchardcore.crestapps.com/docs/user-manual/administration/follow-ups) (user manual).
