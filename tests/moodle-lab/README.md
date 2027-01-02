# The Moodle test lab

Real Moodle sites with made-up people, courses and records. The importer of courses and the move of a whole Moodle site are tested against what these sites write, not against what somebody thinks Moodle writes.

Nothing here comes from a site that people use. Never add a backup, a package, a name or a count of a real Moodle site to this repository.

## Use it

You need Docker, about 2 GB of disk and a connection to `packaging.moodle.org` for the first run.

```bash
./lab.sh up 4.5                    # installs Moodle 4.5, fills it, backs up its courses, and leaves it running
./lab.sh up 5.3 --db postgres      # the same version on the other database
./lab.sh up 4.1 --prefix abc_      # another table prefix
./lab.sh export 4.5                # makes a package of the whole running site with the exporter
./lab.sh week 5.3                  # adds a week of activity, and makes the next package with only the new files
./lab.sh shell 4.5                 # a shell in the Moodle container
./lab.sh down 4.5                  # removes the site (give the same --db as with "up")
./lab.sh all                       # every version, one after another
```

A run takes about a minute. Its results are in `output/<version>-<database>/`, which Git ignores:

| File | Holds |
| --- | --- |
| `<course>.mbz` | A backup of each course with its people and their records, made by Moodle's own backup |
| `answers.json` | Every record a move has to carry, with names instead of ids |
| `install.log` | What Moodle's installer said |

`lab.sh` compares `answers.json` with `expected.json` and fails when they differ. One file serves every version and database, because the sites hold the same records. After a wanted change of the seed, run one version, read the difference, copy its `answers.json` over `expected.json`, and run the other versions.

| Moodle | PHP | Default database |
| --- | --- | --- |
| 4.1 | 8.1 | MariaDB 10.11 |
| 4.5 | 8.3 | PostgreSQL 17 |
| 5.3 | 8.4 | MariaDB 11.4 |

The newest release of each version is downloaded once into `~/.cache/crestapps-moodle-lab` (or `$MOODLE_LAB_CACHE`). Delete a folder there to get a newer one.

`site-packages/<version>` has the packages of the three sites, made by `./lab.sh export`. The exporter runs inside Moodle's container as the web server's user, with a database account that can only read. `databases/4.5-postgres.sql.gz` has the tables the exporter reads, from the 4.5 site, without its settings and with the hashes of passwords replaced, for the tests that run the exporter without Docker.

`seed/week.php` is what happens in that week: somebody joins and takes the quiz, somebody gets another name, leaves a cohort or a course, one page and one question are corrected, one page is new and one link is deleted, and work is handed in and graded. `site-packages/5.3-week` has the package made after it from the site of `site-packages/5.3`, so export and week have to run on one site, one after the other.

`MoodleCutOverRehearsalTests` does the whole cut-over against a lab site that runs and was exported once: set `CRESTAPPS_TEST_MOODLE_LAB` to its container, such as `moodle-lab-53-mariadb-moodle-1`. It leaves the site as it was.

`check_report.py` checks the list of records a move downloads against the backups, without sharing code with the product: every record of Moodle has to be in it exactly once.

```bash
python3 -I tests/moodle-lab/check_report.py records.csv backups/5.3/*.mbz
```

## What is in it

`seed/seed.php` makes the records through Moodle's own API and test generator, so the same script runs on every version. Dates count from 1 January 2025.

- **People:** 12 people with profile fields, among them one with a name in Chinese characters, a suspended one, a deleted one, one who signs in through LDAP, and two who share an e-mail address in different capitals.
- **Roles:** a site manager, teachers, a teacher for a whole category, and a role the site made itself.
- **Forklift basics:** a page, a quiz, an assignment, a SCORM package, two feedback forms, a choice, a forum, a glossary, a link, a label and a hidden page. Somebody has two enrolment methods, one is suspended in the course, one's period has ended. The quiz has an open attempt, and a question that was edited after the attempts.
- **Fire safety:** a weighted course total, a category that drops its lowest grade, a grade by scale, a grade and a course total changed by hand, and a grade left out of the total.
- **Every activity** has one of each other activity and question type: a book, a folder, a file, a lesson, a wiki, a database, a workshop, an outside tool, and a quiz with a random question.
- **Next year's course** is hidden. **A second "Forklift basics"** in another category tracks no completion.
- **A course with subsections** is in the backups of the versions that have them (4.5 and later), and left out of `answers.json`.
- **Everywhere:** completions, competencies with plans and templates, a badge, certificates, groups, and cohorts with cohort enrolment.

The custom certificate plug-in does not come with Moodle. Where it is missing, the seed makes its two tables with the columns a move reads, so its records are there but its activity is not in the backups.
