# 05. Training business and Moodle mover

Status: plan, not started (2026-12-28). Nothing described under "Work" is built. Checked against `main` at 159a3d2b, and pull requests #1319 (5e474404), #1558 (22254a30) and #1706 (at 92ba0cf9) on that date. Progress is tracked in [#1736](https://github.com/CrestApps/CrestApps.OrchardCore/issues/1736).

This plan delivers two things. The first is a training business in a box: a visitor picks a plan on a public page, pays, and gets a branded site of their own where they import a course package, sell it, are paid into their own payment account, and issue certificates, while the operator runs every site from one console. The second is a Moodle mover that carries a whole Moodle site (people, roles, cohorts, courses, enrolments, completion, grades, attempts, certificates, files, learning plans) and lists, record by record, everything it could not carry. The maintainer's decision: extend the learning system into a training business that can be charged for, with a Moodle mover, built on the existing LMS and Surveys modules.

## Contents

1. [Outcome and limits](#1-outcome-and-limits)
2. [What exists today](#2-what-exists-today)
3. [Gaps](#3-gaps)
4. [Definition of complete](#4-definition-of-complete)
5. [Design and where the code goes](#5-design-and-where-the-code-goes)
6. [Work](#6-work)
7. [Tests](#7-tests)
8. [Risks and the hardest part](#8-risks-and-the-hardest-part)
9. [What needs a person](#9-what-needs-a-person)
10. [Dependencies and shared work](#10-dependencies-and-shared-work)
11. [Open questions](#11-open-questions)
12. [Assumptions and what was not verified](#12-assumptions-and-what-was-not-verified)

## 1. Outcome and limits

**Words used here.** The *operator* runs the installation and sells sites. The *seller tenant* is the operator's public site and console. A *customer* is a training provider that bought a site; a *customer site* is their tenant. A *client* is a company that buys training from a customer. A *learner* takes courses. The *mover* is the Moodle migration.

**In scope**

- Hosting of customer sites as a generic capability that knows nothing about training: buying, creating, limits, usage, plan change, late payment, suspension, custom domains, backup, restore, upgrade, support access, export, removal, monitoring. Any product built on this repository can sell sites with it.
- A thin training solution on top: recipes, setup guide steps, evaluation surveys and the few selling features Learning still lacks.
- The Moodle mover: an exporter that runs beside Moodle, a package format, an importer with dry run, mapping, full accounting, repeat runs, reconciliation and redirects.

**Not in scope**

- Prices, plan names for a market, marketing content and legal text. The recipes ship plans with placeholder prices and empty legal pages that refuse to go live until a person fills them.
- A claim of conformance with SCORM, xAPI, cmi5, LTI, QTI or Open Badges. That is project 11. This plan only uses the course package, record store and credential features as they are.
- Posting to a general ledger (project 10, S6), payment and permission attack testing (project 09), database provider coverage and the v2.1.5 upgrade rehearsal (project 02, S1).
- Moving anything out of Orchard Core into separate services, one container per customer, or a mobile application.
- A reseller programme (section 11, Q8), a course content marketplace shared between customer sites, discussions and forums as a course item, proctoring, H5P. The learning plan already leaves these out: see section 14 of [`lms-plan.md`](../learning/lms-plan.md).
- Publishing NuGet packages (project 03 is on hold).

## 2. What exists today

Read in the source on `main` unless a pull request is named. Nothing was run; "verified" means the file was opened and the statement read from it.

### 2.1 Selling and hosting sites

| Area | What it does today | Where (checked) |
| --- | --- | --- |
| Buying a site | The feature **Subscriptions - Sites** adds a "Your new site" step to the checkout of a plan that carries `TenantOnboardingPart` (recipe, feature profile), then records a `TenantProvisioningJob` when the checkout completes. A sweep creates the tenant, retries with a back-off and gives up after five attempts for a person to resolve. | [`TenantProvisioningCheckoutHandler.cs`](../../../src/Core/CrestApps.OrchardCore.Subscriptions.Core/Handlers/TenantProvisioningCheckoutHandler.cs), [`TenantProvisioningService.cs`](../../../src/Core/CrestApps.OrchardCore.Subscriptions.Core/Services/TenantProvisioningService.cs), [`Manifest.cs`](../../../src/Modules/CrestApps.OrchardCore.Subscriptions/Manifest.cs) |
| Where it runs | The Default tenant only (`DefaultTenantOnly = true`). It calls Orchard Core's setup itself instead of the tenant broker; the reusability audit already asks to move it. | the same `Manifest.cs`, [`reusability-audit-2026-11.md`](../reusability-audit-2026-11.md) (row "Tenant provisioning") |
| When payment stops | An agreement has the states active, trialing, past due, canceled, expired, paused and incomplete, and a grace period (7 days by default). When it is no longer current, the tenant is disabled, never deleted, and enabled again when it is current. | [`TenantSubscriptionEntitlementApplier.cs`](../../../src/Modules/CrestApps.OrchardCore.Subscriptions/Services/TenantSubscriptionEntitlementApplier.cs), [`Subscription.cs`](../../../src/Abstractions/CrestApps.OrchardCore.Subscriptions.Abstractions/Models/Subscription.cs), [`SubscriptionSettings.cs`](../../../src/Core/CrestApps.OrchardCore.Subscriptions.Core/Models/SubscriptionSettings.cs) |
| Trial | `SubscriptionPart.TrialDays`; the gateway holds the schedule and a payment method is attached at sign-up. | [`SubscriptionPart.cs`](../../../src/Core/CrestApps.OrchardCore.Subscriptions.Core/Models/SubscriptionPart.cs), [`subscriptions.md`](../../../src/CrestApps.Docs/docs/modules/subscriptions.md) |
| PR #1319 | Reworks this code: purchase rules, site addresses, feature profiles, offline payments and agreements. This plan starts from that version, not from the one on `main`. | `src/Core/CrestApps.OrchardCore.Subscriptions.Core/Services/TenantPurchaseValidator.cs` in PR #1319 |
| Tenant hierarchy | A *parent tenant* creates, suspends, resumes, moves and removes *child tenants* through `ITenantHierarchyBroker`: a database, schema, table prefix or SQLite file per child, a quota (`MaxChildren`, 100 by default), delegated sign-in with one-time codes, an audit trail in the parent, an owner (`RecordRef`), who suspended a child and why, a removal grace period, and workflow tasks. | [`ITenantHierarchyBroker.cs`](../../../src/Abstractions/CrestApps.OrchardCore.TenantHierarchy.Abstractions/Services/ITenantHierarchyBroker.cs), [`ParentTenantPolicy.cs`](../../../src/Abstractions/CrestApps.OrchardCore.TenantHierarchy.Abstractions/Models/ParentTenantPolicy.cs), [`ChildTenantAutomationService.cs`](../../../src/Modules/CrestApps.OrchardCore.TenantHierarchy/Services/ChildTenantAutomationService.cs), [`tenant-hierarchy.md`](../../../src/CrestApps.Docs/docs/modules/tenant-hierarchy.md) |
| What the hierarchy leaves out | Its own page lists: custom domains for children, inviting the owner as a local user, an idle-release service and metrics. A child takes the features its parent does not block; there is no plan or feature profile per child. Orchard Core's Tenants and Feature Profiles features run in the Default tenant only. A child's host must come from the parent's `{business}.` pattern. | `tenant-hierarchy.md`, "Not included" |
| Background work of idle sites | Background tasks run only for tenants that have served a request since the process started, unless Orchard Core's `ShellWarmup` is on (off by default), which loads every tenant at start. | `tenant-hierarchy.md`, "Deployment"; [Orchard Core background tasks](https://github.com/OrchardCMS/OrchardCore/blob/main/src/docs/reference/modules/BackgroundTasks/README.md) |
| Setup recipes | One in this repository has `issetuprecipe: true`: Online store. **Learning setup** runs on an existing site only. | [`online-store.recipe.json`](../../../src/Modules/CrestApps.OrchardCore.Commerce/Recipes/online-store.recipe.json), [`learning-setup.recipe.json`](../../../src/Modules/CrestApps.OrchardCore.Learning/Recipes/learning-setup.recipe.json) (searched every `*.recipe.json`) |
| Branding | Color schemes with light and dark mode, an uploaded logo and the site name, used by the CrestApps theme. | [`theming.md`](../../../src/CrestApps.Docs/docs/modules/theming.md), [`Manifest.cs`](../../../src/Themes/CrestApps.OrchardCore.CrestAppsTheme/Manifest.cs) |
| Setup guide | **Commerce** → **Set up your store** collects `IStoreSetupStep`s from any module; Stripe, currency, taxes, products and a test order have one. No Learning module has one. | [`StoreSetup.cs`](../../../src/Abstractions/CrestApps.OrchardCore.Abstractions/Commerce/StoreSetup.cs), [`store-setup.md`](../../../src/CrestApps.Docs/docs/modules/store-setup.md) |
| Own payment account | Each tenant saves its own Stripe keys and clicks **Connect**, which checks the key and creates the webhook. Money goes to that account and never through the operator's. | [`payments.md`](../../../src/CrestApps.Docs/docs/modules/payments.md), [`StripeSetupStep.cs`](../../../src/Modules/CrestApps.OrchardCore.Stripe/Services/StripeSetupStep.cs) |
| Usage | Invoicing has usage meters with tiers billed by recurring plans. Nothing measures what a tenant uses. | [`UsageFeature.cs`](../../../src/Modules/CrestApps.OrchardCore.Invoicing/Billing/UsageFeature.cs) |
| Reminder sequences | Follow-ups sends the steps of a registered kind about any record on a schedule, inside a send window, from a leased queue. Proposals is the only module that registers a kind today; Subscriptions and Learning register none. | [`follow-ups.md`](../../../src/CrestApps.Docs/docs/modules/follow-ups.md), [`FollowUpsServiceCollectionExtensions.cs`](../../../src/Abstractions/CrestApps.OrchardCore.FollowUps.Abstractions/FollowUpsServiceCollectionExtensions.cs) (searched every `AddFollowUpKind`) |
| Operations | No container image for the host, no backup or restore tool for a site, no load test of many sites. PR #1558 has a disaster recovery runbook that says it was never executed. | only [`Dockerfile`](../../../src/Startup/CrestApps.Aspire.AppHost/Asterisk/Dockerfile) for Asterisk; [`Program.cs`](../../../src/Startup/CrestApps.OrchardCore.Cms.Web/Program.cs); `docs/engineering/psa/security/disaster-recovery-runbook.md` in PR #1558 |

### 2.2 Selling training

| Area | What it does today | Where (checked) |
| --- | --- | --- |
| Courses as products | A course or learning path has a price, sells through cart, checkout and orders, and enrolls the buyer after payment from a retried work queue. A product may grant several courses (a bundle). A full refund takes the enrollment back. | [`learning-commerce.md`](../../../src/CrestApps.Docs/docs/modules/learning-commerce.md) |
| Team seats | A business account buys a licence pool for one course; its admins give, invite and take back seats and see progress. | [`LicensePool.cs`](../../../src/Abstractions/CrestApps.OrchardCore.Learning.Commerce.Abstractions/Models/LicensePool.cs) |
| Said to be missing by its own page | A subscription that grants learning, taking back a purchased learning path, selling certification paths and extra attempts. | `learning-commerce.md`, "Not in this version" |
| Coupons, bundles, taxes, invoices, B2B terms, referrals | Coupons (code, automatic, buy X get Y, generated and per-person codes), Product Bundles, Sales Tax with registrations and exemption certificates, Invoicing with credit notes and statements, Accounts B2B with purchase orders and payment terms, Referrals. | [`checkout.md`](../../../src/CrestApps.Docs/docs/modules/checkout.md), [`products.md`](../../../src/CrestApps.Docs/docs/modules/products.md), [`taxation.md`](../../../src/CrestApps.Docs/docs/modules/taxation.md), [`invoicing.md`](../../../src/CrestApps.Docs/docs/modules/invoicing.md), [`accounts-b2b.md`](../../../src/CrestApps.Docs/docs/modules/accounts-b2b.md), [`customers.md`](../../../src/CrestApps.Docs/docs/modules/customers.md) |
| Classes | Dated sessions with a capacity, a waitlist and attendance, for learners already enrolled in the course. Course offerings (runs) are not built. | [`learning-classes.md`](../../../src/CrestApps.Docs/docs/modules/learning-classes.md) |
| Certification | Paths, renewal windows, issued certificates with a number, PDF and public verification page, education credits, external learning, a compliance report. | [`learning-certifications.md`](../../../src/CrestApps.Docs/docs/modules/learning-certifications.md), [`CertificationRecord.cs`](../../../src/Abstractions/CrestApps.OrchardCore.Skills.Abstractions/Models/CertificationRecord.cs) |
| Required learning | Rules per audience with due dates, reminders, escalation to the manager and exemptions; a team view for managers on staff records. | [`learning-programs.md`](../../../src/CrestApps.Docs/docs/modules/learning-programs.md) |
| Surveys | A Net Promoter Score template and a **Course feedback** template exist; invitations go to users, audiences and addresses, and a workflow task sends one. Survey Invitations sends its own reminders, honors opt-outs and keeps a minimum group size for anonymous results. Course feedback is a course item answered inside the course. Learning has a Course Completed workflow event, so a site can build a later survey by hand with a timer; nothing ships that does it. | [`survey-templates.recipe.json`](../../../src/Modules/CrestApps.OrchardCore.Surveys/Migrations/survey-templates.recipe.json), [`course-feedback-template.recipe.json`](../../../src/Modules/CrestApps.OrchardCore.Learning.Surveys/Migrations/course-feedback-template.recipe.json), [`SendSurveyInvitationTask.cs`](../../../src/Modules/CrestApps.OrchardCore.Surveys/Workflows/SendSurveyInvitationTask.cs) |

### 2.3 The Moodle import on main

The feature **Learning Moodle Import** reads one course backup (`.mbz`, zip or tar.gz) through Bulk Import on the Course type. It is a course content import. Verified line by line in [`MoodleBackupReader.cs`](../../../src/Core/CrestApps.OrchardCore.Learning.Core/Moodle/MoodleBackupReader.cs) and [`MoodleImportHandler.cs`](../../../src/Modules/CrestApps.OrchardCore.Learning.Assessments/ContentTransfer/Moodle/MoodleImportHandler.cs):

| In the backup | Read and used | In the backup but not read or not used |
| --- | --- | --- |
| `moodle_backup.xml` | Backup type (only `course` is accepted), site address and site identifier hash, release, list of sections and activities | Backup settings (whether people are included) |
| `course/course.xml`, sections | Names, summary, id number, dates, format, visibility, own category name, sections and order | The path of parent categories (the backup has only the course's own category), tags, custom fields |
| `course/enrolments.xml` | Enrolment **methods**: self with or without key, manual, cohort sync, duration | `user_enrolments`: who is enrolled, from and until when |
| Course completion (`completion.xml`) | Course completion **criteria** and how they combine, looked for at `course/completion.xml`. Moodle writes the file at the root of the backup (G22). | `course_completions` and per-criterion completions: who completed what and when |
| `gradebook.xml` | The course's maximum grade | Grade categories, weights, manual items, letters, and every `grade_grade` |
| `activities/*/module.xml`, `<type>.xml`, `inforef.xml`, `grades.xml` | Settings of `scorm`, `imscp`, `resource`, `url`, `page`, `label`, `quiz`, `assign`, `feedback`, `choice`; maximum and passing grade; files | Attempts, submissions, answers, SCORM tracks, per-person completion, grade history; every other activity type is reported as a failed row |
| `questions.xml` | The newest ready version of each question, nine question types | Older question versions, other types |
| `files.xml`, `files/` | Files of the activities that are imported | Files of people |
| Not opened at all | | `users.xml`, `roles.xml` and `course/roles.xml`, `groups.xml`, `badges.xml`, `grade_history.xml`, `scales.xml`, `outcomes.xml`, `course/competencies.xml`, comments, calendar, logs |

Importing the same course again updates it: a course and its items keep a source identifier made of the site key and the Moodle ids ([`LearningSourceIndex.cs`](../../../src/Core/CrestApps.OrchardCore.Learning.Core/Indexes/LearningSourceIndex.cs)). Its tests build synthetic backups ([`MoodleBackupBuilder.cs`](../../../tests/CrestApps.OrchardCore.Tests/Learning/Moodle/MoodleBackupBuilder.cs)); no backup made by a real Moodle is in the repository.

Record-level import already exists in another shape. Recipe steps write past records to the stores, and the write itself raises no notice: enrollments with progress and completion ([`LearningEnrollmentsRecipeStep.cs`](../../../src/Modules/CrestApps.OrchardCore.Learning/Recipes/LearningEnrollmentsRecipeStep.cs)), survey responses, which are quiz attempts ([`SurveyResponsesRecipeStep.cs`](../../../src/Modules/CrestApps.OrchardCore.Surveys/Recipes/SurveyResponsesRecipeStep.cs)), coursework submissions ([`LearningSubmissionsRecipeStep.cs`](../../../src/Modules/CrestApps.OrchardCore.Learning.Coursework/Recipes/LearningSubmissionsRecipeStep.cs)), package run-time states ([`LearningPackageRuntimeStatesRecipeStep.cs`](../../../src/Modules/CrestApps.OrchardCore.Learning.Packages/Recipes/LearningPackageRuntimeStatesRecipeStep.cs)), and certificates and skills ([`SkillsRecipeStep.cs`](../../../src/Modules/CrestApps.OrchardCore.Skills/Recipes/SkillsRecipeStep.cs)). They are the reuse point of the mover. The upkeep that runs every hour afterwards ([`SkillsDailyBackgroundTask.cs`](../../../src/Modules/CrestApps.OrchardCore.Skills/BackgroundTasks/SkillsDailyBackgroundTask.cs), [`CertificationUpkeepBackgroundTask.cs`](../../../src/Modules/CrestApps.OrchardCore.Learning.Certifications/BackgroundTasks/CertificationUpkeepBackgroundTask.cs), [`LearningDailyBackgroundTask.cs`](../../../src/Modules/CrestApps.OrchardCore.Learning/Services/LearningDailyBackgroundTask.cs), [`RequiredLearningBackgroundTask.cs`](../../../src/Modules/CrestApps.OrchardCore.Learning.Programs/Services/RequiredLearningBackgroundTask.cs)) does not know that a record was imported: a certificate that expired years ago would still get its expiry notice, and an old due date its reminder.

### 2.4 What Moodle offers as a source

Read in Moodle's own source on GitHub (`main`, and `MOODLE_401_STABLE` to `MOODLE_503_STABLE` where a version matters).

| Source | What it has | What it lacks |
| --- | --- | --- |
| Course backup with people ([`backup_stepslib.php`](https://github.com/moodle/moodle/blob/main/public/backup/moodle2/backup_stepslib.php)) | Users of the course with profile fields, enrolments, roles, groups, completion, grades and their history, attempts with question steps, submissions, SCORM tracks, course competencies, manual badge awards, logs | One course at a time. No cohort members, no learning plans, no category tree, no issued badges (`badge_issued`), no certificates of site-level plug-ins. The password field is written only when the site sets `$CFG->includeuserpasswordsinbackup`. A gradebook is left out when not every graded activity is included. |
| Database and file store ([`install.xml`](https://github.com/moodle/moodle/blob/main/public/lib/db/install.xml)) | Everything, with the same ids the backups use: `user`, `user_info_data`, `cohort`, `cohort_members`, `role_assignments`, `context`, `course_categories`, `user_enrolments`, `course_completions`, `course_modules_completion`, `grade_items`, `grade_grades`, `quiz_attempts`, `question_attempts`, `badge_issued`, the `competency_*` tables, files by content hash | Needs access to the server. The schema changes between versions: SCORM tracks are in `scorm_scoes_track` up to 4.2 and in `scorm_attempt`, `scorm_element` and `scorm_scoes_value` from 4.3; `question_bank_entries` does not exist in 3.9. |
| Web services ([`services.php`](https://github.com/moodle/moodle/blob/main/public/lib/db/services.php)) | `core_user_get_users`, `core_cohort_get_cohorts`, `core_cohort_get_cohort_members`, `core_enrol_get_enrolled_users`, `core_course_get_contents`, `core_completion_get_activities_completion_status`, `core_badges_get_user_badges`, `core_competency_list_*`, `mod_quiz_get_user_quiz_attempts` and others | Password hashes, grade history, question definitions for re-use. Slow for a whole site, and the site owner has to enable and authorize each function. |
| Command line | `admin/cli/backup.php --courseid=N --destination=PATH` writes a course backup; it has no switch for people, so it follows the site's backup defaults (people included unless the site changed that). `admin/cli/maintenance.php --enable` closes the site for the cut-over; command-line scripts still run then ([`setup.php`](https://github.com/moodle/moodle/blob/MOODLE_405_STABLE/lib/setup.php)). | Needs shell access and PHP on the Moodle server. |
| Passwords ([`password.php`](https://github.com/moodle/moodle/blob/main/public/lib/classes/authentication/password.php)) | From 4.3: `crypt()` SHA-512 in the form `$6$rounds=10000$salt$hash`, with an optional site pepper appended to the password. Before: bcrypt. Both are one-way hashes that can be checked elsewhere. | A site with peppers needs the peppers from `config.php`. [Accounts with older MD5 hashes were given random passwords in 4.3](https://docs.moodle.org/503/en/Password_hashing). |

## 3. Gaps

**Hosting (generic)**

- **G1** Sites are sold only from the Default tenant, beside the tenant broker, so creating a tenant has two owners and a sold site has none of the hierarchy's quota, database strategies, activity trail or delegated sign-in (2.1).
- **G2** A customer site cannot have its own domain through the hierarchy, and nothing obtains certificates (2.1, "Not included").
- **G3** A child made by the broker has only a disabled bootstrap administrator; the buyer gets no account of their own (2.1).
- **G4** No limits per plan (storage, learners, staff, e-mail), no measurement of use, and the policy is per parent, not per child (`ParentTenantPolicy`).
- **G5** An agreement cannot change plan. The payment provider can change a recurring amount with proration (`UpdateRecurringAsync` in [`ICheckoutRecurringPaymentProvider.cs`](../../../src/Abstractions/CrestApps.OrchardCore.Checkout.Abstractions/Services/ICheckoutRecurringPaymentProvider.cs)), but nothing in Subscriptions calls it.
- **G6** Late payment has a grace period and workflow events but no notices, although Follow-ups could send them, and the module's page says so ("What is still missing is a dunning email sequence"). The grace period is not on the settings page.
- **G7** Work that is due in a site nobody has visited since a restart (reminders, renewals, expiries) waits for a visit (2.1).
- **G8** No backup, single-site restore, export for a leaving customer, or proof of removal.
- **G9** No way to upgrade many sites in waves with a stop when one fails, no record of each site's version and migration result, no per-site health, no capacity figure.
- **G10** Support staff have standing grants; a grant has no end date, no reason and no consent of the customer ([`AccessGrant.cs`](../../../src/Abstractions/CrestApps.OrchardCore.TenantHierarchy.Abstractions/Models/AccessGrant.cs)).

**Training business**

- **G11** No setup recipe creates a training site, and the setup guide has no course steps (2.1).
- **G12** Multi-frame course packages need a second host name for package content ([`learning-packages.md`](../../../src/CrestApps.Docs/docs/modules/learning-packages.md), "The package content host"); a child has one host.
- **G13** An agreement can record any entitlement kind, but the plan side only copies roles from `SubscriptionEntitlementPart` ([`SubscriptionActivationCheckoutHandler.cs`](../../../src/Core/CrestApps.OrchardCore.Subscriptions.Core/Handlers/SubscriptionActivationCheckoutHandler.cs)), so "all courses while you subscribe" cannot be sold.
- **G14** Not sold today: a place in a dated class held during checkout, seats for a learning path or a bundle, paid certification renewals. A refunded learning path is not taken back (2.2).
- **G15** A client's training contact sees seats and progress, but no compliance status or certificates of their people.
- **G16** Surveys has the engine, but there is no needs assessment template, no rule that sends an evaluation weeks after a course (only a workflow a site builds itself), no evaluation report across courses and instructors (2.2).

**Moodle mover**

- **G17** No people, records or history are carried (2.3), and what a recipe imports is not marked as past, so later upkeep treats it as new.
- **G18** The site-level data that no course backup holds has no reader (2.4).
- **G19** The import report lists what failed. It does not account for every source record, so nobody can prove that nothing is missing.
- **G20** No dry run, no mapping of roles and fields, no comparison of counts and grades, no redirects from Moodle addresses.
- **G21** A certificate issued by Moodle has a code of up to 40 characters (`customcert_issues.code`); the verification index of Skills holds 26 ([`SkillsIndexSchema.cs`](../../../src/Core/CrestApps.OrchardCore.Skills.Core/Indexes/SkillsIndexSchema.cs)) and looks up only codes the site made.
- **G22** Every test uses synthetic backups, so nothing proves the import against a real Moodle of any version (2.3). One difference is already visible by reading both sides: the reader and the test builder use `course/completion.xml`, while Moodle 3.9 to `main` write course completion as `completion.xml` at the root ([`backup_final_task.class.php`](https://github.com/moodle/moodle/blob/main/public/backup/moodle2/backup_final_task.class.php) adds it, and only [`backup_course_task.class.php`](https://github.com/moodle/moodle/blob/main/public/backup/moodle2/backup_course_task.class.php) writes under `course/`). The missing file raises no error, so from a real backup the criteria are missed and the course is imported as one that never completes ([`MoodleImportHandler.cs`](../../../src/Modules/CrestApps.OrchardCore.Learning.Assessments/ContentTransfer/Moodle/MoodleImportHandler.cs) sets `NeverCompletes` when it finds no criteria). 05-P0-6 fixes it.

## 4. Definition of complete

Numbers marked *proposed* are confirmed or changed once, in 05-P0-1, before building starts; after that a builder cannot change them.

**Hosting and training business**

- **A1 From visitor to site.** On a fresh installation, an anonymous visitor buys a plan with a Stripe test card and gets a ready site. Over 50 purchases, 5 at a time, every purchase ends in a ready site and 95% are ready within 10 minutes of payment (*proposed*). Run by the load harness (05-P3-9).
- **A2 To the first sale.** In the new site the owner, using only the setup guide, sets logo and colors, imports a SCORM package, prices the course, connects a second Stripe test account, sells the course to a learner; the learner completes it and gets a certificate that the public page verifies. The payment exists in the customer's Stripe account and not in the operator's. One browser journey, desktop and phone (05-P4-12).
- **A3 Limits.** For each limit kind, a site at its limit behaves as section 5.4 says, a learner who is already enrolled is never blocked, and the console shows the same usage number as a direct count in the site.
- **A4 Money and access.** A clock-driven test takes one site through trial, renewal, failed renewal, notices, grace, suspension, payment and resumption, plan change up and down, cancellation at period end and removal after retention. At every step the agreement, the gateway and the site agree; the reconciler finds zero differences.
- **A5 Domains.** A customer's own domain works over HTTPS only after its ownership record was found, stops working when the site is removed, and the certificate endpoint refuses every host that is not in the registry.
- **A6 Capacity.** 200 customer sites with the seeded profile in section 5.9 run on one application server for 8 hours with 95% of learner pages under 1 second, errors under 0.1%, no due background work more than 10 minutes late, memory under 80% (*proposed*). The report names the server size, the database and the first resource that runs out.
- **A7 Upgrade.** The same 200 sites, made by the previous build, are upgraded in waves. A planted failure in the first wave stops the upgrade, and rolling back restores service with no site beyond the first wave touched. A clean run upgrades all, and record counts and sampled records per site are the same before and after.
- **A8 Backup.** One site is restored to a chosen time without touching any other. Targets: at most 15 minutes of data lost on PostgreSQL or SQL Server and 60 minutes on SQLite, 4 hours to be back (*proposed*; 15 minutes and 4 hours are also the targets of PR #1558's runbook). A restore drill runs weekly by itself and reports. *Measured (2027-01-02, 05-P3-2):* bringing the database of one site to a chosen minute took 0.8 s on a PostgreSQL 16 server with 5 databases (119 MB, 144 MB of log since the base backup), 2.8 s with 50 (995 MB, 864 MB) and 14.9 s with 200 (3.9 GB, 3.3 GB), in a container with 15 GB of memory and everything on one local disk. It grows with all databases of the server, so a real server needs its own run (`PostgreSqlMomentProviderTests.Measure`).
- **A9 Leaving.** A customer downloads a package that a separate, empty installation of this repository on the same kind of database restores to a working site with the same counts; after removal and the retention period, a scan finds no database, file, certificate, backup or host entry of that site.
- **A10 Isolation.** A test enumerates every path between two customer sites, and between a customer site and the seller tenant (addresses, broker calls, files, cookies, background work, backups, console, support access, mover), and each is refused.

**Moodle mover**

- **A11 Every record has an outcome.** For every exported table, the outcomes (created, updated, unchanged, merged, mapped to nothing by choice, not carried with a reason, failed) add up exactly to the number of rows the exporter counted in Moodle. Checked by the importer itself and by an independent script.
- **A12 Records match.** On the seeded Moodle sites and on at least one real site: 100% of course completions with the same date; 100% of final course grades within 0.01 percentage point or named in the difference report with a reason; 100% of issued certificates verify by their old code; 100% of enrolments with the same period and state.
- **A13 Dry run and repeat.** A dry run writes nothing but its own report (checked by comparing the database and file store before and after) and predicts every outcome of the real run on unchanged data. A second run on the same package changes nothing. A run on a newer package changes only what changed.
- **A14 Versions.** A11 to A13 pass for Moodle 4.1, 4.5 LTS and 5.3 LTS, on MySQL or MariaDB and on PostgreSQL. Moodle 3.9 to 4.0 is best effort with its differences listed.
- **A15 Old addresses.** Links to courses, activities, badges and certificate verification of the old site lead to the new page or to a page that explains; none of the 1,000 sampled old addresses returns an error page.
- **A16 No surprise mail.** A full import sends no e-mail, text message, notification or webhook, and issues no new certificate, credit or credential. The same holds after every hourly and daily task has run with the clock moved 14 days on, for records that were already expired, overdue or complete when they were carried.

**Both**

- **A17** The sealed checks of section 7 pass, run by someone who did not build.
- **A18** A person who never saw the code follows the published operator guide on a clean server and completes A1, A2, A7 and A8, noting every place where the guide was wrong; those are fixed and the pass is repeated.

## 5. Design and where the code goes

### 5.1 The shape

```mermaid
flowchart TB
    V[Visitor] --> S
    subgraph Host[One application host]
        D[Default tenant<br/>platform root, no public pages]
        S[Seller tenant = parent tenant<br/>plans, checkout, agreements, operator console]
        C1[Customer site = child tenant]
        C2[Customer site = child tenant]
        D --> S
        S -->|broker: create, limit, suspend, remove| C1
        S -->|broker| C2
    end
    P[Reverse proxy<br/>certificates on demand] --> Host
    C1 --> ST1[Customer's own payment account]
    S --> ST0[Operator's payment account]
    B[Backup store] --- Host
```

**Decision 1: customers' sites are child tenants of a seller tenant.** The hierarchy already owns quota, database per site, delegated sign-in, audit and removal, and the building-block catalog says no other module sets up tenants. *Rejected:* keeping sales in the Default tenant and teaching the broker to run there, because a parent's operations run in that parent. *Rejected:* one tenant with an Account per customer, because a customer needs their own brand, domain, payment account, data and administrators.

**Decision 2: hosting is generic, training is thin.** Nothing in phases P1 to P3 names a training concept, except the bridge in 05-P1-6 that lives in a Learning module. The training solution is recipes, setup steps, survey templates and extensions inside the Learning modules, with one solution module for the setup recipe, as Commerce has for Online store. A test (05-P1-1) fails if a hosting project references a Learning project.

**Decision 3: the customer's money never passes through the operator.** Each site uses its own Stripe account through the existing connection page. *Later option:* platform-managed onboarding with Stripe Connect, where [the connected account can stay the merchant of record and carry its own disputes](https://docs.stripe.com/connect/saas/tasks/refunds-disputes), needs a platform agreement with Stripe (section 11, Q3).

**Decision 4: the mover reads records from files, never a live Moodle, and has two sources.** Both fill one interface, `IMoodleRecordSource` (tables, rows with source ids, files), so mapping, run, ledger and report are written once. A run can then be repeated, compared and tested, and a customer site never connects to a customer's database.

| Source | Who can make it | What it carries | Role here |
| --- | --- | --- | --- |
| Course backups made with people (`.mbz`) | Anyone who may back up a course in Moodle's web pages | Each course with its people, enrolments, completion, grades, attempts and submissions; not the site-level data of 2.4 | First (05-P5-3): needs nothing next to Moodle, builds on today's reader, and is enough for a provider with a handful of courses |
| Site package from the exporter | Someone with the server, or with a copy of the database and file folder | Everything, with counts taken in Moodle itself | Second (05-P5-4, 05-P5-5): the only source for which A11 can be proven for the whole site |
| Web services | An administrator who enables a token and each function | Less than the backups, call by call (2.4) | Not built (Q6) |

*Rejected:* only `.mbz`, because cohorts, category tree, learning plans, issued badges and independent counts are not in it; only web services, for the losses in 2.4; a Moodle plug-in, because many owners may not install one, it needs upkeep per Moodle version, and plug-ins are published under the GPL while this repository is MIT; a direct database connection from a customer site.

**What the exporter costs its user.** It is one self-contained executable (no .NET to install) that runs as the web server's user on the Moodle machine, because Moodle's backup command needs Moodle's own PHP. Where only a database dump and the file folder are available it runs anywhere against the restored dump, and the course backups come from the web pages.

### 5.2 Owners, reuse and new projects

| Concept | Owner | Ladder step | New types |
| --- | --- | --- | --- |
| Creating and changing a customer site from another module | TenantHierarchy | 3, missing extension point | `IChildTenantProvisioner` in `TenantHierarchy.Abstractions`, implemented by today's `ChildTenantAutomationService` |
| Hosts of a site, custom domains, ownership check | TenantHierarchy | 3 | `ChildTenantHost { Host, Purpose, State, VerificationToken, VerifiedUtc }`, `IChildTenantHostService`; `Purpose` is an open string |
| Selling a site | Subscriptions (Sites) | 2, changed to use the provisioner | `TenantOnboardingPart` gains limits and hosts; the old in-place setup code is deleted once Q1 is decided |
| Reminders about an agreement or a completed course | Follow-ups | 1 | none: kinds registered by Subscriptions and Learning Surveys |
| Limits and measured use | **new** block **Site Limits**: `CrestApps.OrchardCore.SiteLimits.Abstractions`, `.Core`, module | 4, two consumers at once (Learning, Media/e-mail) | `ISiteLimitService`, `ISiteUsageMeter`, `AddSiteUsageMeter<T>()` |
| Plan change, notices, entitlement source | Subscriptions | 3 | `ISubscriptionPlanChangeService`, `ISubscriptionEntitlementSource` |
| Backup, restore, export, removal proof | **new** block **Site Backups**: `CrestApps.OrchardCore.SiteBackups.Abstractions`, `.Core`, module | new concept, no owner found (searched "backup", "snapshot", "restore") | `ISiteBackupProvider` per database kind, `SiteBackup`, `ISiteBackupStore` |
| Upgrade waves, readiness, wake-up of idle sites | TenantHierarchy.Core (host services) | 3 | `SiteReleaseGate`, `SiteActivationScheduler`, `SiteVersionRecord` |
| Operator console | TenantHierarchy pages, extended by drivers | 2 | drivers on `ChildTenantListItem` from Subscriptions, Site Limits, Site Backups |
| Proof of accepted terms | Signatures | 1 | none: `AssentEvidence` on the agreement |
| Training sites | **new** solution module `CrestApps.OrchardCore.Learning.Business` (the pattern of `CrestApps.OrchardCore.Commerce`) | recipes and bridges only | no records |
| Outside record to our record, outcomes, run report | ContentTransfer | 3 | feature **Import Ledger**: `ImportRun`, `ImportLedgerEntry`, `IImportLedger` in `ContentTransfer.Abstractions`/`.Core` |
| Moodle reading, mapping, run | **new** `CrestApps.OrchardCore.Learning.Moodle.Core` and module, absorbing today's Moodle code | 4, move | `IMoodleRecordSource`, `MoodleSitePackage`, `IMoodleRecordCarrier` |
| Writing past records | each owner's `.Abstractions` | 3 | `ILearnerRecordImporter`, `ISurveyResponseImporter`, `ISubmissionImporter`, `IPackageStateImporter`, `ICertificateImporter`, extracted from the recipe steps, which then use them |
| The exporter | `utilities/CrestApps.OrchardCore.MoodleExporter` | new tool | .NET console application, no reference to Orchard Core |

No new block names its consumers. The catalog in [`building-blocks.md`](../building-blocks.md) gets a row per new block in the pull request that adds it. The Import Ledger is beside ContentTransfer's own import run, which counts rows and keeps failed ones but not one outcome per source record; Bulk Import can write to it later.

### 5.3 Buying, creating and naming a site

1. The checkout step of a plan asks for a site name, a title and the owner's name and e-mail. It asks for no password: the owner sets one from an invitation (G3). A custom domain is added later in the site's own page, never during checkout.
2. When the payment is confirmed, the job (kept from today, with its retries) calls `IChildTenantProvisioner.EnsureCreatedAsync` with a `CreationKey` made of the checkout session id and an `Owner` of `Subscription:{id}`. Both already exist on `CreateChildTenantRequest`, so a repeated job finds the same child.
3. `ChildTenantPlan` (feature profile, limits, plan id, plan version) is written to the child's shell settings by the broker. The feature profile is Orchard Core's own `FeatureProfile` setting, not a second mechanism. Profiles are managed in Default, so the platform names in the parent policy the ones a parent may use; the broker writes the exact name, because Orchard Core allows every feature for a name it can't find. Shell settings are host-controlled, so a site's own administrator can read but not change them.
4. The first local administrator is created through a new broker call, with no password and a single-use invitation link that expires after 7 days and can be sent again from the console. *Rejected:* keeping the buyer's password on the job.
5. A site gets three kinds of host: `Primary` (`{slug}.{sites domain}`), `PackageContent` (`{slug}.{content domain}`) and `Custom`. Learning Packages reads its content host from a host with that purpose when its own setting is empty.

### 5.4 Limits

| Limit | Counted as | At the limit |
| --- | --- | --- |
| Learners in a month | People with at least one learning activity in the calendar month, in the site's time zone | New enrollments are refused with a message to staff, and the cart refuses the course before payment. Anyone already enrolled, or who has already paid, is let in and counted above the limit. |
| Storage | Bytes in the tenant's media, attachments, protected files and packages | New uploads refused. Learner submissions get 10% more room before refusal. |
| Staff accounts | Enabled users with a role that opens the admin | New staff roles refused |
| E-mails in a day and month | Messages sent, from `IEmailServiceEvents.SentAsync` (Orchard Core) | Bulk mail is held first, in Outreach, which already owns sending limits; the event itself does not say what kind a message is. Everything else continues up to a separate hard cap, refused in `ValidatingAsync`. |
| Published courses | Published Course items | Publishing refused, editing allowed |

Rules: warnings at 80% and 95%; a limit is checked under the same lock that does the counted action, or is documented as approximate; a downgrade never deletes or hides anything, it only stops growth; an operator can grant a dated exception with a reason. Learning asks through a new extension point, `IEnrollmentGuard` (returns allow or a refusal), asked by `DefaultEnrollmentService` before a new enrollment and by `LearningCartLineHandler` before payment. An enrollment from a paid order passes with the refusal recorded, so nobody pays for a course they cannot open.

### 5.5 Late payment, suspension and coming back

The agreement stays the single source of "current". Notices are Follow-ups kinds on the agreement: `SubscriptionPastDue` (counted from the first failure), `SubscriptionGraceEnding` (before the grace period ends) and `SubscriptionTrialEnding` (before the trial ends). Their handlers send a registered `ITemplatedEmailSender` kind and the follow-up is canceled when the agreement is current again. The notice that a site was suspended is sent by the lifecycle handler that suspends it. A suspended site answers visitors with a neutral page and sends its owner to the seller tenant's payment page. Because a suspended tenant does not run, that page is served by the host from the registry (today's `UnavailableAddressMiddleware` is the hook). A daily reconciler compares agreement, gateway and site state, repairs what is certain and lists the rest.

### 5.6 Domains and certificates

- Wildcard certificates cover the sites domain and the content domain. Let's Encrypt [allows 50 new certificates per registered domain every 7 days](https://letsencrypt.org/docs/rate-limits/), so one certificate per site on the operator's domain is not an option at this size.
- A custom domain is added with a TXT record that carries a token; it routes only after the record is found, is checked again every week, and stops routing after 14 days without it (with notices). A host belongs to one site in the whole installation.
- The reference proxy is Caddy with [on-demand TLS restricted by an "ask" endpoint](https://caddyserver.com/docs/automatic-https#on-demand-tls). The host answers `ask` on a loopback port for verified hosts of running or suspended sites, and refuses everything else. Any proxy that can ask an endpoint, or a cloud front door, can replace it.
- The sites domain should be on the private section of the Public Suffix List, as `tenant-hierarchy.md` already advises; that is a request a person makes.

### 5.7 Backup, restore, leaving

A backup is one site at one moment: database, files (media, attachments, protected files, packages), shell settings without secrets that belong to the host, data protection keys, build version and a manifest with counts and hashes. Providers: SQLite (online backup API), PostgreSQL (`pg_dump` per database or schema), SQL Server (native backup per database; a hosted server without it uses its own restore service). Files are stored by content hash so a daily backup writes only new files. Database and files are not one transaction: the database is copied first, the files it names after, and a file that disappeared in between is listed in the manifest. The manifest is encrypted and the store is outside the server.

**Losing 15 minutes, not a day.** Dumps alone cannot reach A8. PostgreSQL's point-in-time recovery works on a whole server, not one database ([continuous archiving](https://www.postgresql.org/docs/current/continuous-archiving.html)), so restoring one site to a moment means recovering the server's base backup and log to a scratch server, dumping that one database and loading it. SQL Server restores one database from its log backups. The restore time of a site therefore depends on the size of all sites on that PostgreSQL server, which 05-P3-2 measures.

A restore always goes to a new database and folder, is checked against the manifest, and is switched in by changing the shell settings; the previous one is kept until a person removes it. The customer's export is the same format with the keys re-wrapped under a passphrase, plus plain CSV and Excel files of people, enrollments, completions, grades, certificates and orders made by Reports. A restore needs the same kind of database; moving between kinds is not offered. *Reason for the format:* because the software is open source, a leaving customer can run the whole site elsewhere, which is the strongest possible export.

### 5.8 Upgrading every site

All sites in a process run the same build, so a wave cannot mean two builds in one process. Orchard Core creates a placeholder for a tenant at start and builds it only at its first request ([`ShellHost.cs`](https://github.com/OrchardCMS/OrchardCore/blob/main/src/OrchardCore/OrchardCore/Shell/ShellHost.cs)), and its data migrations run then. That gives a safe procedure:

1. **Rehearse.** Restore last night's backup of every site to a staging host, start the new build, activate each site, run its smoke checks, compare counts.
2. **Close.** Take a backup of the Default tenant, the seller tenant and the first wave. Start the new build with the *release gate* on: every site answers 503 with a maintenance page and nothing activates it.
3. **Release in waves.** Activate Default, the seller tenant, then wave 1 (operator's demo site and volunteers), and check each. A failure stops the gate.
4. **Go on or go back.** Going back restores only the released sites and starts the old build; a site that was never released was never migrated.
5. **Record.** `SiteVersionRecord` keeps build, migration results, duration and checks per site.

The gate rests on step 2 being true: nothing may activate a gated tenant. 05-P3-6 proves that first and stops if it is not.

*Rejected for now:* two installations with sites moved between them. It allows longer canaries but splits the registry and the console. Backup and restore make it possible later.

### 5.9 Background work of idle sites and capacity

`ShellWarmup` loads every site at start, which costs memory for all of them; without it, work in quiet sites waits. The *site activation scheduler* keeps a next-due time per site (each site reports it when it goes quiet), wakes a site when something is due, limits how many start at once, and lets idle sites be released. 05-P0-3 measures both modes first; if 200 warmed sites fit comfortably, the scheduler is reduced to a staggered warm-up and this is recorded.

Load profile for A6: 200 sites, each with 10 courses (2 packages, 2 quizzes, 1 class), 200 learners, 1,000 enrollments and one year of records; 60 sites active at once with 400 concurrent learners in total, 5 purchases a minute, 2 package imports and 1 report export at any time, 20 sites receiving their first visit in a minute after a restart. Each child database has its own login, so each site has its own connection pool; the pool settings come from the database pool's connection string and are part of what is measured.

### 5.10 The training solution

- **Setup recipe `TrainingBusiness`**: Learning with learner pages, categories, self-enrollment, assessments, packages, certifications, coursework, classes, Learning Commerce, Learning Surveys, products listing, checkout, orders, Stripe, tax, invoicing, accounts with members, theming, reports; roles; catalog; a certificate template; draft privacy and terms pages.
- **Setup guide**: six `IStoreSetupStep`s of Learning modules: brand, first course (import a package or start blank), price, certificate, team seats (optional), test enrollment. Existing Stripe, currency, tax and test order steps stay.
- **Seller recipe `SiteSellerStore`** in the hosting layer (three plans with placeholder prices, plans page, terms acceptance, console menu) and **`TrainingSellerStore`** in the solution module, which only sets the plan texts and the training recipe name.
- **Evaluation** on Surveys, with no second survey engine: a needs assessment before enrolling, course feedback at the end, a follow-up some weeks later to the learner and, separately, to their manager, and the recommendation question. A rule says which survey, who, how many days after completion, and which courses.

### 5.11 The Moodle package and the run

**Package.** `manifest.json` (format version, Moodle release, site identifier hash, time, tables with row counts, hash of every part), `records/<table>.jsonl` with source ids, `courses/<id>.mbz` made by Moodle's own command, `files/<hash>`. It is written in volumes of at most 1 GB so an upload can resume and a later package carries only new files. Password hashes and evidence files are included only on request; a package that has them must be encrypted with a passphrase.

**Why both backups and tables.** The content importer is built and tested on course backups; the tables carry what backups lack. They join on the ids the importer already keeps in `LearningSourceIndex` (site key, course id, course module id). In a package, people and records come from the tables only, even when the backups inside also hold them, so nothing is counted twice. The tables are read after the last backup was written; on a site in use a record can then name content newer than its backup, which is reported, and the final package is made with Moodle in maintenance mode, where that cannot happen.

**Ledger.** `ImportLedgerEntry { SourceSystem, SourceKind, SourceId, TargetKind, TargetId, SourceHash, TargetVersion, Outcome, Reason, RunId }`, unique by system, kind and id. The outcome comes from one place, so the report, the totals, the repeat run and the redirects all read the same data. When a person changed a carried record on the new site since the last run, a newer source value does not overwrite it; the row is listed as a conflict.

**Order.** people → roles → categories → cohorts → courses → course staff → enrolments → activity completion → attempts, submissions, tracks → grades → course completion → certificates and badges → competencies and plans → archive. Each stage is a leased work queue in batches of 200, can pause, resume and be repeated alone, and never raises observers. Carried records are marked, and records already expired, overdue or complete at the time of the move are written with their reminders spent. A run belongs to a mapping version, so a changed mapping starts a new run.

**What becomes what**

| Moodle | Becomes | Rules worth knowing |
| --- | --- | --- |
| `user`, profile fields | User, mapped fields | Matched by an earlier ledger entry, then by e-mail only when both sides are unique. Duplicate e-mails, guest, deleted and system accounts are decided on the mapping page. A suspended account becomes disabled. |
| Password | Nothing by default | Default: the person signs in with **Sign in with an email code** or resets. Option: carry the hash (5.12). `ldap`, `oauth2`, `oidc`, `saml2` accounts map to an external login by provider where the site has one. |
| `role_assignments` | Site role, course staff or nothing | System-level roles map to site roles. Course teachers and non-editing teachers become course staff. A category-level role is expanded to the courses under it and listed. No role maps to Administrator without a person ticking it for that person. |
| `course_categories` | The category taxonomy with its full tree | |
| `cohort`, `cohort_members` | Cohorts of Users | Cohort sync of a course then works as it does today |
| `groups`, `groupings` | A cohort per group, or nothing (choice) | Restrictions by group stay reported |
| `user_enrolments` | `Enrollment` with a grant of source `Moodle`, start, end and state | Several methods on one course become several grants on one enrollment |
| `course_completions`, `course_modules_completion` | Completed enrollment with its snapshot; item progress | Dates kept. A completion Moodle recorded stays a completion even if our rules would not give it; the snapshot says "carried from Moodle". |
| `grade_items`, `grade_grades` | Item scores and the course grade | The final course grade is carried as a recorded value. For an open course our calculator takes over with the next result, so the difference is shown before cut-over, per course. |
| `quiz_attempts` and question attempts | `SurveyResponse` | Always: number, times, score, result. Answers when the question version is the one imported. Otherwise the readable summary Moodle stores (`questionsummary`, `responsesummary`, `rightanswer`) is attached to the attempt. A carried attempt is never rescored. |
| SCORM tracks | `PackageRuntimeState` with `AttemptScores` | Suspend data is kept for open attempts of SCORM 1.2 and 2004 packages with the same package hash |
| `assign_submission`, `assign_grades` | Coursework submissions, grades, feedback, files | Marking workflow states other than the final one are reported |
| Feedback and choice answers | Survey responses | Anonymous ones stay anonymous |
| `customcert_issues`, other certificate plug-ins, `badge_issued` | `CertificationRecord` marked as carried, with the old code; a Digital Credential definition for a badge, without re-signing | The old PDF is attached when Moodle kept one |
| Competency frameworks, ratings, plan templates, plans | Skill categories and skills, skill assignments, learning paths, path progress | Nested competencies are flat in Skills and reported. A template becomes a path from the courses linked to its competencies; one with no linked course is reported. |
| Forums, glossaries, wikis, databases, messages, blogs, comments, unsupported activities | A read-only archive per course (HTML and files) for staff | Counted as "not carried" with the archive's address |
| Logs | Not carried | Row count reported; the operator keeps the Moodle database |

### 5.12 Carrying passwords

`ILegacyPasswordVerifier` in `Users.Abstractions`, with bcrypt and SHA-512 crypt implementations, sits behind a decorator of ASP.NET Core Identity's `IPasswordHasher`. A carried hash is stored with a marker, checked at the first sign-in, and replaced by the site's own hash at once; after 90 days unused ones are cleared and the person uses a code. bcrypt comes from BouncyCastle, which the repository already references; SHA-512 crypt is written against the published test vectors. A site pepper is typed in once, kept as a secret, and deleted with the last carried hash. It is off by default because it moves credentials between systems.

## 6. Work

Each item is headed (size; what it needs first). Sizes: S up to about 500 changed lines, M up to about 1,500, L up to about 3,000, tests included. Phases P1 to P4 and P5 to P7 are two tracks that can run side by side after P0. Within a phase, items without a shared "needs" can run side by side.

### P0. Baseline, decisions and proofs

**Goal:** know what is true before building on it. **Entry:** none. 05-P0-2 and 05-P0-3 matter to hosting only, 05-P0-4 and 05-P0-5 to the mover only. **Exit:** each spike has a written answer in this file (a "Findings" line under the item), numbers in section 4 are fixed, and Q1 and Q4 are decided.

- **05-P0-1 Baseline of today's path** (size S; needs nothing)
  - Build: a scripted walk of buying a site and importing one course backup on current `main` with the Test payments provider, using `OrchardTestHost`; a table of each manual step between "paid" and "first course sold" and between "Moodle backup" and "learner sees their history".
  - Checks: the script runs twice with the same result; the table names every step a person had to do; the proposed numbers of section 4 are confirmed or changed with a reason.
- **05-P0-2 Spike: sell from a parent tenant** (size S; needs PR #1319 merged)
  - Build: a throwaway branch where a parent tenant takes a plan purchase and creates the child through `ChildTenantAutomationService`, with `DefaultTenantOnly` lifted.
  - Checks: answers written for: does a checkout with each payment provider finish in a parent; do the provisioning job's payment rules of PR #1319 work outside Default; how a parent confirms a plan's feature profile (PR #1319 refuses a sale without one it can confirm, and a parent can't enable Orchard Core's Feature Profiles); which of its address rules move into TenantHierarchy; can an existing ordinary tenant be adopted as a child.
  - Findings, from building 05-P1-4 in place of a throwaway branch:
    - *Does a checkout finish in a parent?* With the Test provider and with Pay Later, yes (`SitesOfAParentStoreTests`). No payment module is limited to the Default tenant. **Not answered:** Stripe and the other gateways were not run in a parent. That needs test accounts (section 9).
    - *Do the payment rules of PR #1319 work outside Default?* Those the tests reach do: a site bought with Pay Later waits for its payment, and is created after the payment is found. What read Orchard Core's tenants directly had to branch, into `SoldChildTenants`. Giving up an unpaid site and refunds have no test of their own in a parent.
    - *How does a parent confirm a feature profile?* It asks the broker, which reads the profiles of the Default tenant and returns those the parent's policy names. A plan in a parent may also name none.
    - *Which address rules moved?* The reserved host labels and the suggestion of a label (`TenantAddresses`), and the matching of feature profile names (`FeatureProfileNames`). The Public Suffix List and the prefix rules stay in Subscriptions until 05-P1-5, because a child has no prefix and no domain of its own yet.
    - *Can an ordinary tenant be adopted as a child?* No. The platform's Move and Adopt actions take only a tenant that is a child already, such as one whose parent is gone. Sites sold from Default keep running there (Q1).
- **05-P0-3 Spike: weight of a site** (size S; needs nothing)
  - Build: a script that creates 25, 50, 100 and 200 sites, each set up with a setup recipe and then **Learning setup** (which is not a setup recipe), and measures memory per loaded site, start time cold and warm, database connections, and the same with `ShellWarmup` on, on SQLite and PostgreSQL.
  - Checks: a table with the server's CPU and memory; a decision for 5.9 (scheduler or staggered warm-up); repeated after PR #1706 merges, because it changes how background work runs.
- **05-P0-4 Moodle test lab** (size M; needs a machine that can pull container images, see section 9)
  - Build: `tests/moodle-lab/` with a compose file per version (4.1, 4.5, 5.3; MariaDB and PostgreSQL), a seeding script that uses Moodle's own test generator and scripted learners to create people, cohorts, enrolments, attempts, grades, submissions, completions, certificates (the custom certificate plug-in), badges and learning plans from a fixed seed, and a file of expected answers.
  - Checks: two runs with one seed give the same expected-answers file; it covers every row of the table in 5.11; at least one course has a quiz whose question was edited after attempts, one a person with two enrolment methods, one an overridden grade, one a suspended enrolment, one duplicate e-mail.
- **05-P0-5 Today's importer against real backups** (size S; needs 05-P0-4)
  - Build: import the lab's course backups with today's feature; list what breaks per version.
  - Checks: a table of version by activity type with result; each defect becomes a failing test in 05-P5-1.
  - Findings (2027-01-01, the 17 backups of `tests/moodle-lab/backups`, two databases): the three versions give the same course; they differ only in two kinds that older versions don't have. Every defect is fixed in 05-P5-1 and has a test in `MoodleLabBackupTests` or `MoodleLabImportTests`.

    | Activity | 4.1 | 4.5 | 5.3 | Defect found |
    | --- | --- | --- | --- | --- |
    | Page, URL, file, label, IMS package | Imported | Imported | Imported | None |
    | SCORM package | Imported | Imported | Imported | Its points didn't count toward the course grade |
    | Quiz | Imported | Imported | Imported | Its points didn't count toward the course grade; the points a quiz gives a question and the part each choice gives were lost; random questions from subcategories were dropped; an answer worth part of the points was dropped without a word; a matching question with extra answers was refused; choices got new ids on each import |
    | Assignment, choice | Imported | Imported | Imported | None |
    | Feedback | Imported | Imported | Imported | A number became a long text |
    | Subsection | Not in this version | Imported | Imported | Reported as lost, and its items came last |
    | Question bank (`qbank`) | Not in this version | Not in this version | Nothing to import | Reported as a lost activity |
    | Forum, glossary, book, folder, lesson, wiki, database, workshop, external tool | Reported | Reported | Reported | None: the site has no item for them |

    Course completion had two defects: a course that completes on a grade or a role also asked for every tracked activity, and one that needs a grade nothing in it gives completed without it.
- **05-P0-6 Read course completion where Moodle writes it** (size S; needs nothing)
  - Build: `MoodleBackupReader` reads `completion.xml` at the root of the backup, and the old place only when the root has none; `MoodleBackupBuilder` writes it at the root; the completion file is named in the report when it is missing from a course that has completion turned on; the documentation page lists the right path.
  - Checks: a test with the root path fails before the change and passes after; a course with an activity criterion, a grade criterion and a role criterion imports all three; a course without the file and with completion on is reported instead of silently set to never complete (Moodle also leaves the file out when an activity was left out of the backup); confirmed on the first backup of 05-P0-4.
  - Findings (2027-01-01): built and covered by synthetic backups with the file at the root. Still to confirm on a backup made by a real Moodle (05-P0-4). A missing file keeps the completion of a course imported before; a new course never completes and the report says why.

### P1. Hosting building blocks

**Goal:** a parent tenant can sell, name, limit and measure sites. **Entry:** PR #1319 merged; 05-P0-2 answered. **Exit:** in the integration host, a plan bought in a parent gives a running child with limits, two hosts and an invited owner, with no training feature enabled.

- **05-P1-1 A contract for creating and changing children** (size M; needs 05-P0-2)
  - Build: `IChildTenantProvisioner` (`EnsureCreatedAsync`, `EnsureSuspendedAsync`, `EnsureResumedAsync`, `EnsureRemovedAsync`, `FindByOwnerAsync`) and `IChildTenantObserver` (created, failed, suspended, resumed, removed) in `TenantHierarchy.Abstractions`; implemented by the existing automation service; workflow tasks call the same contract.
  - Checks: the existing workflow and lifecycle integration tests pass unchanged; a repeated create with the same key gives one child under two parallel calls; an architecture test fails when a hosting project references a Learning project.
- **05-P1-2 Plan settings per child** (size M; needs 05-P1-1)
  - Build: `ChildTenantPlan` in the child's shell settings written only by the broker; Orchard Core's feature profile set per child from the names the parent policy allows (5.3), with the parent's blocked features still on top; the plan shown on the child's edit page and read-only inside the child; recipe and deployment support as for owners.
  - Checks: two children of one parent with different profiles can enable different features; a profile name that does not exist or that the policy does not allow is refused, never written; a child administrator's attempts through settings, recipe and API leave the plan unchanged; the removed feature of a downgrade is listed, not silently switched off.
- **05-P1-3 The first local administrator** (size M; needs 05-P1-1)
  - Build: a broker call that creates the owner as a local user in the child without a password; a single-use invitation (7 days) through `ITemplatedEmailSender`; resend and change of e-mail from the parent before acceptance; audit entries.
  - Checks: the link works once, expires, is void after a resend, and never appears in the parent's log or output; the owner is an administrator of that child only. Journey: `OwnerInvitationJourneyTests`.
- **05-P1-4 Sites are sold through the broker** (size L; needs 05-P1-2, 05-P1-3)
  - Build: **Subscriptions - Sites** runs in a parent tenant, which needs `DefaultTenantOnly` and its dependency on Orchard Core's Default-only `OrchardCore.Tenants` feature removed; the job uses `IChildTenantProvisioner`; the checkout step loses the password fields and shows the final address; the entitlement applier suspends and resumes through the contract with an automation actor, so a person's suspension is respected; the address rules of PR #1319 that belong to any tenant move into TenantHierarchy. Sites already sold from Default keep running and being suspended by their agreement; new sales from Default follow Q1.
  - Checks: the subscription and hierarchy suites pass; purchase to ready child in one integration test; ten parallel purchases of one name give one site and nine clear refusals; each point where the process can stop (after payment, after settings, during setup, before the invitation) recovers to exactly one site. Journey: `BuyASiteJourneyTests`.
- **05-P1-5 Hosts, custom domains and certificates** (size L; needs 05-P1-4)
  - Build: `ChildTenantHost` records in the parent registry; verified hosts written by the broker to the child's Orchard Core `RequestUrlHost` (a comma list, today one host), so Orchard Core does the routing; `IChildTenantHostService` (add, verify, make primary, remove), DNS lookup behind `IDnsTxtLookup`, weekly check, page **Domains** in the child for its owner (through the broker) and in the parent; host rules reuse the Public Suffix List code PR #1319 adds (`PublicSuffixRules`), moved with the other address rules in 05-P1-4; redirects from other hosts to the primary one; the `ask` endpoint on a loopback-only port of the host; `deploy/reference/Caddyfile` with wildcard and on-demand sections and settings documentation for other proxies.
  - Checks: unit tests for states with a fake lookup, including a record that disappears and returns; a host in use, reserved, an IP address or a public suffix is refused; a child cannot name another child's host; international names are compared in their encoded form; the endpoint answers verified, unverified, removed, unknown and malformed hosts correctly and is not reachable through any tenant host; an end-to-end run against a local ACME test server (Pebble) gets a certificate for a verified host and none for another. Journey: `CustomDomainJourneyTests`.
- **05-P1-6 A package content host for every site** (size S; needs 05-P1-5)
  - Build: the open purpose `PackageContent` created with the site from a second pattern in the parent policy; Learning Packages takes the host from a small provider interface in its own Abstractions when its setting is empty; the bridge lives in `Learning.Packages` behind `[RequireFeatures]`.
  - Checks: a synthetic multi-frame package runs in a new child with no setting entered; every other route on that host still answers 404 (existing tests run with the provided host).
- **05-P1-7 Site Limits block** (size M; needs 05-P1-2)
  - Build: the three projects of 5.2; `ISiteLimitService.CheckAsync(kind, amount)`, warnings at 80% and 95%, dated exceptions, a **Plan and usage** page in the site; recipe and deployment steps; telemetry; docs and catalog row.
  - Checks: unlimited when no plan is set, so self-hosted sites see no change; concurrent checks at the last free unit admit one; an exception ends at its date in the site's time zone. Journey: `PlanAndUsageJourneyTests`.
- **05-P1-8 Meters for storage, staff and e-mail** (size M; needs 05-P1-7)
  - Build: a storage meter over the tenant file stores with a nightly recount that corrects the running number; a staff meter from users and roles; an e-mail meter that counts in `IEmailServiceEvents.SentAsync`, refuses at the hard cap in `ValidatingAsync`, and gives Outreach a sending limit to ask before a bulk send.
  - Checks: running number equals recount after uploads, replacements, deletions and a failed upload; a held bulk mail goes out when the month turns; a password mail is sent at the bulk limit.
- **05-P1-9 Work that is due in quiet sites** (size M; needs 05-P0-3)
  - Build: `SiteActivationScheduler` as decided in 05-P0-3: next-due time per site, limited parallel starts, release of idle sites, exclusion of gated and suspended sites, metrics.
  - Checks: after a restart with no visitors, 50 sites each with a reminder due in the next hour send it within 10 minutes; at most N start together; an idle site is released and still wakes; works with two nodes and one shared lock.

### P2. Running the business

**Goal:** money, access and people in step, with one console. **Entry:** 05-P1-4. **Exit:** A4 passes with the test payment provider and a virtual clock (S2).

- **05-P2-1 Plans grant more than roles** (size M; needs nothing)
  - Build: `ISubscriptionEntitlementSource` (reads the purchased plan version and adds entitlements) used by the activation handler; the role part and the tenant entitlement move onto it; appliers that fail are retried from a leased work queue.
  - Checks: existing role tests pass; a planted applier failure is retried until it succeeds and applied once; a plan edited after purchase does not change what an agreement has.
  - Findings (2027-01-02): Built. The role part is an `ISubscriptionEntitlementSource`. The entitlement of a sold site keeps its own path, because it names the site and that is known only after provisioning. A failed applier is retried from the leased queue every 5 minutes with the state the agreement has by then.
- **05-P2-2 Change of plan** (size L; needs 05-P2-1)
  - Build: `ISubscriptionPlanChangeService` with `PreviewAsync` (new amount, credit, charge today, what is lost) and `ChangeAsync`; upgrade now with proration, downgrade at period end; the gateway is changed first through `UpdateRecurringAsync` and the agreement after its answer; pending change shown and cancellable; limits updated through `IChildTenantProvisioner`; pages for the customer and staff; workflow event.
  - Checks: preview equals what the Stripe test mode invoice says to the cent for monthly to monthly, monthly to yearly, during a trial, in the last hour of a period and with a coupon; a crash between gateway and agreement is healed by the webhook; two clicks give one change; a downgrade below present use shows what will stop growing. Journey: `ChangePlanJourneyTests`.
  - Findings (2027-01-02): Built, with pages for the customer and staff. A change starts now when it costs at least what is left of the paid period, otherwise at its end; a trial changes at once and for free; a waiting change must be taken back before another is chosen. Not offered for agreements with a fixed term or several lines. Stripe is covered by tests against a recorded API only: the comparison with real proration, and a waiting change to another interval (made with a trial end), still need a run in test mode with a real account. A card whose bank asks for 3-D Secure is refused, and the subscriber gives the card again first. The difference on an agreement this site bills is an ordinary transaction and does not make the agreement past due.
- **05-P2-3 Notices for late payment and trials** (size M; needs nothing)
  - Build: the three Follow-ups kinds of 5.5 in Subscriptions behind `[RequireFeatures]` of Follow-ups; their e-mail kinds with editable templates; the grace days on **Settings** → **Subscriptions** (the reminder days are Follow-ups' own setting); defaults of 7 days and 1 day before a trial ends; a link to update the card that signs nobody in by itself; the follow-ups shown on the agreement's page.
  - Checks: with a virtual clock, a failed renewal gives each stage in order, inside the send window and in the owner's language; paying at any stage cancels the rest; a second failure in the same window does not restart it; a process stopped between sending and recording repeats at most that one step; turning Follow-ups off leaves the lifecycle unchanged.
- **05-P2-4 A suspended site that explains itself** (size M; needs 05-P1-4)
  - Build: host pages for "suspended", "being created" and "in maintenance", with neutral text for visitors, a pay link for the owner after they sign in at the seller tenant, correct status codes (503 or 404), `noindex`; light and dark.
  - Checks: no page names the reason to a visitor; an owner goes from the page to paid and back to a running site in one journey; an unknown host still gets the unavailable page the host answers with today. Journey: `SuspendedSiteJourneyTests`.
- **05-P2-5 Reconciler** (size S; needs 05-P2-2)
  - Build: a daily job and **Check now** comparing agreement, gateway subscription and site state; certain repairs applied and audited; others listed.
  - Checks: a table of all state combinations with the expected action; run twice, the second finds nothing.
- **05-P2-6 Usage history and the console list** (size L; needs 05-P1-8)
  - Build: a nightly usage snapshot per child kept in the parent (18 months), a data set for the Report Builder, and an optional post to an Invoicing usage meter, off by default; columns and filters on the child tenants list by display drivers: plan, agreement state, use against limits, last visit, build version, last backup, open problems (a column shows nothing until its module exists); saved filters; export; bulk actions that already exist.
  - Checks: a snapshot equals the site's own page; a child that is suspended or fails is marked, not counted as zero; 500 seeded children page and filter within the page budget without opening a child; a driver whose module is off adds nothing. Journey: `SiteConsoleListJourneyTests`.
- **05-P2-7 Operator console: one site** (size M; needs 05-P2-6)
  - Build: a site page with cards from each module (agreement, use, hosts, backups, versions, health, support access, timeline with internal notes) and actions with confirmation and reason.
  - Checks: each card respects its own permission; every action appears in the audit trail with the person and reason. Journey: `SiteConsoleDetailJourneyTests`.
- **05-P2-8 Support access by consent** (size M; needs 05-P1-1)
  - Build: `AccessGrant` gains `ExpiresUtc`, `Reason` and `ConsentId`; a parent policy "Access needs the site owner's approval", on in the seller recipe, which also stops the standing grant the platform makes for the parent's Administrator role; request, approve, refuse and end; an emergency access path that needs a second person and tells the owner; a banner during a support session; a **Support access** log inside the child.
  - Checks: no session without an approved, unexpired grant; the session ends within the validation interval after expiry or withdrawal; each entry and change made during a session names the support person in both logs; the owner's log cannot be edited by support. Journey: `SupportAccessJourneyTests`.
- **05-P2-9 Abuse handling** (size M; needs 05-P1-8)
  - Build: a report form on the seller tenant linked from every site's footer in the seller recipe; signals (mail complaints and bounces, sudden mail or sign-up volume, many failed cards, blocked uploads) shown on the console; suspension with a reason code, a message to the owner and a review step; new sites start with a low mail cap that rises with age.
  - Checks: each signal fires on its planted case and not on the normal profile; a suspended site cannot send mail or run jobs; reports are rate limited and reach a person.
- **05-P2-10 Accepting terms** (size S; needs nothing)
  - Build: the checkout and the first sign-in record acceptance of a dated version of the terms, the privacy notice and the data processing terms with `AssentEvidence`; a new version asks owners again; the recipe ships empty documents marked "not approved", and a plan cannot be published for live payments while they are.
  - Checks: evidence shows the exact text accepted; a purchase in live mode is refused with unapproved documents.

### P3. Operating many sites

**Goal:** backups, upgrades and capacity that are proven, not described. **Entry:** 05-P1-4; S1 for the PostgreSQL and SQL Server runs. **Exit:** A6, A7, A8 and A9 have a dated report in the repository.

- **05-P3-1 Backup a site** (size L; needs 05-P1-1)
  - Build: the Site Backups projects; SQLite and PostgreSQL providers; file store by content hash; encryption; a store in a folder that may be a mounted volume; the database copied before the files (5.7); the client tools of each supported PostgreSQL version in the host image, chosen by the server's version; schedule and retention per plan; a deferred job that never blocks the site; settings page and console card; docs and catalog row.
  - Checks: a backup taken under constant writes restores to a consistent database (invariants checked: every enrollment has its progress, every order its lines); a full disk, a lost connection and a killed process leave no half backup listed as good; a second daily backup of an unchanged site stores no file twice.
  - Findings (2027-01-02): SQLite and PostgreSQL work. The repository has no host image, so the client tools are a documented `apt` step and the settings page says when they are missing. SQL Server and a cloud store are in milestone M5.
- **05-P3-2 Restore one site** (size M; needs 05-P3-1)
  - Build: restore to a new database and folder, compare with the manifest, switch, keep the old one; restore to a chosen time by the way of 5.7 for PostgreSQL; hold outbound mail, webhooks and payment jobs for a person's confirmation after a restore; weekly automatic drill of one random site to a scratch place.
  - Checks: another site's data and uptime are unaffected; users can sign in and protected settings can be read after the restore (keys came back); a tampered or truncated backup is refused; a renewal charged after the restore point is recognized, not charged again; the time to restore one of 5, 50 and 200 databases on a PostgreSQL server to a chosen minute is measured and written next to A8. Journey: `RestoreSiteJourneyTests`.
  - Findings (2027-01-02): only background tasks are held after a restore, because what people do on the site is theirs. Payments are recognized by asking Stripe for its events since the restore point, which it keeps for 30 days; this is tested against a fake Stripe and not yet against a real test account. A site on a schema gets a database of its own. Moments before a restore are reached by bringing back the copy that was kept.
- **05-P3-3 Taking your site with you** (size M; needs 05-P3-1)
  - Build: **Export this site** for the owner: whole-site package under a passphrase, CSV and Excel files, course packages; a command that restores a package on an empty installation; expiring download link; one export at a time.
  - Checks: export from the test host, import on a second empty host, counts equal and the owner signs in; the export of a site at its storage limit works; another tenant's administrator cannot fetch it.
- **05-P3-4 Removing a site for good** (size M; needs 05-P3-3)
  - Build: end of agreement → read-only export period → removal through the hierarchy's grace days → deletion of database, files, hosts, certificates and backups after retention, with a removal record that holds no personal data; a hold for legal reasons; personal data requests to the operator use the Personal Data block.
  - Checks: a scanner that knows every place a site can leave data (listed in one class, extended by providers) finds none; a retained database (`RetainRemovedDatabases`) is included.
- **05-P3-5 Versions and migrations per site** (size M; needs nothing)
  - Build: `SiteVersionRecord`; at activation the site reports build, migrations run, resumable steps still pending and failures; console column; a command that activates sites in order and waits for each.
  - Checks: a migration that throws is recorded with the site and does not stop others; a site with pending resumable steps is "finishing", not "done".
- **05-P3-6 The release gate and waves** (size L; needs 05-P3-5, 05-P3-2)
  - Build: first the proof, as the first commit: a middleware and shell host check that keeps chosen tenants from being activated by a request, the background service or another tenant. Then the gate as host configuration; waves in the console; smoke checks per site (`ISiteReadinessCheck`: home page, sign-in page, a query per main collection, module checks); stop on failure; go-back command; maintenance page.
  - Checks: with a build that has one extra migration, a gated tenant's database file has the same hash after 30 minutes with traffic and background work, and after release its migration has run; if that cannot be met with public contracts, stop and bring back the two-installation design of 5.8; the planted failing migration of A7; go-back leaves every unreleased database byte-identical; the seller tenant itself fails: nothing else is released.
- **05-P3-7 Health and alerts** (size M; needs 05-P3-5)
  - Build: per-site health from the readiness checks, failed jobs, queue age, certificate and domain state, backup age; metrics that carry the tenant only through Orchard Core's own switch ([`observability.md`](../../../src/CrestApps.Docs/docs/observability.md)), with its cost at 200 tenants measured; alert rules file for a common collector; an operator page and mail for problems.
  - Checks: each alert fires on its planted fault within its window and clears; 200 healthy sites give no alert for 8 hours.
- **05-P3-8 Reference deployment** (size M; needs 05-P1-5)
  - Build: a container image for `CrestApps.OrchardCore.Cms.Web`, `deploy/reference/` with compose (host, PostgreSQL, Redis, proxy, collector), non-root, health probes, secrets from files; an operator guide in the docs site: install, first seller tenant, DNS, mail, backup store, upgrade, incidents.
  - Checks: CI builds the image and runs the A2 journey's first steps against it; the guide is followed on a clean machine by someone else (A18 later).
- **05-P3-9 Load harness** (size M; needs 05-P0-3)
  - Build: `tests/CrestApps.OrchardCore.LoadTests`: a seeder for the profile of 5.9 (using S2's seeded random source and S3's people where they fit), scripted learners, buyers and staff, faults (restart, database pause, full mail queue), a report of latency, errors, memory, connections and lateness of due work.
  - Checks: the same seed gives the same data; a run with a planted slow query and one with a planted leak are both flagged; it can run at 20 sites in CI and at 200 on demand.
- **05-P3-10 The capacity run and the upgrade rehearsal** (size S; needs 05-P3-6, 05-P3-9, 05-P1-9, S1, a server from section 9)
  - Build: runs at 50, 100, 200 sites and the breaking point; 200 sites from the previous build's database copies upgraded by the procedure, once with the planted failure and once clean; `docs/engineering/big-bets/evidence/05-capacity-and-upgrade.md` with server, build, settings, results, the first limit found and the length of the closed period.
  - Checks: A6 numbers met at 200 or the largest number that meets them is stated; a second run on another day is within 15%; A7.
- **05-P3-11 Backups on SQL Server and in cloud storage** (size M; needs 05-P3-2, S1)
  - Build: the SQL Server provider (full and log backups of one database, restore to a chosen time; a hosted server without native backup named as handled by its own restore service), and a store in Azure Blob through `AddTenantFileStore`'s pattern.
  - Checks: the backup and restore tests of 05-P3-1 and 05-P3-2 pass unchanged with this provider and this store; a store that refuses writes leaves no backup listed as good.

### P4. The training solution

**Goal:** a new customer reaches the first sale without help. **Entry:** none for the items that need nothing or only P4, which also serve self-hosted sites; hosting and Subscriptions items where named. **Exit:** A2 passes.

- **05-P4-1 Training site setup recipe** (size M; needs nothing)
  - Build: module `CrestApps.OrchardCore.Learning.Business` with `TrainingBusiness` (`issetuprecipe: true`) as in 5.10, home page with course catalog, menus, roles from **Learning roles**, a default certificate template, draft legal pages.
  - Checks: set up on SQLite, PostgreSQL and SQL Server through `OrchardTestHost`; every feature's migrations ran without a restart; anonymous, learner, instructor and owner see the expected menus; no lesson file is public. Journey: `TrainingSiteFirstLookJourneyTests` in light and dark.
- **05-P4-2 Setup guide steps for training** (size M; needs 05-P4-1)
  - Build: the six steps of 5.10 as `IStoreSetupStep`s in the modules that own them; importing a package in the guide creates the course, its item and the outline in one action.
  - Checks: each step knows when it is done from data, not from a click; on a self-hosted site set up only through the guide, a learner buys the course with the Test payments provider, completes it and gets a certificate that the public page verifies; skipping an optional step does not block; the guide on a store without Learning is unchanged. Journey: `TrainingSetupGuideJourneyTests`.
- **05-P4-3 Seller recipes** (size M; needs 05-P1-4, 05-P1-7, 05-P2-10)
  - Build: `SiteSellerStore` with the hosting layer and `TrainingSellerStore` in the solution module: plans page, three plans with placeholder prices and limits, onboarding part, notices, console roles, terms.
  - Checks: a fresh parent tenant sells a site in test mode after the recipe and the Stripe keys only; placeholder prices show a warning and block live mode.
  - Findings (2027-01-02): `SiteSellerStore` is in the Subscriptions module, which owns the plans. Both recipes sell a site in a fresh parent tenant with the test payment provider; real Stripe test keys were not available. An example price is a value on `SubscriptionPart`, so any recipe can ship one, and it blocks payments for real money rather than the switch to live mode, which belongs to Stripe. The main menu was left out: the Plans page is the home page, and another recipe's menu with the same alias made the recipe fail.
- **05-P4-4 Subscriptions and memberships that open courses** (size M; needs 05-P2-1)
  - Build: `LearningAccessPart` on a plan or membership product: named courses, paths, categories or every published course; an entitlement kind `Learning`; an enrollment source that grants on first open for "all courses" (no bulk enrollment) and ends when the entitlement ends; what happens to a course in progress is a plan setting (keep or pause).
  - Checks: join, open, lapse, return; a completed course keeps its record and certificate; two sources on one course end independently; 10,000 subscribers and 500 courses add no enrollment until opened.
- **05-P4-5 Seats and refunds for paths and bundles** (size M; needs nothing)
  - Build: licence pools for a learning path and for a list of courses; pool top-up on repeat purchase; refund of a purchased path through `ILearningPathService.StopAsync`, keeping completed courses.
  - Checks: the seat ledger balances after give, remove, refund and top-up in any order (property test, 1,000 sequences); partial refund of seats takes only free seats and says so.
- **05-P4-6 Selling a place in a class** (size L; needs nothing)
  - Build: a session as something to buy: the cart line names the session, an `ICheckoutPaymentGate` holds the place while the buyer pays (as coupons are held; the hold itself is added to Scheduling, which owns places and the waitlist), payment registers the buyer or gives an account N places to name later; waitlist offers can be paid; cancellation rules with refund share; sold sessions listed with dates in the visitor's time zone.
  - Checks: 50 buyers for the last 5 places give 5 sales and no charge to the others; an expired hold frees the place; a cancelled session refunds each buyer once; moved sessions notify. Journey: `BuyAClassPlaceJourneyTests`.
- **05-P4-7 Paid renewals of certification** (size M; needs nothing)
  - Build: a product grant of kind `CertificationPath` for the first cycle and for a renewal; the renewal notice links to it; an account can renew for its people; a renewal opened but unpaid does not enroll.
  - Checks: with a virtual clock, one renewal is charged and enrolled once; an early renewal keeps the anniversary rule; a refund before completion closes the cycle, after issue it asks a person.
- **05-P4-8 The client's training page** (size M; needs nothing)
  - Build: an account page for a client's training contact: their people by course and requirement, expiring certificates, download of certificates as a zip and of the list as Excel; permission by account role; required learning rules can target an account's members through an audience rule source.
  - Checks: a contact sees only their account, also for a person in two accounts; a person can leave the account and disappears from the list the same day; no answers or attempts are shown. Journey: `ClientTrainingContactJourneyTests`.
- **05-P4-9 Evaluation before, at the end and weeks later** (size M; needs nothing)
  - Build: survey templates seeded by Learning Surveys: training needs assessment, follow-up for the learner, follow-up for the manager; for the end of the course, the existing **Course feedback** template (already rating, content and instructor) gains venue and recommendation questions instead of a second template; stable question names so reports join across courses; needs assessment answers can suggest courses by a scoring category to course mapping; `EvaluationRule` in Learning Surveys (survey, courses or categories, who: learner or manager, days after completion, do not ask more than once per N days), which schedules a Follow-ups kind `LearningEvaluation` on the enrollment when a course is completed; the step calls `ISurveyInvitationService`, so opt-outs, reminders and links stay those of Survey Invitations.
  - Checks: a second run of the templates changes nothing an administrator edited; the recommendation question uses the existing Net Promoter Score metric; virtual clock over 120 days; a completion written without notices (a recipe today, the mover later) schedules none; a withdrawn learner or a removed manager gets none; the manager's answer is not shown to the learner unless the rule says so; screen reader pass on one survey. Journey: `CourseEvaluationJourneyTests`.
- **05-P4-10 Training reports** (size M; needs 05-P4-9)
  - Build: data sets and three coded reports: evaluation by course, instructor and class with response rate and Surveys' own minimum group size, 5 by default here; sales by course from Orders with refunds; certificates and renewals due by client. No ledger export (S6 owns that).
  - Checks: totals equal Orders for the seeded store; a group of 4 is never shown alone, also by subtracting two filters; dates in the site's time zone.
- **05-P4-11 Business buyers end to end** (size S; needs nothing)
  - Build: tests and fixes for buying training on an account: purchase order number, approval, invoice with terms, seats usable before or after payment by setting, tax exemption certificate, credit note taking seats back.
  - Checks: each combination in one table-driven integration test; anything that needs new design is a new item, not a silent change.
- **05-P4-12 The first sale journey** (size M; needs 05-P4-2, 05-P4-3, 05-P1-6)
  - Build: `FirstSaleJourneyTests` for A2 with two Stripe test accounts, and the same with the Test payments provider for CI; screenshots; a User Manual guide "Start a training business".
  - Checks: A2; the operator's account shows no payment of the learner; both viewports pass `PageAssert.NoFindings`.

### P5. Mover foundations

**Goal:** a source in, a full plan and an honest account out, before any record type is carried. **Entry:** 05-P0-4. 05-P5-1, 05-P5-3, 05-P5-6, 05-P5-7, 05-P5-10 and 05-P5-11 are enough for the first move (milestone M2); the other items can follow. **Exit:** a dry run over a lab package lists every row with an outcome, all "not carried yet", and the totals match Moodle.

- **05-P5-1 One home for the Moodle code** (size M; needs 05-P0-5)
  - Build: `CrestApps.OrchardCore.Learning.Moodle.Core` and module; the readers and mappers move from `Learning.Core` and `Learning.Assessments.Core`; the feature id stays; `IMoodleRecordSource` with rows by table name and source id; the reader streams large files instead of loading each whole; fixes for 05-P0-5.
  - Checks: existing Moodle tests pass from their new place; a backup with 200,000 attempts is read within a fixed memory budget; Assessments no longer mentions Moodle; catalog row updated.
- **05-P5-2 The package format** (size M; needs nothing)
  - Build: `docs/engineering/learning/moodle-site-package.md` with a JSON schema; `MoodleSitePackageReader` with the safe archive rules of `Learning.Core`; volumes, hashes, encryption; a small hand-written sample package for tests.
  - Checks: missing, reordered, truncated, altered and oversized volumes are refused with the name of the part; an unknown newer format version is refused; reading never writes outside its folder.
  - Findings (2027-01-02): built in a library of its own (`Learning.Moodle.SitePackages.Core`), because the exporter must not carry Orchard Core. Volumes are encrypted in parts with a key made from the passphrase, so a changed or swapped part is refused before it is read.
- **05-P5-3 Course backups with people as a source** (size M; needs 05-P5-1)
  - Build: an `IMoodleRecordSource` over one or more `.mbz` files made with people: `users.xml`, `roles.xml` and `course/roles.xml`, `groups.xml`, `user_enrolments`, course and activity completion, `gradebook.xml` grades, attempts, submissions and SCORM tracks, given as the same rows the tables would give; uploaded through ContentTransfer's chunked upload; it states which kinds this source cannot have (2.4) and counts its own rows for the report.
  - Checks: on every lab version, row counts equal the lab's expected answers for the courses in the files; one person in five backups is one person; a backup made without people is said to be so and still imports content; backups of two different Moodle sites in one run are refused; an anonymized backup is recognized and refused for people.
- **05-P5-4 Exporter: records** (size L; needs 05-P5-2, 05-P5-3)
  - Build: `utilities/CrestApps.OrchardCore.MoodleExporter` (.NET console, built as one self-contained file for Linux and Windows): reads plain values of `config.php` as text and asks for those it computes (or takes them as options), connects read-only to MySQL, MariaDB or PostgreSQL, checks the Moodle version, exports the tables of 5.11 with explicit column lists per version in one consistent snapshot, counts each table with a separate query, and prints a preview first; options to leave out passwords, courses, or people inactive since a date.
  - Checks: against every lab version; counts equal the lab's expected answers; for one course, the records equal those of 05-P5-3 except the listed kinds; the account needs only `SELECT`; an unknown extra column or a missing table is reported, not fatal; a table prefix other than `mdl_` works.
  - Findings (2027-01-02): built and run inside the three lab sites with an account that has `SELECT` only. Evidence files of competencies are not exported. `--active-since` keeps what left-out people wrote in shared places, without their name.
- **05-P5-5 Exporter: courses, files, volumes** (size M; needs 05-P5-4)
  - Build: runs Moodle's own backup command per course before the tables are read, one at a time with a pause option, copies only referenced files by hash, writes volumes, resumes after a stop, and makes a later package that carries only new files; a guide for a site whose owner has no shell access (web backups plus a database dump).
  - Checks: killed at random points 20 times and resumed, the package equals an uninterrupted one; a missing file in Moodle's store is reported with its owner record.
  - Findings (2027-01-02): built. Course backups made by Moodle are never byte for byte the same, so "equals an uninterrupted one" compares their content. No Moodle with a large amount of data was there to measure the speed.
- **05-P5-6 Import Ledger** (size M; needs nothing)
  - Build: first the shared key for "this outside record is that record here" (source, kind, outside ID, `RecordRef`) and its one lookup, beside `RecordRef`, as shared work S7 in the [index](README.md) describes, so the mappings of 06-P2-4 use the same key. Then the ContentTransfer feature of 5.2: runs, entries, totals per kind and outcome, paging, CSV and Excel through the existing exporter, retention, deployment exclusion; `IImportLedger.RecordAsync` and `FindAsync`.
  - Checks: one million entries page within budget on each database; an entry cannot be recorded twice in a run; ledger totals are computed by the database, not by the caller.
- **05-P5-7 Writing past learning records** (size M; needs nothing)
  - Build: `ILearnerRecordImporter` in `Learning.Abstractions`, extracted from `LearningEnrollmentsRecipeStep`, which then uses it; `Enrollment.ImportedFrom`; the certification, credit and competency upkeep skip completions that carry it unless a person chooses otherwise per path; the inactivity, access-ending, due and overdue notices skip dates that had passed when the record was carried.
  - Checks: the recipe round trip test passes unchanged; importing 1,000 completions sends nothing and issues nothing, also after every upkeep task has run with the clock moved 14 days on; a later real completion by the same person issues normally.
- **05-P5-8 Writing past attempts and submissions** (size M; needs 05-P5-7)
  - Build: `ISurveyResponseImporter`, `ISubmissionImporter`, `IPackageStateImporter`, extracted the same way; an imported response is excluded from rescoring and says so on its page.
  - Checks: recipe tests unchanged; **Score versions again** leaves imported responses untouched; anonymous surveys keep their rules.
  - Findings (2027-01-02): built. A submission had no place for the files of its feedback, so Coursework got one (`Submission.FeedbackFiles`).
- **05-P5-9 Certificates from another system** (size M; needs nothing)
  - Build: `ICertificateImporter` in `Skills.Abstractions`; the existing `CertificationRecord.Source` and `SourceId` say where a record came from; new `ExternalCode` (64 characters, indexed) and `ExternalIssuer`; an expired certificate is written as expired and the reminders whose day has passed are written as raised, so no expiry notice follows; the public page finds a certificate by either code and says who issued it; number sequence untouched; optional original PDF as a private attachment.
  - Checks: the migration runs on S1's databases with existing rows; two systems with the same code are told apart; a withdrawn original imports as withdrawn; a certificate that expired last year and one that expires in 10 days cause no notice for the reminders already past, after the hourly check has run; a renewal reminder still to come is sent on its day.
  - Findings (2027-01-02): built. The page lists every certificate with the code, because two systems may have used the same one, and offers no PDF of this site for them. A certificate from another system counts without a copy. Journey: `ImportedCertificateJourneyTests`.
- **05-P5-10 The run** (size L; needs 05-P5-3, 05-P5-6)
  - Build: the **Move from Moodle** page (choose a source, runs, progress); `IMoodleRecordCarrier` (kind, order, `PlanAsync`, `CarryAsync`), stages as leased work, dry run as the same code with a store that refuses writes, pause, resume, repeat a stage, stop on an error rate; no observers, mail or webhooks inside a run, enforced by a scope flag; permission `MoveFromMoodle`, given to no role by default.
  - Checks: A13's dry run comparison with a carrier stub; killed at every stage boundary and resumed; two runs at once refused; the scope flag test plants a handler that sends mail and sees none sent. Journey: `MoodleRunJourneyTests`.
- **05-P5-11 Mapping** (size L; needs 05-P5-10)
  - Build: mapping pages with suggested answers and counts: people conflicts, profile fields, roles by level, sign-in, categories, groups, scales, certificate types, activity types without a home, course selection; saved as a version; export and import of a mapping for the final run.
  - Checks: an unanswered required question blocks the real run and not the dry run; a role that opens the admin needs a second confirmation; a mapping made on the rehearsal applies to the final package. Journey: `MoodleMappingJourneyTests`.
- **05-P5-12 Getting the package in** (size M; needs 05-P5-2, 05-P5-10)
  - Build: the upload part of the **Move from Moodle** page: volumes in chunks (ContentTransfer's chunked upload, extended so an interrupted file resumes), or read them from a host folder an operator allowed; storage counted against the plan with a temporary allowance; stored encrypted; deleted 30 days after the last run or on request.
  - Checks: a dropped connection resumes; two people uploading the same volume do not corrupt it; a stored package is deleted on its day. Journey: `MoodlePackageUploadJourneyTests`.
  - Findings (2027-01-02): built; whole packages of the three lab sites move, move again without a change and compare without a difference. Storage is not counted against a plan yet, because the meter is built in 05-P1-8: the folder `MoodleMoves` needs its temporary allowance there. An interrupted file resumes for an hour, then starts again; files that arrived whole stay.

### P6. Carrying each kind of record

**Goal:** every row of the table in 5.11, from either source where it has the rows. **Entry:** 05-P5-10 and 05-P5-11. **Exit:** on each lab site, outcomes equal the expected-answers file. Every item adds its rows to that file, supports repeat runs and conflicts, and covers its archive rule. Common checks for all: dry run predicts the run, second run unchanged, totals match.

- **05-P6-1 People and cohorts** (size M; needs 05-P5-11)
  - Build: users, names, language, time zone, mapped profile fields, picture (when avatars are on), state, consent records as evidence notes; cohorts and members through `ICohortService` with observers off until the end of the run.
  - Checks: duplicates, changed case, missing or invalid e-mail, a person who already exists on the site, deleted accounts with records; an existing person's roles and password are never changed; a cohort used by a course's sync enrolls nobody twice.
- **05-P6-2 Signing in after the move** (size M; needs 05-P6-1)
  - Build: 5.12, plus a planned invitation wave a person starts after cut-over (batches, sender limits).
  - Checks: bcrypt and SHA-512 crypt test vectors, with and without pepper, including passwords beyond ASCII; hash replaced at first sign-in; lockout and two-factor rules apply; cleared after 90 days; hashes appear in no log, export, recipe or ledger entry.
  - Findings (2027-01-02): built, and tried on the login page of a running site with the right password, guesses until the account is locked, and an account with an authenticator app. The hash is kept protected by the keys of the site and bound to the user, with its peppers inside, so the peppers go with the last hash; the copy on the move goes with the packages. MD5 hashes of very old sites and accounts of another directory are not carried. The invitations use Outreach, which got a planned start and a pace; they send no reset links, which would expire after a day, but lead to the page to choose a password or to get a code. Orchard Core locks an account one failed try later than its setting says, for every account.
- **05-P6-3 Categories and all courses** (size M; needs 05-P5-10)
  - Build: the category tree through `CourseCategoryService` (a course backup gives only the course's own category, which goes under a chosen parent); the course importer driven from the run for each backup, unpublished until the course check passes; failed rows recorded in the ledger under the course.
  - Checks: two categories with one name under different parents stay two; the same result as uploading each backup by hand; one broken backup does not stop the others; a course already imported by hand is adopted.
- **05-P6-4 Roles and course staff** (size M; needs 05-P6-1, 05-P6-3)
  - Build: role assignments at system, category and course level as 5.11; role and expansion report.
  - Checks: a table of context level by role with the expected result; nobody gains access to a course they could not teach before; custom roles without a mapping are reported per person.
- **05-P6-5 Enrolments and completion** (size L; needs 05-P6-3, 05-P5-7)
  - Build: enrolments with several grants, periods, suspended and expired states; item progress and course completion with dates and "carried" snapshots; percentage recomputed for open ones.
  - Checks: A12's completion and enrolment numbers on every lab site; a completion older than the course's present outline is complete; time zones: dates equal to the second in UTC and the same day in the site's zone.
- **05-P6-6 Grades** (size M; needs 05-P6-5)
  - Build: item scores, manual items without an activity as a completed sign-off item or in the archive (choice), final grades, letters to a grade scale, weights and categories where they map (weighted mean, drop lowest), overridden and excluded grades noted.
  - Checks: A12's grade number; each aggregation method Moodle has is in the expected answers, and those our calculator lacks are reported per course with the size of the difference.
- **05-P6-7 Attempts and answers of surveys: results and readable history** (size L; needs 05-P5-8, 05-P6-5)
  - Build: every quiz attempt with number, times, state, score and result, and the readable transcript; attempts never finished; grading method outcome checked against Moodle's `quiz_grades`; responses of identified and anonymous feedback and choice activities.
  - Checks: attempt counts and best grades equal; a transcript opens for staff and for the learner under the quiz's review settings only; totals per feedback and choice option equal; an anonymous answer cannot be tied to a person through dates, order or the ledger (the ledger keeps a count, not ids).
  - Findings (2027-01-02): built for quiz attempts, feedback and choices, and checked on the three lab versions. A choice is never anonymous: teachers in Moodle always see who chose what, and "anonymous results" hides names only from learners. Who answered a feedback anonymously in Moodle can answer it again here, as nothing may say that they did.
- **05-P6-8 Quiz attempts: answers** (size L; needs 05-P6-7)
  - Build: answers of the question types the importer maps, from the question attempt steps, including shuffled choices, partial marks and comments of graders; used only when the attempt's question is the imported version.
  - Checks: for each type, the score of the mapped answer under our scorer equals Moodle's or the attempt keeps the transcript only, and the ledger says which; item analysis does not mix versions.
  - Findings (2027-01-02): built. Moodle keeps no text of the answers of an attempt that is still open, so the transcript says that an answer was given.
- **05-P6-9 Course package history** (size M; needs 05-P5-8, 05-P6-5)
  - Build: SCORM attempts from both table layouts to run-time states and scores; resume data as 5.11.
  - Checks: attempt scores and completion equal on 4.1 and 4.5 packages; a learner continues a half-finished package after the move.
  - Findings (2027-01-02): built. Packages are packed anew on import, so "the same package" means the same manifest and the same part it starts with. A learner who completed the course only looks at the package again. The newer table layout (Moodle 4.3) is never in a course backup, which always writes the old one; the package of 05-P5-2 has to write it too.
- **05-P6-10 Assignments** (size M; needs 05-P5-8, 05-P6-5)
  - Build: submissions, versions, files, grades, feedback text and files, extensions, blind marking identity handled.
  - Checks: file hashes equal; a team submission reaches each member and is counted once; a submission file is readable only by those who may read submissions.
  - Findings (2027-01-02): built. Moving needs the Learning Coursework feature now. Due dates here are the same for everyone, so a longer time of a person who has not handed in yet is a note in the report. A grade that was not released is not given to the learner and stays in the report. No public source says how Moodle 5 works out a grade penalty, so the score is the one of its gradebook.
- **05-P6-11 Certificates and badges** (size M; needs 05-P5-9, 05-P6-1)
  - Build: readers for the custom certificate plug-in and for core badges, a reader interface for other plug-ins, mapping of a certificate activity to a certification, expiry dates, original PDF.
  - Checks: A12's certificate number; an expired one shows expired; the old verification code works at the new page; no notice goes to holders.
  - Findings (2027-01-02): built. The custom certificate plug-in keeps no PDF and no last day, so the last day comes from the certification. A course backup never says who received a badge. The plug-in's own backup layout comes from its source code and was not checked against a real backup, because the lab has no plug-ins.
- **05-P6-12 Competencies and learning plans** (size M; needs 05-P6-5)
  - Build: frameworks, ratings, templates, plans and cohort links as 5.11; the current framework file import is reused.
  - Checks: a completed plan is a completed path with its date; a plan with no courses is reported with its people; ratings below proficiency do not grant a skill.
  - Findings (2027-01-02): built, with tests on synthetic tables. Course backups name competencies only by their number, so a move from them alone brings no names: the package of 05-P5-2 has to. Cohorts' plans are listed to make a required learning of, because that tells people.
- **05-P6-13 The archive** (size M; needs 05-P6-3)
  - Build: forums, glossaries, wikis, databases and other content as static HTML with files per course in a protected file area, a **Moodle archive** page for course staff, search by text.
  - Checks: scripts removed; counts in the ledger; a removed person's posts can be anonymized through the Personal Data block.
  - Findings (2027-01-02): built as the feature Moodle Archive, which stays on without the mover. Items are records shown by a page and not static HTML files, because a search and the erasure of one person's posts need them apart. Their outcome in the ledger is "carried" with the reason "kept in the archive" and not "not carried", so a comparison covers them and a run can be repeated. Comments on submitted work are reported as left in Moodle. Messages and blogs are in no course backup. Wikis, databases, books and lessons with content are checked on files made after Moodle's backup code, because the lab has such activities only with a description. Journey: `MoodleArchiveJourneyTests`.

### P7. Proof and cut-over

**Goal:** a site owner can decide with evidence and switch in one evening. **Entry:** P6 items for the kinds in the lab. **Exit:** A11 to A16 on the lab sites and on one real site.

- **05-P7-1 The report** (size M; needs 05-P5-6)
  - Build: per kind and course: carried, changed, not carried by reason, failed; every row downloadable; a one-page summary for the owner; a list of things to finish by hand with links and check boxes.
  - Checks: A11 by an independent script that reads only the package and the exported report; reasons are sentences a training manager understands. Journey: `MoodleReportJourneyTests`.
- **05-P7-2 Reconciliation** (size M; needs 05-P7-1, 05-P6-6)
  - Build: compare the site with the counts and values of the source (the exporter's separate counts for a package, the files' own for backups): people, enrolments, completions, grades, attempts, certificates, files by hash; sampling with side-by-side view; accept a difference with a name and reason; sign-off document.
  - Checks: ten planted differences (a grade off by 0.02, a completion a day later, a missing file and others) are all found and nothing else.
- **05-P7-3 Newer packages** (size M; needs 05-P7-1)
  - Build: compare by source hash, carry only changes, conflicts, records deleted in Moodle listed and never deleted here.
  - Checks: A13's last sentence on a lab site after a scripted week of activity; a person working on the new site during the rehearsal loses nothing.
  - Findings (2027-01-02): built, and tried on two packages of one Moodle 5.3 site with a scripted week between them (`tests/moodle-lab/seed/week.php`). Of 6 courses and 31 activities the second run wrote one course, two changed activities and a new one, and the dry run said the same before. Four things were wrong until then. A course counted as changed in every newer package, because the hash was of the backup file. An item changed here was overwritten when its course had changed in Moodle. A conflict was forgotten after it was reported once, so the run after it overwrote the change. And the import took an activity out of the course when it was deleted in Moodle.
- **05-P7-4 Old addresses** (size M; needs 05-P6-3)
  - Build: feature **Moodle Addresses**: course, activity, category, profile, sign-in, file, badge and certificate addresses answered from the ledger with a permanent redirect or an explaining page; works under a path prefix.
  - Checks: A15; a redirect never leaves the site and never tells whether a hidden course exists.
  - Findings (2027-01-02): built. 1,000 and more addresses of a moved 5.3 lab site, for records that came, records that did not and numbers that never were, were opened as a visitor and as an administrator (`MoodleAddressTests`): none failed and none left the site. Sections and files are named by numbers the move did not keep, so the import ledger got other names of a record. Attempts of quizzes and topics of forums are not looked up by their own number: they get the page that explains, unless the address names the activity too. Journey: `MoodleLaterPackageJourneyTests`. Run on PostgreSQL for the first time, every course of the move failed: Bulk Import compared a text column with a number. That is fixed for new and existing sites, and all Moodle tests pass on PostgreSQL too.
- **05-P7-5 Cut-over guide and rehearsal** (size S; needs 05-P7-2, 05-P7-3)
  - Build: User Manual page and checklist: rehearsal, dry run, owner's review, notice to learners, Moodle in maintenance mode, final package, run, reconciliation, sign-off, DNS change, invitations, what to watch, when and how to go back, how long Moodle stays readable.
  - Checks: rehearsed on a lab site with a stopwatch; the go-back step is performed, not only written.
  - Findings (2027-01-02): written (User Manual, **The day you leave Moodle**) and rehearsed on the running 5.3 lab site (`MoodleCutOverRehearsalTests`, which runs when `CRESTAPPS_TEST_MOODLE_LAB` names its container): maintenance mode 0.2 s, last package 3.1 s, upload 0.1 s, run 3.3 s, comparison 0.5 s, and the address changed. An old link then led to its course. The way back took 0.2 s: the address back, maintenance mode off, and a learner signed in to Moodle with their password and opened their course. The lab is small (235 records), so these times say that the steps work in this order, not how long a real site takes. A rehearsal with a real site belongs to 05-P8-1.
- **05-P7-6 The mover on a customer site** (size S; needs 05-P5-12, 05-P1-7)
  - Build: the feature allowed in the training profile; limits checked in the dry run ("this site has 340 learners, the plan allows 200"); run speed limited so other sites do not notice.
  - Checks: the load harness at 100 sites with two runs in progress stays within A6.
  - Findings (2027-01-02): built. The limit `Learners` counts who learned in a month, not accounts, so the dry run compares the people with a course who were in Moodle during its last 30 days, and the published courses and staff accounts as well. A run was not stopped by the limit of courses but reported the refused ones as published; they now stay drafts with the reason `PublishRefused`. Speed: two sites per server at a time (`RunsPerServer`), each working 2 of every 5 minutes. No feature profile ships, so the docs say what one must allow. The load check waits for the harness of 05-P3-9. Storage joins the comparison with its meter in 05-P1-8.

### P8. Acceptance

**Goal:** complete, judged by people and checks that did not build it. **Entry:** P1 to P7 done. **Exit:** section 4 signed off.

- **05-P8-1 Real packages and real Moodle data** (size S; needs 05-P4-12, 05-P7-3, permissions from section 9)
  - Build: private runs with real course packages and at least one real Moodle site; only counts, categories of difference and fixes come back to the repository.
  - Checks: A2 with each package; A11 to A16 on the real site.
- **05-P8-2 Sealed checks** (size S; needs S4)
  - Build: hand the build to the holder of section 7.2; fix what they report without seeing the case.
  - Checks: A17.
- **05-P8-3 A stranger operates it** (size S; needs 05-P3-8, 05-P7-5)
  - Build: the A18 pass, then corrections of the guides.
  - Checks: second pass without help.

**Milestones.** Each is useful and can be shown or offered on its own; the work can stop after any of them.

| # | What works | Items |
| --- | --- | --- |
| M1 | A training business on its own server: one setup recipe, a guide to the first sale, evaluation surveys, and today's course import reading real completion rules | 05-P0-6, 05-P4-1, 05-P4-2, 05-P4-9 |
| M2 | Courses move from Moodle with their people, enrolments, completion and grades, from files anyone can make in Moodle's web pages, with a report of everything not carried | 05-P0-4, 05-P0-5, 05-P5-1, 05-P5-3, 05-P5-6, 05-P5-7, 05-P5-10, 05-P5-11, 05-P6-1, 05-P6-3 to 05-P6-6, 05-P7-1, 05-P7-2 |
| M3 | In test mode, a visitor buys a training site and it is reminded, suspended, backed up and restored | 05-P0-2, 05-P1-1 to 05-P1-4, 05-P1-7, 05-P2-3, 05-P2-4, 05-P2-10, 05-P3-1, 05-P3-2, 05-P4-3, after M1 |
| M4 | A whole Moodle site moves and is cut over | the rest of P5 to P7 |
| M5 | Many sites on one host, measured and upgraded in waves | the rest of P1 to P4, then P8 |

05-P0-1, 05-P0-3, 05-P0-4, 05-P0-6, 05-P4-1, 05-P4-9, 05-P5-2 and 05-P5-6 can start today.

## 7. Tests

### 7.1 What builders write

- Every item follows the testing rules of [`AGENTS.md`](../../../AGENTS.md): unit tests first, site tests through [`OrchardTestHost`](../../../tests/CrestApps.OrchardCore.Testing/OrchardTestHost.cs), journeys in [`tests/CrestApps.OrchardCore.PlaywrightTests`](../../../tests/CrestApps.OrchardCore.PlaywrightTests/CrestApps.OrchardCore.PlaywrightTests.csproj). An item with a screen ships its named journey at desktop and phone width, the UX checklist, screenshots, and its technical and User Manual pages with the changelog entry.
- Integration tests go in the projects that exist: [`TenantHierarchy.IntegrationTests`](../../../tests/CrestApps.OrchardCore.TenantHierarchy.IntegrationTests/CrestApps.OrchardCore.TenantHierarchy.IntegrationTests.csproj) for P1 to P3 and [`Learning.IntegrationTests`](../../../tests/CrestApps.OrchardCore.Learning.IntegrationTests/CrestApps.OrchardCore.Learning.IntegrationTests.csproj) for P4 to P7, which reads committed lab packages of a few megabytes with invented people. The load harness is the only new test project.
- Database coverage uses S1. Time-driven scenarios (A4, A16, 05-P2-3, 05-P4-7, 05-P4-9) use S2's virtual clock.
- Lab packages in the repository come only from the seeded lab. No real backup, package, name or count is ever committed.
- Money tests run against the Test payments provider in CI and against Stripe test mode in a scheduled run with a test key.

### 7.2 What builders do not see

Held in the private place of S4 by someone who does not build here:

- Course packages from common authoring tools, including multi-frame, very large, badly formed and hostile ones.
- Three Moodle sites with other seeds, plug-ins and versions than the lab, with known grades and certificates; one older site moved through several upgrades.
- Planted defects in a copy of the code (a lost enrolment method, a grade rounded early, a completion in the wrong time zone, an outcome counted twice, a site not backed up, a wave that does not stop) to measure how many the builders' own tests catch.
- A 200-site database copy of an earlier build for the upgrade.
- A list of attempts to cross from one customer site to another, shared with project 09.
- The runner reports pass or fail and a category, never the case.

## 8. Risks and the hardest part

**Hardest: being responsible for other people's data and income.** The code can make backups, waves and alerts; it cannot answer the telephone at night. The plan therefore proves each operation by performing it (A7, A8, A18), and Q2 asks who operates it before the first paying customer. Until then the same software is useful to people who host their own site.

| Risk | What we do |
| --- | --- |
| Many features per site make each loaded site heavy, and 200 may not fit one ordinary server | Measured first (05-P0-3). Levers in order: release idle sites, a smaller feature set in the training profile, fewer connections per site, then two servers. The number is stated as measured, whatever it is. |
| One process: a crash or a leak in one site touches all | Limits on imports, exports and reports run at once; watch memory per site; a second node after the capacity run |
| Orchard Core is a preview version and PR #1706 changes background work | Spikes are repeated after each upgrade; host-level pieces (gate, scheduler) use public contracts only and have contract tests |
| Moodle sites differ: plug-ins, custom fields, decades of history | Full accounting (A11) turns the unknown into a list instead of a loss; plug-in readers have an interface |
| Grades differ because the two calculators differ | Final grades of finished courses are carried values; for open courses the difference is shown before cut-over and the owner decides |
| Carried completions trigger certificates, credits or mail | One switch in the run and a flag on the record (05-P5-7, 05-P5-9, A16) |
| Old quiz questions no longer exist in the imported version | Results always, answers when exact, readable transcript otherwise |
| Customers send spam or host harmful files from the operator's address | Low starting mail caps, file scanning hooks of Attachments, reports, suspension with review; a separate sites domain |
| Point-in-time restore of one site is slow when one PostgreSQL server holds many | Measured in 05-P3-2; the answer is fewer sites per database server, or a longer target stated as such |
| A restore repeats payments or mails | Outbound work is held after a restore until a person confirms (05-P3-2) |
| Scope: 82 items | Two independent tracks and five milestones, each useful alone |

## 9. What needs a person

| What | Who | Blocks | What can go on without it |
| --- | --- | --- | --- |
| Terms of service, privacy notice, data processing terms, retention periods, acceptable use | A lawyer for the operator's country and for customers' countries | Live sales (05-P2-10 keeps live mode closed) | All building and testing |
| Company, support hours, who is on call, insurance | The maintainer | First paying customer | Everything else |
| Stripe: operator account, a second test account; later a Connect platform agreement (Q3) | The maintainer | 05-P4-12 in Stripe test mode; live sales | The Test payments provider |
| Sales tax and VAT on training and on hosting, invoice requirements | A tax adviser; rates and rules stay in Taxation (S5) | Live sales | Building with placeholder rules |
| Domains: sites domain, content domain, DNS provider with an API for wildcard certificates, Public Suffix List request | The maintainer | 05-P3-8 outside a test network | Local names and a test certificate authority |
| Mail service with a sender reputation and bounce reports | The maintainer | Invitations to real people | A local mail catcher |
| A server and a database server for 05-P3-10 and a storage account outside it for backups | The maintainer | 05-P3-10 | Runs at 20 to 50 sites on a workstation or in CI |
| A machine or CI runner that may pull Moodle, MariaDB and PostgreSQL images | The maintainer | 05-P0-4, and with it M2 | M1, 05-P5-2, 05-P5-6 to 05-P5-9 |
| Written permission for a real Moodle site and its people's data, and a private place to run it | The site's owner, through the maintainer | 05-P8-1 | Lab sites |
| Licences to keep real authoring-tool packages in the private store | The maintainer | Sealed package checks | Synthetic packages |
| Someone who holds sealed checks and someone who runs A18 | Not the builders | 05-P8-2, 05-P8-3 | Everything before |

## 10. Dependencies and shared work

- **PR #1319** changes site purchase, addresses, feature profiles and agreements. P1 starts after it merges. **PR #1706** turns background tasks into Orchard jobs: new recurring work in this plan is written as jobs once it is merged. **PR #1558** has a recovery runbook and reference fixtures; Site Backups should be what that runbook uses, so it is not built twice.
- **S1 (project 02)**: PostgreSQL and SQL Server test hosts for 05-P3-1, 05-P4-1 and 05-P5-9; the restored v2.1.5 site for 05-P3-10. A site sold with the released version, if any exists, is part of that rehearsal.
- **S2 (project 09)**: virtual clock and seeded random source for P2, P4 and 05-P3-9, which makes this project one more consumer. The lab seeder of 05-P0-4 is Moodle-side and stays here.
- **S3 (project 04)**: the reference company may supply people and orders for seeded training sites; this plan adds learning records to it only if project 04 wants them.
- **S4 (project 02)**: the private place and runner for 7.2.
- **S5**: tax rates and rules stay in Taxation. Nothing here holds law as code.
- **S6 (project 10)**: orders, invoices and agreements already are the money records. This plan adds no posting or export for a ledger.
- **Project 09**: A10's list of crossings and the purchase paths are inputs to its scenarios; findings come back as fixes here.
- **Project 11**: changes to packages, record store, LTI, QTI and credentials belong there. 05-P1-6 only supplies a host name. The seller recipe must not claim conformance before project 11 shows it. Carried badges are not re-signed, so project 11's issuer rules are untouched.
- **Project 10 and 06** consume agreements and invoices of this plan as they are.
- **S7 (this project or 06, whoever starts first)**: the outside-record key and lookup. The Import Ledger holds what a run created; 06-P2-4 holds what a person decided. One key type, one lookup.
- **Offered to others**: `IChildTenantProvisioner`, Site Limits, Site Backups, the release gate and the Import Ledger are generic. A provider of any other product on this repository can sell sites with P1 to P3 and its own recipe.

## 11. Open questions

| # | Decision needed | Recommendation | If nobody decides |
| --- | --- | --- | --- |
| Q1 | May sites still be sold from the Default tenant? | No. Existing sold sites keep working; new sales need a parent tenant; the old setup code is removed one version later. | Both paths stay until 05-P1-4 is reviewed |
| Q2 | Who operates paying customers' sites, and from when? | Decide before P3 ends. Until then offer the self-hosted recipe and the mover. | No live sales |
| Q3 | Payment onboarding of customers: own keys, or Stripe Connect run by the operator? | Own keys first; look at Connect once sites have run with their own keys, because it adds a platform agreement and responsibilities. | Own keys |
| Q4 | Database for customer sites | PostgreSQL with a database per site for hosting; SQLite for self-hosted and tests. Confirm with 05-P0-3 (connections) and 05-P3-2 (restore to a moment, where SQL Server is simpler). | As recommended |
| Q5 | Trial without a card? | No at first. A trial with a card exists; without one, abuse and clean-up grow. | Card required |
| Q6 | Build a web services source? | Only when a real owner has neither database nor backups. It would be one more `IMoodleRecordSource` (size L): a token, a request rate it respects, a check that every function is enabled before it starts, and the comparison of 05-P5-4. | Not built, no item |
| Q7 | Carry password hashes? | Keep it off by default and offered on the mapping page. | Off |
| Q8 | Resellers | Not now. A reseller would be a parent tenant of their own, which the hierarchy already allows; commission between operator and reseller is the missing part. | Not built |
| Q9 | What happens to learners when a customer stops paying? | After suspension, learners can still download their own certificates and transcript from a host page for the retention period. If accepted, it is built in 05-P2-4. | Certificates verify only while the site runs |
| Q10 | Course runs (`CourseOffering`), left open by the learning plan | Leave out; 05-P4-6 sells sessions. Revisit when a customer needs runs. | Not built |

## 12. Assumptions and what was not verified

- Nothing was built or run for this plan. Statements about behavior come from reading source and the repository's own documentation. 05-P0-1 checks the main ones.
- Moodle facts come from its source files on GitHub on 2026-12-28 for the tables, backup structure, password format, command-line options and web service names in 2.4. The custom certificate plug-in's tables were read in its repository; the paid edition's certificate tool could not be opened, so its tables are to confirm.
- Moodle 5.3 LTS (5 October 2026) and 4.5 LTS (security fixes until 4 October 2027) were taken from search results (a Moodle.org forum post and secondary pages); check the dates against [Moodle's release calendar](https://moodledev.io/general/releases) when the lab is built.
- PostgreSQL's whole-server limit in 5.7 comes from a search result of its manual; the page itself could not be opened.
- The Stripe Connect statement in 5.1 comes from a search result of Stripe's documentation; its onboarding rules were not studied.
- That Orchard Core never activates a placeholder tenant without a request, a background pass or another caller is an assumption drawn from its source, and the first step of 05-P3-6 proves or refutes it.
- Whether a course backup made with people holds everything of 05-P5-3 in each version, and whether the custom certificate plug-in adds its issued certificates to it, is confirmed in the lab. Which platforms the exporter must run on (old Linux distributions, shared hosting) is not known.
- Whether Orchard Core's Identity setup lets its password hasher be decorated was not tried; if not, the check moves into a login event.
- The proposed numbers (10 minutes, 200 sites, 1 second, 15 and 60 minutes, 4 hours) are targets to confirm in 05-P0-1, not measurements.
- Whether a site was ever sold with a released version is unknown to the author; if so, Q1 needs a migration item.
