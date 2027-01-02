---
sidebar_label: Learning Moodle
title: Learning Moodle
description: "Moves courses, people and learning records from Moodle course backups (.mbz), with a report and a comparison."
user_manual:
  - user-manual/learning/moodle-import
  - user-manual/learning/move-from-moodle
---

**Learning Moodle** (`CrestApps.OrchardCore.Learning.Moodle`, with `Learning.Moodle.Abstractions` and `Learning.Moodle.Core`) is the one home of everything that reads Moodle. It builds on [Learning](learning.md), [Learning Assessments](learning-assessments.md), [Learning Packages](learning-packages.md) and [Content Transfer](content-transfer.md), and none of them knows about Moodle.

## Features

| Feature | Id | Adds |
| --- | --- | --- |
| Learning Moodle Import | `CrestApps.OrchardCore.Learning.Assessments.MoodleImport` | Imports Moodle course backups as courses through Content Transfer. |
| Move from Moodle | `CrestApps.OrchardCore.Learning.Moodle.Move` | Moves people, roles, courses, enrolments, completions and grades from backups made with people, with a report and a comparison. Depends on Learning Moodle Import, Moodle Archive and Import Ledger. |
| Moodle Addresses | `CrestApps.OrchardCore.Learning.Moodle.Addresses` | Leads the old addresses of a moved Moodle site to their new pages, or explains. Depends on Move from Moodle. |
| Moodle Archive | `CrestApps.OrchardCore.Learning.Moodle.Archive` | Shows the staff of a course what was kept of its Moodle course: forum topics, glossaries, wikis, databases, books, lessons and folders. It can stay on when the move is done and its feature is turned off. |

## Supported versions

The import is checked against backups that real Moodle 4.1, 4.5 and 5.3 sites made, kept with the test lab in `tests/moodle-lab`. Backups of other Moodle 3.x, 4.x and 5.x versions have the same layout and are read the same way.

## Course backup import

The **Learning Moodle Import** feature (`CrestApps.OrchardCore.Learning.Assessments.MoodleImport`, an id it keeps from when it was part of Learning Assessments; depends on Learning Assessments, Learning SCORM Packages, Course Categories, Content Transfer and Media) imports Moodle course backups (`.mbz`) as courses. It is a [Content Transfer](content-transfer.md) file format (`MoodleFileFormatProvider`), import only, offered on the import page of the **Course** type: one backup is one course, with the same background import, progress, failed rows and permissions as a spreadsheet. Its rows may be of the Course, Learning package, Quiz, File lesson, Link lesson, Page lesson and Text types, and, while their features are on, Coursework, Feedback survey and Choice (`MoodleRowTypeProvider`, which offers a type only while its course item kind is registered); the person needs to be allowed to import each.

### Reading the backup

`MoodleBackupReader` (`Learning.Moodle.Core`) reads both kinds of `.mbz`: the zip archive and the gzip-compressed tar archive Moodle 2.6 and later write. The archive is extracted by the safe archive rules of learning packages (`PackageArchiveExtractor.Extract`, and `ExtractTarGz` with the same checks for tar: every path through `PackagePath`, links, devices and other special entries refused, duplicates refused, entries and bytes counted as read), within `MoodleImportOptions` (configuration section `CrestApps:Learning:MoodleImport`: `MaxEntries` 100,000, `MaxExpandedBytes` 5 GB and `MaxXmlCharacters` 100 million, because a backup keeps the extracted files of its SCORM packages). Every XML file is read with DTDs prohibited and no resolver. People's records (attempts, submissions, grades, completions, posts, tracks) are passed over while a file is read, so a backup with hundreds of thousands of attempts takes no more memory than its content, and the size limit counts only what is kept, and the directories the backup names must stay inside it. Read: `moodle_backup.xml` (a course backup only), `course/course.xml`, `course/enrolments.xml`, `completion.xml` (at the root of the backup, where Moodle writes it, or in `course/` when the root has none), `gradebook.xml`, `sections/section_*/section.xml`, `activities/<type>_<id>/` (`module.xml`, `<type>.xml`, `inforef.xml`, `grades.xml`), `questions.xml` (Moodle 4 question bank entries with the latest ready version of each, or Moodle 3 questions) and `files.xml`, whose files are under `files/` by content hash. An enrolment password is never read, only whether there is one.

