# Review: PR 1321, Theme Designer and AI theme design tools

Reviewed at head `e94b8879ab` on 2026-12-28. Local worktree: `C:\Code\CrestApps\oc-td`.
https://github.com/CrestApps/CrestApps.OrchardCore/pull/1321

## Verdict

**Hold the merge**, even though the PR is approved. The draft, preview and publish layer is a good building block. The "AI designs your theme" layer is written around Orchard's Blog theme and fails on the CrestApps Theme.

## Your questions

**Can it design any theme?** No. It does not create a theme. It writes two things on top of whichever theme is current:

- Liquid template overrides (Orchard Core Templates and Admin Templates documents).
- Stylesheets and scripts (Site Resources).

There is no new theme to select, export or reuse.

**Based on which theme?** The current front-end theme and the current admin theme. You cannot pick a base theme; you switch themes first under Design > Themes.

- Stylesheets can be limited to a theme.
- Templates cannot. They apply to the whole site, so a Layout designed for one theme stays on after you switch to another.

**Is anything based on the CrestApps Theme?** No. Nothing in the PR mentions it. Every example in the AI's design guide (`theme-design-guide.md`) is the Blog theme: `theblogtheme`, `masthead`, `post-preview`, `#navbarResponsive`. The CrestApps Theme's color schemes and logo settings are not used; no tool reads or changes them. (Color scheme tools exist for the admin theme only.)

## Blockers

### 1. On the CrestApps Theme, the Layout guard leads to HTTP 500

`saveShapeTemplate` refuses a Layout that drops a resource the theme's own Layout loads, and tells the model to add `{% style name: "..." %}` for each one (`SaveShapeTemplateTool.cs:102`). The CrestApps Theme declares `CrestAppsTheme` and `CrestAppsThemeSchemes` inline in its Razor layout (`Layout.cshtml:40-41`), so no Liquid layout can ask for them by name.

**Tested:** I published a minimal Liquid Layout with `{% style name: "CrestAppsTheme" %}`. The front-end page I loaded (`/about`) returned 500, `Could not find a resource of type 'stylesheet' named 'CrestAppsTheme'`. Nothing in the save or publish path renders the page first.

**The other path (from the code, not run):** a Layout that loads `bootstrap` counts as a "new theme" (`SaveShapeTemplateTool.cs:91`). The CrestApps Theme loads Bootstrap itself, so an ordinary restyle that keeps it is accepted, and the theme's CSS can be dropped with only a warning.

The agent's proposed Liquid Layout also lost the user menu, the light/dark toggle and the color scheme attribute. The Razor layout builds those in C#, and the guide gives the model no way to reproduce them.

### 2. The stylesheet the AI writes loads before the theme's CSS

Global site resources are registered before the layout runs (`SiteResourcesFilter.cs:63`), so the theme's stylesheets come after them and win on equal specificity.

**Tested on the CrestApps Theme:** the draft CSS set a cream background and brown headings. The page stayed white with dark headings. `site-theme.css` was the first stylesheet in the head. The assistant still reported that it had "successfully applied" both.

This is in Site Resources, which is already on `main`, so a stylesheet you add by hand under Design > Site Resources has the same problem. I did not check the order on the Blog theme; the guide's advice to write more specific selectors than the theme suggests the same there.

## Should fix

3. **Approval comes before validation.** In one request I allowed four saves; one was saved and three were refused afterwards. Each prompt shows raw CSS or a whole Layout in a small chat box, which nobody can really review.
4. **No manual way to change the draft.** Only the AI tools write to it. The Theme draft page says you can "change templates and site resources here" (`Index.cshtml:61`); you cannot. Saving under Design > Templates or Site Resources publishes at once.
5. **Publishing overwrites newer work.** A draft keeps no copy of what it started from. If someone edits the same template or stylesheet after you drafted it, Publish replaces their change without a warning.
6. **The menu advice is wrong outside the Blog and Agency themes.** The guide says the menu renders `#navbarResponsive`. TheTheme, which the CrestApps Theme is based on, uses `#navbar`.
7. **The preview tool can read any page you can, including admin pages**, and sends the markup to the AI provider without asking. That includes user lists and settings pages.
8. **The admin side is thin.** The guide covers only the front end, so "design the admin theme" amounts to a stylesheet, with the ordering problem above.

## Smaller

9. All users' drafts share one document (`ThemeDesignDraftsDocument.cs:15`), up to 200 changes of 512 KB each. One record per user would be safer.
10. The preview requests the site using the incoming `Host` header and forwards your cookies (`ThemeDraftPagePreviewer.cs:53`). Use the tenant's configured address instead.
11. The menu item requires only Manage templates (`ThemeDesignerAdminMenu.cs:38`), so someone with only admin template or site resource rights cannot see the page they may use.
12. The preview tool hard-codes `/Admin` (`PreviewThemeDraftPageTool.cs:73`); a custom admin prefix is treated as the front end.
13. The PR description is out of date: the built-in Theme designer agent does carry publish and discard (with approval), and there is also a profile template with nearly the same name.

## Is this the right approach?

**Keep:**

- A per-user draft over what Orchard Core already stores, with preview for its owner only and publish in one step. It adds no parallel theme system.
- The cache isolation, the permission checks matched to the owning modules, and approval on every template or script save. A draft script runs in your own admin session, so that approval matters.

**Change:**

The weak part is asking a model to rewrite a whole Layout for a theme it only knows from a Blog theme guide, then patching the results with text checks (does it say `bootstrap`, is the CSS over 3,000 bytes). I suggest the AI change the least powerful thing that does the job, in this order:

1. **Theme settings:** color schemes and logo on the CrestApps Theme. No code, cannot break a page.
2. **A stylesheet** that loads after the theme's CSS.
3. **Content templates** (lists, item pages, widgets).
4. **The Layout,** only for a theme that says it supports it.

And let each theme describe itself: its tokens, zones, named resources, menu markup and a Liquid layout starting point, through an interface the theme implements, in place of one hard-coded guide. Make the CrestApps Theme the first and reference theme: register its styles by name, and give Liquid layouts a way to render its navbar and schemes.

**Scope:** 98 files is a lot to carry while the direction is open. I would ship the draft, preview and publish layer first, with a "Save to draft" choice on the existing editors. The AI tools would follow without Layout rewriting.

## Checks

- Built the web app from the PR head: 0 warnings, 0 errors.
- Ran a fresh Blog site, one real design request on gpt-4o with the CrestApps Theme, and the probe Layout above.
- I did not run the unit tests. CI's unit, browser and build jobs pass.
- At that head, one CI job failed: Integration tests (ubuntu), an Agreements billing test unrelated to this PR. A commit pushed during the review (`c622feb177`) changes that test. It changes no Theme Designer, Site Resources or theme code, so the findings stand. I did not check its CI result.
- Not tried: publishing a draft, designing the admin theme, a second user.
