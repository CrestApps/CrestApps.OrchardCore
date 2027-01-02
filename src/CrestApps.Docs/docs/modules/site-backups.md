---
sidebar_label: Site Backups
title: Site Backups
description: "Back up each child tenant by itself, restore one to a backup or to a chosen minute, and prove every week that a backup works."
---

The **Site Backups** module backs up every child tenant of a [tenant hierarchy](tenant-hierarchy.md) by itself: its database, its files and the keys of its secrets. One site can be restored while all others go on.

It works with SQLite and PostgreSQL. SQL Server isn't supported yet.

## Features

| Feature | Id | Description |
| --- | --- | --- |
| Site Backups | `CrestApps.OrchardCore.SiteBackups` | Backs up the child tenants, restores them, and tries one backup each week. Turn it on in the parent tenant. |

## Set it up

1. Mount a folder of **another server** on the host, such as a network share. A backup on the same server is lost together with the site.
2. Make a key, and keep a copy of it outside the server. Without the key no backup can be read, by anybody:

   ```bash
   openssl rand -base64 32
   ```

3. Name both in the configuration of the host. Keep the key in a secret store or an environment variable:

   ```json
   {
     "OrchardCore": {
       "CrestApps": {
         "SiteBackups": {
           "Folder": "/mnt/site-backups",
           "EncryptionKey": ""
         }
       }
     }
   }
   ```

