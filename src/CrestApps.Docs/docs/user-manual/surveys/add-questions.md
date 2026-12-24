---
sidebar_label: Add questions
title: Add Questions
description: "Use the designer: add pages and questions, choose the question type, write choices, and set a question's settings."
technical_manual:
  - modules/surveys/designing
  - modules/surveys/controls
---

The designer shows the pages and questions on the left and the editor on the right.

| | |
| --- | --- |
| **Menu** | **Surveys** → **Surveys**, then **Design** |
| **Permission** | Manage own surveys, or Manage all surveys |
| **Feature** | Surveys |

<AskYourAdmin />

<YouTube video="surveys-designer-pages-and-questions" title="Video overview of the designer: pages, adding questions, choices and rows, arranging and saving" />

## Add pages and questions

<YouTube video="surveys-designer-pages-and-questions" title="Video of adding pages to a survey" start={93} end={128} />

<YouTube video="surveys-designer-pages-and-questions" title="Video of adding a question and choosing its type" start={128} end={177} />

1. Select **Add page** to add a page.
2. Select the plus button of a page (**Add a question to this page**) and choose a question type.
3. Select a page or a question in **Pages and questions** to edit it on the right. **Save question** or **Save page** saves that item right away; **Save draft** at the bottom of the page saves it too.
4. Drag a question to move it (**Drag to move**), or use **Move up** and **Move down**. **Duplicate** copies it and **Delete** removes it.
5. Select **Save draft**. It saves the survey settings and the question or page open on the right. Respondents see nothing until you [publish](./publish-and-versions.md).

If you leave the designer, or open another question, while some changes are not saved, you are asked first.

## Question types

| Group | Types |
| --- | --- |
| Choice | Single choice, Multiple choice, Yes or no, Ranking |
| Text | Short text, Long text, Multiple text, Contact information |
| Number | Number, Slider, Constant sum |
| Rating | Rating, Net Promoter Score, Customer satisfaction |
| Grid | Matrix, Drop-down matrix |
| Date | Date and time |
| Content | Text block |
| Files | File upload (when attachments are turned on) |
| Quiz | Matching, Fill in the blanks, Choose the missing words |
| Advanced | Hidden value, Calculated value, Signature |

<YouTube video="surveys-question-types-choice-and-text" title="Video of single and multiple choice questions" start={82} end={123} />

<YouTube video="surveys-question-types-choice-and-text" title="Video of yes or no and ranking questions" start={123} end={169} />

<YouTube video="surveys-question-types-choice-and-text" title="Video of short and long text questions" start={169} end={209} />

<YouTube video="surveys-question-types-choice-and-text" title="Video of multiple text and contact information questions" start={209} end={254} />

<YouTube video="surveys-question-types-numbers-grids-and-more" title="Video of number and slider questions" start={81} end={140} />

<YouTube video="surveys-question-types-numbers-grids-and-more" title="Video of constant sum questions" start={140} end={166} />

<YouTube video="surveys-question-types-numbers-grids-and-more" title="Video of rating questions, the Net Promoter Score and customer satisfaction" start={166} end={216} />

<YouTube video="surveys-question-types-numbers-grids-and-more" title="Video of matrix and drop-down matrix questions" start={216} end={265} />

<YouTube video="surveys-question-types-numbers-grids-and-more" title="Video of date and time questions" start={265} end={295} />

<YouTube video="surveys-question-types-files-content-and-advanced" title="Video of file upload and signature questions" start={78} end={123} />

<YouTube video="surveys-question-types-files-content-and-advanced" title="Video of the text block" start={123} end={148} />

<YouTube video="surveys-question-types-files-content-and-advanced" title="Video of the hidden value question" start={148} end={173} />

<YouTube video="surveys-question-types-files-content-and-advanced" title="Video of the calculated value question" start={173} end={205} />

## The question editor

