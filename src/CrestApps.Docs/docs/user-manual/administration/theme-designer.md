---
sidebar_label: Theme Designer
title: "Theme Designer: Restyle Your Site in a Draft"
description: Change how the site and the admin look, by hand or by asking the AI chat widget, in a draft only you see until you publish it.
technical_manual:
  - modules/theme-designer
---

The Theme Designer lets you change how your site looks, its colors, fonts, header, footer and page layouts, without anyone else seeing the changes until you are happy with them. Your changes go to your own **theme draft**. You see the draft while you browse the site and the admin, everyone else sees the published site, and you publish changes one at a time or all together. Every version you replace is kept, so you can go back.

You can ask the AI chat widget to do the work for you, for example "make the site look like a modern bakery, with warm colors and rounded cards", or "put the menu in a dark header with the logo on the left".

| | |
| --- | --- |
| **Menu** | Design > Customizations |
| **Permission** | Manage templates (front-end templates) and Manage admin templates (admin templates), both with Manage Liquid templates; Manage site stylesheets and scripts (site resources) |
| **Feature** | Theme Designer. It turns on what else it needs. |

<AskYourAdmin />

## Ask the AI to restyle the site

1. Ask your administrator to give the assistant the admin widget uses the **Theme Designer Agent** on its **Capabilities** tab.
2. Open the chat widget on any admin page and describe what you want: colors, fonts, a site you like, or the pages to change.
3. The assistant asks you to **Allow** each template, stylesheet or script before it saves it to your draft, then tells you what it did. Your own pages run what is in your draft, so read what it is about to save.
4. Open the site in another tab. A small dark bar at the bottom left says you are previewing your draft.
5. Ask for more changes until you like it, then publish the draft on **Design > Customizations**. If your administrator lets the assistant publish too, it asks you to **Allow** first.

## See everything that changes the look

Open **Design > Customizations**. The list has one row for each template, stylesheet and script that is live or in your draft, wherever it was added. Use the search box and the two filters to narrow it down, for example to **Stylesheets** or to **In my draft**.

The labels on a row say what is going on:

- **Live**: everyone gets it. **Not live**: only your draft has it.
- **Added**, **Changed** or **Removed in your draft**: what publishing will do.
- **Newer version live**: someone changed the live version after you started your draft change.
- **Not used** or **Turned off**: it is there, but no page gets it. Point at the label to see why.

## Add or change something by hand

1. On **Design > Customizations**, click **Add** and choose **Front-end template**, **Admin template**, **Stylesheet** or **Script**. To change something that is there, click **Edit** on its row.
2. Fill in the form and click **Save to draft**. Nothing changes for your visitors yet.
3. Click **Open the site** to look at it. A bar at the bottom left says you are previewing your draft.

To rename a template, change its **Name**. Your draft then adds it under the new name and removes the old one.

A template that would break the site is not saved. The message says what is wrong, for example that it asks for a stylesheet that doesn't exist. Add the stylesheet first, then save the template.

## Start from the theme's own template

You don't have to write a template from scratch.

1. Click **Add** and choose **From a theme or feature**.
2. Pick the front end or the admin, and the theme or feature. Search for the part you want to change, such as `Layout` or `Content`.
3. Click a name to read the file, or click **Customize** to open it in the editor.
4. Change it and click **Save to draft**. The theme's file itself stays as it is.

Files marked **Razor** can only be read. When a theme update changes a file you customized, its row says **File changed since**. Open it to see the file beside your live template, and choose **Start again from this file** to take the new one.

## Change several at once

Select the rows, open **Actions** and choose **Publish**, **Remove** or **Drop from draft**. **Publish** shows what goes live before anything changes, and **Remove** only changes your draft.

## Publish

1. Click **Publish** on a row to publish that change alone, or **Publish draft** to publish everything.
2. Read what goes live. When a change needs another one to work, such as a template and its stylesheet, both are listed and go live together.
3. If someone changed the live version in the meantime, the page says so. Click **Compare** to see both versions before you choose **Overwrite and publish**.
4. Click **Publish**.

To leave something out for good, choose **Drop from draft** on its row. **Discard draft** throws the whole draft away. **Stop preview** shows you the published site again and keeps your draft.

These pages always show the published admin. If a change breaks how the admin looks, open **Design > Customizations** and discard it.

## Go back to an earlier version

1. Choose **History** in the row's actions.
2. Click **View** on a version to see it beside what is live now.
3. Click **Restore**. It goes live for everyone at once, and the version it replaces stays in the history.

To go back to how the theme came, click **Use the theme's own file** on the history page. For a stylesheet or script the button is **Remove**.

The 50 newest versions of each item are kept.

## Changes made somewhere else

Make your changes here: you try them first, and you can go back. A change someone makes another way, for example with a recipe, is live the moment it is saved. It shows up in this list, and the last one saved or published is what everyone sees. It is not in the history until something here replaces it.

The fields of a stylesheet or script, such as **Themes** and **Depends on**, are explained in [Site Resources](site-resources.md).
