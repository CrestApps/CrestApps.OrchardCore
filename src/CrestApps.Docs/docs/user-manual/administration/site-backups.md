---
sidebar_label: Site Backups
title: Site Backups
description: Back up the sites your organization runs for others, restore one of them after a mistake, and let it work again.
technical_manual:
  - modules/site-backups
---

When you run sites for other people, each of them is backed up by itself. You can take a backup before a large change, and bring one site back without touching the others.

| | |
| --- | --- |
| **Menu** | **Child tenants** → **All child tenants** → **Actions** → **Backups**; **Settings** → **Site backups** |
| **Permission** | Manage site backups |
| **Feature** | Site Backups |

<AskYourAdmin />

## See the backups of a site

Open **Child tenants** → **All child tenants**. Each row says when the site was last backed up, and warns when a backup failed or is late. Choose **Actions** → **Backups** for the list.

Each backup shows when it was taken, its size, the number of files, and who asked for it or that the schedule did.

To take one now, click **Back up now**. People can use the site meanwhile, and the page shows when the backup is complete.

## Restore a site

Restoring takes the **whole** site back in time. Sign-ups, course results, orders, content and settings from after that moment are not in the restored site. When only one page or course was deleted, look for it in the site first.

1. Open the backups of the site.
2. Choose **Actions** → **Restore** next to the backup from before things went wrong. When your server supports it, there is also the button **Restore to a moment**, where you enter a date and a time.
3. Read what will happen, and click **Restore**.

The page shows how far the restore is. People can use the site until its copy is ready. Then it shows its maintenance page for a few seconds. When something goes wrong, the site goes on as before and the page says why.

## Look at the site, then let it work

A restored site doesn't know what it did after the moment it was restored to. So it sends no reminders, charges nobody and calls no other services by itself until you say so.

1. Click **Open the site** and look around. Is everything there that you expect?
2. Click **Let it work**. The site first asks its payment provider what was paid since then, so nobody is charged twice.

When the provider can't be reached, click **Try again** later. **Let it work without asking the provider** is for when you have compared the payments yourself.

When the moment is more than 30 days ago, compare the older payments first. Payment providers don't list them.

## The site as it was before

The site as it was before the restore is kept under **Kept from before a restore**.

- **Bring it back** exchanges the two again, for example when you chose the wrong backup.
- **Remove** deletes it for good. It takes as much room as the site did, so remove it once you are sure.

## Decide how often sites are backed up

Open **Settings** → **Site backups**.

| Setting | What it does |
| --- | --- |
| **Back up every (hours)** | How much work a site loses at most. 24 is once a day, and 0 turns the scheduled backups off. |
| **Keep every backup for (days)** | After these days, only one backup of each day is kept |
| **Then one a day for (days)** | After these days, only one of each week |
| **Then one a week for (weeks)** | After these weeks, only one of each month |
| **Then one a month for (months)** | Older ones are removed |
| **Restore one site to a scratch place each week** | Tries the newest backup of a random site, compares it and removes the copy. You are told when it fails. |

A plan can have its own numbers. The page of the site then says **Its plan says so.**

## Troubleshooting

- **No backups can be taken now.** The page says why. It is something on the server, so ask the person who runs it.
- **The site was busy for more than a minute.** Nothing was changed. Try again at a quieter time.
- **Back up now is grey.** A backup or a restore of the site is running, or no backups can be taken now.
- **A backup has no keys for the site's secrets.** After a restore, passwords for other services, such as the payment provider, may have to be entered again.
- **The site is suspended after a restore.** It was suspended before. Resume it from the list, and then let it work.
