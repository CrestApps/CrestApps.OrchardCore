---
sidebar_label: Export
title: Export Responses
description: "Export responses to CSV or Excel, and use the survey data sets in data pipelines and the Report Builder."
technical_manual:
  - modules/surveys/data-pipelines
  - modules/surveys/results-and-reports
---

Export responses from the **Survey responses** report, or read them in data pipelines and the Report Builder.

| | |
| --- | --- |
| **Menu** | **Reports** → **Surveys** → **Survey responses** |
| **Permission** | View responses of own surveys, or View responses of all surveys |
| **Feature** | Surveys and Reports; Data Pipelines for pipelines |

<AskYourAdmin />

<YouTube video="surveys-responses-report-and-export" title="Video of the Survey Responses report and its export" />

## Export to CSV or Excel

<YouTube video="surveys-responses-report-and-export" title="Video of exporting responses to CSV or Excel" start={164} end={210} />

1. Go to **Reports** → **Surveys** → **Survey responses**, or select **Results** in the survey's menu and switch to that report.
2. Pick the survey and the filters.
3. Select **Export**, then **Export CSV** or **Export Excel (.xlsx)**; the Excel choice appears when the Reports (OpenXml) feature is on. Each response is a row and each question a column, across every version. The export holds every response that matches the filters, not only the page on screen. On an identified survey it names who responded; on an anonymous survey it names nobody, shows days only, and has no rows until enough responses match (the survey's minimum group size). A date filter on an anonymous survey counts whole days. A deployment plan's survey responses step writes an anonymous survey's responses by the day only, with no time per answer and no number, and leaves out its responses still in progress (cut to the day, they would look expired after import). Its dates are days in the site's time zone. A user who may not export responses gets empty responses, invitations and accommodations steps that say so, and the refusal is recorded in the audit trail, as every export is.

## Data pipelines and the Report Builder

<YouTube video="surveys-responses-report-and-export" title="Video of the Surveys data source in the Report Builder and data pipelines" start={297} end={347} />

The **Surveys** data source offers surveys, versions, questions, responses, answers, category scores, page visits, invitations, and one data set per published survey with a column per question. Use it to send a survey's responses to Excel every week, or to build your own report.
