---
sidebar_label: Translations
title: Translate a Survey
description: "Translate a survey's texts into the site's languages, side by side or with a translation file."
technical_manual:
  - modules/surveys/translations
---

Translate a survey so each respondent reads it in their language.

| | |
| --- | --- |
| **Menu** | **Surveys** → **Surveys**, then **Translations** in the survey's side menu |
| **Permission** | Manage own surveys, or Manage all surveys |
| **Feature** | Surveys |

<AskYourAdmin />

<YouTube video="surveys-translations" title="Video of survey translations" />

## Translate

<YouTube video="surveys-translations" title="Video of translating a survey" start={122} end={168} />

1. Open the survey and select **Translations** in its side menu. The site needs more than one language; the page says so when it has only one. Your administrator adds languages under **Settings** → **Localization** → **Cultures**.
2. In the **Culture** card, pick the language in **Translate into** and select **Open**. A hint counts the translated texts, such as "7 of 7 texts are translated".
3. Enter the translations next to the originals: the **Survey**, **Pages**, **Questions**, **Choices**, **Rows** and **Endings**. Select **Save**. A text you leave empty shows in the original language.
4. [Publish](./publish-and-versions.md) the survey. Respondents see a translation once it is published, when their language matches. The **Language** field of the collector (or a `culture` value on the link) decides first, then the visitor's own language. Buttons such as **Start** and **Submit** are not survey texts and keep the site's language.

## Use a translation file

<YouTube video="surveys-translations" title="Video of using a translation file" start={210} end={249} />

Under **Translation file**, select **Export** to download every original text as a JSON file, translate the file, and select **Import** to load it (a file of at most 2 MB). If someone reworded a text after you exported the file, its translation is left out, and a message says how many: export the file again and translate those texts. A translation you leave as it is in the file keeps its **Out of date** or **Check** label: change it, or mark it current on the page.

<YouTube video="surveys-translations" title="Video of keeping translations current" start={249} end={301} />

When someone changes a text after it was translated, its translation shows **Out of date** and no longer counts as translated. Change the translation, or tick **Mark current** under it when it still fits the new text, and select **Save**. Respondents see the old translation until you do. Saving the page changes only the translations you changed or marked: the others keep their **Out of date** or **Check** label.

Translations made before the site tracked changes to the original text show **Check**: the site can't tell whether the original changed since. Read each one against the original, fix it if it is wrong or tick **Mark current** if it is right, and select **Save**.

With Surveys AI, **Translate with AI** in the survey's menu translates the texts for you to review.
