---
sidebar_label: Theme Designer
title: "Theme Designer: Several Looks for One Site"
description: Keep several looks for your site, such as a standard and a holiday one, change them by hand or by asking the AI chat widget, and publish the one visitors should see.
technical_manual:
  - modules/theme-designer
---

The Theme Designer lets you change how your site looks, its colors, fonts, header, footer and page layouts, without anyone else seeing the changes until you are happy with them. You keep your changes in a **profile**. You can have several, for example **Standard** and **Holiday**, and publish the one visitors should see. When the holidays are over, publish **Standard** again.

You can ask the AI chat widget to do the work for you, for example "make the site look like a modern bakery, with warm colors and rounded cards", or "put the menu in a dark header with the logo on the left".

<YouTube video="theme-designer-site-from-chat" title="Video of building and designing a whole website from the admin chat widget" />

| | |
| --- | --- |
| **Menu** | Design > Appearance and styling, and Design > Layers |
| **Permission** | Manage templates (front-end templates) and Manage admin templates (admin templates), both with Manage Liquid templates; Manage site stylesheets and scripts; Manage layers (widgets and layers) |
| **Feature** | Theme Designer, and Theme Designer Layers for widgets and layers. They turn on what else they need. |

<AskYourAdmin />

## Add a profile

1. Open **Design > Appearance and styling** and click **Add profile**. A dialog shows what you can start with: an empty profile, which looks as your theme does, or a [starter design](#start-with-a-starter-design).
2. Click **Add** on the one you want.
3. Give it a name you will recognize, such as `Holiday`, and save it.

To start from a look you already have, open the actions of its row and choose **Duplicate**.

## Start with a starter design

A **starter design** is a finished look for your whole site: the header with a menu that opens on phones, the footer, the home page, your pages, lists with prices, dates and pictures, forms, search, and the page for a wrong address. You fill in the details that make it yours.

| Design | Looks | Suits |
| --- | --- | --- |
| **Hearth** | Warm, on cream paper, with lists like a printed menu | Cafes, restaurants, bakeries, inns, farm shops |
| **Meridian** | Clear and calm, with even cards and how to reach you on top | Clinics, consultants, agencies, schools |
| **Marquee** | Dark, with very large headlines, one bright color and what is on next | Venues, festivals, sports, magazines |

1. Click **Add profile**, then **Add** on the design.
2. Give the profile a name.
3. Choose the colors and fonts, and fill in what you want to say: the top of the home page, your address, opening hours, phone number and e-mail address. What you leave empty is left out, or comes from your home page. For **Logo** and **Main picture**, click **Add media** and pick a picture from your media library.
4. Under **Sections of the home page**, choose which of your content it shows, such as your drinks and then your events. A section without items stays hidden until there are some. Items with a date, such as events, are shown from the next one on, and leave the page when they are over: give them a **Date Time** field, because a date written in a text field is not always understood.
5. If the page says that your site has templates of its own, choose what happens to them. **Keep them** when those pages show more than their text, such as the sections of a home page or a contact form: they stay as they are, between the design's header and footer. **Replace them** to have those pages look as the design intends. Your site keeps its own templates either way.
6. Click **Add**, then **Preview** to look at your site with it in a new tab. Your visitors don't see it until you [publish](#publish) it.

A color that would be hard to read is made darker or lighter for you, and a message says which one. Tick **Show the header in the color of the bands** for a header in the color of the footer: its text and menu button change along. The fonts are the ones people already have on their computers and phones, so nothing is loaded from another company.

If a value can't be used, the page says so at the field, and nothing is saved until you correct it.

**To change something later**, open the profile and click **Change design**. What you changed by hand in a template or stylesheet is kept, or replaced if you say so. If the design's own stylesheet, `site-design`, was replaced by something else, it comes back, and the other one stays in its history.

**To put a design in a profile you already have**, open it, click **Add** and choose **Apply** on a design. When the profile has parts of its own that the design also has, the page lists them and asks whether to replace or keep them. What is replaced stays in the history of each item, so you can [go back](#go-back).

The design's header has your site's name or logo and the menu. A sign-in link, a cart or a light and dark switch that your theme showed there is not in it; add those to the menu, or ask the person who looks after your theme.

## Add something to a profile

1. Click the profile's name, then **Add**. A dialog shows what you can add:
   - **Front-end template**: replaces a part of your site's pages, such as the menu.
   - **Admin template**: replaces a part of the admin's pages.
   - **Stylesheet** and **Script**: CSS and JavaScript for your pages.
   - **Widget**: content such as a banner in a place of the layout. See [Add widgets](#add-widgets).
2. Click **Add** on the one you want, fill in the form and click **Save**.

To change something later, click **Edit** on its row. Nothing changes for your visitors until you publish the profile.

A template that would break the site is not saved. The message says what is wrong, for example that it asks for a stylesheet that doesn't exist. Add the stylesheet first, then save the template.

If someone else changed the same item while you had it open, the page tells you before it replaces their change. Their version stays in the item's history. If they took it out of the profile, saving again adds it back with what you entered.

## Start from the theme's own template

1. Click **Add**, and **From a theme** under **Front-end template** or **Admin template**.
2. Pick the theme or feature, and search for the part you want to change, such as `Layout` or `Content`.
3. Click a name to read the file, then open it in the editor and change it. The theme's file itself stays as it is.

Files marked **Razor** can only be read.

## Add widgets

A **widget** is a piece of content, such as a banner or your opening hours, in a **zone** of the layout, such as `Header` or `Footer`. A **layer** says when its widgets show: on every page, on the home page only, or only to people who are signed in. Every widget is in a layer. A widget belongs to one profile. Layers belong to the site, so every profile can use the same ones.

If you don't see the pages below, ask your administrator to turn on **Theme Designer Layers**.

First add a layer, if the site doesn't have the one you need:

1. Open **Design > Layers**, click **Add layer**, give it a name, such as `Every page` or `Home page`, and click **Add**. You can't change the name later.
2. The page now has a card **When its widgets show**. Click **Add** in it and pick a condition. For every page, choose **Boolean condition** and set it to **True**. For the home page only, choose **Homepage condition** and set it to **Is homepage**.
3. Click **Add**. The condition is saved at once. When a layer has several, all of them must be met.

A layer without conditions never shows its widgets.

:::caution[Layers aren't published]

What you change in a layer applies at once, also to the widgets your visitors see now. The page of the layer lists the profiles that use it.

:::

Then add a widget:

1. Open the profile and click **Add**.
2. On the **Widget** card, choose the type of widget and click **Add**.
3. Give it a name, pick its **Layer** and its **Zone**, fill in its content and click **Save**. Leave **Order** empty to put it last in the zone.

The profile lists its widgets by zone, in the order they show. To see only the widgets, choose **Widgets** in the type filter above the list.

To move a widget, click **Edit** and change its **Zone** or **Order**. The widget with the smallest number comes first. A number between two others, such as 1.5, puts it between them.

You can't delete a layer while a widget is in it. The message names the profiles. Move their widgets to another layer first, and publish the profile again if visitors see it.

If a widget says **Not used: layer deleted**, its layer was deleted on another page. Edit the widget and choose another layer. The publish page also lists such widgets: you can still publish, but no page shows them.

If a widget says **Not shown: no such zone in the layout**, the layout of this profile has no place for it. Edit the widget and choose another zone. A starter design has a footer of its own: to show the widgets in the `Footer` zone in it, click **Change design** and turn on **Show the widgets in the Footer zone**.

To change the list of zones, edit a widget and click **Edit zones in a new tab** below its **Zone**. Add a name only if your theme's layout has a zone by that name. A zone with widgets in it can't be taken off the list.

If your site has a **Design > Widgets** page, the widgets there show with every profile whose layout has their zone. The profile's page says when it leaves some out. The ones you add here show only with their profile. Both use the layers under **Design > Layers**.

## Look before you publish

Click **Preview** beside a profile. Your site opens in a new tab with that profile. Only you see it: visitors keep seeing the published one. A bar at the bottom left names the profile you are looking at. Click **Stop preview** to see what visitors see. Publishing or unpublishing a profile also stops your preview.

A menu that has changes waiting in its draft is shown with those changes, so you see the design with the links it will have. Publishing the profile doesn't publish the menu: publish the menu too when visitors should get its new links.

A list, such as the drinks of a menu page or a list of events, is shown with its drafts in the same way. Visitors see an item once you publish it.

The AI assistant turns the preview on when it makes a profile or changes to another one, so you can see its work.

## Publish

1. Open the profile and click **Publish profile**, or choose **Publish** on its row.
2. Read what changes for visitors. If another profile is published now, the page names it under **What is unpublished**, with what visitors stop seeing. That profile is kept, so you can publish it again later. **What changes in the admin** lists what your colleagues get on the admin's pages.
3. Click **Publish**. Everyone sees the profile, you included, and the list of profiles opens.

A profile is always published as a whole. You can keep changing it afterwards; visitors see the changes when you publish it again. **Unpublish**, in the actions of its row, shows everyone the theme as it came. If one of the site's own templates needs a stylesheet or script of the profile, the page says so and nothing is unpublished.

:::tip[If the admin can't be used after you published]

A stylesheet or template for the admin can hide its pages. Open `/Admin/appearance-and-styling` on your site, also when you are signed out: the pages that manage the profiles never show what a profile adds to the admin, and the sign-in page that leads to them never shows it either. Correct the profile there, or unpublish it.

:::

## Go back

- **The whole profile:** open the profile, click **Published versions**, and open a version to see how it differs. **Restore the profile** takes your profile back to it. **Restore and publish** also shows it to visitors at once.
- **One item:** choose **History** in the item's row, then **Roll back** on the version you want. Visitors see it when you publish the profile. An item that isn't in the profile any more is there when you filter the list by **Taken out**. If another item has its name by now, rolling back takes that one out.
- **To see what differs:** **Compare** in an item's row, and the page of an earlier version, show both sources in one view with the lines that were added and taken out.
- **What you changed since the last publish:** **Undo changes** takes back everything, and **Undo unpublished changes** on a row takes back that item.

The 50 newest versions are kept.

## Things made outside the profiles

A recipe, or another page of the admin, can add templates, stylesheets and scripts to the site itself. A profile's list shows them as **The site's own**. They show with every profile, unless the profile has its own by the same name. In a row's actions you can:

- **Copy into the profile**, to change it there,
- **Leave out of the profile**, so it doesn't show with this profile,
- **Remove from the site**, which deletes it for everyone at once.

## Ask the AI to restyle the site

<YouTube video="theme-designer-site-from-chat" title="Video of asking the assistant for a design, previewing it and asking for a change" start={263} end={361} />

For a new look, the assistant starts with a [starter design](#start-with-a-starter-design), which takes one **Allow**, and changes it to what you describe. You can also ask for something no design has, such as a menu on the left.

1. Ask your administrator to give the assistant the admin widget uses the **Theme Designer Agent** on its **Capabilities** tab.
2. Open the chat widget on any admin page and describe what you want: colors, fonts, a site you like, or the pages to change. Ask for a new profile to keep your current look next to it.
3. The assistant asks you to **Allow** each design, template, stylesheet or script before it saves it to your profile, then tells you what it did. Your own pages run what is in the profile you preview, so read what it is about to save.
4. Open the site in another tab to look at it, and ask for more changes until you like it.
5. Publish the profile on **Design > Appearance and styling**. If your administrator lets the assistant publish too, it asks you to **Allow** first.

The assistant doesn't add or change widgets and layers.

The fields of a stylesheet or script, such as **Themes** and **Depends on**, are explained in [Site Resources](site-resources.md).
