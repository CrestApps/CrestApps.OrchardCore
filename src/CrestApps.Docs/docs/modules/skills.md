---
sidebar_label: Skills
title: Skills
description: "A shared skill catalog with proficiency levels and dates, certifications that expire, certificates and a daily expiry check."
user_manual:
  - user-manual/workforce/skills-and-certifications
  - user-manual/learning/competencies
  - user-manual/learning/certifications
---

The **Skills** module keeps one skill catalog for the site. Contact Center routing and workforce scheduling read the same skills, so a person's skills are set once. A skill is how good someone is at something (1 to 5); which pool someone belongs to, such as agent, technician or cashier, is a Staff capability instead (see [Capabilities](./staff.md#capabilities)). It adds:

- **Skills**: a name, a category, a description and an optional required certification.
- **Skill assignments**: a person holds a skill at a proficiency from 1 to 5, optionally between two dates. A person is an Orchard Core user, or a staff member who may have no user account.
- **Certifications** (shown as **Certification types**): a licence that expires after a number of months, with reminder days before expiry.
- **Certification records** (certificates): one person's certificate, with its number, issue and expiry dates, a private copy of the certificate, and a status (`Pending`, `Valid`, `Expired`, `Revoked`, `Rejected`).
- **Required certifications**: a certification that the users in some roles or in a user audience must hold, with a due rule, and a compliance service (`ICertificationComplianceService`) that tells whether a person meets them and what is missing or expiring, for other modules to gate their features on.
- A **daily check** that raises reminders, marks certificates expired, and tells other modules about assignments that start or end that day.

The admin screens are described in the User Manual: [Skills and Certifications](../user-manual/workforce/skills-and-certifications.md).

<YouTube video="workforce-skills-and-certifications" title="Video overview of Skills and Certifications" />

| Feature ID | Name | Depends on |
| --- | --- | --- |
| `CrestApps.OrchardCore.Skills` | Skills | `CrestApps.OrchardCore.Users`, `CrestApps.OrchardCore.Resources`, `CrestApps.OrchardCore.Attachments` |

Projects: `CrestApps.OrchardCore.Skills.Abstractions` (models and contracts), `CrestApps.OrchardCore.Skills.Core` (stores, indexes, services), `CrestApps.OrchardCore.Skills` (the module).

## Copies of certificates

A copy of a certificate (a background check, a licence, a first-aid certificate) holds personal data, so it is never a public file. It is an [Attachments](./attachments.md) file owned by its certificate: the record `Skills.Certificate:{certificateId}` (`SkillsConstants.CertificateDocumentOwnerKind`, `CertificateDocuments.OwnerOf(id)`), named by `CertificationRecord.DocumentId`. So the copy is checked by its own bytes against the site's upload policy, passes the site's file scanners, is kept encrypted at rest and is served at `/attachments/{id}` only to:

- the person who holds the certificate: the user it belongs to, or the user an `ISkillSubjectLinkProvider` links to the staff member it belongs to;
- people with **View skills and certifications** (`ViewSkills`), which **Assign skills** and **Manage skills** imply.

Anyone else signed in gets *not found* and a guest is asked to sign in. Only people with `AssignSkills` attach or remove a copy, on the certificate's editor; a replaced or removed copy is deleted, and deleting a certificate (also when a person's data is anonymized) deletes its copy. The Skills feature depends on Attachments for this.

**Needs a copy of the certificate** (`Certification.RequiresDocument`) counts only a copy that is a file of that very certificate: `ICertificationRecordService.SaveAsync` refuses a valid hand-recorded certificate whose `DocumentId` is empty, names a file that no longer exists, or names a file attached to another record. A record built outside the editor (an API body, a recipe, the AI tools) can neither name nor clear the copy: `SaveAsync` keeps the stored `DocumentId`. The copy does not travel in a deployment or recipe, so a certificate imported on another site is valid there only when its certification needs no copy.