4. With PostgreSQL, install the client tools. See [PostgreSQL](#postgresql).
5. Turn on **Site Backups** in the parent tenant, and look at **Settings** → **Site backups**. **State** says whether everything is ready.

| Key | Default | Meaning |
| --- | --- | --- |
| `Folder` | | The full path of the folder backups are kept in |
| `EncryptionKey` | | The key of new backups: 32 random bytes as base64 |
| `PreviousEncryptionKeys` | Empty | Older keys. Backups made with them can still be read. |
| `WorkFolder` | A folder in `App_Data` | Where a site is copied to before it is encrypted. What is in it is not encrypted, and it is removed afterwards. |
| `PostgreSqlToolsFolders` | Empty | Folders with the PostgreSQL programs, besides the usual places |
| `PostgreSqlArchives` | Empty | Where the log of each PostgreSQL server is kept. See [Restore to a chosen minute](#restore-to-a-chosen-minute). |
| `TimeLimit` | `06:00:00` | How long one backup or restore may take |
| `Lease` | `00:10:00` | How long a server keeps work it stopped doing before another one starts it again |

None of this can be changed on a page. Whoever chooses the folder or the key could read or lose every site.

## What is in a backup

| Part | How |
| --- | --- |
| The database | A consistent copy, made while the site is used |
| The files in the folder of the site | Media, attachments, protected files and packages. A file is stored once, by its content, so the next backup stores only new files. |
| The data protection keys | They are in the folder of the site. They read its stored passwords and tokens. |
| A manifest | The number of rows of every table, and the hash of every file |

Everything is encrypted with AES-256. The manifest is written last, so a backup that was cut off is never listed as complete.

Not in a backup:

- **Files kept elsewhere**, such as media in a cloud storage account. Use the versions and backups of that service.
- **Data protection keys kept elsewhere**, such as in Redis. Without them a restored site works, but its stored passwords for other services have to be entered again. The list of backups says when a backup has no keys.
- **Sites that share tables** by a prefix (`TablePrefixPerChild`). They can't be copied alone, and the page says so.
- **Connection strings and other secrets of the host.** A restored site gets those of its new place.

The database is copied first and the files after it. A file that disappears in between is skipped and named in the manifest.

## Schedule and retention

**Settings** → **Site backups** says how often sites are backed up (every 24 hours at first) and how long backups are kept: every backup for 2 days, one a day for 14 days, one a week for 8 weeks and one a month for 6 months.

A plan can have its own numbers, as [limits of the child](tenant-hierarchy.md#the-limits-of-a-child):

| Limit | Meaning |
| --- | --- |
| `BackupEveryHours` | The hours between two backups. `0` turns the scheduled ones off. |
| `BackupKeepDays` | The days one backup a day is kept. No backup is kept longer then. |

The newest backup of a site that exists is always kept. In a recipe, the settings are the `SiteBackupSettings` member of the `Settings` step.

## Restore a site

**Manage** → **Backups** in the list of children shows the backups of one site. **Actions** → **Restore** brings the site back to one of them.

1. The backup is decrypted into a **new** database and a **new** folder. Every row count and every file hash is compared with the manifest. People use the site meanwhile.
2. The site is stopped, moved to the new place and started. It shows its maintenance page during that time. Requests that are running get a minute to finish. When they don't, nothing is changed.
3. The site as it was is **kept**, until somebody removes it or brings it back.

When a step fails, the site goes on as before. When the server stops half way, another one, or the same one after its start, finishes the work.

The folders of the sites in `App_Data/Sites` and those of the new places in `App_Data/SitePlaces` have to be on the same volume, because they are exchanged by renaming them. Media that is a link to another disk comes back as an ordinary folder.

### What waits after a restore

A restored site knows nothing of what it did after that moment. It would send the same reminders and charge the same renewals again. So its background tasks are off until somebody has looked at the site and clicks **Let it work**. What people do on the site works all the time, including what they buy.

**Let it work** first asks every `IRestoredSiteHandler` of the site to find out what happened since:

- **Stripe** is asked for its events since that moment. Payments the site doesn't know are recorded, so a renewal that was charged isn't charged again. Stripe lists events for 30 days. After a restore to an older moment, compare the older payments yourself.
- A payment for an order or invoice that was made after the moment has nothing to belong to. It is written to the log as a warning.

When a handler fails, the site stays as it is and the page offers to try again, or to start without asking.

To take part, implement `IRestoredSiteHandler` in the module that talks to the other system:

```csharp
internal sealed class ShipmentsRestoredSiteHandler : IRestoredSiteHandler
{
    public async Task CatchUpAsync(DateTime restorePointUtc, CancellationToken cancellationToken = default)
    {
        // Ask the other system what happened since then, and record what this site doesn't know.
        // It can be called again, so skip what is already recorded. Throw when it can't be found out.
    }
}
```

### The weekly try

Each week the newest backup of one random site is restored to a scratch place, compared and removed. The site isn't touched. **Settings** → **Site backups** shows how the newest try went, and the people who manage backups get a notification when it fails. Turn it off there when your host has no room for a second copy of its largest site.

## PostgreSQL

Backups use `pg_dump` and `pg_restore`. They have to be as new as the database server, and the newest ones that are installed are found by themselves. On Debian or Ubuntu, or in a Dockerfile:

```bash
apt-get install -y postgresql-common ca-certificates
/usr/share/postgresql-common/pgdg/apt.postgresql.org.sh -y
apt-get install -y postgresql-client-17
```

A site with a database of its own (`DatabasePerChild`) gets a second database for a restore. A site with a schema (`SchemaPerChild`) gets a second database as well, with the same schema in it. The login of the [database pool](tenant-hierarchy.md#databases-and-provisioners) has to be allowed to create databases.

### Restore to a chosen minute

Between two backups, a site on PostgreSQL can be restored to any moment when the database server keeps its log. PostgreSQL recovers a whole server and never one database, so the module starts a second server for itself from a base backup, lets it read the log up to the moment, copies the one database from it and throws it away.

On the database server:

1. Turn on [continuous archiving](https://www.postgresql.org/docs/current/continuous-archiving.html), to a folder this host can read. `archive_timeout` says how much can be lost at most:

   ```ini
   wal_level = replica
   archive_mode = on
   archive_command = 'test ! -f /mnt/pg-log/%f && cp %p /mnt/pg-log/%f'
   archive_timeout = 300
   ```

2. Take a base backup in the plain format regularly, each in a folder of its own:

   ```bash
   pg_basebackup --format=plain --wal-method=none --pgdata="/mnt/pg-base/$(date +%Y%m%d)"
   ```

On this host, install the **server** programs of the same major version, such as `postgresql-17`, and turn off the server they start. Then name the folders:

```json
"PostgreSqlArchives": [
  {
    "Server": "db1.internal",
    "BaseBackupsFolder": "/mnt/pg-base",
    "LogFolder": "/mnt/pg-log"
  }
]
```

`Server` is the host as the connection strings of the sites name it, with the port when it isn't 5432. A tool that keeps the log in its own format, such as pgBackRest or WAL-G, goes in `RestoreCommand` instead of `LogFolder`.

The page of the site then has the button **Restore to a moment**. What to know:

- The `WorkFolder` needs room for the **whole** database server.
- The application must not run as `root`, because PostgreSQL refuses that.
- Servers with tablespaces are not supported, and the locales of the database server have to exist on this host.
- Files are not in the log of the database. Those of the nearest backups and of the site itself are used, chosen by when they were changed.
- After a restore the site is in a new database. Moments before the restore are then reached by bringing back the copy that was kept.

How long it takes depends on all databases of the server, not on the one site. This was measured in a container with 15 GB of memory and a local disk. Each database had 20,000 rows in the base backup and 2,000 later ones:

| Databases on the server | Size of the server | Log since the base backup | Until the site's database was restored |
| --- | --- | --- | --- |
| 5 | 119 MB | 144 MB | 0.8 seconds |
| 50 | 995 MB | 864 MB | 2.8 seconds |
| 200 | 3.9 GB | 3.3 GB | 14.9 seconds |

Measure your own server with the explicit test `PostgreSqlMomentProviderTests.Measure`. When the time is too long, spread the sites over more servers.

## Permissions

| Permission | Administrator | What it allows |
| --- | --- | --- |
| Manage site backups (`ManageSiteBackups`) | Yes | Back up and restore sites, let them work again, remove backups and kept copies, and change the settings |

The permission is a critical one: whoever has it can bring any site back to an earlier state. Every restore, release and removal is in the [audit trail](tenant-hierarchy.md#activity-in-the-audit-trail) of the parent.

## Telemetry

The meter and activity source `CrestApps.OrchardCore.SiteBackups` has `crestapps.site_backups.backup.duration`, `crestapps.site_backups.restore.duration` (tagged with `kind`) and `crestapps.site_backups.stored`. Failures have the tag `reason`. Alert on `outcome` = `error`. See [Observability](../observability.md).

## Troubleshooting

- **The folder holds no backups although there should be some.** The share isn't mounted. Nothing is written into the empty folder, so the disk of the server doesn't fill up. Mount the share again.
- **A part of the backup is missing, cut off or changed.** It is refused. Use another backup, and find out what changed the folder. The same is said when the key was changed: put the old one in `PreviousEncryptionKeys`.
- **The site has another kind of database than when the backup was taken.** A restore needs the same kind of database, and the same schema.
- **The log of the database server doesn't reach this moment.** The log is copied when a file of it is full or after `archive_timeout`. Wait a few minutes.
- **The site was restored, but it couldn't be started.** Resume it from the list of children. The log of the server says why it failed.

## Related

- [Tenant Hierarchy](tenant-hierarchy.md)
- [Site Limits](site-limits.md)
- In the User Manual: [Site Backups](../user-manual/administration/site-backups.md)
