---
sidebar_label: Attachments
title: Attachments
description: Attach files, such as photos and documents, to a note or comment on a record, open them, and know which files the site accepts.
technical_manual:
  - modules/attachments
---

When the **Attachments** feature is on, you can attach files to the notes and comments of a record, such as a work order or an order. The files are kept with the note: whoever may read the note may open its files.

| | |
| --- | --- |
| **Menu** | On the page of the record, in its notes card: **Notes**, **Notes and history** on a work order, **Conversation** on a ticket, or **History** on a mailing list member |
| **Permission** | Whatever lets you add notes to that record |
| **Feature** | Attachments |

<AskYourAdmin />

The video attaches, opens and refuses files on a work order.

<YouTube video="attachments" title="Video overview of attachments: files on a note, opening them, the files the site accepts, and who may open them" />

## Attach files to a note

1. Open the record and find its notes card (**Notes**, **Notes and history** or **Conversation**, as above).
2. Type your note, or leave the box empty to send only files.
3. Drag and drop files onto the box under your note, paste them, or choose **browse** and pick one or more files.
4. Select **Add note** or **Add comment**.

The note shows each file with its name and size. Select a file to open it: pictures open in a new tab, other files download.

<YouTube video="attachments" title="Video of attaching files to a note, pasting a picture, and opening a file" start={88} end={153} />

## Files the site accepts

By default the site accepts pictures (JPEG, PNG, GIF, WebP), PDF, Word, Excel and PowerPoint documents, text, CSV and vCard files, up to 20 MB each and 10 at a time. Word, Excel and PowerPoint mean the current formats (`.docx`, `.xlsx` and `.pptx`): older `.doc`, `.xls` and `.ppt` files are refused. Your administrator can change these limits.

The site checks what a file really is from its content, not from its name. A file that isn't one of the accepted kinds is refused, even if its name ends in `.png` or `.pdf`. When the site has a virus scanner, every file is scanned first, and an infected file is refused. When one file of several is refused, none of them is attached, and the note is not added, so you can fix it and try again: the text you typed stays in the box, and the message names the file and lists the kinds the site accepts.

<YouTube video="attachments" title="Video of a refused ZIP file, a text file renamed to .png, and a file over the size limit" start={153} end={209} />

Whoever opens a file through its address must be allowed to read its note: someone who is signed out is asked to sign in first, and someone who may not read the note is told the file is not found.

## Remove a file

Redacting a note (see [Notes and Timeline](timeline.md)) removes its text and its files for good.

<YouTube video="attachments" title="Video of redacting a note to remove its files" start={221} end={237} />