The extracted backup stays in a temporary folder while the import's reader is open (`MoodleWorkspaces`); every row carries a random token for it, and the handlers act only on rows of a file the Moodle format read. A file that is not a readable course backup is one failed row with the reason.

### Rows and mapping

The course is the first row, then each activity in section order as the item that fits it (`MoodleCourseRows`); `MoodleImportHandler` imports them:

| Moodle | Becomes |
| --- | --- |
| Course | Title, summary (plain text in `CoursePart.Summary`, sanitized HTML in the body), code (the id number, or the short name when it differs from the title), start and end dates, its category (found by name in the course categories, added when missing: a backup keeps only the category's own name), enrolment and completion (below). |
| Course picture | The overview file becomes the course's `Cover` (media library, `mediafields/Course/<id>/`); the pictures of the summary go there too and the summary's links point at them (`MoodleFiles.Rewrite`). |
| Sections | Outline sections `moodle-<section id>` in order, with their summaries; a subsection (Moodle 4.5 and later) is a section right after the one it was in; sections and items of the course's own are kept. |
| `scorm` (stored in the backup) | A learning package through `LearningPackageImporter`, with the checks of an upload; a refusal is a failed row with the reason the upload page gives (`PackageImportErrorText`). Its new window (`popup`), attempt limit (`maxattempt`) and grading method (`whatgrade`) are kept (`MoodleScormSettings`). |
| `imscp` | A learning package from the package as it was uploaded (file area `backup`), or rebuilt from the files Moodle extracted (`content`); it plays without the run-time API and completes when viewed. |
| `quiz` | A quiz whose owned survey gets the settings: time limit, attempt limit, navigation, open and close dates, pass mark (grade to pass over the most points), questions per page, immediate feedback for Moodle's immediate feedback and interactive behaviours, and the review options per moment from Moodle's review bits (`MoodleQuizSettings`); the grading method goes on the quiz. Fixed questions in slot order on the survey's page; a question is worth the points the quiz gives it; random slots become question pools that draw from the Surveys question bank of their category, and from those of its subcategories when Moodle does, which get every question of the category. When the import publishes, the survey is published. |
| Questions | `MoodleQuestionMapper` maps them onto the QTI item model, and the Surveys QTI mapper (`QtiQuestionMapper`) turns them into survey questions; a question's id comes from its Moodle source, so importing again keeps the answers given. Each Moodle question category becomes a Surveys question bank (titled after the course and the category). Multiple choice becomes single or multiple choice, with the part of the points each answer gives; true/false, short answer (the answers worth the full mark, case), numerical (answer and tolerance; an answer worth part of the points is left out of either, and reported), essay (grader information as guidance) and matching keep their kind; a multiple choice with no answer worth points becomes a survey question (every answer counts); drag into text and gap select keep their kind, with the choices no blank uses as distractors, and so do the answers of a matching question that no question takes; a description becomes a description worth nothing. |
| `resource` | A file lesson; the files go to the media library under `mediafields/FileLesson/<item id>/`, shown by their own names, within the media library's allowed extensions and largest size. |
| `url` | A link lesson (http and https only). |
| `page` | A page lesson. |
| `label` | A Text item, with its pictures in the media library. |
| `assign` | Coursework (Learning Coursework): due date, points (a scale is flagged and graded out of 100), online text and/or files or, with neither, a grade-only sign-off, at most 20 files, the largest file, resubmission; it completes on hand-in when Moodle does, else when graded (`MoodleAssignments`). |
| `feedback` | A feedback survey (Learning Surveys) whose owned survey gets the questions: radio, check box, drop-down and rated items become choice questions, a number item a number question with its bounds, and text items written ones; labels, information and page breaks are left out and anything else (a captcha) is flagged; anonymity, change of answer and close date (`MoodleSurveys`). |
| `choice` | A Choice whose owned survey gets one question (the description), its options, several answers or one, change of answer, close date and when the totals show. It is never anonymous: in Moodle, teachers read who chose what even when a choice publishes anonymous results, and learners here only ever see the totals. |

The text of an item (description, page content, label) keeps its pictures: the files of the activity's text areas go to the media library under the item and the `@@PLUGINFILE@@` links point at them; a picture whose file is missing is left out. A restriction by e-mail address or user name (Moodle's profile condition "is equal to") becomes the `People` release rule with the site's users that have it, and an opening date the `Date` rule; other conditions are flagged (`MoodleRestrictions`). A hidden activity is optional in the outline.

