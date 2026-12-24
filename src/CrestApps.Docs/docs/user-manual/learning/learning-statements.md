---
sidebar_label: Learning statements
title: Learning statements
description: "See the learning statements that courses and learning tools store on your site: who did what and when, with the score and result, and statements that were voided."
technical_manual:
  - modules/learning-xapi
---

Some learning content reports what learners do as learning statements, such as "Ana completed Safety basics with 92%". cmi5 courses and other learning tools that use xAPI send them to your site, which keeps them in its learning record store. **Learning statements** lists them.

<YouTube video="learning-record-store" title="Video overview of finding and reading learning statements and letting a tool send them" />

| | |
| --- | --- |
| **Menu** | **Learning** → **Learning statements** |
| **Permission** | Read all learning statements of the Learning Record Store |
| **Feature** | Learning Record Store |

<AskYourAdmin />

## Find a statement

<YouTube video="learning-record-store" title="Video of the learning statements list, its search box and its filters" start={86} end={151} />

Go to **Learning** → **Learning statements**. The newest statements come first. Each row reads as a sentence, the actor, the verb and the object, with the verb's full id under it, then the result and when it was stored.

- Search by actor: a user name, an e-mail address or an account name.
- Filter by **Verb** (what was done, such as completed or passed; the picker starts at **Any verb**), **Activity IRI** (the web address that names the activity), **Registration** (one attempt at a course) and the days it was stored, from **Stored from** to **Stored to**. The days are in your time zone.

The verb picker applies at once. The text and date filters apply when you click **Filter**. **Clear** removes all the filters.

The **Result** column has badges that show whether the learner succeeded (**Success** or **No success**), whether they completed the activity (**Complete**), their score as a percentage and the first characters of the registration, when the statement has them.

## Open a statement

<YouTube video="learning-record-store" title="Video of opening a learning statement and reading its page" start={151} end={207} />

Select **View** to open a statement. Its page shows the statement id, the verb, the object, the registration, who stored it (**Stored by**), its timestamp and when it was stored, and any attachments. The **Registration** is a link: it opens the list filtered to that registration, so you can follow one run from start to finish. The times at the top are in your time zone. **Statement as stored** shows the full statement; the times inside it are in UTC, as the standard keeps them.

## Voided statements

A statement cannot be changed or deleted. To cancel one, a tool sends a new statement that voids it. A voided statement is marked **Voided** in the list, and its page links to the statement that voided it under **Voided by**. The page of the voiding statement links back with **Voids**, and a statement that points at another one shows **Refers to**. Reports and tools that ask for statements no longer get the voided statement.

## Who can send statements

<YouTube video="learning-record-store" title="Video of the role and the OpenID application that let a tool send statements" start={207} end={272} />

Learning tools connect to the learning record store as applications your administrator sets up, never with someone's sign-in. Courses launched from your site, such as cmi5 packages, get their own short-lived access.

To let a tool send statements, your administrator does two things:

1. Go to **Access control** → **Roles** and make a role for the tool. Tick the permissions it needs:
   - **Write learning statements to the Learning Record Store** lets the tool store statements.
   - **Read the learning statements the client stored** returns only the statements that tool stored.
   - **Read all learning statements of the Learning Record Store** returns everyone's statements. It is also the permission that opens **Learning statements**.
   - **Manage the documents of the Learning Record Store** covers the state and profile documents a tool keeps beside its statements.

   The Administrator role holds all four.
2. Register the tool as an application under **Access control** → **OpenID Connect** → **Management** → **Applications**. It has a client ID and a secret, allows the client credentials flow, and holds the role under **Client Credentials Roles**. Give the tool's provider the client ID, the secret and the address of the learning record store on your site (the Technical Manual has the address).

On a statement's page, **Stored by** names the client that sent it. The Technical Manual has more on how a tool connects.

## Workflows, export and reports

<YouTube video="learning-record-store" title="Video of the workflow event, the deployment step and the Report Builder data set for learning statements" start={272} end={317} />

- In a workflow, the **Learning Statement Stored** event starts when the store keeps a statement. **Verbs** lists the verb ids that start it, one a line; leave it empty for every verb.
- In a deployment plan, the **Learning statements** step exports every statement as it was stored, with its voided mark. It needs the Export learner records permission, and the export is recorded.
- In the Report Builder, the **Learning statements** data set offers the same records for reports: the actor account, verb, object, registration, success, completion, scores and dates.

cmi5 courses launched from your site also write statements: the site itself writes **launched**, **abandoned** and **satisfied**, and the unit writes the rest. See [Learning packages](./learning-packages.md#cmi5-courses).
