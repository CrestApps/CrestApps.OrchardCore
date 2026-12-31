---
sidebar_label: Create a survey
title: Create a Survey
description: "Create a survey from a template, find it in the survey list, and set who may respond and when."
technical_manual:
  - modules/surveys/designing
  - modules/surveys/collecting
---

Create a survey from a template, then design its questions and set who may respond.

| | |
| --- | --- |
| **Menu** | **Surveys** → **Surveys** |
| **Permission** | Manage own surveys, or Manage all surveys |
| **Feature** | Surveys |

<AskYourAdmin />

## Create a survey

<YouTube video="surveys-create-a-survey" title="Video of creating a survey from a template" start={136} end={179} />

1. Go to **Surveys** → **Surveys** and select **Add survey**.
2. Enter a **Title**. Respondents see it too; change what they see with **Title respondents see** in the designer. You can enter a **Technical name** (lowercase letters, digits and dashes), or leave it empty to make one from the title.
3. Under **Start from**, pick a template. **Blank survey** is always there. The others are the site's [survey templates](./templates.md): out of the box **Customer satisfaction**, **Net promoter score**, **Employee engagement**, **Event feedback**, **Quiz** and **Poll**, plus **Course feedback** when Learning surveys are on. **Manage templates** opens the template list.
4. Select **Create**. The designer opens.

## The survey list

<YouTube video="surveys-create-a-survey" title="Video of the survey list and its row menu" start={211} end={307} />

Each row has **Design** and **Preview** buttons, and a menu with **Collect responses**, **Responses**, **Results**, **Versions**, **Access and settings**, **Logic overview**, **Accommodations**, **Regrade versions**, **Grading**, **Save as a template**, **Copy as a draft**, **Close** or **Open**, **Archive** or **Unarchive**, and **Delete**. Search by name, and filter the list by its filters above the rows.

**Copy as a draft** makes a new survey with the same questions, codes, logic and translations. **Delete** removes a survey that has no responses, together with its invitations, accommodations and test responses. A survey that belongs to something else, such as a course quiz, has no **Delete**: it goes when you delete that item.

You can delete only a survey that has no responses. Archive a survey with responses instead: it keeps its results and leaves the default list.

## The survey's pages

<YouTube video="surveys-create-a-survey" title="Video of the pages of a survey and the menu at its side" start={179} end={211} />

Every page of a survey shows a header with its status (**Draft**, **Open**, **Closed** or **Archived**), the published version, an **Unpublished changes** badge when the draft differs, and the **Preview** and **Publish** buttons. **Publish** shows only when there is something to publish: it is hidden on a published survey with no unpublished changes and on an archived survey. In the designer, **Publish** is the **Save and publish** button at the bottom of the page, so your changes are saved first. A menu at the side moves between its pages:

| Group | Pages |
| --- | --- |
| **Build** | **Design**, **Logic**, **Access and settings**, **Translations**, **Versions** |
| **Collect** | **Collectors** |
| **Analyze** | **Responses**, **Results** (opens the Survey results report), **Accommodations** |

On a small screen the menu folds behind a button that names the page you're on.

## Who may respond and when

Open the survey's menu and select **Access and settings**. These settings apply at once, without publishing again. The page groups its fields in six cards: **Survey**, **Who may respond**, **Anonymity**, **When**, **Limits** and **Retention**.

<YouTube video="surveys-access-and-anonymity" title="Video of who may respond, when, limits and retention" />

| Field | What it does |
| --- | --- |
| **Title**, **Technical name**, **Notes**, **Tags** | What staff see. Tags filter the survey list. The technical name can't change once the survey is published: reports use it. |
| **Audience** | **Anyone with the link**, **Signed-in users**, **Members of chosen audiences** or **Only invited people**. |
| **Audiences** | Tick the audiences whose members may respond, when the audience is **Members of chosen audiences**. Audiences are kept in **Content** → **User Audiences**. |
| **CAPTCHA** | Ask respondents who are not signed in to pass a CAPTCHA. People you invited by name, user, e-mail or phone skip it; a personal link made for nobody in particular still asks. The CAPTCHA is checked before a link's password, and five wrong passwords make a respondent wait fifteen minutes. |
| **Statement** | A statement respondents must accept before they start, such as an honor statement or a consent. The start page shows it with a checkbox. The time each identified respondent accepted it is kept on their response. |
| **Responses** | **Identified: record who responded**, or **Anonymous: record nobody**. Choose before the first response: this can't change once the survey has responses. If this page warns that the server can't read the survey's anonymity secret, ask your administrator to restore the site's keys before you use **Reset the anonymity secret**. On a site that runs on several servers that don't share their keys, a reset only moves the problem to the other servers. |
| **IP address** | Record the IP address of identified responses. |
| **Minimum group size** | Reports, lists and exports of an anonymous survey hide any group with fewer responses. It can't go below the smallest size your site allows (5 unless your administrator changes it). |
| **Opens**, **Closes** | When the survey takes responses, in your time zone. |
| **Weekly schedule** | Let responses start only on some days and hours, in the site time zone. |
| **Abandon after** | Idle hours after which an unfinished response is abandoned. |
| **Limits** | How many responses each person may give: **In total**, **A day**, **A week**, **A month**, and **Wait between responses**. **Count** chooses completed or started responses. |
| **Recognize respondents by** | **Their user account**, **Their invitation**, **A browser cookie (weak)** or **Not at all**. A cookie stops honest repeats only. |
| **Most responses** | The survey stops once this many are completed. |
| **Retention** | **Keep responses for** a number of days, **Then** delete them or remove who responded and keep the answers. Removing who responded also deletes the response's uploaded files and signatures. |

<YouTube video="surveys-access-and-anonymity" title="Video of identified and anonymous surveys" start={148} end={189} />

## Defaults for every survey

**Settings** → **Surveys** holds the defaults of the site in two cards. **New surveys** sets what a new survey starts with. **Responding** holds **Smallest group size allowed** (the least an anonymous survey may hide a group at; 5 unless you change it), **Largest upload** and **Allowed redirect hosts** (the sites an ending may send respondents to).

<YouTube video="surveys-access-and-anonymity" title="Video of the defaults for every survey" start={291} end={326} />
