---
sidebar_label: Share and Run Reports
title: Share, Run and Export Reports
description: Put a report in the admin menu, share it with people and roles, send people a link to it, run and export it, and show it on the admin dashboard.
technical_manual:
  - modules/report-builder/permissions
---

A report you build is yours until you share it. You can put it in the admin menu, share it with people and roles, or send people a link that opens it for them. The people you share with run the report, change the filters you let them change, and export it.

Watch the short video, then follow the steps below.

<YouTube video="report-builder" title="Narrated video of putting a report in a group and the admin menu, sharing it with people and roles, creating a share link, and running and exporting it" start={434} end={484} />

<YouTube video="report-builder-sharing" title="Video overview of sharing a report with people, roles, everyone and share links" />

| | |
| --- | --- |
| **Menu** | **Reports** → **Report Builder** → *a report* → **Sharing** |
| **Permission** | Build reports and manage own custom reports and views (to share your reports); Share custom reports publicly and through share links (to share with everyone or create links) |
| **Feature** | Report Builder. Emailing share links needs Email. |

<AskYourAdmin />

## Put a report in the menu

<YouTube video="report-builder-groups-and-pdf" title="Video overview of report groups and PDF export" />

<YouTube video="report-builder-groups-and-pdf" title="Video of putting a report in a group and in the admin menu" start={112} end={158} />

On the **Settings** tab:

