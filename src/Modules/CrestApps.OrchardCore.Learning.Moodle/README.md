# CrestApps.OrchardCore.Learning.Moodle

Moves courses from Moodle to CrestApps Learning. It is the one home of everything that reads Moodle; Learning, Learning Assessments and Learning Packages know nothing about it.

- **Learning Moodle Import** reads Moodle course backups (`.mbz`, zip or tar.gz) through Bulk Import on the Course type: the course with its dates, enrolment and completion, its sections, and an item for each SCORM package, quiz, feedback, choice, assignment, file, link and page. Whatever it can't bring over is a failed row with the reason, and importing a course again updates it.
- **Move from Moodle** moves a whole site from a package that the Moodle exporter (`utilities/CrestApps.OrchardCore.MoodleExporter`) writes, or from backups made with people: users, roles, groups, categories, courses, enrolments, completions, grades, attempts, submitted work, certificates, skills and learning paths, with a dry run, a report of every record, a comparison with Moodle and a signature at the end. Nobody is told of anything while it runs. Afterwards the people are invited by email, at a planned time and pace, and may keep the password they had in Moodle.
- **Moodle Archive** keeps forum topics, glossaries, wikis, databases, books, lessons and folders to be read and searched by the staff of their course. It works without the move once the move is done.
- **Moodle Addresses** leads the old addresses of a moved site to their new pages, or explains why there is none.
- Backups are untrusted files: safe archive rules, size limits (`CrestApps:Learning:MoodleImport`), no DTDs, and enrolment keys and quiz passwords are never imported.
- It is checked against backups made by real Moodle 4.1, 4.5 and 5.3 sites (`tests/moodle-lab`).

See the [Learning Moodle documentation](https://orchardcore.crestapps.com/docs/modules/learning-moodle).