**Enrolment:** self enrolment with a key becomes the key mode, and the key is never imported (a failed row says to set one, and the course editor asks for it); self enrolment without a key is open; manual enrolment only is closed; Moodle's `apply` plugin is approval; a self enrolment duration is the access length.

**Completion:** the activities of the course completion criteria are required in the outline and the others optional; a course without any criteria never completes, and its tracked activities are required. A course grade to pass becomes the **Minimum grade** rule, as a percentage of the course's most points, and every quiz, SCORM package and assignment with points in Moodle counts toward the course grade (a course with that rule and nothing that gives points never completes, and the report says so); manual completion by a role becomes **Staff approval** by the matching course staff role (`editingteacher` Instructor, `teacher` Assistant, any other role its short name, which is flagged); a course without completion criteria never completes (`NeverCompletes`). Moodle leaves `completion.xml` out when an activity was left out of the backup: when completion tracking is on and the file is missing, the report says so, a new course never completes, and a course imported before keeps its completion rules and required items. **Cohort sync** becomes the course's cohort sync (Enrollment by Cohort, `LearningCohortsPart`): the site's cohort whose id is the Moodle cohort's id number or id, or whose name is the cohort's or the enrolment's name (`MoodleCohorts.Match`; a backup always keeps the Moodle cohort id in `customint1`, its name and id number only when it carries them); a cohort the site does not have, an importer without **Manage enrollments** (both in the same words, so the report never tells which cohorts exist), or Cohorts turned off, is a failed row; the import links a cohort only for an importer who may manage enrollments and records them as `LearningCohortsPart.LinkedBy`. Per item (`MoodleCompletion`): a SCORM package with a required score completes at that score (**Minimum score**), one with a passing grade passes at the grade to pass, and otherwise completes on the status it reports; manual completion is marked done; a quiz with a passing grade is passed, with a grade graded, otherwise submitted; files, links and pages are viewed.

Each item joins the course (`ContainedPart`) and its place in its section, after the items that come before it in Moodle.

### What is reported

A question bank (`qbank`, Moodle 5) is a place for questions and not reported. Each other one is a failed row naming the course and the activity, in the category **Not imported from Moodle** or **Needs attention after the Moodle import**: activity types the site has no item for (forum, glossary, database, MooTyper, book, wiki...), an item whose feature is off (coursework, surveys), SCORM packages kept outside the backup or refused, questions of other types (embedded answers, calculated, drag and drop onto an image...), questions whose text shows a picture, answers with pictures, short answers with a wildcard, questions the backup lacks; a cohort the site does not have or the importer may not link, guest access and other enrolment methods, completion on a date, a duration, unenrolment, self completion or other courses, and "any condition" completion; and what to finish by hand: the enrollment key, a quiz password, hidden courses and activities (imported, optional), an assignment graded on a scale, feedback items such as a captcha, restriction conditions other than people and dates, a completion role no course staff role matches (kept on the course, and kept by the course editor, but nobody approves until you choose who does), and several completion roles (only the first is imported).

