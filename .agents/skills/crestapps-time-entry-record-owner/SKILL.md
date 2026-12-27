---
name: crestapps-time-entry-record-owner
description: >
  Skill for letting time that something else logs on a module's records (an accepted AI time suggestion) be saved in
  CrestApps.OrchardCore Time Tracker (CrestApps.OrchardCore.TimeTracker) as the module's own time: implementing
  ITimeEntryRecordOwner (RecordKind, FillAsync) and registering it with services.AddTimeEntryRecordOwner<T>() in a
  startup that requires the Time Tracker feature. Covers the source and source ref, leaving ChargedTo to
  ITimeEntryChargeResolver, and what to test. Tickets and Projects are the reference owners. Use this skill whenever a
  module logs time on its own records, or time accepted from a suggestion doesn't show in a record's totals.
license: Apache-2.0
metadata:
  author: CrestApps Team
  version: "1.0"
---

# Owning the time on a module's records

A module that logs time on its records gives each entry its own `Source` and a `SourceRef` such as `ProjectTask:{id}`.
The record's totals, the charge resolver, the billing rule and the customer resolver all look for them. An
`ITimeEntryRecordOwner` tells Time Tracker these values, so time logged from somewhere else is found the same way.

## 1. The owner

Reference only `CrestApps.OrchardCore.TimeTracker.Abstractions`, and use the same constants and helper as your own page
that logs time:

```csharp
internal sealed class TicketTimeEntryRecordOwner : ITimeEntryRecordOwner
{
    public string RecordKind => TicketsConstants.RecordKind;

    public Task FillAsync(TimeEntry entry, string recordId, CancellationToken cancellationToken = default)
    {
        entry.Source = TimeTrackerConstants.Sources.Ticket;
        entry.SourceRef = TicketTime.SourceRefOf(recordId);

        return Task.CompletedTask;
    }
}
```

- `RecordKind` is the kind of the `RecordRef` other modules use for the record.
- Give the entry what your page gives it too, such as the task's work role, only where it is empty.
- Never set `ChargedTo`. The `ITimeEntryChargeResolver`s are asked when the entry is created, and only when it is empty.
- Don't refuse time here. A rule such as "the project is closed" is an `ITimeEntryValidator`, which every way in asks.

## 2. Register it

```csharp
[RequireFeatures(TimeTrackerConstants.Features.TimeTracker)]
public sealed class TimeTrackerStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services.AddTimeEntryRecordOwner<TicketTimeEntryRecordOwner>();
}
```

One owner per record kind. A record without one keeps the person's own source (`Self`) and names the record in the source
ref, so it shows in no module's totals.

## 3. Test it

Accept a time suggestion about your record on a real tenant, submit and approve the period, and check that it posts, that
your record's total has the minutes and that the entry is charged to the right agreement
(`TimeSuggestionPostingTests` does this for a ticket and a project task).
