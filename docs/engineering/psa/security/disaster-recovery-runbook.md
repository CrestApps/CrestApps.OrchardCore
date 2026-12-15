# PSA disaster recovery: point-in-time restore of one tenant

WP16-T05 (guide section 20, plan section 23).

> **Not executed.** This runbook has not been rehearsed against any environment. The RPO and RTO below are targets, not measured results. The "Drill record" section is empty until the first drill. Do not cite this document as evidence that recovery works.

## Targets

| Target | Value | Meaning |
| --- | --- | --- |
| RPO (recovery point objective) | 15 minutes | At most 15 minutes of committed changes of one tenant may be lost |
| RTO (recovery time objective) | 4 hours | From declaring the incident to the tenant serving users again, smoke tests passed |

The scenario is the one a single customer most often needs: **one tenant's data is damaged** (a bad import, a mistaken bulk change, a faulty migration, a compromised administrator account) while the host and the other tenants are fine. A whole-region outage is handled by the hosting failover plan, not here.

## What makes up a tenant

| Part | Where it lives | How it is recovered |
| --- | --- | --- |
| Records (YesSql documents and index tables) | The tenant's database on Azure SQL or SQL Server; either its own database, or a shared database with the tenant's table prefix | Point-in-time restore (this runbook) |
| Shell settings (connection string, table prefix, features state) | `App_Data/Sites/<tenant>/appsettings.json` and `App_Data/tenants.json`, or the Azure shells configuration container | Kept by the host; only the connection string may change during a restore. Never delete `App_Data` |
| Data Protection keys | The host's key ring (Azure Blob with Key Vault wrapping, or `App_Data/Sites/<tenant>/DataProtection-Keys`) | Must be the same keys as before the incident, or every protected secret (connection credentials, webhook keys, OAuth tokens) becomes unreadable. Keys are never restored to an older point; keep them with versioning and soft delete |
| Media and attachments | Azure Blob Storage (media container, attachments container) or `App_Data` | Blob point-in-time restore or soft delete for the same window |
| Search indexes | Elasticsearch or Azure AI Search | Rebuilt from the records after the restore |
| Caches and locks | Redis | Flushed for the tenant; rebuilt on demand |
| Audit Trail | Same database as the records | Comes back with the restore; events after the restore point are lost with the rest |

## Prerequisites (check before you need them)

1. **Database per tenant for PSA tenants.** A tenant with its own database can be restored without touching any other tenant. A tenant in a shared database needs the table-copy procedure below, which is slower and riskier. New PSA tenants should get their own database.
2. **Backups.** Azure SQL keeps automatic backups with point-in-time restore (full weekly, differential every 12 to 24 hours, log every 5 to 10 minutes). Retention at least 14 days. For SQL Server outside Azure: full recovery model, log backups at least every 10 minutes, copied off the server.
3. **Blob storage.** Versioning, soft delete (14 days) and point-in-time restore turned on for the media and attachments containers; versioning and soft delete on the Data Protection key container.
4. **Access.** The on-call engineer has rights to restore databases, change the tenant's shell settings and restart the app, granted through just-in-time elevation, and can reach this runbook offline.
5. **Heartbeat.** The RPO measurement below needs a heartbeat: a scheduled task that writes the current time into a small record of every PSA tenant every minute. *Not built yet* (follow-up), so the first drill measures RPO from the last Audit Trail event instead.

## Procedure

Times in commands are UTC because the database tools take UTC. Convert the restore point from the site's time zone first.

### 1. Declare and contain (target: 15 minutes)

