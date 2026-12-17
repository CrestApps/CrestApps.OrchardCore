---
sidebar_label: Learning packages
title: Learning packages (SCORM and cmi5)
description: "Import SCORM and cmi5 packages made in authoring tools such as Articulate Rise and Storyline 360 into a course, and set up the package content host that packages in several frames need."
technical_manual:
  - modules/learning-packages
---

A learning package is a lesson made in an authoring tool, such as Articulate Rise, Articulate Storyline or Adobe Captivate, and exported as a SCORM 1.2, SCORM 2004 or cmi5 zip file. Learners open it in the course, and the score and status it reports count in their progress.

<YouTube video="learning-scorm-packages" title="Video overview of importing a SCORM package into a course, attempts and score, what learners see and the content host" />

| | |
| --- | --- |
| **Menu** | A course's outline (add a **Learning package** item); **Settings** → **Learning Packages** |
| **Permission** | Import learning packages (given with Manage courses) to import; Manage learning package settings to set the package content host |
| **Feature** | Learning SCORM Packages (and Learning cmi5 Packages for cmi5 courses) |

<AskYourAdmin />

## Import a package

<YouTube video="learning-scorm-packages" title="Video of adding a Learning package item and importing a package" start={86} end={149} />

1. Add a **Learning package** item to the course and save it.
2. In the item's editor, click **Import a package** and choose the zip file the authoring tool exported.
3. Click **Import**. The package goes into a draft of the item.
4. Publish the item to give the package to learners.

The **Learning package** card then shows the package's title and version, read from its manifest, the SCO it launches, its mastery score and when it was imported. To replace the package, click **Import another package**; the new package goes into a draft the same way, and learners keep what was published until you publish the item again.

A package may hold pages, scripts, images, cursors, fonts, captions, audio, video, PDF and Office documents (Word, Excel and PowerPoint, without macros). A package with a program, a script a server runs or an Office file with macros is refused, and the message names the file.

## Packages from Articulate Rise and Storyline 360

<YouTube video="learning-scorm-packages" title="Video of IMS content packages and the package content host" start={288} end={332} />

Rise and Storyline 360 packages run in several frames that must talk to each other. On a site without a **package content host** they show a blank page. When you import one on such a site, the import page warns you, and the import page always says when no content host is set.

Your administrator sets the content host once:

1. Ask whoever runs your site to point a separate host name at the site, for example packages.example.com, with a certificate. It must not share the site's sign-in cookies; a different domain is best.
2. Go to **Settings** → **Learning packages**.
3. Enter the address in **Package content host** and click **Save**.

From then on, every package opens from that host, and that host shows nothing but package files. Packages that already worked keep working. To go back, empty the field and save.

## IMS content packages

An IMS content package (for example one exported from Moodle) is a zip file of web pages with a manifest but no SCORM tracking. Import it the same way. It plays in the course without reporting a score, and the lesson counts as done when the learner opens it.

## Window, attempts and score

<YouTube video="learning-scorm-packages" title="Video of the attempts, score and completion settings of a learning package" start={149} end={221} />

On the package item's **How learners run it** card:

- tick **Open in a new window** to run the package in a window of its own; the course page shows the learner's progress when the window closes;
- set **Attempts allowed**; once a learner has used them, the package opens only to review;
- choose **Score from**: the best, average, first or last attempt, or the attempt in progress for a package that keeps one attempt that resumes.

With a limit on attempts or a method to score from, each launch after a finished attempt (completed, passed or failed) starts a new attempt. Leave **Attempts allowed** empty for no limit.

## When the lesson counts as done

On the item's **Course item** card, choose when the package lesson counts as done:

| Choice | The lesson is done when |
| --- | --- |
| **When the package reports it complete** (the default) | The package says the learner completed it. |
| **When the learner passes** | The package says the learner passed. If it reports a fail, the lesson is failed. A package that reports no pass or fail is compared with the lesson's pass mark. |
| **When the score reaches the pass mark, whatever the package reports** | The score reaches the lesson's pass mark. Set the pass mark too. |
| **When the learner marks it done** | The learner selects **Mark as done** in the player. What the package reports does not complete it. |
| **When the learner opens it** | The learner opens it. An IMS content package gets this choice when you import it. |

Pick **When the learner marks it done** for a package that never reports that it is complete, such as one that ends without telling the course. Learners would otherwise never finish the lesson. The score the package reports still counts in the grade.

A package reports its result in the browser, where a learner could change it. The **Course item** card has one checkbox, off by default, **Let a result reported by the browser count toward a certification**. Tick it only when you trust that result enough for a certification.

## What learners see

<YouTube video="learning-scorm-packages" title="Video of a learner launching a package in the course player" start={221} end={271} />

Learners open the package with **Launch** in the course player, and **Resume** after they leave a package that saves its place. The panel shows the status (such as **Not started** or **Passed**), the score and time, and, when attempts are limited, how many are used. When the item counts attempts, the button reads **Launch again** after a finished attempt and the next launch starts a new attempt. The package reports its own score and status; the course marks such results as reported by the browser.

Staff see the result on the learner's enrollment, in its progress table, with the **Self-reported** badge.

## cmi5 courses

<YouTube video="learning-cmi5-packages" title="Video overview of importing a cmi5 course, launching its units and reading the statements" />

cmi5 is the standard that joins packaged lessons with learning statements. A cmi5 course is a list of assignable units, or AUs, and each unit reports what the learner did as statements to the site's learning record store. A unit can be a file of the package or live on another server. Turn on the **Learning cmi5 Packages** feature, which also turns on **Learning Record Store**; the statements are kept there.

Import a cmi5 course the same way as a SCORM package: add a **Learning package** item, click **Import a package**, choose the zip file that has the course structure at its root and click **Import**. The message names the course and its number of AUs and asks you to publish the item. The **Learning package** card then shows:

- the **cmi5** badge and the **Course ID**;
- the **Assignable units**, each with badges for when it is satisfied, its mastery score and how it launches: **Frame** (a file of the package, run in the sandboxed frame) or **Own window** (the unit opens in a window of its own, as every unit on another server does).

A cmi5 item has no **How learners run it** card: the attempts and the scoring belong to the course's own rules. The item completes when the course is satisfied, that is, when every unit has met its rule. Publish the item.

In the course player each unit is a row with its status, starting at **Not started**, and its own **Launch** button. A finished unit reads **Satisfied** and its button reads **Launch again**. The result counts in the learner's progress and is marked as reported by the browser. If a learner closes a unit without finishing, the next launch records the earlier session as abandoned and starts another one.

Every step leaves a statement. Under **Learning** → **Learning statements** the site shows **launched** for each unit, the unit's own **initialized**, **passed**, **completed** and **terminated**, and **satisfied** when the course is satisfied; see [Learning statements](./learning-statements.md). A statement that breaks the cmi5 rules is refused and never appears there.
