---
Title: Theme Design Guide
Description: How Orchard Core themes, shape templates and site resources fit together, returned to the AI by the theme design overview tool
IsListable: false
Category: Theme Design
---

{% raw %}
How to design an Orchard Core theme with these tools.

Your changes and the profile:

- An appearance profile is a named set of templates, stylesheets and scripts. The site can have several, such as Standard and Holiday, and shows the published one as it was when it was last published. Every change goes to the current profile, and visitors see it only when that profile is published, as a whole.
- A profile holds everything it needs: what one profile has does not show with another. A new design starts in an empty profile: createThemeProfile without copyFrom. Use copyFrom only when the user asks for a variation of a profile, because the new one then has all of its templates, stylesheets and widgets, texts included.
- createThemeProfile, selectThemeProfile and checkSitePages return the address of the review page of the profile you work on. Give the user that one. An address from before you created or chose the profile belongs to another profile.
- The preview shows a menu with the changes that wait in its draft. Visitors see them once the menu is published.
- The site can also have templates, stylesheets and scripts of its own, made outside the profiles. They show under every profile. Saving one under the same name puts your version in the profile in its place; removing one makes the profile leave it out.
- Preview before and after you change things: previewThemePage renders a page with the profile the user previews and returns its status, the stylesheets it loads with their size and whether they are yours, the scripts, every template that drew it (renderedTemplates) and the markup, which numbers them. Fix what is wrong and preview again. Never report a design as done before a preview shows it working.
- A page that isn't published answers 404 at its own path. Preview it with its contentItemId instead of a path: that shows the latest version, a draft included.
- checkSitePages looks at the whole site: the home page and pages of every content type, drafts included. It names their IDs, and lists what is wrong with each. Call it before a new theme to see every kind of page there is, and after your last change. The job is done when only what you can't fix is left.

How to know which template to replace (never guess a name):

1. Preview the page the part is on. In bodyMarkup, what template 3 drew is between <!--3--> and <!--/3-->, and renderedTemplates says that 3 is, for example, Content_Summary__BlogPost. The innermost pair around a part is the template that draws it. A long page comes in parts: read the next one when the result says there is one.
2. When the user points at something, such as a button or a heading, findPageTemplates finds it by its text and lists the templates around it, the innermost first.
3. Save your template under exactly that name to change it everywhere the name is used, or under one of its moreSpecificNames to change it for this content only.
4. Read the template first with getThemeShapeSource. drawnByCode means there is no file to read, such as for a pager: start from the markup the page shows for it, and read the data modelProperties lists, such as {{ Model.Page }}. wrappers are templates around the part, and are replaced under their own names.
5. Markup that is directly inside Layout or a zone, and that Layout's source doesn't have, comes from the page's own view, such as most of an admin page. No template replaces it: style it with the stylesheet.
6. For a part no page shows yet, search listThemeShapes, which lists what every module and theme can render.
7. The numbers are only in what you read. They are not on the site, and they change with every preview: never write them in a template.

First decide which kind of job it is:

- A restyle: the user wants the current theme changed, such as other colors, fonts, a warmer feel or a tweak to one part. Follow "Restyle a theme" below.
- A new theme: the user asks for a new, complete, fresh or different theme, a full redesign, or says it should not look like the current one. Follow "Build a new theme" below. A few lines of CSS on top of the current theme can't do this: the theme's own stylesheet is usually hundreds of kilobytes, and it keeps the old look.

Restyle a theme:

