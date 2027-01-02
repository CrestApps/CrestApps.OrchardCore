# Site Backups

Backs up each child tenant by itself and restores it without touching any other site.

## Features

| Feature | Id | Description |
| --- | --- | --- |
| Site Backups | `CrestApps.OrchardCore.SiteBackups` | Backs up each child tenant by itself: its database, its files and the keys of its secrets, encrypted, in a folder outside the server. Turn it on in the parent tenant, after the folder and the key are in the host's configuration. |

Enable a feature under **Configuration > Features**, or with the `Feature` step of a recipe.

## Dependencies

`CrestApps.OrchardCore.TenantHierarchy.Parent`. With `OrchardCore.Notifications` on, people are told when a backup or the weekly try fails.

## Extension points

- `ISiteBackupProvider` (CrestApps.OrchardCore.SiteBackups.Abstractions): Copies and restores one kind of database.
- `ISiteMomentProvider` (CrestApps.OrchardCore.SiteBackups.Abstractions): Copies a database as it was at a moment.
- `ISiteBackupStore` (CrestApps.OrchardCore.SiteBackups.Abstractions): Keeps the encrypted files.
- `IRestoredSiteHandler` (CrestApps.OrchardCore.Abstractions): Finds out what happened after the moment a site was restored to, before its background work starts again. Payment modules implement it.

## Documentation

See [Site Backups](../../CrestApps.Docs/docs/modules/site-backups.md) in the technical manual.
