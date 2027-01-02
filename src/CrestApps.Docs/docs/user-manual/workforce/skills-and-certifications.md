---
sidebar_label: Skills and Certifications
title: Skills and Certifications
description: "Track people's skills and proficiency, required certifications and certificates, with reminders before certificates expire."
technical_manual:
  - modules/skills
---

Skills and certifications tell the site who can do what. A **skill** is something a person can do, such as speaking Spanish or servicing boilers, held at a level from 1 (trainee) to 5 (expert). A **certification** is a licence or certificate that expires and has to be renewed, such as a gas safety certificate. A **certificate** is one person's copy of a certification, with its number and its expiry date.

The same skills are used across the site. When Contact Center is on, the agents' skills are the same ones you see here, so you set an agent's skills once.

<YouTube video="workforce-skills-and-certifications" title="Video overview of Skills and Certifications" />

| | |
| --- | --- |
| **Menu** | **Content** → **Skills**, **Content** → **Certification types**, **Content** → **Required certifications**, **Content** → **Certificates** |
| **Permission** | Manage skills and certifications (the lists of skills and certifications), Assign skills and record certifications (giving people skills and recording their certificates), View skills and certifications |
| **Feature** | Skills |

<AskYourAdmin />

## Skills or capabilities?

The site has two ways to say what someone does, and they answer different questions:

| | Skill (**Content** → **Skills**) | Capability (**Staff** → **Capabilities**) |
| --- | --- | --- |
| Answers | How good is this person at something? | Which pool does this person belong to? |
| Examples | Spanish, boiler servicing, forklift driving | Contact Center agent, technician, cashier, bookable, instructor |
| Value | A level from 1 (trainee) to 5 (expert), from a date, and can need a valid certificate | Yes or no |
| Who sets it | You, on the person's skills | You on the staff editor, or a module by itself: signing in to a queue makes someone an agent, opening a register makes them a cashier |
| What reads it | Contact Center routing, shift planning, work order and team assignments that ask for a skill at a level | Pickers, filters and settings that offer only the people of a pool, such as the technicians a work order can be sent to |
| Feature | Skills | Staff (always there with Staff) |

Use both together: the dispatch board offers the people with the **Technician** capability, and a job that needs gas work picks among them the ones holding **Gas safety** at level 3 or more.

## Add a skill

<YouTube video="workforce-skills-and-certifications" title="Video of adding a skill" start={94} end={133} />

Open **Content** → **Skills** and choose **Add skill**.

| Field | What it does |
| --- | --- |
| **Name** | The skill's name, such as "Spanish" or "Boiler servicing". Two skills can't have the same name, whatever the capital letters. |
| **Category** | A group the skill is listed under, such as Languages or Electrical. |
| **Description** | What the skill means, shown under its name in the list. |
| **Required certification** | When set, the skill only counts for a person on the days they hold a valid certificate of this certification. Use it for skills that need a licence, such as gas work. |
| **Enabled** | Untick to stop using a skill without deleting it. A disabled skill can't be given to anyone, and the people who hold it don't count as holding it. |

Deleting a skill takes it away from everyone who held it.

To add many skills at once, such as the competency frameworks of a Moodle site, click **Import** on **Content** → **Skills**, choose a CSV file and click **Upload**. The import runs in the background and you follow it on **Content** → **Import**. A name that another category already holds is not imported: its row shows **Not imported** with the reason, and **Download Errors** gives you the rows to fix. See [Competencies](../learning/competencies.md).

<YouTube video="skills-import" title="Video of importing skills and competency frameworks" />

## Give a person their skills

<YouTube video="workforce-skills-and-certifications" title="Video of giving a person their skills" start={192} end={221} />

Open **Staff** → **All staff**, edit the staff member, and find the **Skills** card. Choose a level for each skill they hold, from **1 - Trainee** to **5 - Expert**, or **Doesn't hold it**, and save. Only people who can assign skills see the card. A user account who isn't a staff member gets the same **Skills** section on the user editor under **Access control** → **Users**.

Contact Center agents' skills are also set on **Interaction center** → **Management** → **Agent entitlements**. Both screens change the same skills.

## Add a certification

<YouTube video="workforce-skills-and-certifications" title="Video of adding a certification type" start={133} end={192} />

Open **Content** → **Certification types** and choose **Add certification type**. A certification type is a credential people can hold, such as *Gas safety*; a certificate is one person holding it.

| Field | What it does |
| --- | --- |
| **Certification type** (the name) | The certification type's name. Two certification types can't have the same name. |
| **Issued by** | Who issues it. |
| **Description** | What it covers. |
| **Valid for (months)** | How long a certificate lasts after it is issued. A certificate entered with only an issue date gets its expiry date from this. Leave it empty when the certification never expires. |
| **Reminders (days before expiry)** | The days before expiry that a reminder is raised, such as *60, 30, 7*. Each reminder is raised once for each certificate. Workflows can listen for it to email the person or their manager. |
| **Needs a copy of the certificate** | When ticked, a certificate recorded by hand can't be marked valid until a copy of it is attached under **Copy of the certificate**. |
| **Enabled** | Untick to stop using a certification without deleting it. |

