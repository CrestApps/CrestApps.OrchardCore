---
sidebar_label: Visuals
title: Tables, Charts, Metrics and Pivot Tables
description: Show a report's result as tables with totals and subtotals, charts, headline numbers and pivot tables, side by side.
technical_manual:
  - modules/report-builder/index
---

Visuals decide how the people who run a report see its result. Without visuals, a report shows one table. Add a chart, a few headline numbers, or a pivot table, and place them side by side.

Watch the short video, then follow the steps below.

<YouTube video="report-builder" title="Narrated video of adding a chart with a reference line, metrics and a table side by side, and where dashboards are built" start={242} end={290} />

<YouTube video="report-builder-visuals" title="Video overview of Report Builder visuals: tables, charts, metrics, pivot tables and how to arrange the page" />

| | |
| --- | --- |
| **Menu** | **Reports** → **Report Builder** → *a report* → **Design** |
| **Permission** | Build reports and manage own custom reports and views |
| **Feature** | Report Builder |

<AskYourAdmin />

## Add a visual

The **Visuals** card on the right, under **Properties**, lists what the report shows, in order.

1. Click **Table**, **Chart**, **Metrics** or **Pivot table** at the bottom of the card. The builder fills the new visual with your columns: the first dimension as categories or rows, and up to three measures as values.
2. The visual opens in the card. Change its settings.
3. Use the arrow to move a visual up, and the cross to remove it. Click a visual in the list to change it again.

Every visual has a **Title**, shown above it, and a **Width**: **Quarter**, **Third**, **Half**, **Two thirds** or **Full**. Visuals that fit on one line are placed side by side, for example two charts at **Half**. Tables and metrics start at **Full**, charts and pivot tables at **Half**.

You can also drag a field from the **Data** pane straight onto a visual's **Categories**, **Values**, **Split into series by**, **Rows** or **Columns across** box. The builder adds the column for you: a number dropped on values is summed, and other fields dropped on values are counted.

## Table

<YouTube video="report-builder-visuals" title="Video of adding a table with totals and subtotals" start={77} end={128} />

A table shows the result rows.

| Setting | What it does |
| --- | --- |
| **Columns shown** | The columns the table shows. Leave all unchecked to show every column that is not hidden. |
| **Show totals** | Adds a grand total row at the bottom. |
| **Show subtotals** | Keeps rows together by their first dimensions and adds a subtotal after each group. |
| **Let viewers sort by clicking a column header** | Each column header gets a sort button, like the sort controls of a Tableau sheet. A click sorts the table by that column from smallest to largest, the next from largest to smallest, and the next goes back to the report's own sort. Only the table reloads, and its sort is kept when viewers change filters or export the report. The sort applies to the rows the table shows, after **Top rows** keeps its rows. Cross-tabs keep their own order. The builder's **Preview** shows plain headers; sort buttons appear when the report runs. |

<YouTube video="report-builder-links-sorting-and-run-on-request" title="Video of letting viewers sort a table by clicking a column header" start={145} end={185} />

With subtotals on and columns *Role*, *User* and *Status* followed by a measure, the table shows a subtotal for each user within a role, then for each role, then the grand total. Put the dimensions in the order you want them grouped: the first column is the outermost group.

## Chart

<YouTube video="report-builder-visuals" title="Video of adding a chart" start={128} end={173} />

| Setting | What it does |
| --- | --- |
| **Chart type** | **Bar**, **Horizontal bar**, **Line**, **Area**, **Pie** or **Doughnut**. |
| **Categories** | The dimension along the axis, or the slices of a pie. |
| **Values** | The measures to draw. |
| **Split into series by** | Draws one series per value of another dimension, using the first value column. For example, one line per region. |
| **Stack series** | Stacks the series on top of each other. |
| **Show legend** | Shows which color is which. |
| **Reference lines** | Draws dashed lines across the chart, such as the average or a target. See [Reference lines](#reference-lines). |

Pick a chart that suits the question:

| Question | Chart |
| --- | --- |
| Which is biggest? | **Bar** or **Horizontal bar** (long names read better horizontally). |
| How does it change over time? | **Line** or **Area**, with a date grouped by **Month** or **Week** as categories. |
| What share does each part have? | **Pie** or **Doughnut**, with a few categories. |
| How is each total made up? | **Bar** with **Split into series by** and **Stack series**. |

A value column shown as a calculation, such as **Percent of total** or **Running total**, is drawn as it is shown. See [Show values as a calculation](columns-and-formulas.md#show-values-as-a-calculation).

### Reference lines

The video below draws an average line and a target line on a bar chart.

<YouTube video="report-builder-table-calculations-and-reference-lines" title="Video of reference lines on a chart" start={207} end={261} />

A reference line is a dashed line across a bar, line or area chart, so people see at a glance which bars are above the average or how far the totals are from a target. Click **Add reference line** under the chart's properties, then set:

| Setting | What it does |
| --- | --- |
| **Line at** | **Average** or **Median** of the values the chart draws for a value column, or a **Constant** value such as a target. |
| **Of** | The value column the average or median is computed from. |
| **Value** | The value of a constant line, as the chart's axis reads it. On a chart of percentages, type 25 for 25%. |
| **Format like** | For a constant line, the column whose format its value is shown in, or **None**. |
| **Label** | The text shown with the line's value, such as *Target*. Left empty, an average or median is labeled **Average** or **Median**, and a constant shows only its value. |

For example, a bar chart of revenue per agent with an **Average** line and a **Constant** line at 10,000 labeled *Target* shows *Average: 7,250* and *Target: 10,000* at the end of the two lines. A line computed from a value column takes that column's color; a constant line, or a line of a chart split into series, is drawn in the text color. The chart's axis stretches to show every line.

Reference lines are drawn on screen and in PDF exports. Pie and doughnut charts draw none. A chart can have up to 10 reference lines. **Add reference line** is disabled until the chart has a value column ticked under **Values**.

## Metrics

<YouTube video="report-builder-visuals" title="Video of metrics and pivot tables" start={173} end={200} />

Metrics show headline numbers: the total of each value column over the whole report, such as the number of orders and the revenue. Pick the **Values** to show.

## Pivot table

A pivot table is a cross-tab:

| Setting | What it does |
| --- | --- |
| **Rows** | The dimensions down the side. |
| **Columns across** | The dimension whose values become the columns along the top. |
| **Values** | The measures shown in each cell. With several, each value across the top gets one column per measure. |
| **Show totals** | Adds totals for each row and column. |

For example, *Assigned to* as rows, *Status* across, and the number of rows as the value shows how many activities each person has in each status.

The report's own table can be a cross-tab too, without a visual: put the row dimensions on the **Rows** shelf. See [Lay out rows and columns](build-a-report.md#lay-out-rows-and-columns). A table visual that leaves **Columns shown** empty shows that layout as well.

## Totals stay correct

Charts, metrics, pivot tables, totals and subtotals add up the underlying rows again rather than adding the numbers shown. An average stays a true average and a distinct count stays distinct, even in a total.

To put data grouped several ways on one page, frame visuals in scrolling containers, or let people click a row or a chart to filter the other visuals, see [Interactive dashboards](dashboards.md).

Next: [Interactive dashboards](dashboards.md).
