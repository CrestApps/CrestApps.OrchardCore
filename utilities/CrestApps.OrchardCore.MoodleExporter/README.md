# Moodle exporter

`moodle-exporter` writes a whole Moodle site into a package for **Move from Moodle**: its people with their roles and cohorts, every course with its backup, all records (enrollments, completions, grades, attempts, submissions, certificates, badges, competencies and plans), and the files people handed in.

It is one file with nothing to install beside it, and it only reads. It needs a database account that can do nothing but `SELECT`, never writes to Moodle's tables or files, and sends nothing anywhere. The package stays on your disk until you upload it.

It reads Moodle 4.1 to 5.3 (tested with 4.1, 4.5 and 5.3) on MySQL, MariaDB and PostgreSQL. It also tries 3.9 to 4.0, and lists what such a version has and it doesn't know. Moodle on SQL Server or Oracle isn't supported.

## Build it

```bash
dotnet publish utilities/CrestApps.OrchardCore.MoodleExporter -c Release -r linux-x64 -o exporter
```

Use `linux-arm64` or `win-x64` for other machines.

## Export a site with access to its server

1. Copy `moodle-exporter` to the Moodle server, outside the folder the web server shows to the world.
2. Make a database account that can only read. On MySQL or MariaDB:

   ```sql
   CREATE USER 'moodle_reader'@'localhost' IDENTIFIED BY 'a-long-password';
   GRANT SELECT ON moodle.* TO 'moodle_reader'@'localhost';
   ```

   Without one, the exporter uses the account of `config.php`. It still only reads.
3. See what would be exported. Run it as the account of the web server, because Moodle's own backup command runs inside:

   ```bash
   sudo -u www-data ./moodle-exporter --moodle /var/www/moodle --preview
   ```

4. Make the package, in a folder outside the web site with room for about twice the size of all courses:

   ```bash
   sudo -u www-data ./moodle-exporter --moodle /var/www/moodle --output /srv/moodle-package --encrypt
   ```

5. Upload the `.moodle.json` file and every `.moodle.vol` file on **Learning** → **Move from Moodle**. Keep the `.files.txt` file: a later package needs it.

`config.php` is read as text and never run. Where it computes a value, such as `getenv('DB_HOST')`, the exporter asks for it or takes it as an option (`--db-host`, `--db-name`, `--db-user`, `--db-prefix`, `--data`, `--url`).

**It was stopped.** Run the same command again. Courses and volumes that are complete stay; the records are read again, so that all of them are of one moment.

**The site is in use.** `--pause 10` waits ten seconds between two courses. For the final package put Moodle into maintenance mode, so nothing changes between the courses and the records.

**A later package.** `--after /srv/moodle-package/<package>.moodle.json` leaves out the files the earlier package has. Write it to another folder. Upload it to the same move.

## Leave something out

| Option | Leaves out |
| --- | --- |
| `--courses 12,15` or `--without-courses 40` | Other courses, or these, with everything in them |
| `--active-since 2024-01-31` | People who haven't been on the site since, and their records. What they wrote in forums, wikis, glossaries and databases stays, without their name, because others replied to it. |
| `--no-files` | What people handed in, attached or uploaded. The files of the courses themselves stay in their backups. |

Passwords are left out unless you add `--passwords`, which needs `--encrypt`. Only their hashes are exported, so nobody can read them. When `config.php` has `$CFG->passwordpeppers`, the exporter says so and leaves the peppers out: enter them on the page of the move. Never exported are the keys of courses and groups, the secrets of outside tools, the evidence files of competencies, and who wrote an anonymous reply to a feedback form. The front page is not a course, so its activities stay behind.

Activities, courses, files and columns the exporter could not read are named at the end, and the exit code is then 2.

## Export a site without access to its server

A hoster can often give you a copy of the database and of the `moodledata` folder, but no command line.

1. Make the course backups on Moodle's pages (**Course reuse** → **Backup**), with people or without, and put all `.mbz` files in one folder. An administrator can have Moodle make them all at night: **Site administration** → **Courses** → **Backups** → **Automated backup setup**.
2. Ask for a dump of the database and a copy of `moodledata/filedir`.
3. Restore the dump into a database on your own computer. It needs the same kind of database, so MySQL or MariaDB for one of those and PostgreSQL for PostgreSQL.
4. Run the exporter there:

   ```bash
   ./moodle-exporter --db-type mariadb --db-host localhost --db-name moodle --db-user root --db-prefix mdl_ \
     --url https://moodle.example.com --data ./moodledata --backups ./course-backups --output ./package --encrypt
   ```

Without a copy of `moodledata`, add `--no-files`. A course without a backup is named at the end: its records are in the package, and its content is not. Delete the database and the copies when the move is signed off.

## For developers

- `Tables/ExportedTables.*.cs` names every table and column. A new column of Moodle goes there, into `Columns` or `Skipped`.
- The format is described in [`docs/engineering/learning/moodle-site-package.md`](../../docs/engineering/learning/moodle-site-package.md).
- `tests/moodle-lab/lab.sh export 4.5` runs the exporter inside a real Moodle with an account that can only read, and keeps the package for the tests.
- `MoodleExporterTests` runs it against a copy of that database on PostgreSQL. Set `CRESTAPPS_TEST_POSTGRES_CONNECTION`.
