---
sidebar_label: Site Limits
title: Site Limits
description: "Keep a site within the limits of its plan, count what it uses, and warn its administrators before a limit is reached."
---

The **Site Limits** module keeps a site within the limits of its plan: how many staff accounts it may have, how many courses it may publish, how many people may learn in a month. It only holds the limits and compares them. The module that owns a thing counts it and decides what to refuse.

It is meant for hosts that sell sites. A site without a plan has no limits, and then the module does nothing.

## Features

| Feature | Id | Description |
| --- | --- | --- |
| Site Limits | `CrestApps.OrchardCore.SiteLimits` | Applies the limits of the plan and shows what is used of them under **Settings** → **Plan and usage**. |

A child tenant of a [tenant hierarchy](tenant-hierarchy.md) that has a plan always has the feature on, and its administrators can't turn it off.

## Where the limits come from

The limits are part of the plan of the child tenant (`ChildTenantPlan.Limits`), which its parent writes into the shell settings of the child. The child reads them and has no screen, recipe step or API that changes them. A parent sets them in one of these ways:

- On the **Limits** page of the child tenant. See [The limits of a child](tenant-hierarchy.md#the-limits-of-a-child).
- On a subscription plan that sells sites, in its **Tenant onboarding** part. See [Limits of a sold site](subscriptions.md#limits-of-a-sold-site).
- With the `TenantHierarchyChildPlans` recipe step.

An **exception** replaces one limit through a last day, in the time zone of the child. It is how a parent lets a site have more for a while. After that day the limit of the plan applies again.

Site Limits has no recipe or deployment step of its own, because the plan already travels with those steps.

## The kinds of limit

| Kind | Feature that counts it | What is counted | At the limit |
| --- | --- | --- | --- |
| `Staff` | Site Limits, with Users and Roles | Enabled accounts with a role that opens the admin | No other account can get such a role. Accounts without one can still be made. |
| `PublishedCourses` | [Learning](learning.md) | Published courses | No other course can be published. Published ones stay, and can be changed and published again. |
| `Learners` | [Learning](learning.md) | People who learned something in the calendar month, in the time zone of the site | Nobody new can enroll until the next month. |

A limit whose kind no module counts is shown and never applied.

Three rules hold for every kind:

- **Nothing is deleted or hidden.** What is there stays and works, also after the plan becomes smaller. Only adding more is refused.
- **Who has paid or was accepted gets in.** A learner who bought a course, holds a seat, renews or is on a learning path is not refused. The enrollment's history says that the limit was passed.
- **A failure never closes a site.** When a meter fails, the error is logged and the action goes on.

The number of learners is approximate. Enrolling counts nobody: a person counts from their first activity of the month. Many people who enroll before the limit is reached can so take the count above it.

A course that is created directly as published, such as by a recipe, is counted and not refused.

## Count something else

Count a thing in the module that owns it. Implement `ISiteUsageMeter` and register it in a startup class that requires Site Limits:

```csharp
[RequireFeatures(SiteLimitsConstants.Feature)]
public sealed class SiteLimitsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddSiteUsageMeter<WarehouseUsageMeter>();
    }
}
```

| Member | What it gives |
| --- | --- |
| `Kind` | The name of the limit in a plan: letters and digits, without spaces |
| `DisplayName`, `Description` | What people read on **Plan and usage**. Say what happens at the limit. |
| `MeasureAsync` | What is used now. Count with one query, because the page and the hourly check ask every meter. |
| `Format` | An amount as people read it, such as a size in GB |

Then ask before you add something:

```csharp
var check = await _siteLimits.CheckAsync("Warehouses", cancellationToken: cancellationToken);

if (!check.IsAllowed)
{
    // check.IsBusy: too many are being added at this moment, so a new try can work.
}
```

- A check that is allowed **holds** the amount for two minutes, so two people who take the last place at the same time don't both get it. The hold is in the distributed cache. Several nodes need a shared one, such as Redis.
- Checks of one kind wait for each other under a distributed lock. Ask once for an import of 50 records (`amount: 50`), not 50 times.
- An `amount` of `0` asks whether there is room at all, and holds nothing.
- Say in your own words what the person can do. Tell visitors nothing about the plan: it isn't theirs.

To refuse an enrollment for a reason of your own, use [`IEnrollmentGuard`](learning.md#refuse-an-enrollment) instead.

## Warnings

Every hour the site compares what is used with its limits. The administrators get a notification at 80%, at 95% and when the limit is reached, once for each. When the use falls and rises again, they are told again. The warnings need **Notifications**, and each person chooses how they get them.

Implement `ISiteUsageWarningSender` to tell somebody else.

## Permissions

| Permission | Administrator | What it allows |
| --- | --- | --- |
| View the plan and usage of the site (`ViewPlanAndUsage`) | Yes | Open **Settings** → **Plan and usage** |

## Telemetry

The meter `CrestApps.OrchardCore.SiteLimits` has the counter `crestapps.site_limits.checks`, tagged with `kind` and `outcome`: `allowed`, `refused`, `busy` or `unmeasured`. An alert on `unmeasured` finds a meter that fails, because its limit isn't applied then.

## Related

- [Tenant Hierarchy](tenant-hierarchy.md)
- [Subscriptions](subscriptions.md)
- In the User Manual: [Plan and Usage](../user-manual/administration/plan-and-usage.md)
