# The package of a Moodle site

A package holds what the move of a whole Moodle site needs: its people and records, its courses, and the files people handed in. The exporter (`utilities/CrestApps.OrchardCore.MoodleExporter`) writes it beside Moodle, and **Move from Moodle** reads it. This page describes version 1 of the format. Item 05-P5-2 of the [plan](../big-bets/05-training-business-and-moodle-mover.md) asked for it.

The code is in `CrestApps.OrchardCore.Learning.Moodle.SitePackages.Core`. It references nothing else, so the exporter stays one small file. Everything that reads a package for a move is in `CrestApps.OrchardCore.Learning.Moodle.Core` (`MoodleSitePackageArchive`, `MoodleSitePackageRecordSource`).

## Files

| File | Holds |
| --- | --- |
| `<package>.moodle.json` | The manifest. It is written last, so a package without it isn't complete. |
| `<package>-0001.moodle.vol`, `-0002`, … | The volumes, each at most 1 GB |
| `<package>.files.txt` | The hashes of the files the package has. It stays with who made the package and is never uploaded; a later package needs it. |

The name of a package is `moodle-<first 8 characters of the site's identifier hash>-<UTC time>`.

Read one after the other, the volumes are one gzip-compressed tar archive with these parts, in this order:

| Part | Holds |
| --- | --- |
| `records/<table>.jsonl` | The rows of a table, one JSON object a line |
| `courses/<id>.mbz` | The backup of a course, made by Moodle's own backup command |
| `files/<first two characters>/<hash>` | A file, under the SHA-1 hash Moodle keeps it by |

The tar entries have no time and no owner, so the same parts always give the same bytes. That is what lets a stopped export go on after the last volume it completed.

## Manifest

[`moodle-site-package.schema.json`](moodle-site-package.schema.json) is the schema. The manifest is readable without a passphrase, so nothing in it is about a person: it has the address and release of the Moodle, the names of the courses, the number of rows of each table, and the size and SHA-256 hash of each volume.

`site.identifierHash` is the same MD5 hash Moodle writes into its course backups (`original_site_identifier_hash`). It gives the package and the course backups of one site the same key, so a move can begin with one and go on with the other.

A reader refuses a `version` it doesn't know and says so, before it looks at anything else. A change that an older reader would misread needs a new version; a new property that it can ignore doesn't.

## Rows

- Every value is a string, as Moodle's own backups have it. Numbers keep the digits the database gives (`87.50000`), and times are seconds since 1970. A value that is null is left out.
- `id` is the id of the row. Three tables use a joined key instead, because backups don't have their ids: `competency_coursecomp` (`course:competency`), `competency_usercompcourse` (`course:person:competency`) and `question_attempt_step_data` (`step:name`). The text of a submission has the id of its submission, and the comment on a grade the id of its grade.
- Columns that Moodle keeps in another table are added where a row can't be understood without them: `courseid` and `coursemoduleid` for what belongs to an activity, `contextlevel` and `instanceid` for roles and files, `modulename` and `name` for an activity, `shortname` for a profile field.
- Rows that belong to other rows come in the order of those, such as the steps of a question after the attempts they are part of. Readers depend on it: they read the tables side by side and never hold one in memory.
- The tracks of SCORM packages are in `scorm_scoes_track` for every version, although Moodle 4.3 cut that table into three.

`ExportedTables` names every table and column. What a Moodle has and it doesn't name is listed in the manifest (`unknownColumns`) and never exported by accident.

These never leave Moodle: keys of courses and groups, passwords of lessons, secrets of outside tools and meetings, the second factor and the last address of a person, and who wrote an anonymous reply to a feedback form (`userid` is 0). Of a quiz only is said whether it has a password. The evidence files of competencies and the texts of messages and blogs stay behind; their rows are counted.

The hash of a person's password is a column of `user` only when the exporter is told to, and then the package has to be encrypted.

## Encryption

Each volume is encrypted by itself, so an upload can be checked volume by volume.

1. The passphrase gives a key with PBKDF2-SHA256, 600,000 rounds and a salt of 16 bytes (`encryption.iterations` and `encryption.salt`). `encryption.check` tells whether a passphrase is right, and nothing else.
2. Each volume begins with a salt of 16 bytes of its own. HKDF-SHA256 makes the key of the volume from it, the name of the package and the number of the volume. A volume of another package, or in another place, can't be decrypted.
3. The rest are chunks of 256 KB, each encrypted with AES-256-GCM and followed by its tag of 16 bytes. The number of the chunk is the nonce, and whether it is the last one is authenticated, so a volume can't be cut at the end of a chunk.

## Later packages

A later package has all records and course backups again, and only the files the earlier ones don't have. `basedOn` names those, the newest first. The reader looks for a file in the package itself, then in each of them, then in the course backups.

## Reading one safely

A package is a file somebody uploads, so the reader believes nothing in it:

- The names, sizes and hashes in the manifest are checked before they are used. The rounds of the passphrase have an upper limit too.
- A volume that is missing, in the wrong place, cut off, changed or too long is refused with its name.
- The archive is extracted with `PackageArchiveExtractor`, which refuses paths that leave the folder, links, duplicates and more than the limits of `MoodleSitePackageLimits`. A part with any other name than those above is refused too.
- A course backup inside is extracted when it is needed, with the limits of every other course backup.

## Packages for tests

`tests/moodle-lab/site-packages` has the packages of the test lab's three sites. `./lab.sh export 4.5` makes one again. `SitePackageTestPackage` writes a small one by hand. Never add a package of a real site.
