---
sidebar_label: Publish and versions
title: Publish and Versions
description: "Publish a survey, read the checks and changes, and see, compare and restore versions."
technical_manual:
  - modules/surveys/versions
  - modules/surveys/recipes-and-deployment
---

You change a survey in its draft. Publishing makes a numbered version that respondents see.

| | |
| --- | --- |
| **Menu** | **Surveys** → **Surveys**, then **Design**, **Versions** or another page of the survey |
| **Permission** | Publish, restore and close surveys, or Publish, restore and close own surveys for your own surveys |
| **Feature** | Surveys |

<AskYourAdmin />

<YouTube video="surveys-publish-and-versions" title="Video of publishing and versions" />

## Publish

<YouTube video="surveys-publish-and-versions" title="Video of the first publish" start={91} end={131} />

<YouTube video="surveys-publish-and-versions" title="Video of the checks before publishing" start={131} end={194} />

<YouTube video="surveys-publish-and-versions" title="Video of reading the changes" start={194} end={240} />

1. In the designer, select **Save and publish** at the bottom of the page: it saves your changes, then opens the publish page. On the survey's other pages, select **Publish** in the header.
2. Fix the problems under **Fix these problems before publishing**, and read **Check these before publishing**. The publish button is disabled while a problem is listed.
3. Read **First version** (the first time) or **Changes Since Version** N. When a change affects existing answers, tick **I understand that some changes affect existing answers and comparisons**.
4. Enter **Notes** and select **Publish Version** N, such as **Publish Version 2**.

The first publish opens the survey and makes its public link. People who already started keep the version they started on; results join the versions question by question.

**Discard draft** (in the designer's action bar) replaces the draft with the published version. If someone else changed the draft since you opened the page, nothing is replaced: reload and try again. If the published version can't be found, nothing is replaced either, the page says so, and the survey still shows that it has unpublished changes.

## Versions

<YouTube video="surveys-publish-and-versions" title="Video of the Versions page" start={240} end={274} />

<YouTube video="surveys-publish-and-versions" title="Video of restoring a version and discarding a draft" start={274} end={320} />

Open the survey's menu and select **Versions**. Each version shows a **Published** badge, when it was published and by whom, how many responses it has and its notes. **View** shows the version's pages and questions, and **Compare with draft** lists what the draft changed. **Restore to draft** copies the version into the draft and replaces the draft's unpublished changes; respondents see it only after you publish again. It needs the permission to publish and restore.

## Preview

<YouTube video="surveys-publish-and-versions" title="Video of the preview" start={320} end={335} />

Select **Preview** to try the draft as a respondent. Preview responses are marked as tests: they are left out of results and limits.
