---
sidebar_label: External tools
title: External tools (LTI)
description: "Register an LTI 1.3 tool, add its activities to a course or pick them in the tool, and let learners launch them and get their scores back."
technical_manual:
  - modules/learning-lti
---

An external tool is a learning application on another site, such as a simulator or a publisher's exercises, that works with your courses through LTI 1.3. Learners open its activities from the course, and the tool sends their scores back to the course's grades.

<YouTube video="learning-external-tools" title="Video overview of registering an LTI tool, what it learns about people and the platform details" />

| | |
| --- | --- |
| **Menu** | **Learning** → **External Tools**; the course editor (Content from external tools) |
| **Permission** | Manage external tools to register tools; Manage the courses you teach (or Manage courses) to add activities and pick them in a tool |
| **Feature** | External Tools (turns on the OpenID Authorization Server, OpenID Token Validation and Secrets if they are off) |

<AskYourAdmin />

<YouTube video="learning-external-tools" title="Video of setting up the sign-in server for tools" start={87} end={115} />

Your administrator sets up the site's sign-in server once, so that tools can sign in on their own to read a roster or send scores back. This is done once for every tool:

1. Go to **Settings** → **OpenID Connect** → **Authorization Server**, turn on the token endpoint and allow the client credentials flow.
2. Go to **Settings** → **OpenID Connect** → **Token Validation** and choose this site as the authorization server tenant, so the site accepts the tokens it issues.

The [Technical Manual](../../modules/learning-lti.md) has the settings in detail.

## Register a tool

The tool's provider gives you their details, and you give them the site's.

<YouTube video="learning-external-tools" title="Video of registering a tool: the Tool, Client and Launch cards" start={115} end={197} />

1. Go to **Learning** → **External tools** and click **Add external tool**.
2. Fill in the three cards:
   - **Tool**: a **Name**, which course authors pick the tool by, and **Notes** for your team. **Can be launched** is ticked.
   - **Client**: the **Client ID** (the tool's id on your site), the **Redirect URIs** (one a line; a launch to any other address is refused), and the **Tool's JWKS URL** or, below it, the tool's public key set pasted in. Never paste a private key. The client ID cannot be one that another OpenID application of the site already uses (one you made under **Access control** → **OpenID Connect**, for example); the editor refuses it.
   - **Launch**: the **Deployment ID**, which the site proposes for you and sends with every launch, the **Login initiation URL**, the **Target link URI** (the tool's default launch address), the **Deep linking URL** if the tool lets you pick content, and **Custom parameters** to send with every launch, one name and value per line.
3. Under **Privacy and services**, choose **What the tool learns**: an anonymous id only, the id and the name, or the id, the name and the e-mail address.
4. Tick **May read the course roster** and **May post grades** if the tool needs them.
5. Click **Save**. The site confirms that the tool has been registered.
6. Open the tool again and scroll to **Platform details** (read only). Copy its details (issuer, authorization endpoint, platform JWKS URL, token endpoint, Deep Linking return URL, client ID and deployment ID) and send them to the provider. The tool cannot be launched until the provider has entered them on their side.

<YouTube video="learning-external-tools" title="Video of choosing what the tool learns and the services it may use" start={197} end={238} />

The tool never gets a person's user id: it gets an id made for that tool only. The level you choose applies to launches, to custom parameters and to the roster.

<YouTube video="learning-external-tools" title="Video of the platform details to give the tool's provider" start={238} end={273} />

To stop a tool, edit it and untick **Can be launched**. Its activities stop opening and its requests are refused; tick it again to bring the tool back.

## The list of tools

**Learning** → **External tools** lists the tools. Each row shows the tool's client ID, a **Deep linking** badge when course staff can pick content in it, **Roster** and **Grades** badges when those services are allowed, the privacy level (**Anonymous**, **Name** or **Name and e-mail**) and **Disabled** for a tool that is turned off.

**Delete** removes the tool for good, after you confirm: its course items stop launching and its OpenID application is removed.

## Add an activity to a course

<YouTube video="learning-external-tool-activities" title="Video of adding an External tool item to a course" start={78} end={143} />

Add an **External tool** item to the course like any other course item. On the **External tool** card, choose the **Tool**, and if the provider gave you one, the **Target link URI** of the activity; leave it empty to use the tool's default. **Custom parameters** (one name and value per line) are sent with this item's launches, added to the tool's own and winning over them. Set the **Maximum score** if the activity counts toward the grade; the tool then gets a grade column with this maximum, named by **Line item label** (empty uses the item's title).

On the **Course item** card, **Completed** is set to **When the work is graded**, so the item completes when the tool sends its final score. Tick **Counts toward the course grade** and set a **Weight** and a **Pass mark** if the score belongs in the grade.

## Pick activities in the tool

<YouTube video="learning-external-tool-activities" title="Video of picking activities inside the tool" start={143} end={189} />

If the tool supports it, you can choose activities inside the tool instead:

1. Save your changes to the course.
2. In the course editor, under **Content from external tools**, click **Pick From** and the tool's name, for example **Pick From Virtual Warehouse Lab**. There is a button for every registered tool that offers Deep Linking.
3. Choose the activities in the tool and confirm.

You come back to the site, and each activity you chose is added as an External tool item at the end of the course's last section. Publish the course when you are ready.

## What learners see

<YouTube video="learning-external-tool-activities" title="Video of a learner opening an external tool activity" start={189} end={228} />

An enrolled learner opens the activity and clicks **Launch**. The activity opens in the tool in a new window, already signed in. When the tool sends a final score, it becomes the item's score in the course, so the gradebook and the course's completion use it.

Once the tool has sent a score, the panel shows it as **Score: x of y**, with a badge (**Graded**, **Grading pending**, **Grading failed** or **In progress**) and when the **Last score** arrived. When an administrator turns the tool off, the panel reads **This activity is not available right now.** A learner whose enrollment is not active sees **Your enrollment is not active, so the activity cannot be opened.**

## Workflows and moving a site

In a workflow, the **External Score Received** event starts when a tool posts a score for a learner. **Grading progress** limits it to some states, one a line; leave it empty for every score. In a deployment plan, the **External tools** step exports every tool with its settings, so the ids each tool knows people by stay the same on the importing site. Keep the exported file safe.

## Personal data

A person's data export lists the scores tools sent for them and the id each tool knows them by. Erasing a person deletes those scores here, but the tools keep their own records: ask each tool's provider to erase them, using the id from the export.

:::note
The site has not been through 1EdTech's LTI certification.
:::
