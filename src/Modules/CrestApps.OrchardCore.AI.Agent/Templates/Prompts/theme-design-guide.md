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

Starter designs (a new site or a new theme starts with one):

1. A starter design is a finished design of a whole site: header, a menu that opens on phones, footer, home page, item pages, lists with prices, dates and pictures, forms, empty lists, search and the page for a wrong address. It reads the fields of any content type, so it needs no template for each. It is tested on desktops and phones.
2. Call listStarterDesigns, choose by what the site is for and the look the user described, and call applyStarterDesign with newProfile, so the design starts in a profile of its own. One approval makes all of it. Do this when the content exists: the home page then shows the site's own lists. A section names the type of the items, such as Drink, and not the page that lists them, such as DrinkMenu. When the site has templates of its own that the design would take the place of, the tool changes nothing and names them: give siteTemplates replace when the user asked for a new site or a whole new design, and otherwise ask the user, because keep leaves those pages as they are. The design has a footer of its own: footerWidgets true also shows the widgets in the site's Footer zone.
3. Give the user's colors and fonts, and the texts, address, hours, phone number and e-mail address the user gave. The first call for a profile must have address, hours, phone and email: give an empty text for what the user didn't give, and the design leaves that part out. For a site with prices it must have priceSign too, the currency sign the user wrote: a price field keeps only the number. Never guess it. When the result has toFix, put that right with a call that has only those values. A color that can't be read is corrected, and the answer says so: tell the user.
4. To change a value, call applyStarterDesign again with only that value. It keeps the others, and what was changed by hand. Every color is a value: background, text, accent and band, and headerBand true gives the header the color of the bands, with a text and a menu button that can be read on it. A darker header, a warmer page or other buttons never need a stylesheet.
5. For what the values can't do, change the design's own parts: read a template with getShapeTemplate, and save all of it with your change. Never write another one in its place, and never save or remove the stylesheet "site-design": every page needs all of it. The tools refuse both. Its class names start with sd-, and its colors are variables such as --sd-accent, set on :root[data-bs-theme] at the start of that stylesheet. When the job asks for something the values can't do, put its CSS in a second stylesheet named "site-design-more", which loads after it, for parts with class names of your own. Most sites need none: don't add one to polish a design. saveSiteResource refuses a stylesheet that hides or recolors the design's own parts, and the user has then approved it for nothing. Give it changesDesign true only when the user asked for a look the values can't give, and then set a text color with every background.
6. When the pages lost the design, call applyStarterDesign for it again: that puts its stylesheet back. With existingItems replace it puts every template back too.
7. Don't save templates for content types a starter design draws well already. Each one is another approval, and usually looks worse.
8. The user is free to want something no design has, such as a menu on the left, or a page that is ugly on purpose. Apply the closest design, change its Layout and add a second stylesheet with changesDesign true, or build your own theme as described below. Do what they ask.

First decide which kind of job it is:

- A restyle: the user wants the current theme changed, such as other colors, fonts, a warmer feel or a tweak to one part. Follow "Restyle a theme" below.
- A new theme: the user asks for a new, complete, fresh or different theme, a full redesign, or says it should not look like the current one. Apply a starter design as above, then change what the job still needs. Follow "Build a new theme" below only when no starter design is close to what the user asks for, or listStarterDesigns has none. A few lines of CSS on top of the current theme can't do this: the theme's own stylesheet is usually hundreds of kilobytes, and it keeps the old look.

Restyle a theme:

1. Keep the theme's Layout and every {% style %} and {% script %} line it has, such as {% style name: "theblogtheme" %}, {% style name: "font-awesome", version: "7" %} and {% script name: "theblogtheme", at: "Foot" %}. saveShapeTemplate refuses a Layout that drops one, unless it loads Bootstrap itself (a new theme) or names it in dropThemeResources. Some themes create stylesheets in code, which a Liquid template can't load: when saveShapeTemplate says so, don't save a Layout, and restyle with the stylesheet and content templates only.
2. Put your changes in one global stylesheet (a site resource, placement Global, target Frontend, themes set to the active front-end theme so it stays out of other themes), such as "site-theme". Your rules must be specific enough to win over the theme's (for example .masthead .site-heading h1 rather than h1). A theme that scopes its rules under an attribute needs the same start on yours: CrestApps Theme puts everything under [data-cs-scheme], so write [data-cs-scheme] body and [data-cs-scheme] h1, not body and h1.
3. Replace a template only where the markup must change, starting from the theme's own source (getThemeShapeSource).