`CertificationRecord.DocumentPath`, the media library path older versions kept, is obsolete. Migration 5 moves each such copy into a private attachment of its certificate after the migration commits, one certificate at a time, then deletes the public media file once every certificate that named it has its copy. A copy that can't be moved (the Media feature is off, the file is gone, or the upload policy refuses it) keeps its path, is logged, and no longer counts as the required copy; the certificate's editor shows the path and asks for the file again.

## Certificates people add themselves

A signed-in person with **Add your own certificates for a check** (`SubmitOwnCertificates`, given to the `Authenticated` role on a new site) adds their own certificate on **My certificates** (`MyCertificatesController`, `/skills/certificates`, `SkillsConstants.MyCertificatesUrl`; in the store's account menu as **My certificates** when Commerce's account pages are on, framed like the other account pages). The form takes an enabled certification, the number, the issue and expiry dates and a copy, which is required. The record is a `User` certificate of the person, `Pending`, with `SubmittedByHolder` set, and the copy is a private attachment of it (`CertificateDocumentUploader`, which the certificate editor uses too). The page lists every certificate of the person and of the subjects an `ISkillSubjectLinkProvider` links to their user, with its status and, when it was not accepted or withdrawn, the reason.

**Content** → **Certificates to check** (`/Admin/certificates/queue`, `AssignSkills`) is the queue: an admin list of the `Pending` certificates, rendered by the same row driver as the certificate list. Each row's menu has **Mark as checked** (`ICertificationRecordService.VerifyAsync`) and **Reject**, which opens a page (`/Admin/certificates/reject/{id}`) that takes the reason (`RejectAsync`). Both bring the reviewer back to the queue.

- `RejectAsync(id, actor, reason)` turns down only a `Pending` certificate and needs a reason. It sets `Status = Rejected`, `RejectedReason`, `RejectedBy` and `RejectedUtc`, commits, then calls `ICertificationRecordObserver.RejectedAsync`. A rejected certificate never counts; the holder adds it again.
- `VerifyAsync` commits and calls `ICertificationRecordObserver.VerifiedAsync` when the certificate wasn't valid before.

### Notices to the holder

With Orchard Core's Notifications on, `CertificateHolderNotifier` (an `ICertificationRecordObserver` and `ICertificationExpiryObserver`) tells the holder of **every** certificate, whatever its `Source`, through `INotificationService`. Each kind is its own notification type, linked site-relative to My certificates with the certificate as `ReferenceId`:

| Type | When |
| --- | --- |
| `Skills.CertificateVerified` (Certificate checked) | A certificate that wasn't valid is checked. |
| `Skills.CertificateRejected` (Certificate not accepted) | A pending certificate is turned down; the notice gives the reason. |
| `Skills.CertificateExpiring` (Certificate expiring) | The daily check reaches one of the certification's reminder days; the notice names the last valid day. |
| `Skills.CertificateExpired` (Certificate expired) | The daily check marks the certificate expired. |

The holder is the user of a `User` certificate, or the users an `ISkillSubjectLinkProvider` links to its subject (`CertificateHolderUsers`), so a staff member's certificate reaches the user linked to them. Learning Certifications no longer sends its own expiry notice (`CertificationsConstants.NotificationTypes.Expiring` is obsolete), so the holder of a certificate earned through learning hears once.

## Required certifications and compliance