| Field | What it does |
| --- | --- |
| **Text** | The question. Write a code in braces to show the answer to an earlier question. |
| **Code** | Names the answer in exports, formulas and piping. |
| **Description**, **Placeholder** | Help shown with the question. |
| **An answer is required** | The respondent must answer. |
| **Keep its place when the page shuffles** | The question stays put when the page shows questions in a random order. |
| **Question pool** | Puts the question in a pool of the page. |
| **Shows**, **Required when**, **Can be answered when** | See [Logic](./logic.md). |

**Choices** lists the choices: their text, **Export value**, **Image path**, **Other with text**, **Clears the others**, **Pinned**, **Retired** and **Show this choice only when**. **Show the choices in a random order** shuffles them; **Carry forward from** reuses the choices of an earlier question (all, the ones picked, or the ones not picked); answers, results and exports show that question's choice texts. A ranking question asks respondents to rank only the items they are shown.

<YouTube video="surveys-designer-pages-and-questions" title="Video of writing the choices of a question" start={177} end={258} />

**Validation** adds checks: a length, a number range, a pattern, an e-mail or web address, or a formula, each with an optional **Message**.

<YouTube video="surveys-question-types-choice-and-text" title="Video of validating the answers to a text question" start={254} end={301} />

Each question type also has its own settings card, such as the lowest and highest value of a slider. A few of them:

| Type | Settings |
| --- | --- |
| Single choice | **Show the options as**: radio buttons, buttons, a drop-down list or image tiles |
| Ranking | **Items to rank** (leave it empty to rank them all) and **Answer with**: a list with move buttons or a rank number for each item |
| Short text | **Expect**: any text, an e-mail address, a web address or a phone number |
| Constant sum | **Total**: what the numbers of the rows must add up to |
| Rating | **Results show**: the average, the Net Promoter Score or the customer satisfaction score |
| Matrix | **Each row takes** one column or several columns |
| Hidden value | **Variable**: the variable that records the value (empty uses the question's code) |
| Calculated value | **Formula** with question codes in square brackets, **Respondents** (do not see or see the value) and **Format** (such as `N2`) |
| Choose the missing words | **Wrong words** that fit no blank, and **Pick words with**: a drop-down in each blank or words dragged into the blanks |

For a date and time question, **Earliest** and **Latest** count only what the question asks for: a time, a day, or both. After you change what it asks for, save the question and enter them again in the new form: saving clears them, unless the question asked for a date and a time, whose limits keep the part it now asks for.

## Survey settings

Select **Survey settings** to change the whole survey. It has five tabs: **General**, **Scoring**, **Endings**, **Variables** and **Quotas**.

<YouTube video="surveys-settings-and-endings" title="Video of the title and introduction of a survey" start={80} end={104} />

<YouTube video="surveys-settings-and-endings" title="Video of the presentation of a survey: numbers, page titles, progress bar and page order" start={104} end={160} />

<YouTube video="surveys-settings-and-endings" title="Video of navigation: going back, resuming and changing a finished response" start={160} end={200} />

The **General** tab has three cards. **General** holds the title respondents see and the introduction. **Presentation** has **Show the title**, **Number the questions**, **Show page titles**, **Show a progress bar**, **Progress counts**, **Go straight to the first page**, **Questions per screen**, **Page order**, **CSS class** and **After the ending, go to**. **Navigation** covers going back, resuming, confirming before finishing and changing a finished response. **Scoring** has the cards **What respondents see**, **Time limit**, **Score categories** and **Score bands**; see [Quizzes](./quizzes.md). **Endings**, **Variables** and **Quotas** are described in [Logic](./logic.md).

Some options belong to one page and are in the page editor: **Respondents may go back from this page** and **Time on the page** (a limit in seconds; leave it empty for no limit).

<YouTube video="surveys-settings-and-endings" title="Video of the options of one page" start={200} end={229} />

A guest who answers without signing in comes back to a finished response in the same browser. While they may still change it, or see their answers later, the browser remembers the response for 30 days. Otherwise it remembers it for one day after the ending shows.
