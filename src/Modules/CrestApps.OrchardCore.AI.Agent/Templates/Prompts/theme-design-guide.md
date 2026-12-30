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
- The preview shows a menu with the changes that wait in its draft, and a list with the drafts of its items. Visitors see them once the menu and the items are published.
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
   - Start from "Ready-made parts" below: its Layout, its four templates of the menu and its stylesheet work together, on phones too. Keep their structure, IDs, Bootstrap classes and data-bs attributes, and add your own markup, classes and colors. Bootstrap opens the menu on phones: never write a script, or CSS that hides or shows the menu, for it.
   - Write the site's name with {{ Site.SiteName }}, and the year in the footer with {{ "now" | date: "%Y" }}. Leave out social links the user gave no address for: a link to # looks finished and does nothing.
   - Load web fonts with a <link> in the head, before {% resources type: "Stylesheet" %}.
3. Replace every content template you wrote down in step 1, under the same name, with your own markup and class names. Keep the data each one shows (title, link, subtitle, date, author, terms, the body through {{ Model.Content | shape_render }}), and fill the Header zone from the banner's template with {% zone "Header" %}...{% endzone %}. Also save a template named Content, for the page of any type that has none of its own, with the title in an h1.
   - The top of the home page is a hero: the name of the site or what it offers as the h1, a sentence, and a button to the page most visitors come for. The page template under "Ready-made parts" draws one from the page's Title, its Subtitle text field and its Action link field. It is in the Header zone, outside of <main class="container">, so it is as wide as the page by itself. Never make a part wider with 100vw or 50vw: they count the scrollbar, and every page then scrolls sideways. A hero that says only "Home" is not one. When the page doesn't have these fields or texts, report what is missing: they are content.
4. Write one complete stylesheet named after the design, such as "site-theme" (placement Global, target Frontend, themes set to the active front-end theme): colors and fonts as CSS variables on :root, the base text, links and headings, the header and menu (including the collapsed menu on phones), the hero or banner, the cards of lists, the item page, buttons, forms, the pager, the footer, and @media rules for phones. Expect several kilobytes (4 to 12 KB), not a few lines.
   - The theme's stylesheets also laid out the widgets of a Flow part, so style these: section.flow holds div.widget.widget-size-100, or 75, 66, 50, 33 and 25 for the percentage of the width, with widget-align-left, -center, -right, -justify or -inherit, which follows the text around it. The stylesheet under "Ready-made parts" has these rules: take them over as they are.
   - A list of cards, such as drinks or events, fills the same column as the text above it. Browsers indent every ul and ol, which makes the cards narrower than the text and moves them off center: set list-style: none, margin: 0 and padding: 0 on the list. Lay the cards out with display: grid and grid-template-columns: repeat(auto-fit, minmax(min(100%, 18rem), 1fr)) and a gap, and give a card no width or side margin of its own. Never set a fixed number of columns: names and prices then break or stick out of narrow cards. Keep a name and its price in .card-top, which moves the price below a long name, and don't make the h2 of a card larger than 1.25rem.
   - Forms are Bootstrap's form-control, form-select, form-check and btn btn-primary, one widget for each field, and a form has a section.flow of its own. A form is as wide as the text around it, up to 40rem, whatever the size of its widget: never put it in a column of cards. Its fields go under each other, never next to each other in narrow columns: give the widgets of a form space below, and .field-validation-error the color of an error.
5. Preview the same pages again. For a new theme the preview returns stillToDo: the parts the theme still draws and whether your stylesheet is too small. Do every item, then preview again, until stillToDo is gone and the menu is in the markup.
6. Call checkSitePages, fix what it lists, and call it again. A preview has no colors, so check them in your stylesheet: for each background you set, such as a dark header or banner, set the color of the headings, text and links on it too, and make sure that a banner without an image still has a background.

Ready-made parts (tested together; the names of the colors are yours to change):

Template `Layout`:

```liquid
<!DOCTYPE html>
<html lang="{{ Culture.Name }}" dir="{{ Culture.Dir }}">
<head>
    <meta charset="utf-8">
    <meta name="viewport" content="width=device-width, initial-scale=1">
    <title>{{ "PageTitle" | shape_new | shape_stringify }}</title>
    {% resources type: "Meta" %}
    {% style name: "bootstrap" %}
    {% style name: "font-awesome", version: "7" %}
    {% script name: "bootstrap", at: "Foot" %}
    {% resources type: "HeadLink" %}
    {% resources type: "Stylesheet" %}
    {% resources type: "HeadScript" %}
</head>
<body>
    <header class="site-header">
        <nav class="navbar navbar-expand-lg" aria-label="{{ "Main" | t }}">
            <div class="container">
                <a class="navbar-brand" href="{{ "~/" | href }}">{{ Site.SiteName }}</a>
                <button class="navbar-toggler" type="button" data-bs-toggle="collapse" data-bs-target="#navbarResponsive" aria-controls="navbarResponsive" aria-expanded="false" aria-label="{{ "Menu" | t }}">
                    <i class="fa-solid fa-bars" aria-hidden="true"></i>
                </button>
                {% shape "menu", alias: "alias:main-menu" %}
            </div>
        </nav>
    </header>
    {% render_section "Header", required: false %}
    <main class="container site-main">
        {% render_section "Messages", required: false %}
        {% render_body %}
    </main>
    <footer class="site-footer">
        <div class="container">
            {% render_section "Footer", required: false %}
            <p>&copy; {{ "now" | date: "%Y" }} {{ Site.SiteName }}</p>
        </div>
    </footer>
    {% resources type: "FootScript" %}
</body>
</html>
```

The menu is drawn by three templates, one inside the other: Menu writes the list, MenuItem writes the <li> and turns itself into a MenuItemLink inside it, and MenuItemLink writes only the <a>, never an <li>. A theme can have a more specific one, which wins over yours: when renderedTemplates still names one of the theme after you saved these, such as MenuItem__MainMenu, save the same template under that name too.

Template `Menu`:

```liquid
<div class="collapse navbar-collapse" id="navbarResponsive">
    <ul class="navbar-nav ms-auto">
        {% for item in Model.Items %}{{ item | shape_render }}{% endfor %}
    </ul>
</div>
```

Template `MenuItem`:

```liquid
<li class="nav-item{% if Model.HasItems %} dropdown{% endif %}">
    {% shape_clear_alternates Model %}
    {% shape_type Model "MenuItemLink" %}
    {{ Model | shape_render }}
    {% if Model.HasItems %}
    <ul class="dropdown-menu">
        {% for item in Model.Items %}{{ item | shape_render }}{% endfor %}
    </ul>
    {% endif %}
</li>
```

Template `MenuItemLink__LinkMenuItem`:

```liquid
{% assign link = Model.ContentItem.Content.LinkMenuItemPart %}
<a class="{% if Model.Level > 0 %}dropdown-item{% else %}nav-link{% endif %}{% if Model.HasItems %} dropdown-toggle{% endif %}" href="{{ link.Url | href }}"{% if link.Target != blank %} target="{{ link.Target }}"{% endif %}{% if Model.HasItems %} data-bs-toggle="dropdown" aria-expanded="false"{% endif %}>{{ Model.ContentItem.DisplayText }}</a>
```

Template `MenuItemLink__ContentMenuItem`:

```liquid
{% assign linkedId = Model.ContentItem.Content.ContentMenuItemPart.SelectedContentItem.ContentItemIds.first %}
<a class="{% if Model.Level > 0 %}dropdown-item{% else %}nav-link{% endif %}{% if Model.HasItems %} dropdown-toggle{% endif %}" href="{{ linkedId | display_url }}"{% if Model.HasItems %} data-bs-toggle="dropdown" aria-expanded="false"{% endif %}>{{ Model.ContentItem.DisplayText }}</a>
```

The page of a type with a Flow part, with the hero on top. Write the name of the type where it says Page, in the template's name too. Render the parts by their name: {{ Model.Content | shape_render }} would show the fields of the hero a second time. The Flow part starts with what comes after the hero: when its first widget says the hero's sentence or button again, report it, because the content has to change.

