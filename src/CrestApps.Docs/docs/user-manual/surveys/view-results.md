---
sidebar_label: View results
title: View Results
description: "Read the responses and the survey reports: results per question, quiz results, item analysis, funnel, participation and trends."
technical_manual:
  - modules/surveys/results-and-reports
  - modules/surveys/workflows
---

Read each response, and the totals in the survey reports.

| | |
| --- | --- |
| **Menu** | **Surveys** → **Surveys**, then **Responses** or **Results** in the survey's menu; **Reports** → **Surveys** |
| **Permission** | View responses of own surveys, or View responses of all surveys |
| **Feature** | Surveys; Reports for the reports |

<AskYourAdmin />

<YouTube video="surveys-responses" title="Video of reading, filtering, voiding and deleting responses" />

## Responses

Select **Responses** in the survey's menu. Search by number and filter the list with **Status**, **Version**, **Collector** and **Include test responses**; the **Preview** button next to the filters tries the survey as a respondent, and its test response shows under **Include test responses**.

<YouTube video="surveys-responses" title="Video of the responses list and its filters" start={98} end={209} />

<YouTube video="surveys-responses" title="Video of reading one response" start={209} end={267} />
 Open a response to see its **Summary**, the **Answers** page by page, the **Score by category**, **Variables**, **Page visits** and **Score history**, in your time zone. On an anonymous survey the list stays empty until the responses you filtered reach the survey's minimum group size, a status that fewer responses than that share is left out of the list (a lone abandoned response, for example), a response opens only once the survey has that many completed responses, and times show the day only. Responses of an anonymous survey show a short code instead of a number, in no particular order, and you search by the whole code: numbers count up across the whole site, so a number next to a named response's number would give the person away. A response doesn't open on its own when too few completed responses share its link (collector) or version, and its version isn't shown when too few share it. You can't void or delete a response you gave yourself. **Void** and **Delete** (in a row's **Actions** menu, on the response's own page, or for the ticked rows in the list's **Actions** menu) need the Void and delete survey responses permission, or Void and delete responses of own surveys for your own surveys. A voided response stays in the list and is left out of the results; a deleted one is gone for good.

### Responses the hourly upkeep stopped trying

Every hour the site abandons unfinished responses left idle too long, submits responses whose time ran out, and deletes or anonymizes old responses as the survey's retention says. If this fails on a response five runs in a row, the site stops trying it. A run that works clears the count.

When that happens, a warning on the **Responses** list says how many responses it stopped trying, and those rows show **Upkeep stopped**. Select **Show them** to list only them (or pick **Upkeep stopped** in the filter). Once the cause is fixed, select **Try again**: the next hourly run tries those responses again. **Try again** needs the Void and delete survey responses permission, or Void and delete responses of own surveys for your own surveys.

## Reports

Select **Results** in the survey's menu (it is missing when the Reports feature is off), or go to **Reports** → **Surveys**:

<YouTube video="surveys-results" title="Video of opening the Survey Results report" start={82} end={113} />

<YouTube video="surveys-results" title="Video of the results of each question" start={113} end={162} />

| Report | Shows |
| --- | --- |
| **Survey Results** | How many responded and finished, how long it took, and the answers to each question, optionally compared across the choices of one question |
| **Survey responses** | Every response with its answers, one row each |
| **Quiz Results** | How scores spread, how many passed, averages by category, each person's best and latest score |
| **Item Analysis** | How hard each quiz question is and how well it tells strong from weak respondents |
| **Completion Funnel** | How many reached and left each page, and how long they spent |
| **Survey Participation** | Who in a user audience completed an identified survey and who has not. You pick one of the audiences the survey is for; with the right to manage user audiences you may pick any audience |
| **Satisfaction Trend** | The average answer to a rating, score or number question by day, week or month |
| **Survey Activity** | Completed responses per survey and the responses waiting for a grader |

<YouTube video="surveys-quiz-results-and-regrading" title="Video of the Quiz Results and Item Analysis reports" start={87} end={210} />

<YouTube video="surveys-responses-report-and-export" title="Video of the Survey Responses, Survey Participation and Survey Activity reports" />


**Survey Results** starts with how many people completed and started the survey. When some were screened out, it counts them as **Screened out** and leaves them out of the **Completion rate**: they did all the survey asked of them. On an anonymous survey they are counted apart only once there are enough of them.

The filters are **Survey**, **Versions**, **Collector**, **Include test responses** and **Date range**, plus **Compare by** on Survey Results and **Status** and **Page** on Survey Responses; select **Show** to apply them. A test response is stored with the draft's version, so pick **All versions** to see it. The reports start on **Published version**: right after you publish a new version, the responses given to earlier ones are left out until you pick **All versions**. The dates you pick match when a response was finished, or when it started if it isn't finished yet.

<YouTube video="surveys-results" title="Video of filtering and comparing the results" start={162} end={223} />

<YouTube video="surveys-responses-report-and-export" title="Video of the Survey Responses report" start={90} end={164} />

**Survey responses** lists completed responses unless you pick another **Status**, and shows 100 rows at a time: use **Page** to see the next ones, or export the report to get them all. Scores below the pass mark show in red, failed responses get a red **Passed** cell, and Net Promoter Score answers are red from 0 to 6, amber at 7 and 8 and green at 9 and 10. A note lists the questions left out because their question type is turned off.

### Follow up on responses

Workflows can follow up on responses: send an invitation, grant an extra attempt after a failed quiz, void a response and more. The technical page [Survey workflows](../../modules/surveys/workflows.md) lists every survey event and task, and the video below shows them and builds one workflow.

<YouTube video="surveys-workflows" title="Video overview of survey workflows: every survey event and task, the fields that limit an event, and one workflow built and run" />

### Who you see

<YouTube video="surveys-results" title="Video of the results of an anonymous survey" start={322} end={346} />

<YouTube video="surveys-responses" title="Video of the responses of an anonymous survey" start={329} end={365} />

- On an identified survey, anyone who may see a survey's responses, or grade them, sees who gave each one: their name, **Guest** when they didn't sign in, or **Deleted user** when the account is gone.
- On an anonymous survey nobody is named; responses show **Anonymous**.
- An anonymous survey shows nothing until enough responses match your filters: its minimum group size. A status that fewer responses share (a lone abandoned response, for example) is left out, even when you filter to it. Times show the day only, in the site's time zone (even when your own profile uses another one), how long a response (or a page of it) took shows in whole minutes, and responses show a code instead of a number.
- On an anonymous survey, a date filter counts whole days, whatever time of day you pick.
- On an anonymous survey, when fewer responses than the minimum share a response's link (collector), version and context together, all three show as **Other** (or blank), and there is no attempt number. If those small groups are still too few together, their responses aren't listed or counted, and they don't open for viewing or grading. When you filter by a link or a version, the responses shown as **Other** are left out, so the filter can't tell which link or version they came from.
- In Report Builder and pipelines, today's responses to an anonymous survey appear tomorrow, once the day is over.
