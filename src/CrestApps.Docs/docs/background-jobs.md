---
sidebar_label: Background jobs
sidebar_position: 5
title: Background jobs
description: "The work CrestApps modules do in the background: where to see its runs, how to change its schedules, what still runs as a background task, and how to write a job of your own."
---

# Background jobs

> Reminders, renewals, imports, retries and clean-ups run in the background, once per site, whatever the number of servers.

The CrestApps modules do their background work as jobs of Orchard Core's **Jobs** feature (`OrchardCore.Jobs`). A job runs on one server, whichever takes the run first. A background task runs on every server, and only the two that need that are left (see [What is still a background task](#what-is-still-a-background-task)).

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

On a site with the Contact Center, Telephony or the provider webhook inbox it is two minutes, because callers wait for some of these jobs. A value you set yourself is kept. Offers, ring timeouts and queue announcements don't wait for a job: they are timed on the server that made them, and the jobs only pick up what a stopped server left.
:::

:::warning[Several servers need a shared lock]
When the site runs on several servers, turn on a distributed lock, such as **Redis Lock** (`OrchardCore.Redis.Lock`). Without one, a lock is known only to the server that holds it: a job someone starts by hand could run next to the scheduled one on another server, and jobs that change the same calls could undo each other's work.
:::

## Limit what they do to the database

Orchard Core stores each run, so a job writes a little even when it finds nothing to do: about four small transactions a run. With every CrestApps feature on, that is about 79,000 runs a day, or three to four transactions a second. A site only has the jobs of the features it turned on. Most of the runs come from the jobs that run every minute, because someone waits for what they do: calls, messages, reminders, imports, bookings, web requests to other systems. The jobs for live calls are 16 of them. On a small database, give the ones you don't need that fast a longer schedule under **Tools** → **Jobs** → **Schedules**.

These settings are in the `OrchardCore:Jobs` section of the application's configuration:

| Setting | Default | When to change it |
| --- | --- | --- |
| `MaxConcurrentRunsPerServer` | `20` | How many runs a server executes at once, for all its sites. The others wait for their turn. Jobs that are due in the same minute start together, up to about 95 on the hour with every feature on, where background tasks ran one after the other. Lower it, for example to `10`, when the database has peaks at those minutes. `0` means no limit, which is Orchard Core's own default |
| `MaxConcurrentRuns` | `4` | How many runs of the same job a server executes at once for a site, such as imports of large files |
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

A run keeps its place until it ends, so a few long ones, such as large imports, can hold up the jobs that charge cards or send messages. Don't set `MaxConcurrentRunsPerServer` lower than the number of long runs you expect at once, plus a few. With the Contact Center, keep it at 20 or more: its jobs start together each minute. Raise it on a server that runs several sites with the Contact Center.

:::note[Several sites on one server]
The limit of 20 comes with the CrestApps features, so a site without any of them has no limit, and its runs aren't counted. All sites of a server share one limit: the first one that has a limit sets it. To have the same limit for every site, set `MaxConcurrentRunsPerServer` in the application's configuration, not in the settings of one tenant.
:::

## After the upgrade from background tasks

Most jobs were background tasks before. A task whose schedule you had changed, or that you had turned off, under **Tools** → **Background tasks** keeps that: its job starts with the same schedule, on or off. This happens once, the first time the site starts with the job. From then on, only **Tools** → **Jobs** → **Schedules** counts.

The settings are read from Orchard Core's **Background Tasks** feature, so leave it on until the upgraded site has started. A job of a feature that you turn on later finds them too.

## What is still a background task

Two tasks are left under **Tools** → **Background tasks**. Each server has to do them itself:

- **The clean-up of unfinished content import uploads.** The files are on the disk of the server that received them.
- **The soft phone health check.** The counts it reports are in the memory of each server.

## Jobs that turn themselves off

Some jobs upgrade existing data once: the index and lead import backfills of the Contact Center and Omnichannel, and the move of time clock punches to Time Tracker. When the last record is done, the job turns its schedule off. That is why they show as off under **Tools** → **Jobs** → **Schedules**, also on a new site after their first run.

**Resumable upgrade steps** does the same when nothing is left, and an upgrade or a change that needs it turns it on again. If you turn it off yourself, it stays off, and the upgrades wait.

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
- **Derive from `OneTimeJob` to upgrade existing data once.** Do a batch in `ExecuteBatchAsync` and return whether it was the last one. The job then turns its schedule off. Keep how far it got in a document, and save that with `UpdateBackfillStateAsync` when other upgrades share the document, because jobs run at the same time.
- **Jobs that change the same records take turns** when they return the same `LockName` and `LockExpiration`, and `true` for `TakesTurns`. A job that finds the lock taken is queued again a few seconds later until it gets it, so it never loses its turn and doesn't keep others from running meanwhile. A job that can run long stops at 60% of the lock's time, because another one can start once it has expired. By default a job only excludes other runs of itself. The shared locks are `CheckoutJobLocks` (jobs that complete, cancel or end what customers paid for), `AIConversationJobLocks` (AI conversations), `MessagingJobLocks` (messaging conversations), `DispatchConstants.VisitJobsLock` (visits), `ProductsConstants.SearchRecordJobsLock` (product search records) and `GeoConstants.GeocodeJobLock` (records with coordinates).
- **Save a record another job may change with a concurrency check.** Jobs of a tenant run at the same time, where background tasks took turns, and a save without the check undoes what the other job saved without any error. Read the record again and save it with `checkConcurrency: true` in `ScopedWork.RunUntilSavedAsync`, which tries again when the other job saved it first.
- **Call `services.AddJobRunLimit()`** in the feature's startup (`CrestApps.OrchardCore.YesSql.Core`), so a server that has only this feature also runs 20 jobs at once at most. `ReplaceBackgroundTask` does it for you.
- **Call `services.AddFastJobRecovery()`** when a caller waits for the job, so it goes on two minutes after a server stopped.
- **Do what can't be undone in a session of its own.** When a job sends an email for each record and then marks the record, run each one with `ScopedWork.RunAsync` (`CrestApps.OrchardCore.YesSql.Core`), which saves it before the next one starts. In one session for the whole run, a single conflict loses every mark, and the next run sends all the emails again. `ScopedWork.RunUntilSavedAsync` tries a change again when something else saved the record in the meantime.
- **Give work that takes long a run of its own.** A schedule starts nothing while its last run executes, so one large file would hold up all the others. Let the scheduled job find the work, and queue a run of a second job for each item with `IJobManager.EnqueueAsync<TJob>(parameters, request => ...)`. Set the `DeduplicationKey` to the id of the item, so it never has two. The second job reads its parameters from `Context`, and puts the id in its `LockName`. **Imported files processor** and **File import** work this way.
- **Report a failure you log and swallow** with `run.ReportError(exception)`, so the run fails once its work is saved. An exception that leaves the job fails the run at once, and is logged for you. Neither is stored on the run, so don't write the text of an exception to the log of the run (`JobExecutionContext`) either.
- **There is no request.** The tenant's pipeline isn't built, so links come from the site's base URL (`SiteUrlGenerator`). A route can't be built before the server has served a page of the site, so check for a missing link before you send it.
- **A job that replaces a background task** also calls `services.ReplaceBackgroundTask(RenewPassesJob.Name, "Full.Type.Name.OfTheTask")`, from `CrestApps.OrchardCore.YesSql.Core`, so it starts with the schedule the task had.
