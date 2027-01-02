---
sidebar_label: The day you leave Moodle
title: Plan and do the cut-over from Moodle
description: "A checklist for the days before, the day itself and the weeks after you leave Moodle, with the way back."
technical_manual:
  - modules/learning-moodle
---

This page is the plan for the day your learners stop using Moodle. [Moving a whole site from Moodle](move-from-moodle.md) explains each page it mentions. Print it, and write names and times next to the steps.

Two rules keep the day calm. Nothing on it should happen for the first time, so **rehearse**. And Moodle stays as it is until you are sure: a move only reads it, so you can go back.

<AskYourAdmin />

## Two to four weeks before: rehearse

1. Have a [package of the whole Moodle](move-from-moodle.md#make-a-package) made. Learners keep working in Moodle.
2. On the new site, upload it, answer the questions, and do a **dry run**. Read the report. Correct what is wrong in Moodle, such as people without an email address, or change an answer. If the report says that the plan of your site has no room, ask for a larger one now.
3. Do the **run**. Write down how long each step takes: the package, the upload, the run and the comparison. That is how long the day will take.
4. Work through **To finish by hand**, and **Compare with Moodle**.
5. Let the **owner** and two or three teachers look at it: a course with its activities, a learner with old grades, a certificate, a quiz somebody took. Give them the **summary for the owner**.
6. Take a learner's path yourself: sign in, open a course, finish an activity.

What you do by hand on the new site stays. A [newer package](move-from-moodle.md#add-a-newer-package) brings only what changed in Moodle.

**Go on only when** the comparison has no open difference, the owner agreed, and the time of the rehearsal fits into the window you have.

## One week before: tell people

Tell learners and teachers, in Moodle and by email:

- on which day and between which hours Moodle is closed, with some hours to spare
- to hand in work and finish quizzes before it closes, because a quiz that is still open does not move
- where they find their courses afterwards, and that they get an email about how to sign in
- whom they can ask

Choose a quiet day, and not a Friday. Ask your administrator to prepare the change of the address: who does it, and that its **time to live** (TTL) is set to five minutes the day before, so that the change, and the way back, reach everybody quickly.

## The day itself

| | Step | Who | Done when |
| --- | --- | --- | --- |
| 1 | In Moodle, go to **Site administration** → **Server** → **Maintenance mode** and turn it on. | Administrator of Moodle | A learner sees the message that the site is closed |
| 2 | Have the **last package** made, with the one from the rehearsal as the earlier one. | Administrator of Moodle | The manifest and its files are there |
| 3 | On the page of the move, **Add a newer package**. | You | The page says what the package has |
| 4 | Do a **dry run** and look at **Need a decision**. | You | Nothing in it surprises you |
| 5 | Do the **run**. | You | The report shows nothing that failed |
| 6 | **Compare with Moodle**. | You | No difference is open |
| 7 | Look at ten samples, and **sign off**. | You and the owner | The signed document is printed or saved |
| 8 | **Change the address** so that it leads to the new site. | Administrator | You see the new site on your phone, without the office network |
| 9 | Open five old links to courses and one to check a certificate. | You | Each leads to its page |
| 10 | **[Invite the people](move-from-moodle.md#7-invite-the-people)**, at a pace your help desk can take. | You | The page of the move counts the emails that were sent |

Stop before step 8 if something is wrong that you can't explain. Until then nobody has noticed anything but a closed Moodle: open it again and choose another day.

### Old links keep working

With the feature **Moodle Addresses** on, links to the old site lead to the new pages: from emails, bookmarks, search engines and printed certificates. Courses, activities, files, course categories, the sign-in page and the check of a certificate or a badge find their way. Where a page has no counterpart, the visitor reads why and gets a link to the course or to sign in.

It works when the old address leads to the new site, which is step 8. If the new site has another name, your administrator keeps the old name as a second one.

## The first two weeks: watch

- **Sign-in.** On the page of the move, see how many invitations were refused or had no address. Call those people.
- **Questions of learners.** One question asked three times is a message to everybody.
- **Old links.** Ask people to send you the address when one leads nowhere.
- **Notices.** A run tells nobody anything. From now on people hear of overdue trainings and of certificates that end soon as usual, so expect questions about them.
- **Numbers.** Compare how many people finish something each day with a week in Moodle.

## The way back

Decide before the day who may say it, and until when. A good rule: **until the end of the first working day**. After that, mend what is wrong on the new site, because every hour people work there makes the way back more expensive.

Go back when people can't sign in and you can't mend it within an hour, or when records are wrong for many people.

1. Change the address back to Moodle.
2. In Moodle, turn **Maintenance mode** off. It is as it was when you closed it.
3. Stop the invitations on the page of the move, and tell people to use Moodle again.
4. On the new site, look up what people did there meanwhile, under **Enrollments** and **Gradebook**. Nothing takes it to Moodle: enter it there by hand, or ask those people to do it again.
5. Leave the new site as it is. Find out what went wrong, and begin again at **One week before**. The next package brings what changed in Moodle, and your work on the new site stays.

## Keep Moodle for a while

- Leave Moodle in maintenance mode, so that nobody works in it by mistake. Its administrators can still sign in and look things up. When its old address leads to the new site, it needs another one for them.
- Keep it readable for **at least three months**, or until the first certificates or reports of the year were made on the new site. Ask who needs old records, such as an auditor, before you choose the day.
- Then keep one last full backup of Moodle as long as your records have to be kept, and turn the server off. It holds personal data, so note the day it has to be deleted.
- On the new site, **[delete the uploaded files](move-from-moodle.md#delete-the-uploaded-files)** when the move is signed off.
- Leave **Moodle Addresses** and **Moodle Archive** on. Links live longer than servers.
