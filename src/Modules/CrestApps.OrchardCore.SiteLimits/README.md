# Site Limits

Keeps a site within the limits of its plan and shows what is used of them.

## Features

| Feature | Id | Description |
| --- | --- | --- |
| Site Limits | `CrestApps.OrchardCore.SiteLimits` | Keeps a site within the limits of its plan and shows what is used of them under **Settings > Plan and usage**. Without a plan there are no limits. A child tenant with a plan always has it on. |

Enable a feature under **Configuration > Features**, or with the `Feature` step of a recipe.

## Dependencies

This module has no required features. With `OrchardCore.Users` and `OrchardCore.Roles` on it counts staff accounts, and with `OrchardCore.Notifications` on it warns the administrators of the site.

## Extension points

- `ISiteUsageMeter` (CrestApps.OrchardCore.SiteLimits.Abstractions): Counts one kind of use. Register it with `AddSiteUsageMeter<T>()`.
- `ISiteLimitService` (CrestApps.OrchardCore.SiteLimits.Abstractions): Says whether there is room for more before a module adds something.
- `ISiteUsageWarningSender` (CrestApps.OrchardCore.SiteLimits.Core): Tells people that a limit is near or reached.

## Documentation

See [Site Limits](../../CrestApps.Docs/docs/modules/site-limits.md) in the technical manual.
