---
sidebar_label: Background jobs
sidebar_position: 5
title: Background jobs
description: "The work CrestApps modules do in the background: where to see its runs, how to change its schedules, what still runs as a background task, and how to write a job of your own."
---

# Background jobs

> Reminders, renewals, imports, retries and clean-ups run in the background, once per site, whatever the number of servers.

The CrestApps modules do their background work as jobs of Orchard Core's **Jobs** feature (`OrchardCore.Jobs`). A job runs on one server, whichever takes the run first. A background task runs on every server, and only the work that needs that is still one (see [What is still a background task](#what-is-still-a-background-task)).

Every feature that has a job depends on **Jobs**, so it is turned on with the feature.

## See and change them

- **Tools** → **Jobs** → **Runs** lists the runs, with their status, server, duration, log and result. A run that is kept counts what it processed, such as `reminded: 12`.
- **Tools** → **Jobs** → **Jobs** lists the jobs of the features that are on. **Run now** starts one at once.
- **Tools** → **Jobs** → **Schedules** changes when a job runs, or turns it off.

A job that runs more than once an hour doesn't keep the runs that succeeded, or they would hide everything else. The runs that failed are always kept, for 30 days by default (`RunRetentionDays`).

A run that failed says that it did, and the kind of error, such as `TimeoutException`. Why is in the application log, because an error can contain a password or a customer's data.

A run you start by hand while the scheduled one is still going does nothing. A run holds a lock for that, which expires after 30 seconds to an hour, depending on the job. Don't start a job by hand while a run of it takes far longer than usual: once the lock expired, the second run would execute next to the first.

:::note[A server that stops]
A run whose server stops is reported as failed about five minutes later (`AbandonedAfterMinutes`), and the job runs on its schedule again once the lock of that run has expired too. Records are saved as the work goes, so the next run goes on with what is left.
:::

:::warning[Several servers need a shared lock]
When the site runs on several servers, turn on a distributed lock, such as **Redis Lock** (`OrchardCore.Redis.Lock`). Without one, a lock is known only to the server that holds it: a job someone starts by hand could run next to the scheduled one on another server, and every server would run the background tasks below at the same time.
:::

## Limit what they do to the database

Orchard Core stores each run, so a job writes a little even when it finds nothing to do: about four small transactions a run. With every CrestApps feature on, that is about 56,000 runs a day, or two to three transactions a second. A site only has the jobs of the features it turned on. Most of the runs come from the jobs that run every minute, because someone waits for what they do: messages, reminders, imports, bookings, web requests to other systems. On a small database, give the ones you don't need that fast a longer schedule under **Tools** → **Jobs** → **Schedules**.

These settings are in the `OrchardCore:Jobs` section of the application's configuration:

| Setting | Default | When to change it |
| --- | --- | --- |
| `MaxConcurrentRunsPerServer` | `0`, no limit | How many runs a server executes at once, for all its sites. Jobs that are due in the same minute start together, up to about 80 on the hour with every feature on, where background tasks ran one after the other. Set it, for example to `10`, when the database has peaks at those minutes |
| `RunRetentionDays` | `30` | How long runs are kept. A job that runs every minute and keeps failing adds 1,440 failed runs a day, about 43,000 in 30 days. Lower it to keep fewer, and turn the job off while you look for the cause |

```json
{
  "OrchardCore": {
    "Jobs": {
      "MaxConcurrentRunsPerServer": 10,
      "RunRetentionDays": 7
    }
  }
}
```

There is no limit by default because a run keeps its place until it ends. A few long ones, such as large imports, would then hold up the jobs that charge cards or send messages. Don't set it lower than the number of long runs you expect at once, plus a few.

## After the upgrade from background tasks

Most jobs were background tasks before. A task whose schedule you had changed, or that you had turned off, under **Tools** → **Background tasks** keeps that: its job starts with the same schedule, on or off. This happens once, the first time the site starts with the job. From then on, only **Tools** → **Jobs** → **Schedules** counts.

The settings are read from Orchard Core's **Background Tasks** feature, so leave it on until the upgraded site has started. A job of a feature that you turn on later finds them too.

## What is still a background task

These are under **Tools** → **Background tasks**:

| Why | Background tasks |
| --- | --- |
| Live calls depend on them. After a server stops, the run of a job is given up only after about five minutes, and most of these go on sooner than that | The Contact Center's reservation expiry, dialer pacing, queue treatment, callbacks, direct ring timeout, agent session clean-up and recovery, event outbox, provider call and command recovery, secure capture and secure pause; the provider webhook inbox; telephony interaction and Asterisk inbound call reconciliation |
| They look after something each server has of its own | The clean-up of unfinished content import uploads, and the soft phone health check |
| They upgrade existing data, and have nothing to do the rest of the time, so as jobs they would only fill the database with empty runs | The resumable upgrade steps, the index, lead import and agent skill backfills, and the move of time clock punches to Time Tracker |

Every server runs a background task on its schedule, but not at the same time: a run holds a lock, and another server skips the task while it does. After a server stops in the middle of a run, the task goes on once that lock expires. That takes one or two minutes for the live call tasks, except provider command recovery, whose lock lasts 30 minutes.

## Write a job

Derive from `ExclusiveJob` (`CrestApps.OrchardCore.Jobs`, in `CrestApps.OrchardCore.Abstractions`). It holds a lock while it runs, so two runs never overlap, does the work in a scope of its own that is committed before the lock is released, and measures the run (see [Observability](./observability.md#shared-platform-instruments)).

```csharp
public sealed class RenewPassesJob : ExclusiveJob
{
    public const string Name = "RenewPasses";

    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(5);

    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<RenewPassesJob>("Pass renewals");
        job.Description = LocalizationSource.Create<RenewPassesJob>("Renews the passes that end today.");
        job.Schedule = "*/15 * * * *";
        job.KeepSucceededRuns = false;
    }

    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var renewed = await serviceProvider.GetRequiredService<IPassService>().RenewDueAsync(cancellationToken);

        run.AddItems(renewed, "renewed");
    }
}
```

Register it in the feature's startup, and add `OrchardCoreFeatureIds.Jobs` to the feature's dependencies in `Manifest.cs`. Without the dependency the job never runs.

```csharp
services.AddJob<RenewPassesJob>(RenewPassesJob.Name, RenewPassesJob.Describe);
```

- **The name is permanent.** The runs and schedules saved in the database refer to it. It must be unique among all modules.
- **Turn `KeepSucceededRuns` off** for a job that runs more than once an hour.
- **Run it every minute only when someone waits for it.** Each run is stored, also one that finds nothing to do. A job that only repeats what failed can run every five minutes, away from the minutes other jobs use (`2-59/5 * * * *`).
- **Keep nothing in fields.** A job is created for each run. Save what the next run must know in a document.
- **Report a failure you log and swallow** with `run.ReportError(exception)`, so the run fails once its work is saved. An exception that leaves the job fails the run at once, and is logged for you. Neither is stored on the run, so don't write the text of an exception to the log of the run (`JobExecutionContext`) either.
- **There is no request.** The tenant's pipeline isn't built, so links come from the site's base URL (`SiteUrlGenerator`). A route can't be built before the server has served a page of the site, so check for a missing link before you send it.
- **A job that replaces a background task** also calls `services.ReplaceBackgroundTask(RenewPassesJob.Name, "Full.Type.Name.OfTheTask")`, from `CrestApps.OrchardCore.YesSql.Core`, so it starts with the schedule the task had.
