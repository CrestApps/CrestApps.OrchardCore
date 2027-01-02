---
sidebar_label: Resources
sidebar_position: 5
title: Resources
description: Extends the Resources module with additional reusable scripts and stylesheets.
user_manual: user-manual/administration/recipes
---

| | |
| --- | --- |
| **Feature Name** | CrestApps Resources |
| **Feature ID** | `CrestApps.OrchardCore.Resources` |


<YouTube video="site-wizard-recipes" title="Video overview of wizards, recipes and shared resources" />

Provides shared resources and libraries used by various CrestApps modules.

## Overview

This module provides shared frontend resources (CSS and JavaScript) that are used by other CrestApps modules. It acts as a central resource library, ensuring consistent styling and behavior across the CrestApps module ecosystem.

Other CrestApps modules declare a dependency on this feature to leverage common scripts and stylesheets without duplicating assets.

## Shared libraries

This feature registers reusable Orchard resource-manager assets that can be consumed by other CrestApps modules.

Current shared libraries include:

- `intl-tel-input` script and stylesheet resources, backed by local copied assets with CDN fallbacks
- `fullcalendar`, `fullcalendar-locales` and `fullcalendar-theme` scripts: [FullCalendar](https://fullcalendar.io/) 7 (MIT), the day, week, month and list calendar the Calendars module uses, with its translations and its classic theme, plus the `fullcalendar`, `fullcalendar-theme` and `fullcalendar-palette` stylesheets it needs. Local copied assets with CDN fallbacks; the scripts are served minified unless resource debug mode is on.

## Named script resources

The feature also registers reusable scripts that other modules can require by name with the `<script asp-name="...">` tag helper (or the Liquid `{% script %}` tag). Because they are registered here, any module that depends on the **CrestApps Resources** feature can use them without shipping its own copy.

| Resource name | Depends on | Description |
| --- | --- | --- |
| `flatpickr` | – | The [Flatpickr](https://flatpickr.js.org/) date/time picker (script and matching `flatpickr` style). |
| `flatpickr-culture` | `flatpickr` | Exposes `flatpickrCulture.createLocalizedDateConfig` / `createLocalizedDateTimeConfig` helpers that translate .NET culture date/time patterns into Flatpickr configuration. |
| `list-management-ui` | – | Select-all / row-selection behavior for admin list tables. A bulk action, or a row button with `data-list-prompt="Action"`, that a modal inside the list's form names in `data-list-action-prompt` (space-separated actions) opens that modal first; its fields post with the form, and its `data-list-action-prompt-ok` button runs the action once they are valid. |
| `item-selector` | – | A reusable item selector widget (script and style). The style also gives every `bootstrap-select` picker of the page a visible focus ring. |
| `crestapps-session` | – | Notices that the person's session ended while a page stays open, described below. |
| `chat-session` | `crestapps-session` | Ties the AI chats on a page to the person's session, described below. |
| `collapsible-panel` | – | Toggle behavior for collapsible admin panels. |
| `date-range-picker` | `flatpickr`, `flatpickr-culture` | A reusable date-range dropdown described below. |
| `crestapps-repeater` | – | **Add** and **Remove** buttons for the rows of a list edited in a form, described below. |
| `invalid-field` | – | Shows a field the browser refuses when its tab, collapsed panel or `<details>` is closed, described [below](#fields-in-closed-tabs). |
| `file-drop` | – | The file picker of the `FileDropInput` shape, described below (script and `file-drop` style). |
| `signature-pad` | – | The signature pad of the `SignaturePad` shape, described below. Its functions are also `window.CrestAppsSignaturePad`. |
| `email-html-editor` | – | The editor and live preview of the `EmailHtmlEditor` shape, described below (script and `email-html-editor` style). It sets up Orchard Core's `monaco` editor itself. |
| `fullcalendar` | – | [FullCalendar](https://fullcalendar.io/) 7 global build (`FullCalendar.Calendar`), with the day grid, time grid, list, multi-month and interaction plugins. |
| `fullcalendar-locales` | `fullcalendar` | Every FullCalendar translation; pass the page culture as the calendar's `locale`. |
| `fullcalendar-theme` | `fullcalendar` | The FullCalendar classic theme. FullCalendar 7 draws nothing without a theme; pair it with the `fullcalendar-theme` and `fullcalendar-palette` styles. |

## Fields in closed tabs

A browser checks a form before it posts it. When it refuses a field that is in a tab or a panel the person has not opened, it has nowhere to show its message, so **Save** seems to do nothing. `invalid-field` opens the tab, the collapsed panel or the `<details>` first, then puts the cursor in the field with the browser's message. It needs no markup:

```html
<script asp-name="invalid-field" at="Foot"></script>
```

Add it to a page whose form has required fields or limits on more than one tab. The AI profile editor uses it.

## Fields of a form

`crestapps-browser` also binds these attributes, so a page needs no script of its own for them:

| Attribute | On | What it does |
| --- | --- | --- |
| `data-shows` | A `<select>` with an `id` | Shows the elements of the chosen option and hides the others. |
| `data-shown-by`, `data-shown-for` | The elements | The `id` of the select, and the option values, separated by spaces, that show the element. A hidden field is still posted. |
| `data-fields-of` | An element outside a form, such as a sidebar card | Its fields belong to the form with this `id`, also those a picker adds later. |
| `data-technical-name-of` | The input of a technical name | Fills it from the field with this `id` as the person types. Needs the `technical-name-generator` script. |

## Session notice

A page that asks the server for something on its own goes on asking after the person's session ended. The `SessionNotice` view component and the `crestapps-session` script stop it and tell the person:

```html
@await Component.InvokeAsync("SessionNotice")
```

Render it on every page whose script repeats a request or keeps a SignalR connection, and depend on the **CrestApps Resources** feature. It is written once per page, and only for a signed-in person. The notice says that the session ended, or that somebody else signed in. It is announced to screen readers, takes its own room above the page's content, and links to the sign-in page on a new tab.

The script exposes `window.crestAppsSession`:

| Member | What it does |
| --- | --- |
| `fetch(url, init)` | Sends a request of the page. A refusal (400, 401, 403 or a redirect) is checked with the server; once the session ended, it answers 401 without sending anything. |
| `check()` | Asks the server whether the session goes on. Call it when a connection drops. |
| `isEnded()` | Whether the session ended. |
| `onEnded(handler)`, `onResumed(handler)` | Stop and start what the page repeats. |
| `followConnection(connection, start)` | Stops a SignalR connection with the session and calls `start` after the person signed in. Also calls it, every 30 seconds until it connects, when the connection closed for good while the session goes on. Returns the function that starts it the first time. |
| `trackActivity(element, events)` | Counts the person's typing in an element as activity, reported at most every 15 seconds. |
| `guardForm(form)` | Keeps a form on the page when it is sent after the session ended. |
| `guardSend(input, button)` | The same for a box whose text a script sends on Enter or a click, such as a chat's. |

Markup does the common cases: `data-session-activity` on an element counts typing in it as activity (or the events it names, such as `data-session-activity="input pointerdown"`), and `data-session-guard` on a form guards it.

The page itself asks once a minute whether the session goes on, every 10 seconds while it gets no answer, every 30 seconds once the session ended, and when the person comes back to the page or the network returns.

The `chat-session` script does all of this for the AI chats on a page. Render it with the notice, for a signed-in person, on a page with a chat.

A script built with the asset pipeline imports `pageSession` from `Assets/js/session/page-session.js` of the Resources module, which also works on a page without the notice.

## Date range picker

`date-range-picker` enhances two machine-formatted date/time inputs (a "from" and a "to") with a single Bootstrap dropdown that offers common presets grouped into **Relative days** (Today, Yesterday, Last 7 Days, Last 30 Days, Last 90 Days), **Calendar periods** (This Week, Last Week, This Month, Last Month, This Quarter, Last Quarter, This Year, Last Year), and **Rolling months** (Last 3 Months, Last 6 Months, Last 12 Months), a **Custom range** (two Flatpickr date-time inputs), and single **On or before** / **On or after** date-time bounds. The dropdown button always shows the current selection as readable text (for example, _From Jan 1, 2026 to Jan 31, 2026_).

When a user opens an empty custom or single-bound panel, the picker seeds it with today's local date. Lower-bound inputs default to `00:00`; upper-bound inputs default to `23:59`.

Although it was introduced for the [Reports](reports.md) module, it is a general-purpose resource and can be used anywhere. It is purely client-side: it reads and writes the two underlying inputs, so the surrounding form submits their values unchanged.

### Rendering with the view component (recommended)

The Resources feature ships a `DateRangePicker` view component that renders the full markup contract for you (including the required script/style resources), so you only supply the two field names and their current values:

```cshtml
@await Component.InvokeAsync("DateRangePicker", new
{
    fromName = Html.NameFor(m => m.From),
    toName = Html.NameFor(m => m.To),
    fromId = Html.IdFor(m => m.From),
    toId = Html.IdFor(m => m.To),
    from = Model.From,
    to = Model.To,
    selectedRangeName = Html.NameFor(m => m.Range),
    selectedRange = Model.Range,
    label = T["Date range"].Value,
})
```

| Parameter | Purpose |
| --- | --- |
| `fromName` / `toName` | **Required.** The form field names posted for the lower and upper bounds. |
| `fromId` / `toId` | Optional HTML ids. Default to values derived from the field names. |
| `from` / `to` | Optional `DateTime?` initial values. |
| `selectedRangeName` | Optional form field name used to persist the selected preset key (for example `last30` or `custom`). Bind it to a `string` property so the picker restores the same option after the form is submitted; when omitted the picker falls back to the Custom option whenever initial values are present. |
| `selectedRange` | Optional initial selected preset key (the current value of the `selectedRangeName` field). |
| `label` | Optional label rendered above the control. |
| `labelCssClass` | Optional CSS classes for the label element (defaults to `form-label`). Use `form-label form-label-sm mb-1` for dense filter forms. |
| `placeholder` | Optional toggle placeholder shown when nothing is selected (defaults to _Select range_). |
| `wrapperCssClass` | Optional CSS classes for the root element (defaults to `col p-1`). |
| `toggleCssClass` | Optional CSS classes for the dropdown toggle button (defaults to `form-select`). Use `form-select form-select-sm` for dense filter forms. |

The bound fields should be `DateTime?` so the machine format (`yyyy-MM-ddTHH:mm`) round-trips through model binding.

### Persisting the selected option

The picker enhances two raw from/to date inputs, so on its own it cannot tell whether a reloaded range came from a preset (for example _Last 30 Days_) or a hand-picked custom range — it would default to **Custom range** every time the page reloads. To keep the originally chosen option selected, bind `selectedRangeName` to a `string` property and echo it back through `selectedRange`. The picker writes the current preset key into a hidden input on every change, the form submits it alongside the dates, and the option is restored on reload. For paginated list filters, also add the key to your driver's route values (next to the from/to values) so it survives page navigation. Named presets keep the exact stored range that was filtered — they are **not** recomputed on reload — while the label still shows the preset name.

### Requiring the resource manually

If you render the markup yourself instead of using the view component, require the resources:

```html
<style asp-name="flatpickr"></style>
<script asp-name="flatpickr" at="Foot"></script>
<script asp-name="flatpickr-culture" at="Foot"></script>
<script asp-name="date-range-picker" at="Foot"></script>
```

### Markup contract

The script auto-initializes every element with a `data-date-range-picker` attribute. The expected structure is:

| Selector | Purpose |
| --- | --- |
| `[data-date-range-picker]` | Root element. Reads `data-week-start` (0=Sunday .. 6=Saturday), `data-date-pattern`, `data-time-pattern`, the previously selected preset key `data-drp-initial`, and the localized `data-prior-label`, `data-after-label`, `data-from-word`, `data-to-word` words. |
| `[data-drp-toggle]` | The dropdown toggle button. |
| `[data-drp-label]` | A child of the toggle; its text is replaced with the current selection. Its `data-placeholder` is shown when nothing is selected. |
| `[data-drp-selected]` | Optional hidden input; the script writes the selected preset key into it so it round-trips with the form. |
| `input[type=radio][data-drp-range]` | One radio per option; the `value` is the preset key (`today`, `yesterday`, `last7`, `last30`, `last90`, `thisWeek`, `lastWeek`, `thisMonth`, `lastMonth`, `last3Months`, `last6Months`, `last12Months`, `thisQuarter`, `lastQuarter`, `thisYear`, `lastYear`, `custom`, `prior`, `after`). |
| `[data-drp-panel="custom"]` | Panel holding the custom inputs `[data-drp-from]` and `[data-drp-to]` — the real submit inputs. |
| `[data-drp-panel="prior"]` | Panel with a single `[data-drp-prior-date]` date-time input; choosing a value sets only the **to** input (on or before). |
| `[data-drp-panel="after"]` | Panel with a single `[data-drp-after-date]` date-time input; choosing a value sets only the **from** input (on or after). |

Presets are computed in the browser using the supplied first day of the week; the resulting range is written into the from/to inputs and the surrounding form submits them. The `DateRangePicker` view component renders this exact contract; see its `Views/Shared/Components/DateRangePicker/Default.cshtml` view for a complete, localized example.

## Repeater

`crestapps-repeater` gives a list of things edited in a form (rates, registrations, skill requirements) **Add** and **Remove** buttons, so an editor never draws blank rows for the user to fill or asks them to save to get more. It has no dependencies and binds every `[data-repeater]` on the page once, however many views of one editor include it. Payroll's employer editors, Contact Center's queue and agent entitlement editors, the agreement editor's entitlements, coverage rules, recurring lines and milestones, approval policy stages and their rules, recurring plans' usage charges and tiers, project phases and budget lines, template tasks, task dependencies, staff teams, capacity profile shifts, and the service desk's ticket template child tickets, escalation steps, approval steps, change risk questions and asset type attributes and meters use it. The template of a repeater nested in a row writes `__NESTED_KEY__` where its own rows' keys go: adding the outer row gives `__KEY__` the outer row's key, then hands the nested repeater `__KEY__` for its rows and binds it. No script is needed.

### Markup contract

| Attribute | On | Purpose |
| --- | --- | --- |
| `data-repeater` | The section | Holds one list. A repeater nested in a row of another one is its own. |
| `data-repeater-rows` | A `tbody` or any element | Where the rows live. |
| `data-repeater-row` | Each row | One item. It carries the hidden `<prefix>.Index` field with the row's key. |
| `data-repeater-template` | A `<template>` in the section | One blank row, with `__KEY__` wherever the row's key goes. |
| `data-repeater-add` | A button | Adds a row from the template with a new key, focuses its first field and starts its pickers. |
| `data-repeater-remove` | A button in a row | Removes its row. |
| `data-repeater-max` | Optional, on the section | How many rows the list may have. **Add** is hidden while it has that many. |
| `data-repeater-table` | Optional | Shown only while there are rows, such as the table around the rows. |
| `data-repeater-empty` | Optional | Shown only while there are no rows, such as "No rates yet." |
| `data-repeater-title-source` | Optional select in a row | The text of its chosen option names the row. |
| `data-repeater-title` | Optional element in a row | Shows that name, or its `data-repeater-title-empty` text while nothing is chosen. |

Render the saved rows and the template from one partial, so a new row never misses a field a saved row has. Write `hidden` on the table and the empty text to match the saved rows, so the page draws right before the script runs. Give the table's `table-responsive` frame `position-relative`: a `visually-hidden` header is positioned, and without it a table wider than its frame makes the whole page scroll sideways.

```cshtml
@model RatesViewModel   @* public List<RateRow> Rates { get; set; } = []; *@
@{
    var prefix = Html.NameFor(m => m.Rates).ToString();
    var templateRow = new RateRowEditor(prefix, "__KEY__", new RateRow());
}

<div data-repeater>
    <div class="table-responsive position-relative" data-repeater-table hidden="@(Model.Rates.Count == 0)">
        <table class="table table-sm align-middle">
            <thead>
                <tr>
                    <th scope="col" class="text-nowrap">@T["Rate"]</th>
                    <th scope="col"><span class="visually-hidden">@T["Actions"]</span></th>
                </tr>
            </thead>
            <tbody data-repeater-rows>
                @for (var i = 0; i < Model.Rates.Count; i++)
                {
                    <partial name="_RateRow" model="new RateRowEditor(prefix, i.ToString(CultureInfo.InvariantCulture), Model.Rates[i])" />
                }
            </tbody>
        </table>
    </div>
    <p class="text-muted" data-repeater-empty hidden="@(Model.Rates.Count > 0)">@T["No rates yet."]</p>

    <template data-repeater-template>
        <partial name="_RateRow" model="templateRow" />
    </template>

    <button type="button" class="btn btn-sm btn-secondary" data-repeater-add><i class="fa-solid fa-plus" aria-hidden="true"></i> @T["Add Rate"]</button>
</div>

<script asp-name="crestapps-repeater" at="Foot"></script>
```

`_RateRow.cshtml` (`RateRowEditor` is the view's own record of `Prefix`, `Key` and `Row`):

```cshtml
@model RateRowEditor
@{
    var name = Model.Prefix + "[" + Model.Key + "].";
}

<tr data-repeater-row>
    <td>
        <input type="hidden" name="@(Model.Prefix).Index" value="@Model.Key" />
        <input type="number" step="any" name="@(name)Rate" value="@Model.Row.Rate?.ToString(CultureInfo.InvariantCulture)" class="form-control form-control-sm" aria-label="@T["Rate"]" />
    </td>
    <td class="text-end">
        <button type="button" class="btn btn-sm btn-outline-danger" data-repeater-remove title="@T["Remove"]" aria-label="@T["Remove"]"><i class="fa-solid fa-trash" aria-hidden="true"></i></button>
    </td>
</tr>
```

### How the post binds

ASP.NET Core's model binder reads a list from the keys in its `<prefix>.Index` fields: for each `Rates.Index` value `k` it binds `Rates[k].Rate` and the rest. Keys need not be numbers or in order, so a new row's key (`n` and a random suffix) never collides with a saved row's index, and a removed row leaves no gap the binder stops at. The list binds in the order of its rows on the page, and to an empty list when every row is removed: validate and drop incomplete rows on the server, as a blank row is still a row.

### Script API

- `crestapps:repeater-added` and `crestapps:repeater-removed` bubble from the section after a row is added or removed, with the row in `event.detail.row`. The pickers of a new row (`select.selectpicker` and the `ItemSelector` component) are already started by then, so an editor adds no script for them; use the event for anything else a new row needs.
- `window.crestAppsRepeater.init(root)` binds the repeaters in content added to the page later.

## Signature pad

The `SignaturePad` shape renders a box the signer draws their signature in with a finger, a pen or the mouse, with a **Clear** button. The drawing posts with the form under the input's name as a PNG data URL; without script, the box stays hidden and a note says signing needs JavaScript. A page that adds a pad later calls `CrestAppsSignaturePad.initSignaturePads(element)`, and the control raises a bubbling `signature:change` event when the drawing changes. Waivers' signing page and Surveys' signature question use it.

```cshtml
@await DisplayAsync(await New.SignaturePad(InputName: "DrawnSignature", Label: T["Draw your signature"].Value))
```

| Property | Description |
| --- | --- |
| `InputName` | The name the drawing posts under. Required. |
| `InputId` | The hidden input's id. Defaults to the name with dots replaced by underscores. |
| `Value` | A drawing kept from an earlier post, put back on the pad. |
| `Label` | The pad's accessible name. |
| `Height` | The pad's height in pixels, from 80 to 400; 150 by default. |
| `DescribedBy`, `Invalid` | The pad's `aria-describedby`, and whether it is marked invalid. |

## File drop input

The `FileDropInput` shape renders a file picker that takes files dropped on it or pasted into it, as well as picked with the browse dialog. The files of each drop or pick add up instead of replacing the ones already chosen, a file chosen twice is kept once, and each chosen file is listed with its size and a button that removes it. The files stay in the form's own file input, so the form posts them under the input's name as it would with a plain `<input type="file">`; without script, or in a browser that can't set an input's files, the plain input shows. The colors come from Bootstrap's variables, so the zone follows the light and dark themes.

```cshtml
@await DisplayAsync(await New.FileDropInput(InputName: "files", InputId: "ticket-files", Target: "form"))
```

| Property | Description |
| --- | --- |
| `InputName` | The name the files post under. Required. |
| `InputId` | The input's id, for a `<label for>`. Defaults to the name with dots replaced by underscores. |
| `Multiple` | Whether several files may be chosen. Defaults to `true`; with `false` a new file replaces the chosen one. |
| `Accept` | The input's `accept` attribute (`.pdf,image/*`). Dropped and pasted files it doesn't match are left out, with a message. The server still checks each file. |
| `Compact` | A one-line zone, for composers such as a reply box. |
| `Target` | A CSS selector of the area around the picker that also takes drops and pastes, found with `closest()`: `form` lets a user drop files anywhere on a reply form, or paste a screenshot into its text box. |
| `Text`, `Hint`, `CssClass`, `Disabled` | The zone's text, a hint under it, extra classes, and a disabled picker. |

The script raises a `filedrop:change` event on the input, with the chosen files in `detail.files`, each time they change; `CrestAppsFileDrop.initializeAll(root)` enhances pickers added to the page later.

## E-mail HTML editor

The `EmailHtmlEditor` shape edits an HTML e-mail body with Liquid, such as a newsletter, and shows a live preview of the e-mail. The body is in Orchard Core's Monaco editor, in its Liquid language, which completes HTML and, while the Liquid feature is on, Liquid filters and tags. The preview is the e-mail as the owning module renders it, in a frame with an empty `sandbox`, so nothing in the e-mail runs script or reaches the admin page. A toolbar switches between **Code**, **Side by side** (the default on a wide screen) and **Preview**, and between **Desktop** and **Mobile** widths. The body posts with the form from a plain textarea under its name, which is all that shows without script; Monaco is read-only inside a disabled fieldset.

```cshtml
@await DisplayAsync(await New.EmailHtmlEditor(
    InputName: Html.NameFor(m => m.Body).ToString(),
    InputId: Html.IdFor(m => m.Body).ToString(),
    Value: Model.Body,
    PreviewUrl: Url.Action("Preview", "CampaignsAdmin", new { area = "CrestApps.OrchardCore.Marketing" }),
    PostFields: "Subject AudienceKind"))
```

| Property | Description |
| --- | --- |
| `InputName` | The name the body posts under. Required. |
| `InputId` | The textarea's id, for a `<label for>`. Defaults to the name with dots replaced by underscores. |
| `Value` | The body. |
| `PreviewUrl` | The owning module's preview endpoint. Without it, only the code editor shows. |
| `PostFields` | The names of other fields of the form to post with the body, separated by spaces, such as the subject. A change to one refreshes the preview. |
| `Rows`, `Disabled` | The textarea's rows (14 by default) and a disabled textarea. |

Only the owning module knows its e-mail's Liquid values, so it renders the preview. The script posts the body as `body`, the fields named in `PostFields` and the form's antiforgery token to `PreviewUrl`, 400 ms after the last change, and shows the answer to the latest change only. The endpoint answers JSON `{ "subject": "…", "html": "…" }`, or a `400` with `{ "errors": ["…"] }`, which shows above the preview. Render it the way the e-mails are rendered, for a made-up recipient rather than a real one, and check the caller's permission: see `CampaignsAdminController.Preview` in [Marketing](marketing.md#editing-and-previewing-the-e-mail).

## DOMPurify on a page with the AI chat

`dompurify` sets one `window.DOMPurify` for the page. On a page with the AI chat, `chat-output-guard` hardens that instance, so that a model's answer can't carry form elements, ids or data attributes, except the few the chat itself writes: every call to `DOMPurify.sanitize` on the page drops them, also a call your own script makes. A script that must keep them makes an instance of its own, which has none of the guard's rules and still removes scripts:

```js
const purify = DOMPurify(window);

element.innerHTML = purify.sanitize(html);
```

Never pass a model's answer to an instance of your own: the guard protects only the page's one.

## Record links

A record link is a typed link between two records of any modules: an incident and its problem, a ticket and an asset, a work order and the invoice it produced. The contracts are in `CrestApps.OrchardCore.Abstractions` (`CrestApps.OrchardCore.Records`), the store and the service in `CrestApps.OrchardCore.YesSql.Core` (`AddRecordLinks()`), and this feature owns the table (its own `RecordLinks` collection), so every module that links records shares one set of links.

A module registers the kinds it links with, with the inverse kind the other record reads:

```csharp
services.AddRecordLinkKind("Problem", "Incident", LocalizationSource.Create("Problem", typeof(Startup)), LocalizationSource.Create("Incident", typeof(Startup)));
services.AddRecordLinkKind("Related", "Related", LocalizationSource.Create("Related", typeof(Startup)));
```

`IRecordLinkService` keeps these rules:

| Rule | What it means |
| --- | --- |
| One link per pair and kind | Linking A to B as `Problem` twice stores one link; linking B to A as `Incident` is the same link. |
| The other end reads the inverse kind | `GetLinksAsync(B)` returns A with the kind `Incident` and `IsInverse` set. |
| The user must see both records | `LinkAsync`, `UnlinkAsync` and `GetLinksAsync` ask each record's `IRecordSource.CanViewAsync`; a link to a record the user may not see is not listed. Record sources that can tell more cheaply than reading summaries override `CanViewAsync` (tickets ask the ticket access service, content items `ViewContent`). |
| Registered kinds only | A kind nobody registered is refused, as is a link from a record to itself or to a kind without a source. |

`IRecordLinkStore` reads and writes links without permission checks, for migrations, recipes and a module's own copy of its links; `IRecordLinkObserver` (`AddRecordLinkObserver<T>()`) hears about links made and removed through the service.

The `RecordLinks` view component lists a record's links, with their kinds and the other records' titles and pages, for the user:

```cshtml
@await Component.InvokeAsync("RecordLinks", new { kind = "Ticket", id = Model.TicketId })
```

| Piece | Name | Requires |
| --- | --- | --- |
| Recipe step | `RecordLinks` with a `Links` array of `{ "From": "Kind:Id", "To": "Kind:Id", "Kind": "Problem" }`; unregistered kinds are refused | Recipes |
| Deployment step | **Record links** (all links) | Deployment; Manage every record link |
| Data source | **Record links** (`RecordLinks`): from, to, kind, who and when | Data Pipelines; Manage every record link |
| Workflow events | **Record Link Created**, **Record Link Removed**, filtered by link kind and record kind | Workflows |
| Workflow tasks | **Link Records**, **Unlink Records** (Liquid `Kind:Id` values, as the person the workflow runs for) | Workflows |

The **Manage every record link** permission (`ManageRecordLinks`) guards the export and the data source, which list links across every module.
