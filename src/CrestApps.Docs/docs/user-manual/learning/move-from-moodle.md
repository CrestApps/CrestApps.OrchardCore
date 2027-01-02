---
sidebar_label: Moving a whole site from Moodle
title: Moving people, courses and records from Moodle
description: "Bring people, courses, enrolments, grades, certificates and more from Moodle, check every record, and sign the move off."
technical_manual:
  - modules/learning-moodle
---

**Move from Moodle** brings a training site over with its history: the people, their roles, the courses in their categories, who is enrolled where, what everybody completed and when, and their grades. It works from a **package of the whole site**, which a small program writes on the Moodle server, or from course backups you make in Moodle **with people**. You see what would happen before anything is written, every record ends up in a report, and at the end the site is compared with Moodle record by record.

When you are ready to plan the day itself, use [the checklist for the day you leave Moodle](moodle-cut-over.md).

To bring only the content of a few courses, without people, use [Moving courses from Moodle](moodle-import.md) instead.

| | |
| --- | --- |
| **Menu** | **Learning** → **Move from Moodle** |
| **Permission** | **Move people, courses and records from Moodle**. No role has it until an administrator gives it, because a move creates users and gives them roles. |
| **Feature** | Move from Moodle |

<AskYourAdmin />

## Before you start

- Turn on the features for what your courses use: **Learning Coursework** for assignments, **Learning Surveys** for feedback and choices, **Learning Gradebook** for weights and grade letters, and **Cohorts** if you want to keep groups of people. The page asks about activities the site has no place for.
- Start on a copy of your site or a new one if you can. You can move again on the live site with the same answers.
- Nobody is told anything while a run works: no emails, text messages, notifications or workflows. When you are ready, you [invite them](#7-invite-the-people) yourself.

## 1. Get the data out of Moodle

| | Package of the whole site | Course backups |
| --- | --- | --- |
| **Who makes it** | Somebody with access to the Moodle server, or with a copy of its database | Anybody who may back up a course in Moodle |
| **What it has** | Every person, every course, and who received each badge and competency | The courses you choose, with the people in them |
| **Later changes** | A later package brings the newest records and only the files that are new | Make the backups of the changed courses again |

Use the package when you can. Backups are for a few courses, or for a Moodle whose server nobody can reach.

### Make a package

1. Ask whoever runs the Moodle server to run the **Moodle exporter** of CrestApps. It is one program, needs no installation, and only reads. [Its guide](https://github.com/CrestApps/CrestApps.OrchardCore/tree/main/utilities/CrestApps.OrchardCore.MoodleExporter) has the commands, also for a hoster who gives you nothing but a copy of the database.
2. You get a file that ends in `.moodle.json`, the manifest, and one or more that end in `.moodle.vol`. If a passphrase was chosen, you need it too. Have it told to you in another way than the files.

### Make course backups

1. In Moodle, open the course and go to **Course reuse** → **Backup**.
2. Keep **Include enrolled users** on and **Anonymize user information** off. Keep every activity, and keep **Include user completion details** and **Include groups and groupings** on.
3. Finish the backup and download the `.mbz` file. Do the same for each course.

Backups of Moodle 4.1, 4.5 and 5.3 are tested; other 3.x, 4.x and 5.x versions have the same layout.

## 2. Upload them

1. Go to **Learning** → **Move from Moodle** and select **New move**.
2. Choose the files and select **Upload**. Each file shows how far it is.
   - Under **The whole site**, choose the manifest and all files of the package at once.
   - Under **Single courses**, choose one or more `.mbz` files of the same Moodle site.

**A package** is large, so you don't have to finish in one go. When the connection breaks, the upload goes on by itself where it stopped. If you close the page, open the move again: it lists the files that are still missing, and you choose only those. A file is checked when it arrives, and a damaged one is refused with its name. If the package has a passphrase, the page asks for it once all files are there. The site then reads the package, which can take a while for a large one; you can leave the page meanwhile.

If your administrator put the package in a folder of the server, it is listed under **Packages on the server**, and there is nothing to upload.

**Course backups** are listed with the day each was made and whether it has people in it. A backup of another Moodle site, one that was added before, and one without real people are refused, with the reason.

### Add a newer package

When people went on working in Moodle, have another package made and select **Add a newer package** on the page of the move. Runs read the newest one. Keep the earlier one: a later package has only the files that are new, and takes the rest from it.

### Passwords

A package can have the passwords of the people in the form Moodle keeps them in, which nobody can read. They are in it only when the person who made it chose so. To let people sign in with the password they had:

1. Ask an administrator to turn on the feature **Passwords from another system**.
2. Ask who runs the Moodle server whether `$CFG->passwordpeppers` is in its `config.php`. If it is, open **Moodle adds a pepper to its passwords** under **Passwords** on the page of the move, and add each value.
3. Under **People** in the questions, choose that people keep their password.

After the first sign-in the password is kept the way your site keeps all its passwords. What nobody used within 90 days is deleted, and the person sets a new password. Passwords that Moodle didn't check itself, such as those of a company directory, and those of very old Moodle sites never come over.

## 3. Answer the questions

Select **Answer the questions**. The page asks only what your backups raise, and suggests an answer where there is a safe one:

| Card | What it asks |
| --- | --- |
| **People** | What happens to people who have a user here already, which user names new users get, what to do with several Moodle accounts that share one email, and whether people keep their password. |
| **Profile fields** | Which field of your users takes each profile field of Moodle. |
| **Roles** | What each Moodle role becomes: a course staff role, a role on the site, or nothing. An answer that gives power over the site asks you to confirm it. |
| **Cohorts and groups** | Whether groups of courses become cohorts, and what happens to cohorts of the same name. |
| **Courses** | Where the categories go, which courses are published at the end, and what happens to courses with activities the site has no place for. |
| **Grades** | What happens to grades teachers added without an activity. |
| **Certificates and badges** | Which certification each kind of certificate or badge becomes. |
| **Competencies and learning plans** | Whether competencies become skills and at which level, which skills a course gives, and whether templates of learning plans become learning paths. |
| **Archive** | Whether forum topics, glossaries, wikis and the like are kept to be read. |

**Save** keeps the answers as a new version. **Download the answers** and **Take answers from a file** carry them to another site, such as from a trial site to the live one.

## 4. Do a dry run, then a run

Select **Start dry run**. It reads everything, writes nothing, and tells what a run would do with each record. Look at its report, change answers or Moodle, and do it again until you are content. Then select **Start run**.

You can leave the page: a run goes on in the background, and after a restart of the site. **Pause**, **Go on** and **Cancel the run** work at any time; what was carried so far stays. A run stops itself when many records fail, and says so. When one run has not ended, no other can start.

If your site has a plan with limits, the dry run also tells whether the plan has room for the move. **Plan of this site** in its report compares learners, published courses and staff accounts with what the plan allows. Ask for a larger plan before the run, or go on without: everybody moves and can learn, but courses over the limit stay drafts, and people over the limit of staff accounts get no role that opens the admin. After the plan was raised, do the run again and it publishes the rest.

Every course is a draft while the run works on it. At the end, those you chose are published; courses hidden in Moodle stay drafts.

A run can be repeated, with the same or newer backups. It recognizes what it brought before, updates only what changed in Moodle, and never makes anything twice. You can keep working on the new site in the meantime:

- **What you changed here stays.** If it changed in Moodle too, it is listed under **Need a decision**, and you choose which one is right.
- **What you deleted here stays deleted**, and a course you took offline stays offline.
- **What is new in Moodle joins the course**, even when you changed the course here.
- **What was deleted in Moodle is still here.** With a package of the whole site, **To finish by hand** lists it, and you delete what nobody needs.

### What comes over

| In Moodle | On your site |
| --- | --- |
| People | Users with their name, email, language, time zone, picture and the profile fields you chose. Their password too, if the package has it and you chose so. |
| Roles | Course staff and site roles, as you answered. |
| Courses and categories | As [Moving courses from Moodle](moodle-import.md#what-becomes-what) describes. |
| Enrolments | Enrollments with their own dates and state. |
| Activity and course completion | Completed items and courses, with the day each was completed in Moodle. |
| Grades | The score of each activity and the final course grade, as Moodle recorded them, and the weights, grade groups and grade letters of the course. |
| Quiz attempts | Every attempt with its dates, score and result, and the answers. When a question was changed since, the answers are kept as text that can be read. |
| Answers to feedback and choices | Answers to the survey. Anonymous answers stay anonymous: nobody can see here whose they are, or that one person gave two. |
| Attempts on packages | Each attempt with its score. Who had not finished goes on where they stopped, when the package is the same. |
| Submitted work | The text and files of each attempt with its grade, the feedback and the files of the grader. The work of a team is there for each member. |
| Certificates | The certificates people received, with their dates. The old code still works on the page that checks certificates. |
| Competencies | Skills of the people who are proficient, when you chose so. |
| Learning plans | Learning paths, and how far each person is on them. |
| Forums, glossaries, wikis, databases, books, lessons and folders | The **Moodle archive**, which the staff of a course can read and search. |
| Groups | Cohorts, when you chose so. |

Course backups leave two things out that a package has. They don't say who received a badge, and they name competencies by a number only. The report lists what could not come over because of it.

### What stays in Moodle

Drafts that were never handed in, grades the teachers had not released, learning plans made for one person, and comments on submitted work are not carried. Each of them is in the report with that reason. Private messages, blogs, chats, answers in lessons and the work of workshops are in no report, because nothing here reads them. For a package, **What stays in Moodle** counts them on the page of the move. Keep Moodle, or a copy of its database and files, for as long as you may need them.

### The Moodle archive

**Learning** → **Moodle archive** has what was kept to be read. Search for a word of a title, a text or a file name, or choose an activity or a course above the list. Select a title to read it: a forum topic with every answer, its writers, its dates and its files.

People who may see the records of all learners read the whole archive. Teachers read the archive of their own courses. Learners don't see it, so copy what they should still read into a page of the course.

Somebody who did not come along from Moodle is not named. When a person asks to be forgotten, their texts and files are removed from the archive too.

## 5. Read the report

**Show report** on a run lists every record of the backups once: carried, part of another record, left out, needs a decision, or failed, each with its reason. Select a number, or **List every record**, to see the records behind it. **Download** gives the list as a file, as CSV or, with Excel files turned on, as a spreadsheet.

**To finish by hand** lists what only a person can finish, such as enrollment keys, courses to publish and activities to replace. Tick each thing when it is done; the site keeps who ticked it and when. **Show summary for the owner** is one page to print.

## 6. Compare with Moodle and sign off

After a run, select **Compare with Moodle**. It looks up every record of the backups on your site and changes nothing. The page shows, for each kind of record, how many are the same, different or missing here, and how many stay in Moodle on purpose.

- **Show the differences** lists each one with the value in Moodle next to the value here. Correct it here or in Moodle and compare again. If it is fine as it is, tick it, select **Accept the ticked ones** and write why. Your name and the reason are kept, and later comparisons know it until the value changes again. **Accept all** takes everything the filters show.
- Under **Accepted** in the first filter you find what was accepted, by whom and why. **Open the ticked ones again** takes it back.
- **Look at samples** picks ten records at random, with both values and a link to the page in Moodle. Look at some of them by hand before you sign.
- **Sign off** is there when no difference is open and nothing was moved since. Write your full name and, if you want, what was agreed. The signature can't be taken back; a later comparison can be signed again.
- **Show the signed document** has the counts, the accepted differences with their reasons, the backups with their fingerprints, and the signature. Select **Print** to print it or save it as PDF.

Two things are not compared: pictures of people, and what was added here that Moodle never had.

After a new run or new backups, compare again: an older comparison can't be signed any more.

## 7. Invite the people

Nobody knows yet that they have an account. When the site is ready for them, select **Invite people** under **Invitations** on the page of the move.

1. Write a subject and a message. Below your message, the email tells each person their user name and how they sign in, with a button: with their password from Moodle, by choosing a password, or with a code by email, whatever your site offers them. It is in the person's own language where the site has it; your message is sent as you wrote it.
2. Choose who gets it: everybody who got no invitation yet, or, as a reminder, everybody who still has no password of their own.
3. Choose when it starts, and how many **people an hour** get it. Mail providers limit how much a site may send, and your help desk will thank you for a slow start.
4. Select **Send a test to me** and read it. Then select **Send invitations**.

The page of the move shows how many were sent, how many people have no email address, and how many emails were refused. **Stop** ends it; at most the emails that are going out at that moment still arrive. Who was left out gets theirs with the next invitation, and nobody gets the first one twice. People who had an account here before the move, and accounts that are turned off, get nothing.

The page says what is missing before you can send: an email service, the address of the site, or a way in for people without a password.

## Let old links lead here

Turn on the feature **Moodle Addresses**, and have the old address of your Moodle lead to this site. Links to courses, activities, files and course categories, the sign-in page, and the check of a certificate or a badge then open the new page. Where there is none, a page says why. Somebody who may not see a course reads the same as for a course that never was.

## Delete the uploaded files

Packages and backups hold the personal data of everybody in them. They are kept encrypted, and the site deletes them by itself 30 days after the last run read them; the page says on which day. Once the move is signed off, **Delete** removes them at once. What came over, the reports and the signed document stay.

When somebody asks to be forgotten, their name and values are removed from the reports too. If the uploaded files are still on the site, the request says so: delete them, because a later run would bring the person back.

## If something is wrong

| You see | What to do |
| --- | --- |
| **This backup is from another Moodle site** | One move has the backups of one site. Upload them as a new move. |
| Files are still missing | Open the move and choose the files it lists. |
| **That is not the passphrase of the package** | Ask for it again from whoever made the package. Nobody can read the package without it. |
| **The package is being read** | Wait a few minutes. A run that was started goes on by itself when it is ready. |
| **The server has no room for the content of the package** | Ask your administrator for more disk space; the page says how much is needed. |
| **The backup was made with 'Anonymize user information' on** | Make it again with that setting off. |
| **Questions have no answer yet** | Answer them. Only a dry run goes without. |
| A run stays at **Waiting** for a while | Other sites on the same server are moving. Yours begins when it is its turn; you can leave the page. |
| **This site refused to publish it** | The plan of your site has no room for another published course. Unpublish one or ask for a larger plan, then do the run again. |
| A person is missing | Look for them in the report. Without a valid email in Moodle nobody gets a user here. |
| **Another run has not ended yet** | Open it and wait, or cancel it. |
| An old link says **This page is not available here** | The course is a draft, the visitor may not see it, or the activity did not come over. Look it up in the report. |
| A file is missing in the comparison | The media library does not take files of that kind or size. Ask your administrator to allow it, then do the run again. |
| **Somebody without a password finds no way in** | Ask your administrator to turn on **Users Reset Password** and allow it in its settings, or to turn on **Sign in with an email code**. |
| Somebody can't sign in with their password from Moodle | They can use **Forgot your password?**. If nobody can, a pepper is missing: add it and do the run again. |
| Course grades would differ | The grades from Moodle stay as they are. The report says for which courses the site would work out another grade once somebody gets a new result. |