### Importing again

`MoodleSourceRowFilter` gives a row the id of the course or item an earlier import made (`LearningSourceIndex`, of the row's type, editable by the person who queued the import), so the import updates it. Activities added since join their section in their place. Bank questions are matched by their source identifier, and survey questions keep ids made from their source. A SCORM package is imported again each time, and its earlier file stays in the protected store.

### Not built

The web-services path (`core_course_get_contents`); pictures in questions; section summary pictures (section summaries are plain text); users, enrolments and grades, which [Move from Moodle](#move-from-moodle) brings together with attempts, answers, submitted work, certificates and competencies; restrictions on other profile fields, groups, grades and completion; question categories no quiz uses.

## Move from Moodle

**Move from Moodle** (`CrestApps.OrchardCore.Learning.Moodle.Move`) carries a site from the package of a whole Moodle site, or from course backups made with people. Its pages are under **Learning** → **Move from Moodle** (permission `MoveFromMoodle`, security critical, in no role by default). The [user manual](../user-manual/learning/move-from-moodle.md) describes the steps.

### How a move is built

| Part | What it is |
| --- | --- |
| Source (`MoodleSource`) | The uploaded files of one Moodle site: packages (`IMoodlePackageService`) or course backups (`IMoodleSourceService`). Each file is checked when it arrives and kept encrypted in `MoodleSourceFiles`. |
| Record source (`IMoodleRecordSource`) | Gives the rows of Moodle by the name of their table, one at a time, whatever they come from. `MoodleSitePackageRecordSource` reads a package, which has the tables as they are. `MoodleBackupRecordSource` reads backups: `MoodleBackupTables` says in which file and element each table is, and a record that several backups hold, such as a person, is given once. |
| Questions (`IMoodleMappingSection`) | Each part of the move asks what it can't decide. `IMoodleMappingService` collects the questions and keeps the answers by site, as versions. |
| Carrier (`IMoodleRecordCarrier`) | Carries one kind of record. `PlanAsync` decides what happens to each record of a batch and writes nothing, so a dry run is the same code as a run; `CarryAsync` writes what the plan says. |
| Run (`MoodleRun`) | The stages in order, with the position in each. A leased background work item (`LeasedWorkRunner`) works for a time slice, saves each batch with its outcomes in one transaction, and goes on from there after a restart or on another server. |
| Outcome | One entry of the [import ledger](content-transfer.md#import-ledger) for each record of Moodle, with its reason. |

To carry another kind of record, write a carrier and register it from the module that owns the records:

```csharp
services.AddMoodleRecordCarrier<MyCarrier>();       // IMoodleRecordCarrier: Kind, Order (MoodleStageOrder), PlanAsync, CarryAsync
services.AddMoodleRecordChecker<MyChecker>();       // IMoodleRecordChecker: compares the same kind afterwards
```

A kind without a carrier is registered with `AddMoodleUnmovedRecords`, so its records are in the report as left in Moodle.

Learning records are written through `ILearnerRecordImporter`, which keeps the dates of Moodle and sends nothing. A run works inside `QuietWork.Begin()`: emails, text messages, notifications and workflows ask `QuietWork.IsActive` and stay silent.

### The package of a whole site

The [exporter](https://github.com/CrestApps/CrestApps.OrchardCore/tree/main/utilities/CrestApps.OrchardCore.MoodleExporter) runs on the Moodle server, reads its database and files, and writes a manifest (`.moodle.json`) and volumes of at most 1 GB (`.moodle.vol`). The [format](https://github.com/CrestApps/CrestApps.OrchardCore/blob/main/docs/engineering/learning/moodle-site-package.md) is described with a JSON schema.

- **Uploading.** The page sends the manifest first and then each volume in chunks. A chunk that fails is sent again up to ten times, and a page opened later goes on where the file stopped, for as long as Content Transfer keeps unfinished uploads (`TemporaryFileLifetime`, one hour). After that the volume it was at starts again; complete volumes stay. Each volume is checked against the size and hash in the manifest.
- **From the server.** With `PackageFolder` set, packages in `{PackageFolder}/{tenant name}` are listed on the page. They are read where they are and never deleted by the site. Only the host's configuration can name the folder.
- **Reading it.** A package is extracted to the temporary folder of the server once, one at a time, after a check that the disk has room. Pages wait `PreparationWait` and then say that it is being read; a run waits without failing.
- **Later packages.** A package made with `--after` has all records and only the files that are new. It goes into the same move, the newest complete package is the one that runs read, and an earlier one it is based on can't be removed.
- **Deleting.** Uploaded files are deleted `FileLifetime` after the last run or comparison that read them, or with **Delete**. The passphrase is kept protected by the keys of the site and goes with the package.

### What people did in activities

Past work is written through the importer of the feature that owns it, which keeps its dates and tells nobody: `ISurveyResponseImporter`, `IPackageStateImporter` and `ISubmissionImporter`. Each belongs to the enrollment of the person in the course.

| In Moodle | What it becomes |
| --- | --- |
| A quiz attempt | A survey response with its number, times, state, score and result. Its answers are mapped when every question is still the imported one and the scorer here gives the points Moodle gave; otherwise the response keeps a readable transcript (`SurveyResponse.Transcript`), which the analysis of questions leaves out. An attempt that was not finished is kept as abandoned, and the person begins anew. |
| An answer to a feedback | A response to its survey. When one answer of a feedback is anonymous, all of its anonymous answers are counted together: nothing in a response, its place, its time or the ledger says whose it is. Who answered anonymously in Moodle can answer again here. |
| An answer to a choice | A response with the person's name, as teachers in Moodle always see who chose what. |
| The attempts on a SCORM package | One runtime state for each person and package, with the score of each attempt by the grading method of Moodle. A person who had not finished goes on where they stopped when the package is the same: its manifest and the part it starts with. The file can't be compared, because packages are packed anew. Otherwise the person begins at the start and the attempts are kept. |
| A submission | A submission with its text, files, grade, feedback and the files of the grader, one for each attempt. The grade of an attempt the learner was to hand in again is kept in its history. |
| A grade nothing was handed in for | A sign-off. |
| The work of a team | A submission for each member, with their own grade. It is counted once. |

- The score of an assignment with a scale is the place of the word on the scale. With a grade penalty, the gradebook of Moodle says what was taken off.
- With a marking workflow, a grade that was not released is not given: the work waits for a grader, and the report has the points.
- An empty draft is nothing handed in. A draft with something in it stays in Moodle, and the report lists it.
- A longer time to hand in counts for the lateness of work that was handed in. For people who still have time the report says so, as the due date here is the same for everyone.
- Graders here see whose work it is, also when Moodle hid it. The report says for which work that is new.

### Certificates and badges

Each kind of certificate or badge is a question: make a certification of it, use one that is here, or leave it out. What people received is written through `ICertificateImporter` of [Skills](skills.md#certificates-another-system-issued) with its dates and its old code, so the verification page (feature **Issued Certificates**) still answers for a certificate printed years ago. A certificate without a last day expires by the validity of its certification. The issuer is the one of the badge, and otherwise the host name of the Moodle site.

- The custom certificate plug-in (`customcert`) keeps no PDF, so there is none to bring, and the old one is not made again. Its table layout is read from the source of the plug-in; a backup of a real site with it was not available to test.
- The package of a whole site has who received each badge. A course backup holds the badges of the course and not who received them. Each badge can still become a certification and, with **Digital Credentials** on, a credential to issue from now on. Badges are not signed again, and their pictures don't come along.
- Another certificate plug-in is read by an `IMoodleCertificateReader`: it says which tables hold its certificates, and the rest of the move is the same.

### Competencies and learning plans

| In Moodle | What it becomes |
| --- | --- |
| A competency | A skill, with its framework as the category. Skills are in one list, so a competency that is part of another one stands on its own. A skill of the same name is used; when two frameworks have the same name, the second becomes "Name (Framework)". |
| A person who is proficient | The skill, at the level the answers give, from the day it was rated. People who are not proficient get nothing, and a skill a person has here already stays as it is. |
| A competency linked to a course | The skills the course gives (feature **Learning Competencies**), when completing the course completes the competency in Moodle. |
| A learning plan template | A [learning path](learning-programs.md) with a set for each competency, met by any course of it. It is a draft when Moodle hid the template or none of its courses is published. |
| A learning plan of a person | Their progress on the path, without enrolling them or telling them. A completed plan is a completed path with its date. |

- Competencies without a course that came along are left out of the path, and the report counts them. A template with no course at all can't be a path: the report lists it with its people.
- A plan made for one person, and a plan that was not started, stay in Moodle.
- Plans a cohort was given are in the report, to make a **required learning** of by hand, because that tells people.
- A course backup names competencies only by their number, without their names, so most of this needs the package of a whole site.

`ILearningPathImporter` (Learning Programs) writes the progress of a person on a path as it was in another system.

### The archive

What has no place in a course here is kept to be read, when the answers say so. Each item is a `MoodleArchiveItem` in the collection `MoodleArchive`: a forum topic with its posts, a glossary entry, a wiki page, an entry of a database, or an activity with its description (books with their chapters, lessons with their pages, folders with their files). Comments go with what they are about.

- **Texts** are sanitized when they are stored. Links to other pages of Moodle lose their address, and addresses of files are filled in when the page is shown.
- **Files** are in a protected area (`MoodleArchiveFiles`) and are served only through the page of their item. Pictures are recognized by their content and shown; everything else is a download.
- **Who reads it**: people with **View learner records**, and the staff of a course for that course (`MoodleArchiveAccess`). Learners don't see it.
- **Search** looks in titles, texts and file names (`MoodleArchiveItemIndex.SearchText`).
- **Names**: only people who came along are named. Posts of others say that somebody wrote them.
- **Erasure**: a request removes the texts and files of the person, and leaves a mark where they were, so the rest of a topic can still be followed. Of a wiki page, which many people write, only the name goes. A later run does not bring them back.

Not kept: earlier versions of wiki pages, what people answered in lessons, submissions and assessments of workshops, chat messages, private messages and blogs. A course backup has no private messages and no blogs at all.

### Doing it again

The ledger keeps a hash of each record of Moodle and a version of the record here. A later run leaves what is unchanged, updates what changed only in Moodle, and reports a conflict for what changed on both sides or was deleted here. A conflict stays one in every later run.

- **Courses** are compared piece by piece: the course with its sections, and every activity, with the questions a quiz asks or draws from (`MoodleContentHash`). Moodle writes another file each time it backs up a course, so the file itself says nothing. Only the pieces that changed are imported (`MoodleImportKept`), and the version of an item is a hash of what it says (`MoodleItemVersion`), so publishing it, or its weight in the course grade, is no change.
- **Questions in a bank** keep a mark with the revision the import left (`MoodleQuestionMark`). One that somebody changed here stays as it is.
- **Publishing**: once a course is online, a later run publishes only what it brought itself. Drafts of other people stay drafts, and a course that was taken offline here stays offline.
- **Deleted in Moodle**: `MoodleDeletedRecordCarrier` lists what an earlier run brought and the newer package has no more. Nothing is deleted here, and an activity keeps its place in the course. It runs only on a package with every course and all people, because anything else says nothing about what is missing. Anonymous answers have no number of their own and are not listed.
 People are recognized by their confirmed email, and courses by their source identifier, so courses imported by hand before are adopted.

### On a site with a plan

A site that was bought has limits when its plan does, and the [Site Limits](site-limits.md) feature is then on. `IMoodlePlanCheck` compares the move with them:

- When a dry run ends, it counts what the move needs (`MoodleRun.Needs`): the people with a course who were in Moodle during its last 30 days, the courses a run would publish, and the people who would get a role that opens the admin. The page of the move, the report and the summary for the owner compare that with what the plan allows at that moment, so a larger plan shows at once.
- A run is not stopped by a limit. Everybody who learned in Moodle is enrolled here. A course the plan has no room for stays a draft with the reason `PublishRefused`, and a later run publishes it once there is room. A person who would need one more staff account keeps their account and misses the role; the report says so.

At most `RunsPerServer` sites of one server move at the same time, comparisons included, so the other sites keep their speed. The others wait for their turn, and the one that waited longest is next (`MoodleRunTurns`). Each server counts for itself.

A [feature profile](tenant-hierarchy.md) of the plan must allow **Move from Moodle** and the features it depends on, which the **Features** page lists. Without a feature profile a child tenant can turn it on.

### Comparison

A comparison is a run of its own (`ComparisonImporter`, always a dry run) whose stages are the checkers. Each checker looks up what the ledger says a record became and compares values: names, emails and sign-in state, group membership, course titles, activities, enrolments, completions with their time, scores and grades, and the attempts, answers, package attempts and submitted work with its files. Percentages may differ by less than 0.01 and times by less than a second. Files are compared by their SHA-1, which Moodle keeps; for packages the hashes of the files inside are compared, because packages are packed anew. Pictures of people are not compared.

It reads with the answers of the last run and is refused when the backups changed since. An accepted difference (`MoodleAcceptance`) covers the exact values it was accepted for. The signature (`MoodleSignOff`) keeps the counts, the accepted groups and the SHA-256 of each backup, so the document stays as it was signed.

### Passwords and invitations

With the feature [**Passwords from another system**](users.md#passwords-from-another-system) on and a package that has the password hashes (`--passwords` of the exporter), the **People** questions ask whether people keep their password; nobody does by default. `MoodlePasswords` gives each hash to `ILegacyPasswordService.Carry` with the peppers of the move (`MoodlePeppers`, encrypted, at most five, deleted with the last package that has passwords). A later run writes the password again only when it changed in Moodle and the person has not signed in here. The ledger and its source hash know nothing of passwords.

**Invite people** sends waves through [Outreach](outreach.md): `MoodleInvitationAudienceSource` walks over the users with a `MoodleAccountMark` of the site, `MoodleInvitationRenderer` writes the email in the person's language with the links of `ISignInLinks`, and `MoodleInvitationSender` keeps a `MoodleInvitationMark` on the user before it sends, so an interrupted batch never sends twice. A wave has a start (`OutreachRun.NotBeforeUtc`) and a pace (`PageSize` with `BatchInterval`), at most 1,200 people an hour, and one wave of a move runs at a time. It needs an email feature and the site's base URL.

### Old addresses

With **Moodle Addresses** on, `MoodleAddressesController` answers what a Moodle site can have been asked for, after every route of the site itself (`MoodleAddressConstraint`). Addresses that only scripts and the Moodle app use are left alone.

- `MoodleAddressReader` reads an address into what it was about (`MoodleAddressKind`) and the number or name in it. It knows no records.
- `MoodleAddressSites` finds the Moodle site the address belongs to. The address of that site (`MoodleSource.WwwRoot`) is compared with the host, the folder and the tenant's prefix of the request, so it does not matter whether Moodle was at the top of a host or in a folder. When two moved sites both have a record of that number and nothing tells them apart, no guess is made.
- `MoodleAddressResolver` looks the record up in the ledger. Files, sections and some activities are named by other numbers than the record's own; a run writes those down with the record (`MoodleAddressNames`, found with `IImportLedger.FindByAliasAsync`). Runs done before this feature was there have none: do the run again.

| Old address | Leads to |
| --- | --- |
| `/course/view.php?id=`, `?name=`, `?idnumber=`, `/course/section.php`, `/enrol/index.php`, pages about a course | the course |
| `/mod/…/view.php?id=`, pages of an activity with `cmid` | the item in the player |
| `/pluginfile.php/…`, `/file.php/…` | the item or the course the file belonged to |
| `/course/index.php?categoryid=`, `/course/` | the catalog, at the category |
| `/my/`, `/grade/report/overview/index.php` | My learning, the transcript |
| `/login/…`, `/user/profile.php` of the visitor | sign-in, register, forgotten password, the account |
| `/badges/badge.php?hash=`, `/mod/customcert/verify_certificate.php?code=`, `/admin/tool/certificate/index.php?code=` | **Verify a certificate** with that code |

Everything else gets a page that explains (status 200, `noindex`), with a link to the course or its item of the archive when the visitor may see them. A redirect is permanent (301), always within the site, and kept by no shared cache, because what it says depends on who asks. A course that the visitor may not see gets the same answer as a number that never was. With Orchard Core Rate Limits on, a visitor may open 240 old addresses a minute (group `MoodleAddresses`).

### Personal data

The names in the reports and the values of a comparison are personal data. `MoodlePersonalDataContributor` exports them, and on an erasure request empties them and deletes accepted differences. Uploaded backups can't be edited: the result of the request warns while backups of the person's Moodle site are still there. The request finds a person through their user here. Somebody who was left out of the move has none: their name leaves the reports of dry runs and comparisons after the retention time of the import ledger, and stays in the report of a run.

## Configuration

`ConfigurationSchema.json` in the module describes the section, under `OrchardCore` in the host's or a tenant's settings:

```json
{
  "OrchardCore": {
    "CrestApps": {
      "Learning": {
        "MoodleImport": {
          "MaxEntries": 100000,
          "MaxExpandedBytes": 5368709120,
          "MaxXmlCharacters": 100000000
        },
        "MoodleMove": {
          "BatchSize": 200,
          "TimeSlice": "00:02:00",
          "RunsPerServer": 2,
          "Lease": "00:10:00",
          "MinimumFailures": 20,
          "MaximumFailureRate": 0.1,
          "MaximumFiles": 500,
          "WorkspaceLifetime": "02:00:00",
          "FileLifetime": "30.00:00:00",
          "PreparationWait": "00:00:20",
          "MaximumPackages": 20,
          "PackageLimits": {
            "MaxEntries": 5000000,
            "MaxExpandedBytes": 536870912000
          },
          "PackageFolder": ""
        }
      }
    }
  }
}
```

| `MoodleMove` | Meaning |
| --- | --- |
| `BatchSize` | How many records are carried and saved together. |
| `TimeSlice` | How long a run works before other background work has its turn. |
| `RunsPerServer` | How many sites of one server may move at the same time. |
| `Lease` | How long a server may take over one batch before another server takes the run over. |
| `MinimumFailures`, `MaximumFailureRate` | A run stops itself when more records failed than the first, and more than this share of all. |
| `MaximumFiles` | The most backups one move holds. |
| `WorkspaceLifetime` | How long extracted backups and packages stay on the server after they were last read. |
| `FileLifetime` | How long uploaded backups and packages are kept after the last run read them. |
| `PreparationWait` | How long a page waits for a package that is being extracted before it says so. |
| `MaximumPackages` | The most packages one move holds. |
| `PackageLimits` | How many files and bytes a package may have once it is extracted. |
| `PackageFolder` | A folder of the server with a folder for each site, whose packages can be used without uploading them. |
| `AzureBlob` | Keeps the uploaded files in Azure Blob Storage instead of the site's folder (`ConnectionString`, `ContainerName`, `BasePath`). They are encrypted in both. |
