---
sidebar_label: Theme Designer
title: "Theme Designer: Several Looks for One Site"
description: Keep several looks for your site, such as a standard and a holiday one, change them by hand or by asking the AI chat widget, and publish the one visitors should see.
technical_manual:
  - modules/theme-designer
---

The Theme Designer lets you change how your site looks, its colors, fonts, header, footer and page layouts, without anyone else seeing the changes until you are happy with them. You keep your changes in a **profile**. You can have several, for example **Standard** and **Holiday**, and publish the one visitors should see. When the holidays are over, publish **Standard** again.

You can ask the AI chat widget to do the work for you, for example "make the site look like a modern bakery, with warm colors and rounded cards", or "put the menu in a dark header with the logo on the left".

| | |
| --- | --- |
| **Menu** | Design > Customizations |
| **Permission** | Manage templates (front-end templates) and Manage admin templates (admin templates), both with Manage Liquid templates; Manage site stylesheets and scripts; Manage the widgets of appearance profiles (widgets) |
| **Feature** | Theme Designer. It turns on what else it needs. |

<AskYourAdmin />

## Add a profile

1. Open **Design > Customizations** and click **Add profile**.
2. Give it a name you will recognize, such as `Holiday`, and click **Save**.

To start from a look you already have, open the actions of its row and choose **Duplicate**.

## Add something to a profile

1. Click the profile's name, then **Add**. A dialog shows what you can add:
   - **Front-end template**: replaces a part of your site's pages, such as the menu.
   - **Admin template**: replaces a part of the admin's pages.
   - **Stylesheet** and **Script**: CSS and JavaScript for your pages.
   - **Widget**: a piece of content, such as a banner, in a place of the layout.
2. Click **Add** on the one you want, fill in the form and click **Save**.

To change something later, click **Edit** on its row. Nothing changes for your visitors until you publish the profile.

A template that would break the site is not saved. The message says what is wrong, for example that it asks for a stylesheet that doesn't exist. Add the stylesheet first, then save the template.

If someone else changed the same item while you had it open, the page tells you before it replaces their change. Their version stays in the item's history.

## Start from the theme's own template

1. Click **Add**, and **From a theme** under **Front-end template** or **Admin template**.
2. Pick the theme or feature, and search for the part you want to change, such as `Layout` or `Content`.
3. Click a name to read the file, then open it in the editor and change it. The theme's file itself stays as it is.

Files marked **Razor** can only be read.

## Add a widget

1. Click **Add**, choose the **Type of widget**, and click **Add** under it.
2. Give it a name and pick its **Zone**, the place in the layout it goes in, such as `Header` or `Footer`. The form lists the zones your site has.
3. Fill in the widget and click **Save**.

The widget shows on every page. To show it on some pages only, or to some people, choose **When it shows** in its row's actions and add a condition, such as **Homepage condition**. All the conditions must be met.

If your site uses Orchard Core's layers, the widgets under **Design > Widgets** show with every profile. Widgets you add here show only with their profile.

## Look before you publish

Click **Preview** on a profile, then **Open the site**. Only you see it. A bar at the bottom left names the profile you are looking at. Click **Stop preview** to see what visitors see.

## Publish

1. Open the profile and click **Publish profile**, or choose **Publish** on its row.
2. Read what changes for visitors.
3. Click **Publish**. Everyone sees the profile, in place of the one that was published.

A profile is always published as a whole. You can keep changing it afterwards; visitors see the changes when you publish it again. **Unpublish** shows visitors the theme as it came.

## Go back

- **The whole profile:** open the profile, click **Published versions**, and open a version to see how it differs. **Restore the profile** takes your profile back to it. **Restore and publish** also shows it to visitors at once.
- **One item:** choose **History** in the item's row, then **Roll back** on the version you want. Visitors see it when you publish the profile.
- **What you changed since the last publish:** **Undo changes** takes back everything, and **Undo unpublished changes** on a row takes back that item.

The 50 newest versions are kept.

## Things made outside the profiles

A recipe, or another page of the admin, can add templates, stylesheets and scripts to the site itself. A profile's list shows them as **The site's own**. They show with every profile, unless the profile has its own by the same name. In a row's actions you can:

- **Copy into the profile**, to change it there,
- **Leave out of the profile**, so it doesn't show with this profile,
- **Remove from the site**, which deletes it for everyone at once.

## Ask the AI to restyle the site

1. Ask your administrator to give the assistant the admin widget uses the **Theme Designer Agent** on its **Capabilities** tab.
2. Open the chat widget on any admin page and describe what you want: colors, fonts, a site you like, or the pages to change. Ask for a new profile to keep your current look next to it.
3. The assistant asks you to **Allow** each template, stylesheet or script before it saves it to your profile, then tells you what it did. Your own pages run what is in the profile you preview, so read what it is about to save.
4. Open the site in another tab to look at it, and ask for more changes until you like it.
5. Publish the profile on **Design > Customizations**. If your administrator lets the assistant publish too, it asks you to **Allow** first.

The assistant doesn't add or change widgets.

The fields of a stylesheet or script, such as **Themes** and **Depends on**, are explained in [Site Resources](site-resources.md).