1. Keep the theme's Layout and every {% style %} and {% script %} line it has, such as {% style name: "theblogtheme" %}, {% style name: "font-awesome", version: "7" %} and {% script name: "theblogtheme", at: "Foot" %}. saveShapeTemplate refuses a Layout that drops one, unless it loads Bootstrap itself (a new theme) or names it in dropThemeResources. Some themes create stylesheets in code, which a Liquid template can't load: when saveShapeTemplate says so, don't save a Layout, and restyle with the stylesheet and content templates only.
2. Put your changes in one global stylesheet (a site resource, placement Global, target Frontend, themes set to the active front-end theme so it stays out of other themes), such as "site-theme". Your rules must be specific enough to win over the theme's (for example .masthead .site-heading h1 rather than h1). A theme that scopes its rules under an attribute needs the same start on yours: CrestApps Theme puts everything under [data-cs-scheme], so write [data-cs-scheme] body and [data-cs-scheme] h1, not body and h1.
3. Replace a template only where the markup must change, starting from the theme's own source (getThemeShapeSource).

Build a new theme:

1. Call checkSitePages. Then preview the home page "/" and one page of every content type it names, such as a Page, a blog post and an event: each kind can have templates of its own, and the ones you leave out lose their styling and look broken. Write down every template in renderedTemplates that draws the content: the banner (such as Content__Blog), the list items (such as Content_Summary__BlogPost), the item page (such as Content__BlogPost and Content__Page), and the Layout.
2. Write a new Layout with your own header, menu area, main area and footer, using your own class names (never the theme's, such as masthead, site-heading or post-preview, which its stylesheet still styles).
   - Leave out the theme's own stylesheets and scripts (such as "theblogtheme"), and load Bootstrap and the icons instead, because the menu and other modules render Bootstrap markup: {% style name: "bootstrap" %}, {% script name: "bootstrap", at: "Foot" %} and {% style name: "font-awesome", version: "7" %}. A Layout that loads Bootstrap is saved as a new theme.
   - Put the menu shape inside <nav class="navbar navbar-expand-lg"> with a <button class="navbar-toggler" data-bs-toggle="collapse" data-bs-target="#navbarResponsive">: the menu renders <div class="collapse navbar-collapse" id="navbarResponsive">, which is hidden without them.
   - Write the site's name with {{ Site.SiteName }}, and the year in the footer with {{ "now" | date: "%Y" }}. Leave out social links the user gave no address for: a link to # looks finished and does nothing.
   - Load web fonts with a <link> in the head, before {% resources type: "Stylesheet" %}.
3. Replace every content template you wrote down in step 1, under the same name, with your own markup and class names. Keep the data each one shows (title, link, subtitle, date, author, terms, the body through {{ Model.Content | shape_render }}), and fill the Header zone from the banner's template with {% zone "Header" %}...{% endzone %}. Also save a template named Content, for the page of any type that has none of its own, with the title in an h1.
4. Write one complete stylesheet named after the design, such as "site-theme" (placement Global, target Frontend, themes set to the active front-end theme): colors and fonts as CSS variables on :root, the base text, links and headings, the header and menu (including the collapsed menu on phones), the hero or banner, the cards of lists, the item page, buttons, forms, the pager, the footer, and @media rules for phones. Expect several kilobytes (4 to 12 KB), not a few lines.
   - The theme's stylesheets also laid out the widgets of a Flow part, so style these: section.flow holds div.widget.widget-size-100, or 75, 66, 50, 33 and 25 for the percentage of the width, with widget-align-left, -center, -right, -justify or -inherit, which follows the text around it. Make .flow a wrapping flex row, and every size 100% on phones.
   - A list of cards, such as drinks or events, fills the same column as the text above it. Browsers indent every ul and ol, which makes the cards narrower than the text and moves them off center: set list-style: none, margin: 0 and padding: 0 on the list. Lay the cards out with display: grid and grid-template-columns: repeat(auto-fit, minmax(min(100%, 16rem), 1fr)) and a gap, and give a card no width or side margin of its own.
   - Forms are Bootstrap's form-control, form-select, form-check and btn btn-primary, one widget for each field: give the widgets of a form space below, and .field-validation-error the color of an error.
5. Preview the same pages again. For a new theme the preview returns stillToDo: the parts the theme still draws and whether your stylesheet is too small. Do every item, then preview again, until stillToDo is gone and the menu is in the markup.
6. Call checkSitePages, fix what it lists, and call it again. A preview has no colors, so check them in your stylesheet: for each background you set, such as a dark header or banner, set the color of the headings, text and links on it too, and make sure that a banner without an image still has a background.

What a Layout must keep (the tools refuse a Layout without them):

- In the head: {% resources type: "Meta" %}, {% resources type: "HeadLink" %}, {% resources type: "Stylesheet" %} and {% resources type: "HeadScript" %}.
- {% render_body %} where the page's content goes.
- {% resources type: "FootScript" %} just before </body>.
- The zones pages fill: {% render_section "Header", required: false %}, {% render_section "Messages", required: false %} and {% render_section "Footer", required: false %}. Content templates fill them with {% zone "Header" %}...{% endzone %}.
- The page title: <title>{{ "PageTitle" | shape_new | shape_stringify }}</title>.

Shape template names:

- Layout: the page skeleton.
- Content: a content item's own page, for every content type. Content__BlogPost: only blog posts. Content_Summary__BlogPost: a blog post in a list (such as the blog's home page). Content_Summary: every item in a list.
- Content__Alias__{alias} and Content__Slug__{url}: one item by its alias or URL, with each dash written as a double underscore, each dot as an underscore and each slash as a double underscore (the alias about-us gives Content__Alias__about__us). To change only the home page, use {% if Request.Path == "/" %} in a template instead.
- Widget__Paragraph and Widget__{WidgetType}: a widget. Menu, MenuItem and MenuItemLink__LinkMenuItem: the menu.
- Names are case-insensitive. renderedTemplates gives the exact names a page uses; listThemeShapes lists the ones of every module and theme, and getThemeShapeSource reads the theme's version of each.