## Record a certificate

<YouTube video="workforce-skills-and-certifications" title="Video of recording a certificate" start={221} end={266} />

Open **Content** → **Certificates** and choose **Add certificate**. You can also record one from a person's profile: open them under **Staff** → **All staff**, choose the **Skills** section, and choose **Add** next to their certificates. The form there has the same fields, with the person already chosen, except the copy of the certificate: attach the copy afterwards on the certificate in **Content** → **Certificates**.

| Field | What it does |
| --- | --- |
| **Held by** | The person who holds it. |
| **Certification** | Which certification it is. |
| **Certificate number** | The number printed on it. |
| **Issued on** | The day it was issued. |
| **Valid until** | The last day it is valid. Leave it empty to work it out from the issue date and the certification's **Valid for (months)**. |
| **Copy of the certificate** | A scan or photo of the certificate, such as a PDF or a picture. Choose the file and save. The copy is kept private: only the person who holds the certificate and people who can view certificates can open it, from the link above the field or the **Copy attached** badge in the list. Choose another file to replace it, or tick **Remove the copy** to delete it. |
| **Status** | **Pending check** while it waits to be checked, **Valid** once it has been checked, **Expired** or **Withdrawn**. A certificate turned down on its **Reject** page shows **Not accepted**. Only a valid certificate counts. |
| **Notes** | Anything else to keep with it. |

## Require a certification of a role or an audience

Some certificates are a must for some people, such as "every coach holds a valid safeguarding certificate". Open **Content** → **Required certifications** and choose **Add required certification**:

- **Name**, and the **Certification** people must hold. A description says why.
- **Who must hold it**: the **Roles** whose users must hold it, and an **Audience** (when User Audiences is on) whose members must hold it too, such as the people in a team or with a job title.
- **When it is due**: **At once**, **Some days after joining** (counted from the day the person is given the role or joins the audience) or **By a day**. Until then, a person without the certificate is shown as **Due** rather than **Missing**. **Expiring warning (days)** is how many days before its expiry a certificate is shown as **Expiring** (30 by default).

Untick **Enabled** to stop the requirement without deleting it. A user audience a requirement uses can't be deleted.

Choose **Who holds it** on a requirement to see everyone it applies to and where they stand:

| Standing | Meaning |
| --- | --- |
| **Held** | They hold a valid certificate. |
| **Expiring** | Their valid certificate expires within the warning days. |
| **Due** | They hold no valid certificate yet, but the due day has not passed. |
| **Missing** | They hold no valid certificate and the due day has passed (or it is due at once). |

The counts at the top tell how many are in each standing, and the **Standing** filter shows one. A certificate waiting for a check is shown, but counts only once it is checked. Choose **Record certificate** to record the certificate of someone who has none, or **Certificate** to open the one they have. You need **Manage skills and certifications** to add and change requirements, and **View skills and certifications** to see who holds them.

Each person sees the certifications required of them on **My certificates**, under **Required of you**, with their standing and the day they need it by. Other features of the site can use the same answer to close tools to someone who misses a required certification. To also remind people and tell their manager, require the certification with [Required Learning](../learning/required-learning.md) (**Certification held**).

## People add their own certificates

People can add the certificates they hold themselves, such as a coach's first-aid certificate or coaching licence. Once signed in, they open **My certificates** (`/skills/certificates`, also in the account menu when the store's account pages are on), choose **Add certificate** with the certification, the number, the dates and a scan or photo of the certificate, and it waits as **Pending check** until someone checks it. The copy is private: only the person and people who can view certificates can open it.

The page lists every certificate the person holds, whoever recorded it, with its status: **Waiting for a check**, **Valid**, **Expired**, **Withdrawn**, or **Not accepted** with the reason they were given. A certificate that was not accepted can be added again.

Signed-in people get **Add your own certificates for a check** by default on a new site. On a site that had Skills before, give it to the roles that should add their own under **Security** → **Roles**.

## Check certificates waiting for a check

Open **Content** → **Certificates to check**. It lists every certificate waiting for a check, such as the ones people added themselves (marked **Added by holder**). Search by name or number, or show one certification. For each certificate:

- Open the **Copy attached** badge to see the copy.
- Choose **Mark as checked** in its menu when it is right. The certificate counts from now on, and its holder is told.
- Choose **Reject** in its menu when it is not, write the reason (an unreadable copy, the wrong certificate) and choose **Reject**. The certificate shows **Not accepted** and never counts, and its holder is told the reason so they can add it again.

You need **Assign skills and record certifications** to check certificates.

## Issued Certificates

<YouTube video="skills-issued-certificates" title="Video of issued certificates: numbering, templates, verification, withdrawing and automation" />

With the feature **Skills: Issued Certificates** on, the site can print the certificates it issues, such as the ones a certification path in Learning awards, and prove them to anyone who asks. Every issued certificate has a verification code, shows in **Content** → **Certificates** with the other certificates, and has **Certificate** and **Verification page** buttons and no **Edit**: it can't be changed by hand.

