---
sidebar_label: Moving from Another PSA
title: Moving from another PSA
description: Bring your accounts, contacts, assets, agreements, open tickets and rate cards over from the system you used before, one spreadsheet at a time.
technical_manual:
  - modules/professional-services-migration
---

When you move your service desk from another system, you bring its records over with spreadsheets: export each list from the old system, copy the columns into the matching sample file, and import it. The professional services site ships a sample file for each list, with the columns its import reads.

| | |
| --- | --- |
| **Menu** | **Settings** → **Professional services** → **Get started** for the sample files; **Content** → **Import** to load them |
| **Permission** | **Import content items from file** for accounts and contacts; **Manage assets**, **Manage agreements with accounts**, **Manage ticket settings** and **Manage work roles and rate cards** for the other lists |
| **Feature** | Professional Services and Content Transfer (the Professional Services recipe turns both on); CRM for contacts |

<AskYourAdmin />

## Get the sample files

Go to **Settings** → **Professional services** → **Get started**. The **Moving from another system** card has one sample file per list. Each file is a CSV file whose first row names the columns and whose next rows are made-up examples. Replace the examples with your own rows and keep the first row.

## Load the files in order

Each file names records that an earlier file created, by their name. Load them in this order:

| Order | File | What it creates | Import |
| --- | --- | --- | --- |
| 1 | **Accounts** | The businesses you serve. | **Account** |
| 2 | **Contacts** | The people at each account. The **Account** column names the account. | **Contact** |
| 3 | **Assets** | The devices you look after: workstations, servers, network devices. | **Assets** |
| 4 | **Agreements and entitlements** | Each customer's agreement with the hours, money or incidents it includes. | **Agreements** |
| 5 | **Open tickets** | The tickets still open in the old system. | **Open tickets** |
| 6 | **Rate cards** | A customer's own rates, when they differ from your standard rates. | **Rate cards** |

To load a file, open **Content** → **Import**, click **Import**, pick the list from the table above, choose your file and click **Upload**. The import runs in the background; see [Bulk Import and Export](../administration/import-and-export.md) to follow it and download the rows that failed.

A row that can't be saved fails with its reason, for example *No account is named Contoso*, and the other rows still import. Fix the failed rows and import just those again.

## What each file holds

### Assets

| Column | What it holds |
| --- | --- |
| **ExternalId** | The asset's id in the old system. Importing the file again updates the assets that have one, instead of adding them twice. |
| **Name** | The asset's name, such as its host name. Required. |
| **AssetType** | The asset type, by name. The Professional Services recipe adds **Workstation**, **Server**, **Network device**, **Printer** and **Mobile device**; add others under **Assets** → **Asset types** first. Required. |
| **Account** | The account that owns it. Empty means one of your own assets. |
| **SerialNumber**, **Manufacturer**, **Model** | What is printed on the device. |
| **Status** | **Active**, **InService**, **OutOfService** or **Retired**. Empty means **Active**. |
| **InstallDate**, **WarrantyEnd**, **WarrantyProvider** | When it was installed, when its warranty ends (year-month-day) and who gives the warranty. |

### Agreements and entitlements

One row per entitlement. Rows with the same **Agreement** and **Account** make one agreement.

| Column | What it holds |
| --- | --- |
| **Agreement** | The agreement's name. Required. |
| **Account** | The customer's account. Required. |
| **Type** | An agreement type, by name. Its terms fill in what the row leaves out. |
| **Kind** | **RecurringService**, **BlockHours**, **Retainer**, **PerIncident**, **TimeAndMaterials**, **FixedPrice** or **Umbrella**. |
| **StartDate**, **EndDate** | When the agreement starts and ends (year-month-day). |
| **Currency**, **TimeZone** | The agreement's currency, such as USD, and the time zone its periods follow. Empty uses the site's time zone. |
| **Status** | **Active** starts the agreement once it is imported; **Draft** keeps it as a draft. Empty means **Active**. |
| **Entitlement** | What this row includes, such as *Remote support hours*. |
| **EntitlementKind** | **Hours**, **Money**, **Incidents** or **Unlimited**. |
| **Amount** | How many hours, how much money or how many incidents. |
| **Period** | **Month**, **Quarter**, **Year** or **Term** (once for the whole agreement). Empty means **Month**. |
| **Rollover** | **Carry** keeps what is left for the next period; **None** lets it expire. |
| **OverageRate** | The hourly rate for work past the entitlement. |

What the old system already used up isn't imported: the new agreement starts each entitlement full.

### Open tickets

| Column | What it holds |
| --- | --- |
| **ExternalId** | The ticket's number in the old system. It starts the ticket's first reply, so people can find it. An import that stops and resumes, or the same file uploaded again, skips the tickets added before: those with the same number and subject. To fix failed rows, correct them and upload the file again. A row without a number is added on every upload. |
| **Subject** | The ticket's subject. Required. |
| **Description** | What was asked. |
| **Type** | **Incident**, **ServiceRequest**, **Problem** or another ticket type. Empty uses the default. |
| **Desk**, **Priority** | The desk and priority, by name. Empty lets the ticket type and desk choose. |
| **Account** | The account the ticket is for. |
| **RequesterName**, **RequesterEmail** | The person who asked. |
| **Assignee** | The user name or e-mail address of the agent it is assigned to. |

Imported tickets are new tickets on your site: each gets a ticket number and starts its service level clock when it is imported. Nobody is e-mailed about them. Close the tickets you finish in the old system before you move, and import only those still open.

### Accounts, contacts and rate cards

The **Accounts** and **Contacts** files are content imports: the columns are listed on the import page, and the **Account** column of the contacts file names each person's account. The **Rate cards** file has one row per rate: the first row of a card names the card, its currency, its account and its default rate, and the next rows add one rate each for a work role or a time stage. See [Rates](../administration/rates.md).

## Tips

- Import a few rows first and check them before you import everything.
- Names must match exactly, apart from capital letters. When two accounts share a name, put the account's id in the **Account** column instead.
- Keep the old system's ids in the **ExternalId** columns. Importing the assets file again updates the assets that have one, and an agreement already imported is updated while it is a draft. A ticket already imported, with the same number and subject, is passed over and keeps what was done on it since.
