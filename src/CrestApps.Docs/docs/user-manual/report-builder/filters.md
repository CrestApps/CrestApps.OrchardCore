---
sidebar_label: Filters
title: Filter the Data
description: Narrow a report's data before or after grouping, and let the people who run the report choose their own period or values.
technical_manual:
  - modules/report-builder/index
  - modules/report-builder/large-data
---

Filters decide which data a report shows. A filter can narrow the rows before they are grouped (only this year's orders) or the finished result (only customers whose total is above 1,000). You can also let the people who run the report change a filter, for example to pick their own period.

Watch the short video, then follow the steps below.

<YouTube video="report-builder" title="Narrated video of adding a filter and letting viewers change it" start={208} end={243} />

| | |
| --- | --- |
| **Menu** | **Reports** → **Report Builder** → *a report* → **Design** |
| **Permission** | Build reports and manage own custom reports and views |
| **Feature** | Report Builder |

<AskYourAdmin />

## Add a filter

The video below adds filters in three ways, sets their conditions and values, and lets viewers change them.

<YouTube video="report-builder-filters" title="Video overview of Report Builder filters" />

<YouTube video="report-builder-filters" title="Video of adding a filter by drag, by its filter icon and from a column's menu" start={82} end={121} />

1. Drag a field onto **Filters**, or click the filter icon next to it in the **Data** pane. You can also drag a column from **Columns** or **Rows**, or pick **Filter on this field** in the column's menu.
2. Click the filter to set it in **Properties** on the right.
3. Pick a **Condition** and enter a **Value**.

A measure, such as *Number of rows* or *Sum of Total*, filters the result: dragging it onto **Filters** adds a **Result, after grouping** filter on that column with the condition **is at least**, ready for a value such as 10 for agents with at least 10 calls. The video below filters the result.

<YouTube video="report-builder-filters" title="Video of a filter on the result, after grouping" start={159} end={183} />

| Setting | What it does |
| --- | --- |
| **Applies to** | **Rows, before grouping** filters the data itself. **Result, after grouping** filters the finished rows, for example customers whose total is above 1,000: pick the result **Column** to compare. |
| **Condition** | How the value is compared. See [Conditions](#conditions). |
| **Value** | What to compare with. A date without a time covers the whole day. For **is one of** and **is none of**, enter one value per line. For **is between**, enter **From** and **To**; leave a side empty to leave it open. |
| **Let viewers change this filter** | Shows the filter above the report so the people who run it can change it. The values you set become its defaults. |
| **Filter label** | The label viewers see. |
| **Control** | How viewers pick values. See [Let viewers change a filter](#let-viewers-change-a-filter). |

Filters combine: a row must match every filter. Filters that viewers cannot change always apply, and viewers cannot see or remove them.

To remove a filter, click the cross on it.

## Conditions

The video below sets a date filter and a number condition.

<YouTube video="report-builder-filters" title="Video of dates and numbers in a filter" start={121} end={159} />

The conditions you can pick depend on the type of the field:

| Field type | Conditions |
| --- | --- |
| Text | **is**, **is not**, **is one of**, **is none of**, **contains**, **does not contain**, **starts with**, **ends with**, **is empty**, **is not empty** |
| Numbers | **is**, **is not**, **is one of**, **is none of**, **is greater than (after)**, **is at least (on or after)**, **is less than (before)**, **is at most (on or before)**, **is between**, **is empty**, **is not empty** |
| Dates and times | **is**, **is not**, **is greater than (after)**, **is at least (on or after)**, **is less than (before)**, **is at most (on or before)**, **is between**, **is in the last number of days**, **is in the next number of days**, **is empty**, **is not empty** |
| Yes or no | **is**, **is not**, **is empty**, **is not empty** |

Text is compared without regard to upper and lower case. **is empty** matches rows with no value, and text that is blank. **is in the last number of days** counts today: the last 7 days are today and the 6 days before.

## Let viewers change a filter

The video below lets viewers change a filter with each control, then runs the report.

<YouTube video="report-builder-filters" title="Video of filters viewers can change, with every control" start={183} end={239} />

<YouTube video="report-builder-filters" title="Video of the report page with Show and Reset Filters" start={239} end={269} />

Check **Let viewers change this filter** to show the filter above the report. The people who run the report change it and click **Show**. The values you set are what the report opens with. A filter viewers can change is marked **Viewer** on the **Filters** shelf.

Pick the **Control** viewers use:

| Control | What viewers see | Fits |
| --- | --- | --- |
| **Automatic** | A control that suits the field and condition. | Any field |
| **Text box** | A box to type a value. | Text, numbers, dates |
| **Drop-down list** | A list of the values found in the data, to pick one, or **Any**. | Text, numbers |
| **List with several choices** | A list of the values found in the data, to pick several. | Text, numbers |
| **Recent period (last 30 days...)** | A choice of periods grouped by days, weeks, months, quarters and years, such as **Today**, **Yesterday**, **Last 30 days**, **This week**, **Last month**, **Month to date**, **Last 3 months**, **This quarter**, **Year to date** or **All time**. Its **Default period** is what the report opens with. | Dates |
| **Date range** | A start and an end date. | Dates |
| **Number range** | A smallest and a largest number. | Numbers |
| **Yes or no** | A choice of **Any**, **Yes** or **No**. | Yes or no fields |

Some controls set the condition for you: a range uses **is between**, a list with several choices uses **is one of**, and a recent period uses **is in the last number of days**. A list with more than eight values has a search box.

### Recent periods

<YouTube video="report-builder-viewer-filters" title="Video of the calendar periods a viewer can pick" start={74} end={114} />

A recent period works like a relative date in Tableau. **Last 7 days** counts today and the 6 days before. The calendar periods cover whole periods in the site's time zone:

| Period | Covers |
| --- | --- |
| **This week**, **This month**, **This quarter**, **This year** | The whole current period, including the days still to come. |
| **Last week**, **Last month**, **Last quarter**, **Last year**, **Yesterday** | The whole period before the current one. |
| **Week to date**, **Month to date**, **Quarter to date**, **Year to date** | From the start of the current period to today. |
| **Last 4 weeks**, **Last 3 months**, **Last 6 months** | The current period and the ones before it, such as March, April and May for the last 3 months in May. |

Weeks start on the first day of the week of the site's culture.

### Where a list takes its choices

<YouTube video="report-builder-viewer-filters" title="Video of lists that take their choices from another data set" start={114} end={167} />

<YouTube video="report-builder-viewer-filters" title="Video of a list you type" start={167} end={198} />

A **Drop-down list** or a **List with several choices** lists the values found in the data by default. Under **Choices** you can pick another source:

| Choices | What viewers see |
| --- | --- |
| **The values in the data** | The values of the field that the report's other fixed filters leave in, up to 500. |
| **The rows of another data set** | Pick a **Data set** (the list groups them by data source), the **Value field** the filter compares and the **Text field** people see. For example, filter orders by *Owner* with the choices from the **Users** data set: **Value field** *User id*, **Text field** *User name*. Viewers pick names; the filter compares ids. The data set is read with the report owner's access, like the report's own data. The list shows every row of the data set, sorted by the text, even values the report's own data does not hold. |
| **A list I type** | One choice per line, such as `NV = Nevada`: the value the filter compares, then optionally `=` and the text people see. |

### Let viewers exclude values

<YouTube video="report-builder-viewer-filters" title="Video of letting viewers exclude values" start={198} end={218} />

<YouTube video="report-builder-viewer-filters" title="Video of the filters on the report page" start={218} end={258} />

For a **List with several choices**, check **Let viewers exclude the picked values**. An **Exclude** switch then shows next to the filter's label. When viewers turn it on, the report keeps every row except those with the values they picked, like **Exclude Values** in Tableau.

## The date filter a new report starts with

When you add the first data set to a new report, the builder adds a filter on its main date, such as when records were created. It is a **Recent period** that viewers can change, set to the last 30 days. Reading only that period keeps a report over a lot of data quick and complete.

- To start on another period, click the filter and change its **Default period**.
- To show all the data, pick **All time**, or remove the filter with its cross.

## Examples

| You want | Filter |
| --- | --- |
| Only open activities | *Status* **is** *Open*, applied to rows. |
| Orders of three regions | *Region* **is one of** *North*, *South* and *West*, one per line. |
| Customers who spent more than 1,000 | **Result, after grouping**: the *Sum of Total* column **is greater than** 1,000. |
| Records with no email | *Email* **is empty**. |
| A report people run for their own period | The main date with **Let viewers change this filter** and the **Recent period** control. |
| A report people run for one agent at a time | *Assigned to* with **Let viewers change this filter** and the **Drop-down list** control. |
| A list of people by name for a field that holds user ids | *Owner* with the **List with several choices** control and **Choices** from the **Users** data set (*User id*, *User name*). |
| Every status except the ones a viewer picks | *Status* with the **List with several choices** control and **Let viewers exclude the picked values**. |
| Last month's numbers, every month | The main date with the **Recent period** control and **Last month** as its **Default period**. |

Next: [Visuals](visuals.md).