### Number and design them

Every certification type then has an **Issued certificates** card. Tick **Number the certificates the site issues** and choose the **Number prefix**: each issued certificate gets the next number of its prefix. **Certificate template** chooses the design; without one, the default design prints. Save, edit the type again and click **Preview a certificate** to see a sample with a made-up holder.

A design is a content item of the type **Certificate Template** (**Content** → **Content Items**). It sets the **Background image**, the **Paper** (US Letter or A4) and whether it is **Landscape**, the **Font**, the **Accent color** and the **Text color**, a border, the QR code (**Print the QR code of the verification page**, with its **Left**, **Top** and **Size**, in points from the top left corner) and the **Text blocks**: each has its text, position, size and alignment, and can hold placeholders for the holder's name, the number and the dates. Publish the template and choose it on the certification type.

### Verify a certificate

<YouTube video="skills-issued-certificates" title="Video of the public verification page" start={209} end={246} />

**Verification page** opens the public page of the certificate. Anyone with the code or the QR code can open it without signing in. It shows **Valid**, the holder, who issued it, the number, the dates and the code, and **View the certificate** opens the printed certificate. Someone who has only the paper opens **Verify a certificate** (`/certificates/verify`), types the code printed under the QR code and clicks **Verify**; a certificate past its last day shows **Expired**.

Certificates that came from the system you used before can be checked there too, by the code printed on them. The page says who issued them. In **Content** → **Certificates** the list shows **issued by** and the issuer's name next to such a certificate.

### Withdraw a certificate

An issued certificate can't be deleted. To take one back, open its **Actions** menu in **Content** → **Certificates** and choose **Withdraw**: it stops counting at once and its history is kept. The list shows the badge **Withdrawn**; the public verification page of the same certificate shows **Revoked**, with the day, and does not hand out the printed certificate.

### Workflows and webhooks

<YouTube video="skills-issued-certificates" title="Video of the workflow events and webhooks for issued certificates" start={281} end={321} />

With Workflows on, the events **Certificate issued**, **Certificate renewed** and **Certificate revoked** start a workflow, each limited if you like to chosen certification types, for example to e-mail holders the link to their verification page. With Webhooks on, the same three moments are webhook events: edit a webhook and choose **Certificate issued**, **Certificate renewed** or **Certificate revoked** (a webhook needs at least one event, or **Every event**).

## Check, withdraw and find certificates

<YouTube video="workforce-skills-and-certifications" title="Video of checking, withdrawing and finding certificates" start={266} end={321} />

In **Content** → **Certificates**, each certificate's menu has **Mark as checked** (for one that isn't valid), **Reject** (for one waiting to be checked), **Withdraw** (for a valid one that should no longer count) and **Delete**.

A certificate with a copy shows a **Copy attached** badge, which opens the copy. Deleting a certificate also deletes its copy.

Use the filters above the list to show one certification, one status, or **Expiring in 60 days**, which lists the valid certificates that run out in the next 60 days, soonest first. Search finds a person's name or a certificate number.

## What happens when a certificate expires

Once a day the site checks every valid certificate:

- When a certificate reaches one of its certification's reminder days, a **Certificate expiring** workflow event is raised, once for that reminder.
- The day after its **Valid until** date, the certificate's status changes to **Expired** and a **Certificate expired** workflow event is raised. From then on, skills that require that certification stop counting for the person.

With Orchard Core's **Notifications** feature on, the person who holds the certificate is told too, whatever recorded it (by hand, by the person themself, or issued by the site): **Certificate expiring** at its reminder day and **Certificate expired** the day after. A certificate held by a staff member reaches the user linked to them. People are also told when a certificate is checked (**Certificate checked**) and when one is not accepted, with the reason (**Certificate not accepted**). Each is a notification type of its own, so people choose how each reaches them in their notification settings.

When the person renews it, edit the certificate with the new dates and the reminders start again for the new expiry date.

## Workflows

<YouTube video="staff-reports-workflows-and-deployment" title="Video of the Skills workflow events and the Assign Skill task" start={217} end={290} />

In **Design** → **Workflows**, the events and the task are in the **Activities** list of the designer, under the Skills group. The **Certification types** box of the certificate events limits them to some certification types. The **Assign Skill** task has four fields: **Held by** (a user or a worker), **User or worker ID**, **Skill** and **Proficiency**.

| Workflow activity | What it does |
| --- | --- |
| **Certificate expiring** (event) | Starts when a certificate reaches a reminder day. It can be limited to some certifications. |
| **Certificate expired** (event) | Starts when a certificate passes its expiry date. It can be limited to some certifications. |
| **Skills changed** (event) | Starts when the skills a person holds change. |
| **Assign Skill** (task) | Gives a person a skill at a level, or takes it away when the level is 0. |

## Reports

With the Report Builder on, the **Skills** data source offers the **Certifications** and **Certificates** data sets, and **Reports** → **Operations** has a **Skill holders** report that counts how many people hold each skill and lists who holds it. Where a skill is held by a staff member, the holders list may show the staff member's id instead of a name.
