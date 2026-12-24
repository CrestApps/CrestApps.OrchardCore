---
sidebar_label: Build a Report
title: Build a Report
description: Create a report, add data sets, drag fields onto columns, sort, keep the top rows, preview and publish.
technical_manual:
  - modules/report-builder/index
---

A report starts with one or more **data sets**, such as your customers or the activities of your team. You drag their fields onto **Columns**, and the preview shows the result as you work.

Watch the short video, then follow the steps below.

<YouTube video="report-builder" title="Narrated video of building a report from a data set, with columns, sorting, a cross-tab on the Rows shelf and a live preview" start={103} end={156} />

| | |
| --- | --- |
| **Menu** | **Reports** → **Report Builder** → **New report** |
| **Permission** | Build reports and manage own custom reports and views |
| **Feature** | Report Builder |

<AskYourAdmin />

## Design a report

1. Open **Reports** → **Report builder** and click **New report**.
2. The builder opens on **Design**. Give the report a title on the **Settings** tab, the first tab, where you can also add a description and pick the [group](share-and-run.md#organize-reports-into-groups) it is listed under.
3. Click **Add data set**. Pick a data source on the left (or **All**), then click **Add** on the data set's card. Its fields appear in the **Data** pane on the left, grouped by part.
4. Drag fields onto **Columns**. You can also click the column icon next to a field. Numbers are added as a **Sum** by default; text, dates and identifiers become dimensions.
5. Click a column to change it in **Properties** on the right (see [Columns and formulas](columns-and-formulas.md)).
6. The **Preview** under the shelves refreshes as you work. Click **Refresh** to run it again.
7. Click **Publish** (or press Ctrl+S). Unfinished designs can be published: the builder lists their problems, and the report shows them when it runs until they are fixed.

Drag a column along the **Columns** shelf to move it. Click the cross on a column to remove it, or the arrow next to it (or right-click it) for its menu: make it a dimension or pick a measure such as **Sum** or **Count distinct**, transform it, sort by it, filter on it, move it to **Rows**, change its format and colors, hide it or remove it.

Right-click a field in the **Data** pane, or click its **More options** (⋮) button, to add it to **Columns**, **Rows** or **Filters**, or to make a [calculated field](columns-and-formulas.md#calculated-fields) of it with a common formula, such as its sum or its number of distinct values.

The video below walks through the menu of a column and the menu of a field.

<YouTube video="report-builder-cross-tabs-and-colors" title="Video of the menus of a column and of a field in the Report Builder" start={121} end={161} />

## Lay out rows and columns

Watch the video for a cross-tab laid out on the **Rows** shelf, then the part about the **Rows** shelf.

<YouTube video="report-builder-cross-tabs-and-colors" title="Video overview of Report Builder cross-tabs, menus, quick formulas and colors" />

<YouTube video="report-builder-cross-tabs-and-colors" title="Video of laying out a cross-tab on the Rows shelf" start={79} end={121} />

Fields dropped on **Columns** become the columns of the table, side by side. To lay out a cross-tab, drag the dimensions that should head the rows onto the **Rows** shelf instead:

- the dimensions on **Rows** head the rows, down the side;
- the dimensions on **Columns** spread their values across the top, under a header that names them;
- the measures fill the cells, and the report's own table ends with a total for each row and each column. A **Table** visual shows those totals when its **Show totals** is ticked.

For example, *Agent* on **Rows**, *Disposition* on **Columns** and **Number of rows** shows how many calls each agent closed with each disposition: one row per agent, one column per disposition.

With two dimensions on **Columns**, such as *Region* and *Disposition*, the columns are grouped by region, then by disposition. With several measures, each value across the top gets one column per measure. To list the measures one under the other instead, move every measure to **Rows**.

A report with nothing on **Rows** shows its columns side by side, as before. A table visual that lists its own columns also shows them side by side.

## Add data sets

<YouTube video="report-builder-data-sets-and-joins" title="Video of adding data sets to a report" start={72} end={128} />

**Add data set** opens a window that lists every data set you may use:

- The list on the left shows **All** data sets, then one entry per data source, with how many data sets each one has. Type in **Filter** to find a data set by its name or description.
- Once your report has a data set, the window opens on **Related**, which lists the data sets linked to the ones you already have. Their cards say **Related to** and the data set they link to; they are joined for you when you add them.
- A data set you already added says **Added**, and its button becomes **Add again**. Adding a data set twice is useful to report on the same data in two roles, such as the person who created an activity and the person it is assigned to.

In the **Data** pane, each data set is a card with its fields. The first data set is marked **Base**, and the others are numbered in the order they are joined. A small sign before each field tells its type: **Abc** for text, **#** for numbers, **Date** for dates and times, and **T/F** for yes or no values. Use **Search fields** at the top to find a field across all data sets. Use the buttons on a data set's card to edit its join or to remove it.

When a report reads more than one data set, the data sets must be joined. See [Join data sets](joins.md).

## Group and add up

The video below shows how a column becomes a dimension or a measure, and how a measure is picked.

<YouTube video="report-builder-columns-and-sorting" title="Video of dimensions and measures in the Report Builder" start={77} end={130} />

A column is either a **dimension** or a **measure**:

- A **dimension** shows values as they are, such as *Region* or *Status*.
- A **measure** combines the values of many rows, such as the **Sum** of *Total* or the **Count** of orders.

A report without measures shows one row per record. As soon as a report has a measure, it shows one row for each group of dimensions: with *Region* and the **Sum** of *Total*, one row per region with its total.

To count rows, drag **Number of rows** from **Calculated fields** in the **Data** pane onto **Columns**. It counts the rows of each group.

## Sort and keep the top rows

The video below sorts a report and keeps its top rows.

<YouTube video="report-builder-columns-and-sorting" title="Video of ordering, sorting and keeping the top rows of a report" start={213} end={241} />

Under the shelves:

- **Sort**: pick a column in **Add sort…** to sort by it. Click a sort to switch between ascending and descending, or click the cross next to it to remove it. Add more sorts to break ties.
- **Top rows**: type a number to keep only the first rows after sorting, for example the top 10 customers by revenue. Leave it empty to keep all rows.

## The date filter a new report starts with

A new report starts filtered on the last 30 days of its first data set's main date, such as when records were created, which keeps reports over a lot of data quick. People who run the report can pick another period; to change the default or remove the filter, click it under **Filters**. See [Filters](filters.md).

## Preview your report

The **Preview** runs the report as you build it, with your own access to the data. When something is not right, a message above the preview says what to fix, such as a join that still needs matching columns.

A report over a lot of data can take a while to run. While it runs, the preview is dimmed and shows **Running the report…** with the seconds it has been running; wait for it. When you change the report before it finishes, the builder stops that run and starts a new one. If the preview cannot be loaded, the message says why and has a **Try again** button.

When you publish, the builder checks the report. If it still has problems, it is published anyway and lists them, so you can come back and fix them; until then, the report shows the problems instead of running. See [Publish and versions](publish-and-versions.md).

Next: [Columns and formulas](columns-and-formulas.md).