1. Open an incident, note the time (start of the RTO clock) and the tenant name.
2. Decide the restore point: the last moment the data was known good (for example just before the bad import, from the Audit Trail or the import's run history).
3. Put the tenant in maintenance: disable the tenant from the host's Tenants page, or turn on a maintenance page for its host name. This stops new writes that would be lost anyway.
4. Pause outbound integrations for the tenant (accounting sync, RMM sync, e-mail sending) so the restored tenant does not resend or re-sync work.

### 2. Restore the database to a new database (target: 1 to 2 hours, depends on size)

**Azure SQL, tenant with its own database**

```bash
az sql db restore \
  --resource-group <rg> --server <server> \
  --name <tenant-db> \
  --dest-name <tenant-db>-restored-<yyyyMMddHHmm> \
  --time "<restore point, UTC, ISO 8601>"
```

Wait for the restore to finish (`az sql db show ... --query status`). Never restore over the damaged database: keep it for investigation and as a fallback.

**SQL Server outside Azure**

```sql
RESTORE DATABASE [<tenant-db>-restored] FROM DISK = N'<full>.bak'
  WITH MOVE ..., NORECOVERY;
RESTORE DATABASE [<tenant-db>-restored] FROM DISK = N'<differential>.bak' WITH NORECOVERY;
RESTORE LOG [<tenant-db>-restored] FROM DISK = N'<log>.trn'
  WITH STOPAT = N'<restore point>', RECOVERY;
```

**Tenant in a shared database (table prefix)**

1. Restore the shared database to a new database as above.
2. In the restored copy, list the tenant's tables: every table whose name starts with `<prefix>_`.
3. With the tenant still disabled, copy those tables over the live ones inside one transaction (rename the live tables to `<prefix>_damaged_*` first, then `SELECT INTO` or bulk copy from the restored copy, then recreate indexes and foreign keys from the restored copy's script). Other tenants' tables are never touched.
4. Keep the renamed damaged tables until the incident is closed.

### 3. Point the tenant at the restored data (target: 15 minutes)

1. For a database-per-tenant restore, change the tenant's connection string in its shell settings to the restored database (or rename databases: damaged to `-damaged`, restored to the original name, which keeps the shell settings unchanged).
2. Check the Data Protection keys are the current ones (no restore of the key container).
3. Restore media and attachment blobs to the same point if they were damaged (`az storage blob restore` with the same UTC time); otherwise leave them, since records point at files by id.

### 4. Bring the tenant back (target: 30 minutes)

1. Enable the tenant (or remove the maintenance page). Orchard Core reloads the shell; migrations run if the restored database is behind the code.
2. Flush the tenant's Redis keys and release the shell if the app runs on several instances.
3. Rebuild search indexes from the admin search pages.
4. Smoke test as the PSA Administrator and as one portal user: sign in; open tickets, an agreement, a project, an invoice; create and delete a test ticket; open the Audit Trail and the Access Review.
5. Resume integrations one at a time, checking the accounting sync log and the RMM inbox for repeats (both are idempotent by design; see the [billing](threat-model-billing-and-accounting.md) and [integrations](threat-model-integrations.md) models).
6. Note the time: end of the RTO clock.

### 5. After

1. Tell the customer what was lost (changes between the restore point and the incident) and what they must re-enter.
2. Keep the damaged database or tables for the investigation, then drop them after the agreed retention.
3. Write the drill or incident record below.

## Measuring RPO and RTO

| Measure | How | Pass |
| --- | --- | --- |
| RPO, backup side | Azure portal or `az sql db show --query earliestRestoreDate` plus the log backup interval; for SQL Server, the age of the newest log backup at any time | Newest restorable point is never older than 15 minutes |
| RPO, drill | Before the drill, note the newest heartbeat (or Audit Trail event) of the tenant; simulate the incident; after the restore to "now", read the newest heartbeat in the restored database. RPO = incident time minus newest restored heartbeat | ≤ 15 minutes |
| RTO, drill | Incident declared (step 1.1) to smoke tests passed (step 4.6), timed by the incident record | ≤ 4 hours |
| Data correctness | Row counts of the main tables (tickets, time entries, invoices, agreements) and the PSA golden fixture report totals compared before and after on a staging copy | Equal up to the restore point |

Run a drill at least twice a year and after any change to hosting, database layout or backup settings. Run it on staging with a copy of a real-sized tenant; never on production.

## Drill record

| Date | Environment | Tenant size | Restore type | Measured RPO | Measured RTO | Problems | Follow-ups |
| --- | --- | --- | --- | --- | --- | --- | --- |
| — | *No drill yet: this runbook has not been executed.* | | | | | | |

## Readiness checklist

- [ ] PSA tenants have their own database
- [ ] Point-in-time backup retention ≥ 14 days confirmed on every PSA database
- [ ] Blob versioning, soft delete and point-in-time restore on media, attachments and key containers
- [ ] On-call engineers have restore rights through just-in-time elevation
- [ ] Heartbeat task built (follow-up) or the Audit Trail fallback agreed
- [ ] First drill run on staging and recorded above
- [ ] Backup and restore logs exported for reviewers (see [evidence-exports.md](evidence-exports.md))
