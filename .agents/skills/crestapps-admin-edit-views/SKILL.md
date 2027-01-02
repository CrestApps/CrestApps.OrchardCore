---
name: crestapps-admin-edit-views
description: >
  Builds or converts a CrestApps.OrchardCore admin create, edit, settings, import or other form page so its
  buttons (Save, Cancel, Delete, Save and test, Import...) sit in Orchard Core's sticky bottom action bar
  (<div class="action-bar-bottom">), with the less used ones marked action-bar-secondary so they go into the bar's
  ellipsis menu in the Menu actions layout and on small screens. Covers which forms use the bar and which keep
  their buttons inline (modals, card sub-forms, list filters, row actions, storefront pages), forms shared with a
  modal, button groups, hints that sat beside the buttons, script-hidden bars, and the lint test that guards it.
  Use for every new admin form page and when touching an existing one.
license: Apache-2.0
metadata:
  author: CrestApps Team
  version: "1.0"
---

# CrestApps admin edit views

Orchard Core keeps the buttons of every admin edit page in a sticky bar fixed to the bottom of the screen, so
**Save** and **Cancel** stay visible however long the form is (OrchardCore PR #19302, TheAdmin
`4.0.0-preview-19210` and later). This repository follows the same rule on every admin form page.

The bar comes from TheAdmin theme; a view only marks it up:

- `action-bar-bottom` on the `<div>` that holds the buttons. The theme fixes it to the bottom of the content area,
  reserves the space it covers, and keeps focused fields above it.
- `action-bar-secondary` on each less used button (**Delete**, **Preview**, **Deliveries**, "Receive everything").
  When **Configuration → Settings → Admin → Actions layout** is **Menu**, and always on small screens, the theme
  moves these into an ellipsis menu so only the main buttons stay in view.

The bar is `position: fixed`, so it can sit anywhere inside the `<form>`: the buttons stay in the form and submit
it as before. Content item editors and site settings pages already get the bar from Orchard Core
(`Content.Edit`, `SiteSettings.SaveButton`), so only the module's own views need it.

## Grouping fields in cards

