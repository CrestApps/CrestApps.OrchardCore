---
sidebar_label: Digital credentials
title: Digital credentials
description: "Define a digital credential (an Open Badges 3.0 badge or certificate), award it when a course, quiz, learning path or certification is done or by hand, let learners download and share it, and revoke it."
technical_manual:
  - modules/learning-credentials
---

A digital credential is a badge or certificate that the site signs, so anyone can check it is real. Learners download it to keep in a digital wallet, or share its verification page. The site's credentials follow the Open Badges 3.0 standard.

<YouTube video="learning-digital-credentials" title="Video overview of defining a digital credential, choosing what awards it and the first award" />

<YouTube video="learning-credential-awards-and-verification" title="Video overview of the credential awards, My Credentials and the verification page" />

| | |
| --- | --- |
| **Menu** | **Learning** → **Credential definitions**; **Learning** → **Credential awards**; My Credentials (for learners) |
| **Permission** | Manage credential definitions to define credentials; Award and revoke digital credentials to award and revoke; View digital credential awards to see the awards list; Access learning for My Credentials |
| **Feature** | Digital Credentials (turns on Secrets if it is off) |

<AskYourAdmin />

Your administrator sets the site's **Base URL** in the site settings, so every credential carries the site's public address. Until it is set, no credential is awarded, and the **Credential awards** page says so.

<YouTube video="learning-digital-credentials" title="Video of turning on Digital Credentials and setting the Base URL" start={82} end={128} />

## Define a credential

<YouTube video="learning-digital-credentials" title="Video of the credential definition editor, from the title and image to the achievement card" start={128} end={183} />

1. Go to **Learning** → **Credential definitions** and click **New**, then **Credential definition**.
2. Enter the **Title**, pick an **Image**, and write the **Description** (what the holder achieved) and the **Criteria** (what a person did to earn it). Both are required, and both show on the verification page.
3. Choose the **Achievement type**, such as Badge or Certificate, and add **Tags** if you want them.
4. Enter **Valid for (months)** if the credential expires; leave it empty if it does not.
5. Under **Award rules**, choose what awards it: a course completed, a quiz passed, a learning path completed or a certification issued. Any one rule awards it. Save to get more rule rows.

<YouTube video="learning-digital-credentials" title="Video of choosing what awards a credential" start={183} end={227} />

6. Under **Alignments**, you can link the credential to a skill or certification of the site (when Skills is on), or to a competency of an outside framework. Each framework row has a **Name** and an **Address**, and, if you have them, a **Framework**, a **Code** and a **Type**.
7. Click **Publish**. Only a published definition awards credentials; a draft awards nothing.

<YouTube video="learning-digital-credentials" title="Video of the alignments and publishing a credential" start={227} end={259} />

A person gets a credential once while their award is valid. A course completion that rests on a result a learning package reported in the browser does not award a credential unless the course item allows it. Besides these rules, staff can award a credential by hand, and a workflow can award one (see [Automate, export and report](#automate-export-and-report)).

## Award a credential by hand

<YouTube video="learning-credential-awards-and-verification" title="Video of awarding a credential by hand" start={128} end={161} />

1. Go to **Learning** → **Credential awards** and click **Award a credential**.
2. Choose the **Credential** and the **Person**, and write a **Reason** if you want one (only staff see it).
3. Click **Award**.

A person who already holds a valid award of that credential does not get a second one; the page says so.

The credential names the person by a protected code made from their e-mail address, never by the address itself. A person without an e-mail address still gets the credential: it names them by a protected code made from their user ID on the site instead. The award's page shows which one the credential uses, under **Named by**, and learners see it on My Credentials.

## See and revoke awards

<YouTube video="learning-credential-awards-and-verification" title="Video of the credential awards list and an award's page" start={85} end={128} />

**Learning** → **Credential awards** lists every award. Search by the recipient's user name, or filter by credential, status (active, expired, revoked) and issue dates (**Issued from** and **Issued to**, then **Filter**). Each row carries the tag **Active**, **Expired** or **Revoked**, and a tag that says what awarded it: a rule of the credential, **By hand** or **Workflow**. Click **View** to see an award: its recipient, dates and **Awarded by**, the **Reason** of an award made by hand, the **Status list** entry, the result of the site's check of its signature, the verification page and the credential.

<YouTube video="learning-credential-awards-and-verification" title="Video of revoking a credential" start={161} end={196} />

To revoke one, click **Revoke** (on the award or in the row's menu), write why, and click **Revoke**. The verification page says the credential is revoked at once, and so does the site's revocation list that other verifiers check. A revocation cannot be undone; you can award the credential again by hand.

Some revocations happen by themselves: when a certificate is revoked, the credentials it earned are revoked too, and so are the credentials of a quiz attempt that is voided or no longer passes after a regrade. When a completed enrollment is flagged for review, nothing is revoked until you decide: the review card on the enrollment's page offers **Revoke the credential** for each credential the completion earned.

## For learners: My credentials

<YouTube video="learning-credential-awards-and-verification" title="Video of the My Credentials page, its downloads and the share link" start={196} end={234} />

Learners open **My credentials** from the account menu or the user menu; the page is titled **My credentials**. The link shows only when the **Learner Pages** feature is on. Each credential is a card with its picture, description, status and dates. For each credential they can:

- **Download (JSON)** or **Download signed (JWT)**, to keep it or add it to a wallet.
- Open the **Verification page**, the public page of the credential, and copy the **Share link**, its address.
- **Show my name** or **Hide my name** on the verification page. The name is hidden until the learner shows it.

The site sends a **Credential awarded** notification when a learner earns one, and a **Credential revoked** notification when one is revoked.

## The verification page

<YouTube video="learning-credential-awards-and-verification" title="Video of the public verification page and what it shows" start={234} end={272} />

Anyone with the share link can open the verification page without signing in. The site checks the credential on the spot (the signature, the expiry and the revocation list) and shows **Valid**, **Expired**, **Revoked** or **Not valid**, with the credential, its image, the issuer and the dates. It shows the holder's name only if the holder chose to show it; **Holder** reads **Not shown** otherwise. An address that matches no credential shows **Not found**. Below the credential, three buttons give wallets and other verifiers the credential (**Credential (JSON-LD)**), the signed credential (**Signed credential (JWT)**) and the issuer's keys (**Issuer keys**).

## Automate, export and report

<YouTube video="learning-credential-awards-and-verification" title="Video of the workflow event and task, the deployment step and the Report Builder data set for credential awards" start={320} end={362} />

- In a workflow, the **Credential Awarded** event starts when a credential is awarded, for every credential or only the ones you choose. The **Award Credential** task awards a credential to a person; it ends in **Done** or **Failed**. The awards list tags such an award **Workflow**.
- In a deployment plan, the **Credential awards** step exports every award with its signature. It holds personal data, so it needs the Export learner records permission.
- In the Report Builder, the **Credential awards** data set, under **Digital credentials**, has one row per award, for reports on who holds what.

## Personal data

When a person's personal data is erased, their credentials are revoked and their details removed from them. Copies they downloaded or shared stay signed, but the revocation list shows them as revoked.