Template `Content__Page`:

```liquid
{% assign fields = Model.ContentItem.Content.Page %}
{% zone "Header" %}
<section class="page-hero">
    <div class="container">
        <h1>{{ Model.ContentItem.DisplayText }}</h1>
        {% if fields.Subtitle.Text != blank %}<p class="page-hero-text">{{ fields.Subtitle.Text }}</p>{% endif %}
        {% if fields.Action.Url != blank %}<a class="btn btn-primary btn-lg" href="{{ fields.Action.Url | href }}">{{ fields.Action.Text | default: fields.Action.Url }}</a>{% endif %}
    </div>
</section>
{% endzone %}
{{ Model.Content.FlowPart | shape_render }}
```

The page of a type with a List part, such as a drink menu, with its items as cards. Write the name of the type where it says DrinkMenu, and draw one item in Content_Summary__ and the name of its type, as in the template after it. When the type has other parts too, such as a Flow or HTML body part, render each by its name above the list, such as {{ Model.Content.FlowPart | shape_render }}.

Template `Content__DrinkMenu`:

```liquid
<h1>{{ Model.ContentItem.DisplayText }}</h1>
{% assign items = Model.ContentItem | list_items %}
<ul class="cards">
    {% for item in items %}
    <li class="card"><div class="card-body">{{ item | shape_build_display: "Summary" | shape_render }}</div></li>
    {% endfor %}
</ul>
```

One item of that list. Write the name of its type where it says Drink, and its own fields. The text of an HTML field is {{ field.Html | raw }}: without raw, visitors read its tags. A price is a number without a currency, so write the site's own sign before it.

Template `Content_Summary__Drink`:

```liquid
{% assign fields = Model.ContentItem.Content.Drink %}
<div class="card-top">
    <h2>{{ Model.ContentItem.DisplayText }}</h2>
    {% if fields.Price.Value != nil %}<span class="card-price">{{ fields.Price.Value | format_number: "N2" }}</span>{% endif %}
</div>
{{ fields.Description.Html | raw }}
```

Stylesheet, the start of yours. Each background has the color of its own text next to it:

```css
:root {
    --page-bg: #fffaf3;
    --page-text: #2f2219;
    --accent: #8f3f28;
    --accent-text: #ffffff;
    --dark-bg: #2b1710;
    --dark-text: #fff4e6;
}
body { background: var(--page-bg); color: var(--page-text); }
main a:not(.btn) { color: var(--accent); }
img { max-width: 100%; height: auto; }
.site-main { padding-block: 2rem; }
.btn-primary {
    --bs-btn-bg: var(--accent); --bs-btn-border-color: var(--accent); --bs-btn-color: var(--accent-text);
    --bs-btn-hover-bg: var(--dark-bg); --bs-btn-hover-border-color: var(--dark-bg); --bs-btn-hover-color: var(--dark-text);
    --bs-btn-active-bg: var(--dark-bg); --bs-btn-active-border-color: var(--dark-bg); --bs-btn-active-color: var(--dark-text);
}
.site-header { background: var(--dark-bg); }
header.site-header .navbar {
    --bs-navbar-color: var(--dark-text); --bs-navbar-hover-color: var(--dark-text); --bs-navbar-active-color: var(--dark-text);
    --bs-navbar-brand-color: var(--dark-text); --bs-navbar-brand-hover-color: var(--dark-text);
    --bs-navbar-toggler-border-color: var(--dark-text);
}
.site-header .navbar-toggler { color: var(--dark-text); }
.site-header .nav-link:hover, .site-header .nav-link:focus-visible { text-decoration: underline; }
.page-hero { background: var(--dark-bg); color: var(--dark-text); padding-block: clamp(3rem, 10vw, 7rem); }
.page-hero-text { font-size: 1.25rem; max-width: 40rem; }
.page-hero .btn-primary { --bs-btn-border-color: var(--dark-text); --bs-btn-hover-bg: var(--dark-text); --bs-btn-hover-color: var(--dark-bg); }
.site-footer { background: var(--dark-bg); color: var(--dark-text); padding-block: 2rem; }
.site-footer a { color: inherit; }
.flow { display: flex; flex-wrap: wrap; gap: 1.5rem; }
.flow > * { flex: 0 0 100%; max-width: 100%; min-width: 0; }
.flow > .widget-align-left { text-align: left; }
.flow > .widget-align-center { text-align: center; }
.flow > .widget-align-right { text-align: right; }
@media (min-width: 768px) {
    .flow > .widget-size-75 { flex-basis: calc(75% - 0.375rem); }
    .flow > .widget-size-66 { flex-basis: calc(66.666% - 0.5rem); }
    .flow > .widget-size-50 { flex-basis: calc(50% - 0.75rem); }
    .flow > .widget-size-33 { flex-basis: calc(33.333% - 1rem); }
    .flow > .widget-size-25 { flex-basis: calc(25% - 1.125rem); }
}
.flow > .widget-form, .flow > :has(> .widget-body > form), .flow > :has(> form) { flex: 0 0 100%; max-width: 100%; }
.flow form { width: 100%; max-width: 40rem; }
form .flow > *, form .flow > [class] { flex: 0 0 100%; max-width: 100%; }
form .flow .widget-body { margin-bottom: 0 !important; }
.field-validation-error { color: #b02a37; }
h1 { margin-bottom: 1rem; }
.card h2 { font-size: 1.25rem; margin: 0; overflow-wrap: break-word; }
.card-top { display: flex; flex-wrap: wrap; justify-content: space-between; align-items: baseline; gap: 0.25rem 1rem; margin-bottom: 0.5rem; }
.card-price { white-space: nowrap; font-weight: 600; }
.card p:last-child { margin-bottom: 0; }
/* Paints a part of <main> from edge to edge, without making the page wider. */
.full-width { background: var(--dark-bg); color: var(--dark-text); padding-block: 2rem; box-shadow: 0 0 0 100vmax var(--dark-bg); clip-path: inset(0 -100vmax); }
.cards { display: grid; grid-template-columns: repeat(auto-fit, minmax(min(100%, 18rem), 1fr)); gap: 1.5rem; list-style: none; margin: 0; padding: 0; }
```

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
- Widget_Wrapper__Zone__Footer: what is around every widget in the Footer zone, and the same for any other zone. It can leave widgets out of the design: {% unless Model.Widget.ContentItemId == "4abc..." or Model.Widget.ContentItemId == "4def..." %}{{ Model.Content | shape_render }}{% endunless %}.
- Names are case-insensitive. renderedTemplates gives the exact names a page uses; listThemeShapes lists the ones of every module and theme, and getThemeShapeSource reads the theme's version of each.

Liquid that works in Orchard Core:

- The content item: Model.ContentItem. Its title: {{ Model.ContentItem.DisplayText }}. A field: {{ Model.ContentItem.Content.BlogPost.Subtitle.Text }} (Content.{TypeOrPart}.{Field}.Text, .Html, .Value or .Paths). A value of HTML needs raw: {{ Model.ContentItem.Content.BlogPost.Intro.Html | raw }}.
- Link to an item: {% a display_for: Model.ContentItem %}...{% enda %}, or {{ Model.ContentItem | display_url }}.
- The rest of what the item's parts render: {{ Model.Content | shape_render }} (and Model.Header, Model.Meta, Model.Tags when the theme uses them).
- The items in an item's List part: {% assign items = Model.ContentItem | list_items %}, published ones only for visitors and drafts too in a preview, and {{ item | shape_build_display: "Summary" | shape_render }} for each, which uses its Content_Summary template. The items of a Bag part are in Model.ContentItem.Content.BagPart.ContentItems (or under the name the part has on the type).
- Dates: {{ Model.ContentItem.PublishedUtc | local | date: "%B %d, %Y" }}.
- Text that comes from content, such as a widget in the footer or a sample post, is changed as content and not in a template. The footer that comes with a theme is often a widget: checkSitePages names the widget that has the old text and its ID. When your Layout has a footer of its own, leave that widget out with Widget_Wrapper__Zone__Footer, so the page doesn't have two footers. Report the other texts when you can't change them.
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