Every non-content-item admin form groups its fields in logical cards, and **every card comes from placement**
(OrchardCore PR #20256): views never write `card`, `card-header`, `<fieldset>` or `<legend>` markup. A shape placed
in the `Content` zone without a card falls back into a card titled "Content", so every Edit shape declares one:

```csharp
.Location(l => l.Zone("Content", "1").Card(S["Server"], "10"))
```

- `S` is the driver's `IStringLocalizer`; card, tab and column names are sentence case ("Default deployments").
  Button labels (Save, Cancel, Delete...) are sentence case too: "Save and continue", "Add price list". See "UI Text Casing" in `AGENTS.md`.
  `.Tab(...)` goes before `.Card(...)`. Cards are ordered by their position; shapes in the same card share it.
- A view holding several logical sections is split into one shape per card, each with its own view, bound to the
  same view model and prefix. A view holds only its rows: no heading row, the card title replaces it.
- Content definition part/field settings share card names: General (10), Behavior (15), Settings (20),
  Editor (30), Indexing (40), GraphQL (50).
- A page whose controller edits a view model renders `@await DisplayAsync(Model.Editor)`, as the snippet below
  shows: `[BindNever] public IShape Editor` on the view model, a `DisplayDriver<TViewModel>` placing one shape per
  card with `Initialize<TViewModel>` and `BuildPrefix` returning the empty prefix (posted names stay unchanged), the
  driver registered with `services.AddDisplayDriver<TViewModel, TDriver>()`, and the controller calling
  `IDisplayManager<TViewModel>.BuildEditorAsync` (GET) and `UpdateEditorAsync` (POST, before validating).
  `OrchardCore.Templates` is the reference implementation.
- Content item editors (editors of content parts and fields) are not grouped in cards. Modals, card sub-forms,
  list filters, row actions, read-only detail pages and storefront pages are not either.
- In a tab the theme renders the card as a fieldset; never group fields in an accordion, a collapse or `<details>`.
- `tests/js/lint/admin-edit-views-place-cards.test.js` guards the rule: an admin edit view that writes its own card
  or fieldset markup fails.

## Field rows and sizes

The admin theme sizes every field from the `ocat-*` classes, and the admin scheme's **Horizontal form layout** puts
each label beside its field through those classes alone. A field never sets its own width.

```html
<div class="ocat-wrapper">
    <label asp-for="Name" class="ocat-label">@T["Name"]</label>
    <div class="ocat-end">
        <input asp-for="Name" class="form-control" />
        <span asp-validation-for="Name"></span>
        <span class="hint">@T["The name shown in lists."]</span>
    </div>
</div>
<div class="ocat-limited-wrapper">
    <label asp-for="Days" class="ocat-label">@T["Days"]</label>
    <div class="ocat-limited">
        <input asp-for="Days" type="number" min="0" class="form-control" />
        <span asp-validation-for="Days"></span>
    </div>
</div>
```

- Use the limited row for a short field: a number, date, time, amount or code, or a select of a few short fixed
  choices. Its validation and hint go inside `ocat-limited`.
- Every other field fills `ocat-end`, including every multi-select and every select of record names (teams, workers,
  shifts, pay codes, bank accounts...): the data decides their length.
- Pair the parts: `ocat-limited` only in an `ocat-limited-wrapper`; `ocat-end`, `ocat-end-offset` and `ocat-start`
  only in an `ocat-wrapper`. Put one part on each element, never `ocat-end ocat-limited-wrapper` or
  `form-control ocat-limited`.
- A control inside a sentence or an input group takes Bootstrap's `w-auto`. Add `mw-100` on a select,
  `flex-grow-0` in an input group, and `flex-wrap` on its `d-flex` row so it wraps at phone width.
- A field in a table cell fills its cell; give its column header `text-nowrap` so the column keeps the header's width.
  `w-auto` there gives a number or text box the browser's default width (about 170px) and widens the table.
- Give every field a name: `asp-for` on both the label and the field, `for` and `id` when the field has an id of its own or
  its row is repeated, or `aria-label="@T["..."]"` when the page shows the name another way, such as a table's column header.
  A placeholder doesn't count. Show a value that can't change as one `<input asp-for="..." readonly />`.
- Label a group of controls (checkboxes, one input per weekday) with `<span class="ocat-label" id="...">` and put
  `role="group" aria-labelledby="..."` (`role="radiogroup"` for radio buttons) on its `ocat-wrapper`. The group's own inputs may share a line inside
  `ocat-end`; separate fields never do.
- `tests/js/lint/form-fields-take-their-width-from-the-theme.test.js` fails on an inline field width, a mixed or
  mismatched row part. Check the form with the horizontal layout on and off, and at phone width.

## The markup

The bar replaces the old `ocat-wrapper` / `ocat-end-offset` button row at the end of the form:

```cshtml
<form asp-action="Edit" method="post" class="no-multisubmit">
    @Html.ValidationSummary()
    @await DisplayAsync(Model.Editor)

    <div class="action-bar-bottom">
        <button class="btn btn-primary" type="submit">@T["Save"]</button>
        <a class="btn btn-secondary cancel" role="button" asp-action="Index">@T["Cancel"]</a>
    </div>
</form>
```

Not this:

```cshtml
    <div class="ocat-wrapper">
        <div class="ocat-end-offset">
            <button class="btn btn-primary" type="submit">@T["Save"]</button>
            <a class="btn btn-secondary cancel" role="button" asp-action="Index">@T["Cancel"]</a>
        </div>
    </div>
</form>
```

Rules:

- Put the buttons straight in the bar. Do not wrap them in `ocat-wrapper`, `ocat-end-offset`, `d-flex gap-2` or
  `mb-3` divs, and do not add `mt-*`/`ms-*`/`mb-1` spacing: the bar lays them out and clears their margins. A
  `btn-group` (a split **Save** button with "and continue") and an `input-group` (a date input with its button) are
  fine as direct children.
- Order the buttons as before: the main action first (`btn-primary`), then the other actions, then **Cancel** or
  **Back**.
- Mark destructive and rarely used actions with `action-bar-secondary`, as Orchard Core does for **Delete** and
  **Preview**. Never mark the main action or **Cancel**.
- Keep one bar per page. Razor branches (`@if (readOnly) { ... } else { ... }`) that each render one bar are fine.
- Text that sat under the buttons (a hint, a "not set up" warning) moves above the bar, in its own
  `ocat-wrapper` / `ocat-end-offset` row, because the bar only holds buttons.
- A bar that a script hides and shows (`element.style.display = 'none'`, then `''`) keeps working: the theme's
  `display: flex` comes back when the inline style is cleared. Keep the element's `id` when the script uses it.
- A view with no form, whose only button ends the page (a "Done" link after showing a new API key), uses the bar
  too.

## When a form keeps its buttons inline

The bar is for the page's own form. These keep their buttons where they are:

- **Modals.** A bar fixed to the bottom of the page is wrong inside a modal: use the `modal-footer`. When a partial
  renders both on a full page and in a modal (the calendar event forms), branch on the modal flag and render the
  bar only on the full page; a local Razor function renders the shared buttons once:

  ```cshtml
  @{
      void EventActions()
      {
          <button class="btn btn-primary" type="submit">@T["Save"]</button>
          <button class="btn btn-danger action-bar-secondary" type="submit" formaction="...">@T["Delete"]</button>
      }
  }

  @if (modal)
  {
      <div class="ocat-wrapper">
          <div class="ocat-end-offset">
              @{ EventActions(); }
              <button type="button" class="btn btn-secondary" data-bs-dismiss="modal">@T["Close"]</button>
          </div>
      </div>
  }
  else
  {
      <div class="action-bar-bottom">
          @{ EventActions(); }
          <a class="btn btn-secondary cancel" role="button" asp-action="Index">@T["Back"]</a>
      </div>
  }
  ```

- **Sub-forms in a card, an accordion or a tab** that act on that part of the page only, such as "Generate codes"
  under a coupon or each step of Store Setup.
- **Admin list pages**: the search, the **Add** button and the list toolbar follow
  `.agents/skills/crestapps-admin-index-views`. Row actions stay in the row.
- **Filter and "Show" forms**, and status panels whose buttons act on a record at once (Confirm, Mark paid, Refund)
  on detail pages.
- **Storefront and customer pages** (cart, checkout, account, booking): the bar belongs to the admin theme only.

## Lists of things in a form

A list the form edits (rates, registrations, skill requirements, choices) gets **Add** and **Remove** buttons. Never
pre-create blank rows for the user to fill, or ask them to save to get more rows.

- Use the shared `crestapps-repeater` script of the Resources module:
  `<script asp-name="crestapps-repeater" at="Foot"></script>`, with the module's feature depending on
  `ResourcesConstants.Feature.Area`. Never copy a repeater script into a module view.
- Markup: a `data-repeater` section; its rows in `data-repeater-rows`; each `data-repeater-row` holds a hidden
  `<prefix>.Index` field with its key and a `data-repeater-remove` button; a `<template data-repeater-template>` row
  with `__KEY__` for the key; a `data-repeater-add` button labelled "Add <Thing>"; optional `data-repeater-table` and
  `data-repeater-empty` ("No rates yet.") shown with and without rows.
- Render the saved rows (key = index) and the template (key = `__KEY__`) from one partial.
- The script starts the pickers of a new row (`select.selectpicker` and `ItemSelector`); a view adds no script for them.
- The model binder reads the list from the `.Index` keys, so new keys need not be numbers and removed rows leave no
  gap. Drop incomplete rows on the server.
- Contract, Razor example and script events: the "Repeater" section of
  `src/CrestApps.Docs/docs/modules/resources.md`. Example: `src/Modules/CrestApps.OrchardCore.Payroll/Views/EmployerRegistrations.Edit.cshtml`.

## Checks

- `tests/js/lint/admin-forms-use-action-bar.test.js` fails when a module view ends a form with an
  `ocat-wrapper` / `ocat-end-offset` row of buttons outside a card, an accordion or a modal. Run it with
  `npx vitest run tests/js/lint`.
- Open the page in the admin: the buttons sit in the bar at the bottom, and the last field scrolls clear of it.
  Switch **Actions layout** to **Menu** and check that the secondary buttons move into the ellipsis menu. Check a
  phone-width window too.
- Never put `data-url-af="RemoveUrl"` on a button with a `formaction` or `asp-action` of its own: after the question the dialog posts the form to the form's address, so Delete saves. Use a link that posts to its own address: `<a role="button" asp-action="Delete" asp-route-id="..." data-url-af="RemoveUrl UnsafeUrl" data-title="..." data-message="...">`. Pass names as they are (`@T["Delete {0}?", name]`).
- Enter in a one-line field presses the first submit button of the form, in page order, and that must be **Save**. A button in a card that does something else and needs nothing from the fields ("New secret", "Test the connection") submits an empty form of its own: `form="webhook-new-secret"` and its `formaction` on the button, and `<form method="post" id="webhook-new-secret" class="no-multisubmit"></form>` after the editor's form. When the page belongs to another module (site settings, a provider's card), put that form in `<zone Name="Footer">` in the card's own view. A posting link (`data-url-af="UnsafeUrl"`) isn't the same: a second press posts again, and Space doesn't press it. When the button needs the fields, as a decision needs its note, make the note a `<textarea>`. Orchard Core's content editor is an exception, because Enter on a published item presses **Unpublish** there. `tests/js/lint/enter-presses-save.test.js` guards this.
- Never put `@T["..."]` inside a quoted string of a script: an apostrophe, in English or in a translation, ends the string and stops the whole script. Write `@Json.Serialize(T["..."].Value)`, which is a complete string; fill in arguments with `.replace('{0}', () => value)`, because `.Value` drops them.
- Submit each button, including `formaction` ones and those that a script confirms first.
- Press Enter in every field too. When the form's first submit button isn't the safe one (**Send test** comes before **Send** and **Save draft** in a campaign) and the buttons need the form's fields, start the form with a hidden button that saves: `<button type="submit" name="submit" value="save" class="visually-hidden" tabindex="-1" aria-hidden="true">`. A field with a button of its own, such as the test's address, goes in a `data-enter-box` with it (`crestapps-browser`), and Enter there presses that button.

## Reference

- Orchard Core: `src/OrchardCore.Themes/TheAdmin/Assets/js/TheAdmin/actionBar.ts` and
  `Assets/scss/components/_action-bar.scss` (PR #19302); the "Edit page action bar" section of the Admin module
  docs.
- Simple page: `src/Modules/CrestApps.OrchardCore.AI/Views/Profiles/Edit.cshtml`.
- Secondary actions: `src/Modules/CrestApps.OrchardCore.Commerce.Webhooks/Views/WebhooksAdmin/Edit.cshtml`.
- Page and modal from one partial: `src/Modules/CrestApps.OrchardCore.Calendars/Views/CalendarEvents/_EditEventForm.cshtml`.
- Hint moved above the bar: `src/Modules/CrestApps.OrchardCore.AI/Views/ProfileWizard/Setup.cshtml`.