| Setting | What it does |
| --- | --- |
| **Report title** | Shown at the top of the report and in the report list. |
| **Description** | Shown above the report. |
| **Group** | The [report group](#organize-reports-into-groups) the report is listed under, in the admin menu and the report list. Nested groups show their path, such as *Sales / Regional*. Choose **No group** to leave it out of any group. |
| **Show in the admin menu** | Adds the report under **Reports**, inside its group, for everyone who can open it. A report in no group is added directly under **Reports**. Clicking it runs the report and shows its results; people who may change it open the builder from there with **Edit design**. |
| **Let people the report is shared with export it** | Turn it off to let them view the report but not download it. |

Publish the report to apply the settings.

## Organize reports into groups

<YouTube video="report-builder-groups-and-pdf" title="Video of adding, nesting and ordering report groups" start={71} end={112} />

Report groups arrange the reports in the admin menu, like folders. A group can be nested in another one, so **Sales** can hold **Regional**, which holds the regional reports. In the admin menu, each group is an item under **Reports**, with the groups nested in it first and then its reports. A group shows only when it holds a report in the menu that you may open, so people never see empty groups.

To manage the groups, open **Reports** → **Report groups**. You need the *Manage report groups* permission.

1. Click **Add group**, or choose **Add a group inside** from a group's actions to nest the new group in it.
2. Enter the **Name**.
3. Choose the **Parent group**, or **None (top level)**. A group cannot be placed in itself or in a group nested in it, so those groups are not offered.
4. Set the **Display order**. Lower numbers come first among the groups that share a parent; groups with the same number are sorted by name.
5. Click **Save**.

Two groups in the same parent cannot have the same name. Anyone who builds reports can then pick a group on a report's **Settings** tab.

A group that still holds groups or reports cannot be deleted: move its reports to another group (or to **No group**) and its groups to another parent first. If a group disappears anyway, for example on another site that imported only some groups, its reports are listed as reports in no group.

:::note[Categories became groups]
Reports saved before report groups existed had a free-text **Category**. When the site is upgraded, each category becomes a top-level group with that name, and its reports, drafts and versions are placed in it.
:::

## Share a report

<YouTube video="report-builder-sharing" title="Video of sharing with people and roles" start={69} end={97} />

<YouTube video="report-builder-sharing" title="Video of what a viewer sees" start={97} end={120} />

<YouTube video="report-builder-sharing" title="Video of sharing with everyone" start={120} end={142} />

On the **Sharing** tab:

| Setting | What it does |
| --- | --- |
| **People** | Search by user name or email and pick the people who may run the report. |
| **Roles** | Everyone in a checked role may run the report. **Authenticated** means everyone who is signed in. **Anonymous** means everyone, including visitors who are not signed in, and needs the *Share custom reports publicly and through share links* permission. |

Publish the report to apply the sharing. The people you share with find the report under **Reports** → **Shared reports** (or **Report builder** if they build reports), and in the admin menu when it is pinned there.

:::warning[A shared report shows data with your access]
A shared report reads data with **your** access: people see what the report shows even when they could not open that data themselves. Share only what they should see. If your account is disabled or deleted, your reports stop running; someone who designs reports can clone them and share the copies again.
:::

People who cannot open the admin can open a shared report at its own page outside the admin, at `/reports/view/` followed by the report's id. A report shared with the **Anonymous** role opens there for anyone, including visitors who are not signed in: this is how you show a report to everyone.

## Create a share link

<YouTube video="report-builder-sharing" title="Video of creating a share link" start={142} end={197} />

<YouTube video="report-builder-sharing" title="Video of opening a link" start={197} end={220} />

A share link sends one report to people who have an account on the site. Only the people you send it to can open it, and only once they sign in. A link always expires, and you can limit how many times it is used. You need the *Share custom reports publicly and through share links* permission and the right to change the report, and the report must be published.

A link is for named people only. To show a report to everyone, share it with the **Anonymous** role instead (see above).

1. On the **Sharing** tab, under **Share links**, fill in the settings below.
2. Click **Create link**.
3. If the link was emailed, the page says who received it. Otherwise, click **Copy** and send the link to its recipients yourself. For security, the full link is shown only on this page, and not again once you leave it.

| Setting | What it does |
| --- | --- |
| **Recipients** | Search by user name or email and pick the people the link is for. They must be users of the site. |
| **Note** | Optional. What the link is for. It is sent with the email and shown in the list of links. |
| **Expires after (days)** | How many days the link works, at least 1. It starts at 7. |
| **Most uses** | How many times the link can be used, or `0` for no limit. Opening the report, changing its filters and exporting it are each a use. |
| **Allow export** | Lets the recipients download the report. |
| **Email the link to the recipients** | Sends the link and your note to each recipient by email. It is on at first, and needs the Email feature. Turn it off to send the link yourself. |

The list under the settings shows every link of the report:

| Column | What it shows |
| --- | --- |
| **Shared with** | The recipients, and the note. |
| **Expires** | When the link stops working. |
| **Uses** | How many times the link was used, such as *3 of 10* when it has a limit. |
| **Allows** | **Export** when the recipients may download the report. |
| **Status** | **Active**, **Expired**, **Used up** (used as many times as allowed) or **Revoked**. |

To stop a link working before it expires, click **Revoke**.

When a recipient opens the link, the site asks them to sign in if they are not signed in yet. Someone else who signs in with the link is refused, and a link that expired, was used up or was revoked no longer opens. Pages opened through a share link are hidden from search engines, and every opening and export through a link is recorded in the site's logs.

The links of every feature of the site, such as report links and the files of data pipelines, are listed together under **Tools** → **Shared links** for people with the *Manage shared links* permission. They can revoke and delete links there too. A link is deleted a day after it stops working, and a report's links are deleted with the report.

## Run and export a report

<YouTube video="report-builder-links-sorting-and-run-on-request" title="Video overview of links, header sorting and reports that run on request" />

The video below runs a report with **Show** and **Reset filters**.

<YouTube video="report-builder-filters" title="Video of the report page with Show and Reset Filters" start={239} end={269} />

<YouTube video="report-builder-groups-and-pdf" title="Video of exporting a report to PDF" start={158} end={197} />

**Reports** → **Report builder** (or **Shared reports**) lists every report you can open. Click **Run**, or the report's title, to open it. A report pinned to the menu also opens from **Reports** > *its group* (or directly from **Reports** when it is in no group).

1. Change the filters shown above the report, if any, and click **Show**. **Reset filters** goes back to the report's default filters, without picks or sorts.
2. To download the report, click **Export CSV**. When the Reports (OpenXml) or Reports (PDF) feature is on, the button becomes an **Export** menu with **Export CSV**, **Export Excel (.xlsx)** and **Export PDF**. The PDF lays the report out as it looks on the page, with a band for each container, its charts as drawn, and numbered pages.

The export uses the filters on screen. People the report is shared with can export it when **Let people the report is shared with export it** is on; people who may change the report can always export it. A share link exports only when its **Allow export** is checked.

When you may change the report, **Edit design** opens it in the builder.

### Reports that wait to be run

<YouTube video="report-builder-links-sorting-and-run-on-request" title="Video of a report that waits to be run" start={185} end={230} />

On the **Settings** tab, check **Wait for viewers to run the report** to open the report with its filters only, like pausing auto updates in Tableau. Viewers pick their filters and click **Run report**; only then does the report read its data. Use it for reports over a lot of data, or when every viewer should pick filters first. The lists of filter choices are still filled when the report opens. Exports, workflows, share link exports and dashboard widgets always run the report. Until a viewer clicks **Run report**, the page shows no **Export** and no **Reset filters**, and **Reset filters** makes the report wait again.

## Show a report on the dashboard

<YouTube video="reports-dashboard-widgets" title="Video of the Custom Report widget" start={175} end={213} />

When your site uses the admin dashboard, you can put a report you built on it as a widget. The widget shows the report's headline numbers, tables and charts for a period such as the last 30 days, and keeps itself up to date. You do not need a developer.

1. Publish the report. A report that was never published cannot be shown.
2. Open the admin dashboard and click **Manage Dashboard**, then **Add Widget**, and pick **Custom Report**.
3. Give the widget a title, and fill in the settings below.
4. Save the widget.

| Setting | What it does |
| --- | --- |
| **Report** | The report to show. The list has the published reports you may run and, if you build reports, the views you may use. A view shows as one table. |
| **Period** | Today, yesterday, the last 7, 30 or 90 days, this month, last month, this year, the last 12 months, all time, or your own dates. Every period except your own dates moves with the clock: the last 30 days is always the 30 days up to today. The period replaces the report's first date filter that people may change (a filter with **Let viewers change this filter** on, that picks either a date range or a number of past days, such as the *in the last 30 days* filter a new report starts with). The report itself does not change. A report without such a filter shows its usual dates, and the widget says **Its own dates**. |
| **Show** | Everything (the first time), figures and tables, figures only, tables only, or charts only. Figures are the headline numbers. |
| **Rows per table** | How many rows of each table to show. It starts at 10. A total row always stays. 0 shows every row. |
| **Keep for (minutes)** | How long the widget keeps what it shows before it runs the report again. It starts at 30, so the dashboard stays quick. 0 runs the report each time the dashboard opens. Saving the widget, or publishing a new version of the report, starts over. |

Everyone who opens the dashboard sees the widget, but only people who may run the report see its numbers: the owner, the people and roles it is shared with, and people who may view all custom reports. Other people see *You can't view this report*. As when the report runs from the list, it shows data with its owner's access. A view shows data with the access of the person who looks at it, and only people who build reports can see it.

Click **Open the full report** under the widget to open the report with all its filters. If the report is deleted, the widget asks you to choose another one: edit the widget and pick a report. If the report cannot run, the widget shows the same message as the report's page.

## Clone and delete

<YouTube video="report-builder-managing-reports" title="Video of cloning and deleting a report" start={193} end={213} />

From the list:

- **Clone**, under **Actions**, makes your own copy of a report you can run, named after it with *(copy)*, and opens it in the builder. The copy is not shared with anybody and not in the admin menu. You need the *Build reports and manage own custom reports and views* permission.
- **Delete** removes the report, its versions and all its share links. You need to own the report and be allowed to build reports, or to have *Manage all custom reports and views*.

Next: [Troubleshooting](troubleshooting.md).