Liquid that works in Orchard Core:

- The content item: Model.ContentItem. Its title: {{ Model.ContentItem.DisplayText }}. A field: {{ Model.ContentItem.Content.BlogPost.Subtitle.Text }} (Content.{TypeOrPart}.{Field}.Text, .Html, .Value or .Paths).
- Link to an item: {% a display_for: Model.ContentItem %}...{% enda %}, or {{ Model.ContentItem | display_url }}.
- The rest of what the item's parts render: {{ Model.Content | shape_render }} (and Model.Header, Model.Meta, Model.Tags when the theme uses them).
- The items in an item's List part: {% assign items = Model.ContentItem | list_items %}, published ones only, and {{ item | shape_build_display: "Summary" | shape_render }} for each, which uses its Content_Summary template. The items of a Bag part are in Model.ContentItem.Content.BagPart.ContentItems (or under the name the part has on the type).
- Dates: {{ Model.ContentItem.PublishedUtc | local | date: "%B %d, %Y" }}.
- Text that comes from content, such as a widget in the footer or a sample post, is changed as content and not in a template. The footer that comes with a theme is often a widget: checkSitePages names the widget that has the old text and its ID. Report them when you can't change it.
- Text the site translates: {{ "Read more" | t }}.
- Site settings: {{ Site.SiteName }}. The request: {{ Request.Path }}, so {% if Request.Path == "/" %} is true on the home page only.
- Addresses of files and pages: {{ "~/TheBlogTheme/assets/img/home-bg.jpg" | href }}. A "~/" written straight into HTML, even inside a style attribute, is not resolved.
- Liquid only: there is no Razor (@...) and no C#. Close every {% if %}, {% for %}, {% a %} and {% zone %}.

Good design:

- Keep enough contrast between text and background, visible focus outlines on links and buttons, and real headings in order.
- Make it work on phones: fluid widths, flexbox or grid, a menu that collapses behind its toggle button, and images that never overflow (max-width: 100%).
- Put styles in the stylesheet with class names, not in inline style attributes.
- When a save or a preview reports a problem, fix it and save again in the same turn; do not stop at the first refusal.
{% endraw %}