A `RequiredCertification` says that the users in some roles (`Roles`), the members of a [user audience](users.md#user-audiences) (`AudienceName`), or both, must hold a valid certificate of a certification (`CertificationId`), such as "every coach holds a valid safeguarding certificate". Its name is unique. **Content** → **Required certifications** (`/Admin/required-certifications`, `ManageSkills`) lists and edits them; `IRequiredCertificationManager` (an `ICatalogManager<RequiredCertification>`) is the contract, and its handler refuses a requirement without a certification, without a role or an audience, with an audience that does not exist, with a fixed due rule and no day, or with negative days. The built-in `Anonymous` and `Authenticated` roles are not offered: they name nobody in particular. A disabled requirement applies to nobody.

The due rule (`DueRule`) sets the day by which a person must hold the certification:

| Rule | Due day |
| --- | --- |
| `Immediately` | None: a person without a valid certificate misses it at once. |
| `DaysAfterCovered` | `DueDays` after the day the person came under the requirement (given the role, or joined the audience). |
| `FixedDate` | `DueDate`. |

`ExpiringDays` (30 on a new requirement, 0 never) is how many days before its expiry a certificate is shown as expiring.

`ICertificationComplianceService` answers for a user, counting the certificates of their user and of the subjects an `ISkillSubjectLinkProvider` links to it (such as their staff record), on today's local day:

| Member | Returns |
| --- | --- |
| `CheckAsync(userId)` | A `CertificationCompliance`: the person's `RequiredCertificationStanding` under every enabled requirement that applies to them, `IsCompliant`, and the `Missing`, `Due` and `Expiring` standings. A person no requirement applies to is compliant. |
| `CheckAsync(userId, requirementId)` | One standing, or `null` when the requirement does not exist, is disabled or does not apply to the person. |
| `PageAsync(requirementId, state, skip, take)` | The people a requirement applies to with their standing, the ones missing it first. |
| `ListCoveredUserIdsAsync(requirement)` | The users in its roles and the members of its audience. |
| `GetHoldingAsync(userId, certificationId)` | A `CertificationHolding`: the valid certificate that lasts longest and a certificate waiting for a check. |
| `GetHolderUserIdsAsync(record)` | The users who hold a certificate. |

A standing's `State` is `Met` (a valid certificate), `Expiring` (valid, and it expires within `ExpiringDays`), `Due` (no valid certificate, the due day has not passed) or `Missing` (no valid certificate, and the due day passed or there is none). `IsCompliant` is true for every state but `Missing`, so a person still within their time is not locked out. The standing carries the valid certificate (`ValidRecord`, the one that lasts longest when a renewal overlaps the old one), a certificate waiting for a check (`PendingRecord`), `DueOn` and `ExpiresOn`. A pending, rejected, withdrawn or expired certificate never meets a requirement.

Gate a feature on it from another module through Skills.Abstractions:

```csharp
var compliance = await complianceService.CheckAsync(userId);

if (!compliance.IsCompliant)
{
    // Close the team tools and say what is missing.
    var missing = compliance.Missing.Select(standing => standing.Certification?.Name);
}
```

For a `DaysAfterCovered` requirement, the day each person came under it is a `RequiredCertificationCoverage` document. It is recorded when the requirement is saved and by the daily check for people who came under it since, and removed when they no longer do (so a person given the role again gets their days again). A person the check has not seen yet counts from today. Deleting the requirement deletes them.

**Who holds it** on a requirement's row (`/Admin/required-certifications/compliance/{id}`, `ViewSkills`) lists the people it applies to with their standing, filtered by state, with how many are missing, due, expiring and holding it. A person without a certificate has **Record certificate** (for `AssignSkills`), which opens a new certificate of that person and certification. **My certificates** shows the signed-in person the certifications required of them under **Required of you**, with their standing and due day. A user audience a requirement uses can't be deleted (`IUserAudienceUsage`).

Required learning can require a certification too: see the **Certification held** target of [Learning Programs](learning-programs.md#required-learning).

## Issued certificates

<YouTube video="skills-issued-certificates" title="Video of issued certificates: numbering, templates, verification, withdrawing and automation" />

The site can issue certificates itself, numbered and provable in public, instead of only recording certificates someone else issued.

- **`ICertificateIssuer`** (`IssueAsync`, `RenewAsync`, `RevokeAsync`, `FindByVerificationCodeAsync`) creates a record with `Source`, `SourceId` and an evidence summary, a number from `INumberSequence` when the certification says so (prefix and six digits, after any hand-recorded number with the same prefix), and a 16-character verification code (80 random bits, separate from the number). Issuing is idempotent: one certificate per certification, source and source id (a revoked one does not count), and one renewal per certificate, under a lock, committed inside it.
- A **renewal** is a new record linked both ways (`PreviousRecordId`, `RenewedByRecordId`); the old one keeps its dates. The daily check sends no reminder for a renewed certificate and expires it quietly.
- **Revocation** records the reason, who and when, without touching the notes. A certificate the site issued is withdrawn, never edited or deleted. The admin calls the action **Withdraw** and shows the badge **Withdrawn**; the public verification page calls the same state **Revoked**.
- **`ICertificationRecordObserver`** (issued, renewed, revoked) runs after the commit; workflows (Certificate Issued, Renewed, Revoked events) and webhooks (`skills.certificate.issued`, `.renewed`, `.revoked`, without the code) listen.

The **Skills: Issued Certificates** feature (`CrestApps.OrchardCore.Skills.IssuedCertificates`) prints and proves them:

- The **Certificate Template** content type: paper (Letter or A4, landscape or portrait), an installed font family (embedded in each PDF, for letters beyond Latin), colors, a border, a background image (media field), the QR code position and size, and text blocks in Liquid (`Certificate.HolderName`, `Number`, `IssuedOn`, `ExpiresOn`, `Evidence`, `VerificationCode`, `VerificationUrl`; `Certification.Name`, `Issuer`, `Description`). A certification picks its template on its editor; without one the default design prints.
- The certificate PDF, built with the PDF building block (`IPdfDocumentRenderer` in `CrestApps.OrchardCore.Pdf.Abstractions`): from the verification page, from **My certifications**, and for staff from the certificates list (a revoked one is marked revoked).
- The **public verification page** `/certificates/verify` (by code, `/certificates/verify/{code}`), behind Orchard Core rate limits (30 lookups a minute per visitor when Rate Limits is on), marked `noindex`. It shows the least that proves the claim: holder, certification, issuer, number, dates and status. It also finds certificates of another system by the code they came with (below).

### Certificates another system issued

**`ICertificateImporter`** (`ImportAsync`) writes certificates that another system issued, such as the ones of a site people move from. The record names its certification, its holder, where it came from (`Source` and `SourceId`), who issued it (`ExternalIssuer`) and, when it has one, its code there (`ExternalCode`, up to 64 characters).

- Importing the same `Source` and `SourceId` of a certification again updates the certificate.
- It spends no number and gets no verification code of this site. No observer hears of it, so nobody is told.
- One whose last day has passed is written as expired. Reminders whose day has passed are written as sent, so the daily check says nothing about them. A reminder still to come is sent on its day.
- It counts without a copy, also when the certification requires one. `CertificateImport.Document` keeps the original PDF as a private copy when Attachments is on.
- The verification page lists every certificate with the code, each with who issued it, because two systems may have used the same code. It offers no PDF for them. `ICertificationRecordService.FindByExternalCodeAsync` is the same lookup in code: an exact match wins, otherwise upper and lower case don't matter.

The certification editor renders through `IDisplayManager<Certification>`, so modules add cards to it with display drivers (Learning Certifications adds **Earned through learning**). The `Skills` data source (Certifications and Certificates data sets, never the code) and the personal-data contributor (exports skills and certificates; anonymizing keeps issued certificates without the name and evidence) come with the module.

## Storage

Every record is a YesSql document in the `Skills` collection: `Skill`, `SkillAssignment`, `Certification`, `CertificationRecord`, `RequiredCertification`, `RequiredCertificationCoverage`, and one `SkillsDailyCheckpoint` that remembers the last day the daily check ran. Day columns in the indexes are stored as `yyyyMMdd` numbers, so a day comparison never shifts with a time zone.

| Index | Columns |
| --- | --- |
| `SkillIndex` | ItemId, Name, NormalizedName, Category, Enabled |
| `CertificationIndex` | ItemId, Name, NormalizedName, Enabled |
| `SkillAssignmentIndex` | ItemId, SubjectKindName, SubjectId, SkillId, Proficiency, EffectiveFrom, EffectiveTo (and the legacy number column `SubjectKind`) |
| `CertificationRecordIndex` | ItemId, SubjectKindName, SubjectId, SubjectName, CertificationId, Number, Status, IssuedOn, ExpiresOn (and the legacy number column `SubjectKind`) |
| `RequiredCertificationIndex` | ItemId, Name, NormalizedName, CertificationId, Enabled |
| `RequiredCertificationCoverageIndex` | ItemId, RequirementId, UserId |

Names are unique without regard to case or surrounding spaces (`NormalizedName`). A person holds each skill at most once.

## Services

| Contract | What it does |
| --- | --- |
| `ISkillManager` | The skill catalog (`ICatalogManager<Skill>`): validate, create, update, delete, `FindByNameAsync`, `GetEnabledAsync`, `SearchAsync`. |
| `ICertificationManager` | The certification catalog, with the same members. |
| `IRequiredCertificationManager` | The required certifications, with the same members. |
| `ICertificationComplianceService` | Whether a person meets the required certifications that apply to them; see [Required certifications and compliance](#required-certifications-and-compliance). |
| `ISkillAssignmentService` | `GetAssignmentsAsync` (every assignment of a person), `GetEffectiveAsync` (the ones that count on a day: inside their dates, the skill enabled, and the required certification valid that day, including skills held under another subject that names the same person), `SetAsync` (replace a person's set), `AssignAsync`, `RemoveAsync`, `FindHoldersAsync` (who holds a skill at a proficiency on a day) and `HoldsAsync`. |
| `ICertificationRecordService` | `SaveAsync` (works out the expiry date from the certification's validity when a record has an issue date and no expiry date, and refuses a valid record without its private copy when the certification requires one), `VerifyAsync`, `RejectAsync` (turns down a pending certificate with a reason), `RevokeAsync`, `DeleteAsync` (deletes the certificate's copy too), `GetForSubjectAsync`, `IsValidOnAsync`, `PageAsync` and `FindByExternalCodeAsync`. |

A person is a `SkillSubject`: `SkillSubject.User(userId)` or `SkillSubject.Worker(workerId)`. The kind is an open string: `SkillSubjectKind.User` and `SkillSubjectKind.Worker` are the well-known kinds, and a module adds its own with `new SkillSubject("MyKind", id)` (and an `ISkillSubjectLinkProvider` that links it to the user or worker it names) without changing Skills. Records saved while the kind was a number are still read (`SkillSubjectKindJsonConverter` reads `0` as `User` and `1` as `Worker`), and the Skills migration adds the `SubjectKindName` index column and fills it in from the number, so nothing is dropped. Until that re-index has reached a row, the queries match it by the number column (`SubjectKind`: 0 for a user, 1 for a worker), so an older assignment or certification is never hidden and assigning the same skill again updates it rather than adding a second one.

```csharp
var subject = SkillSubject.User(userId);

var result = await assignmentService.AssignAsync(subject, new SkillAssignmentInput
{
    SkillId = spanish.ItemId,
    Proficiency = 4,
    EffectiveFrom = new DateOnly(2026, 12, 1),
}, actor: "hr-import");

var holders = await assignmentService.FindHoldersAsync(spanish.ItemId, minimumProficiency: 3, today, SkillSubjectKind.Worker);
```

## Extension points

| Contract | When it runs | Use it for |
| --- | --- | --- |
| `ISkillSubjectLinkProvider` | Whenever a person's effective skills are read (`GetEffectiveAsync`, `HoldsAsync`). | Telling Skills which other subjects name the same person. Workforce links a worker profile and its user, so a skill Contact Center gives an agent's user counts for the worker in scheduling, coverage and Dispatch matching. When both hold a skill, the higher proficiency counts. |
| `ISkillSubjectProvider` | When the AI tools name a person. | Describing the people of one subject kind: their names (`GetNamesAsync`), and whether a signed-in person may change their skills beyond the Skills permission (`CanManageAsync`). The access rules of the AI tools ask `CanManageAsync` before a tool changes someone's skills or certificates. Skills provides the one for users; Staff adds one that names staff members and answers `CanManageAsync` with the caller's staff scope. |
| `ISkillAssignmentHandler` | In the request, after a person's skills changed and before the session commits; also once a day for each person whose assignment starts or ends that day (`EffectiveDatesOnly`). | Keeping a copy of a person's skills in step, as Contact Center does for agents. |
| `ICertificationExpiryObserver` | From the daily check: `ExpiringAsync` once per reminder offset and expiry date, `ExpiredAsync` once when a certificate is marked expired. | Notifications. A failing observer is logged and doesn't stop the check. |
| `ICertificationRecordObserver` | After the change is committed: `IssuedAsync`, `RenewedAsync`, `RevokedAsync`, `VerifiedAsync` (a certificate that wasn't valid was checked) and `RejectedAsync` (a pending one was turned down). Every member has a default that does nothing. | Notices, workflows, webhooks. A failing observer is logged and does not undo the change. |
| `ICatalogEntryHandler<Skill>`, `ICatalogEntryHandler<Certification>` | The catalog managers' lifecycle. | Reacting to catalog changes. |
| `SkillSubjectSkillsDisplayDriverBase<TModel>` (in `CrestApps.OrchardCore.Skills.Core`) | When the editor of a record that holds skills is built and updated. | Adding a Skills section to that editor: one proficiency choice per enabled skill, shown only to users with **Assign skills**. Derive a small driver that says who holds the skills (`GetSubject`, an empty subject hides the section), names the section's shape (`ShapeType`, whose view takes a `SubjectSkillsViewModel`) and may move it (`Location`, `Content:10` by default), pass an `IStringLocalizer` to the base constructor (it titles the section's card "Skills", placed with `CardPosition`, `Location`'s position by default), and register it with `services.AddDisplayDriver<TModel, TDriver>()`. The assignments are written while the editor is updated, so the editor cancels the session when the record isn't saved. Skills uses it for the user editor (`UserSkills_Edit`), and Workforce for the worker editor (`WorkerSkills_Edit`). |

## Daily check

The **Skills and certificates daily check** background task wakes every hour and runs once per day in the site's time zone:

1. Valid certificates whose expiry date is within the largest reminder offset are read. When a certificate reaches a reminder offset, every offset already reached is marked raised and only the nearest is announced, so a certificate entered a week before it expires raises one reminder rather than one per offset. When the expiry date moves (the certificate was renewed), its reminders start again.
2. The day after a certificate's expiry date, its status becomes `Expired`.
3. People whose assignment starts that day or ended the day before are passed to the `ISkillAssignmentHandler`s.
4. For each enabled `DaysAfterCovered` required certification, the day people came under it is recorded, and forgotten for the people it no longer applies to.

## Workflows

With Workflows on, the module adds **Certificate expiring** (`DaysBefore` in the input), **Certificate expired**, **Skills changed** and the **Assign Skill** task. The events start after the change is committed. Certificate events can be limited to some certifications; their input holds `CertificationRecordId`, `CertificationId`, `CertificationName`, `SubjectKind`, `SubjectId`, `SubjectName`, `Number` and `ExpiresOn`. **Skills changed** holds `SubjectKind`, `SubjectId`, `SkillIds`, `ChangedSkillIds`, `RemovedSkillIds`, `EffectiveDatesOnly` and `Actor`.

## Recipes and deployment

<YouTube video="staff-reports-workflows-and-deployment" title="Video of the Teams, Staff and Skills deployment steps" start={336} end={386} />

In a deployment plan, **Skills and certifications** is in the **People setup** group; tick **Include the skills people hold** and **Include the certificates people hold** to carry them too.

The `Skills` step imports certifications, required certifications and skills (by id, or by name when the id is new), then assignments and certificates. A required certification names its certification with `certificationName` and goes through `IRequiredCertificationManager`, so one naming a certification or an audience the site does not have is refused with the reason. A skill can name its certification with `RequiredCertificationName` and an assignment its skill with `skillName`, so a recipe written for one site works on another. A certificate with an `externalIssuer` is one another system issued: it needs `source` and `sourceId`, may have an `externalCode`, and goes through `ICertificateImporter`.

```json
{
  "steps": [
    {
      "name": "Skills",
      "Certifications": [
        { "name": "Gas safety", "issuer": "Gas Board", "validityMonths": 12, "reminderDays": [60, 30, 7], "requiresDocument": true }
      ],
      "RequiredCertifications": [
        { "name": "Engineers hold gas safety", "certificationName": "Gas safety", "roles": ["Engineer"], "dueRule": "DaysAfterCovered", "dueDays": 30, "expiringDays": 30 }
      ],
      "Skills": [
        { "name": "Spanish", "category": "Languages" },
        { "name": "Boiler servicing", "category": "Heating", "RequiredCertificationName": "Gas safety" }
      ],
      "Assignments": [
        { "subjectKind": "User", "subjectId": "4x2kf6wqmq7a9y3p0v1d8hn5bt", "skillName": "Spanish", "proficiency": 4 }
      ],
      "CertificationRecords": [
        { "subjectKind": "User", "subjectId": "4x2kf6wqmq7a9y3p0v1d8hn5bt", "subjectName": "John Smith", "certificationName": "Gas safety", "issuedOn": "2026-03-15", "status": "Valid" }
      ]
    }
  ]
}
```

The **Skills and certifications** deployment step exports every skill, certification and required certification, and optionally the assignments and certificates. The private copies of certificates stay on the site: neither the file nor `documentId` is exported, and the step ignores a `documentId` or `documentPath` in a recipe.

## Import skills from a file

<YouTube video="skills-import" title="Video of importing skills and competency frameworks" />

With [Content Transfer](content-transfer.md) on, skills and competency frameworks are a ContentTransfer import target (`SkillsImportTarget`, named `Skills.Skill`, checked by **Manage skills and certifications** (`ManageSkills`); see [Import targets that are not content types](content-transfer.md#import-targets-that-are-not-content-types)). They share its background run, progress, pause and resume, and file of failed rows. The **Import** button on **Content** → **Skills** opens the import (`/Admin/import/contents/Skills.Skill`); it shows only when ContentTransfer is on. The Bulk Import row of the run shows the target by that technical name, `Skills.Skill`, as its content type. The columns are `Name`, `Category`, `Description` and `Enabled`. `SkillImportRowReader` (Skills.Core) reads each row and `SkillImporter` saves it:

- A **Moodle competency framework export** (Moodle's *Export competency framework*, known by its `isframework` column): the framework row's short name is the category, and each competency becomes a skill named by its short name (or ID number), its description made plain text. Nested competencies (`parentidnumber`) are imported flat.
- A **plain file** with a `Name` column and optional `Category`, `Description` and `Enabled` columns, in any case.

Skills are matched by name in any case. A new name adds a skill; a known one in the same category, or with none, is updated (an empty cell keeps the value); a known one in another category, and a name repeated in the same batch, fail with the reason, and are listed in the failed-rows file. Importing a file again changes nothing. The framework of a Moodle export is kept on the import between batches, so a resumed import keeps it. Learning shows skills as competencies and categories as competency frameworks; see [Learning Certifications](learning-certifications.md#competencies).

## User audience rules

With User Audiences on, the module adds two rules to the audience editor: **Holds a skill** (the skills of the person or of their staff record) and **Holds a valid certification** (a certificate valid today, of the certification types chosen). Within a rule a person matches any value chosen.

<YouTube video="staff-user-audiences" title="Video of the audience rules that Teams and Skills add" start={119} end={158} />

## AI tools

<YouTube video="staff-and-skills-ai-agents" title="Video of asking the Skills Agent about skills and certificates" start={223} end={273} />

The module registers the **Skills agent** (`skills-agent`) and twelve tools in the **Skills** group: List Skills, Save Skill, Delete Skill, Save Certification Type, Delete Certification Type, Get Person's Skills, Save Skill Assignment, Find Skill Holders, List Certificates, Save Certificate, Set Certificate Status and Delete Certificate. Tick the agent on the **Capabilities** tab of an AI profile and the profile has all of them; the tools of a ticked agent are hidden from the tool list, with a note that counts them. The person using the AI needs **View skills and certifications** to read, **Manage skills and certifications** to change the catalog, and **Assign skills and record certifications** to give a skill or change a certificate. A staff member whose skills they change must be one they manage. The destructive ones (the deletes) ask the person to allow the action first. The tools that give a skill or record a certificate take the person as a user id, user name or e-mail, or a staff member id; a name alone is not found. A skill that requires a certification is given, but the answer says it does not count until the person holds a valid certificate; a certificate recorded by an assistant starts as **Pending check** until it is marked checked.

The permission **Access AI agent - Skills Agent** lets the people of a role use the agent; **Access any AI agent** implies it.

## Reports

With Reports on, the **Skill holders** report (`skills-skill-holders`, View skills) shows who holds each enabled skill today: holders and average level per skill, and one row per person and skill with the level, the effective dates and who gave it, up to 5,000 rows. The **Category (framework)** filter (`SkillsReportFilters.Category`) narrows it to one category; the date range counts the skills given or changed in it.

## Admin menu

**Content** → **Skills**, **Certification types**, **Required certifications**, **Certificates** and **Certificates to check** sit under Orchard's **Content** menu (id `content`, `NavigationConstants.AdminMenuContentPosition`), so they merge with the Contents module's items. A site without the Contents feature still shows **Content** with Orchard's icon: the module has a copy of Orchard's `NavigationItemText-content.Id.cshtml`, as Teams and Agreements do.

## Permissions

| Permission | Allows |
| --- | --- |
| `ManageSkills` (Manage skills and certifications) | The skill, certification and required certification lists. Implies the two below. |
| `AssignSkills` (Assign skills and record certifications) | The Skills section of the user editor, adding, checking, rejecting and withdrawing certificates, and the **Certificates to check** queue. |
| `ViewSkills` (View skills and certifications) | The certificate list, **Who holds it** of a required certification, and opening the copies of certificates. A person always opens the copies of their own certificates. |
| `SubmitOwnCertificates` (Add your own certificates for a check) | Adding your own certificates, with a copy, on My certificates. Given to `Authenticated` on a new site; on an existing site, grant it to the roles that should. Anyone signed in sees their own certificates there. |

## Contact Center

Contact Center keeps its skills in this catalog: the Contact Center Agents feature depends on Skills, so turning Contact Center on turns Skills on. No migration is needed.

- **Skills**: with the Work Distribution (Queues) feature on, the Contact Center skill store (`IContactCenterSkillStore`) reads and writes the shared catalog. The first time it is read, skills Contact Center kept in its own store before are copied into the catalog with the same ids, so queues and agents that name them keep working. A skill whose name the catalog already has is left out, because Contact Center names skills by their name. Nothing is copied back: the old store is only read for that first copy. A change to a catalog skill clears Contact Center's cached skills.
- **Screens**: skills are edited on the Skills module's pages (`Admin/skills`). Contact Center's menu item **Skills** opens them, and its old addresses (`Admin/contact-center/skills`) redirect there. A role with **Manage Contact Center skills** may also manage and assign the shared skills (`ContactCenterSkillsAuthorizationHandler`), so roles set up before keep their access.
- **Agents**: with the Agents feature on, an agent's routing proficiencies (`AgentProfile.SkillProficiencies`, keyed by skill name) and the user's assignments stay in step both ways. Routing still reads the agent profile, so it does no extra queries. A fingerprint of the proficiencies on the profile means a save that didn't change them (most saves are presence changes) touches nothing. A save that did change them is written to the catalog after it is committed, in a scope of its own (a deferred task), never inside the agent's save: a failed catalog query cancels the whole YesSql session, so a catalog that can't be read, for example because the Skills migration timed out, would otherwise throw away every agent state change. A sync that fails is logged and tried again at the agent's next save. A new agent with no proficiencies takes the user's shared skills the same way, just after it is created. A Contact Center skill name that isn't in the catalog stays only on the agent. The skills are stored on the agent's user; a Workforce worker profile linked to the same user holds them too. The **Contact center shared skills backfill** background task pushes the agents saved before Skills was turned on, 100 every five minutes, until all are done.