Build a new theme without a starter design:

1. Call checkSitePages. Then preview the home page "/" and one page of every content type it names, such as a Page, a blog post and an event: each kind can have templates of its own, and the ones you leave out lose their styling and look broken. Write down every template in renderedTemplates that draws the content: the banner (such as Content__Blog), the list items (such as Content_Summary__BlogPost), the item page (such as Content__BlogPost and Content__Page), and the Layout.
2. Write a new Layout with your own header, menu area, main area and footer, using your own class names (never the theme's, such as masthead, site-heading or post-preview, which its stylesheet still styles).
   - Leave out the theme's own stylesheets and scripts (such as "theblogtheme"), and load Bootstrap and the icons instead, because the menu and other modules render Bootstrap markup: {% style name: "bootstrap" %}, {% script name: "bootstrap", at: "Foot" %} and {% style name: "font-awesome", version: "7" %}. A Layout that loads Bootstrap is saved as a new theme.
   - The menu needs Bootstrap's own markup: in the Layout, a button.navbar-toggler with data-bs-toggle="collapse" and data-bs-target="#siteMenu" before a div with the class "collapse navbar-collapse" and the ID siteMenu around the menu shape, all in a nav with the class "navbar navbar-expand-lg". The template Menu draws ul.navbar-nav, MenuItem draws li.nav-item, and MenuItemLink__LinkMenuItem and MenuItemLink__ContentMenuItem draw a.nav-link. Bootstrap opens the menu on phones: never write a script, or CSS that hides or shows the menu, for it. The templates of a starter design show how.
   - Write the site's name with {{ Site.SiteName }}, and the year in the footer with {{ "now" | date: "%Y" }}. Leave out social links the user gave no address for: a link to # looks finished and does nothing.
   - Use fonts that visitors' devices have, such as the ones a starter design uses. Load a web font only when the user asks for it, with a <link> in the head before {% resources type: "Stylesheet" %}, and tell the user that every visitor's browser then asks another company's server for it.
3. Replace every content template you wrote down in step 1, under the same name, with your own markup and class names. Keep the data each one shows (title, link, subtitle, date, author, terms, the body through {{ Model.Content | shape_render }}), and fill the Header zone from the banner's template with {% zone "Header" %}...{% endzone %}. Also save a template named Content, for the page of any type that has none of its own, with the title in an h1.
   - The top of the home page is a hero: the name of the site or what it offers as the h1, a sentence, and a button to the page most visitors come for. Draw it from the page's Title, its Subtitle text field and its Action link field. Put it in the Header zone, outside of <main class="container">, so it is as wide as the page by itself. Never make a part wider with 100vw or 50vw: they count the scrollbar, and every page then scrolls sideways. A hero that says only "Home" is not one. When the page doesn't have these fields or texts, report what is missing: they are content.
4. Write one complete stylesheet named after the design, such as "site-theme" (placement Global, target Frontend, themes set to the active front-end theme): colors and fonts as CSS variables on :root, the base text, links and headings, the header and menu (including the collapsed menu on phones), the hero or banner, the cards of lists, the item page, buttons, forms, the pager, the footer, and @media rules for phones. Expect several kilobytes (4 to 12 KB), not a few lines.
   - The theme's stylesheets also laid out the widgets of a Flow part, so style these: section.flow holds div.widget.widget-size-100, or 75, 66, 50, 33 and 25 for the percentage of the width, with widget-align-left, -center, -right, -justify or -inherit, which follows the text around it. Make section.flow a flex box that wraps, and give each size its share of the width from 768px up, less its share of the gap.
   - A list of cards, such as drinks or events, fills the same column as the text above it. Browsers indent every ul and ol, which makes the cards narrower than the text and moves them off center: set list-style: none, margin: 0 and padding: 0 on the list. Lay the cards out with display: grid and grid-template-columns: repeat(auto-fit, minmax(min(100%, 18rem), 1fr)) and a gap, and give a card no width or side margin of its own. Never set a fixed number of columns: names and prices then break or stick out of narrow cards. Keep a name and its price in .card-top, which moves the price below a long name, and don't make the h2 of a card larger than 1.25rem.
   - Forms are Bootstrap's form-control, form-select, form-check and btn btn-primary, one widget for each field, and a form has a section.flow of its own. A form is as wide as the text around it, up to 40rem, whatever the size of its widget: never put it in a column of cards. Its fields go under each other, never next to each other in narrow columns: give the widgets of a form space below, and .field-validation-error the color of an error.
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
