# PSA accessibility and localization check (WP16-T07)

A WCAG 2.2 AA check of the admin pages the PSA work packages added, and the localization guards. This page records how
the check runs, what it found, what was fixed and what is left.

## Localization

Every string the PSA adds goes through `IStringLocalizer`, `IHtmlLocalizer`, `IViewLocalizer` or `LocalizationSource`.
The guards pass on the WP16 branch:

- `ViewLocalizerFormatArgumentsArchitectureTests`: no `T["..."]` with arguments read through `.Value` in a view.
- `LocalizationSourceJsonIgnoreArchitectureTests`: every `LocalizationSource` property of a stored model is
  `[JsonIgnore]`.

## How the accessibility check runs

The repository has no axe engine, and WP16 does not add one (no new third-party test dependency). The check is
`ProfessionalServicesAccessibilityTests` in `tests/CrestApps.OrchardCore.ProfessionalServices.PlaywrightTests`, which runs with the rest of the PSA
Playwright suite on a site set up from the `ProfessionalServices` recipe:

```powershell
dotnet build tests/CrestApps.OrchardCore.ProfessionalServices.PlaywrightTests -c Release
$env:CRESTAPPS_PLAYWRIGHT_REQUIRED = 'true'
dotnet tests/CrestApps.OrchardCore.ProfessionalServices.PlaywrightTests/bin/Release/net11.0/CrestApps.OrchardCore.ProfessionalServices.PlaywrightTests.dll -class "*ProfessionalServicesAccessibilityTests"
```

For each page it signs in as the administrator, opens the page and runs a script in the browser that reports:

| Rule | WCAG 2.2 | What is checked |
| --- | --- | --- |
| `page-language` | 3.1.1 Language of Page | `<html lang>` is set |
| `one-h1`, `heading-order` | 1.3.1 Info and Relationships, 2.4.6 Headings and Labels | One visible `h1`; headings don't skip a level |
| `control-name` | 1.3.1, 3.3.2 Labels or Instructions, 4.1.2 Name, Role, Value | Every visible input, select and text area has a label, `aria-label`, `aria-labelledby` or title |
| `button-link-name` | 2.4.4 Link Purpose, 4.1.2 | Every visible button and link has text or an accessible name |
| `image-alt` | 1.1.1 Non-text Content | Every visible image has an `alt` attribute |
| `target-size` | 2.5.8 Target Size (Minimum), new in 2.2 | Every visible button is at least 24 × 24 CSS pixels |
| `tabindex` | 2.4.3 Focus Order | No positive `tabindex`, so focus follows the page order |
| `focus-visible` | 2.4.7 Focus Visible | The first 15 controls reached with the Tab key show an outline or shadow |
| `contrast` | 1.4.3 Contrast (Minimum) | Text against its first solid background: 4.5:1, or 3:1 for large text; disabled controls are left out |

Pages checked: PSA Get Started, PSA settings, tickets, ticket templates, recurring tickets, escalation chains,
agreements, projects, the resource planning board, allocations, time approvals, billing review, unbilled charges,
invoices, assets, expense reports, My Work expenses, the PSA KPIs report, RMM alerts, purchase orders, work orders, the
dispatch board and the client portal.

## Results

The first run failed on every page. All 23 pages pass now, with the upstream findings below reported in the test output
and kept out of the assertion.

### Fixed in this repository

| Finding | Page | Fix |
| --- | --- | --- |
| The PSA settings page answered 500 | PSA settings, and every other settings page | Accounting Sync's settings driver needs Orchard Core Secrets, and the `ProfessionalServices` recipe turned Accounting Sync on without it. Accounting Sync now depends on `OrchardCore.Secrets` (`AccountingSyncSettingsPageTests`). |
| `contrast`: the "50 to 85%" legend badge at 4.17:1 | Resource planning board | The legend badges and the board's load cells use the matching `text-*-emphasis` color on their `bg-*-subtle` background. |
| A button that never posts | Agreement editor (Activate, Suspend, Renew and the other moves), expense report (Delete Report), time settings (Delete, Turn Off) | Not a WCAG rule, found by the same run (W8). A `<button>` marked `data-url-af="RemoveUrl UnsafeUrl"` is stopped by TheAdmin and opens no dialog. Those controls are links now, and `tests/js/lint/admin-confirm-buttons-post.test.js` guards every view. |

### Upstream, not fixed here

Reported by the test as `upstream:` lines. They come from Orchard Core's admin theme or from third-party scripts.
They should be raised with those projects:

| Finding | Where it comes from |
| --- | --- |
| `button-link-name: button#navbarDropdown` | TheAdmin's user menu button in the top bar has an icon and no accessible name (every admin page). |
| `control-name: input#select-all` | The AdminList shape's select-all check box has no label (every admin list). |
| `page-language: html` | The front theme of a site set up from the `ProfessionalServices` recipe (TheTheme) leaves `lang` off `<html>` (client portal). |
| `contrast: a "Leaflet"` | The map library's attribution link, 3.64:1 (dispatch board). |

The script leaves out visually hidden controls (`.visually-hidden`, such as the admin list's hidden filter submit
button) for target size: nobody points at them. A submit input with no value counts as named "Submit", as browsers
name it.

## Left to check by hand

The script can't decide these. They were not checked in WP16 and are listed so a person can run them, with the keyboard
only, on a site set up from the `ProfessionalServices` recipe:

- **Keyboard access (2.1.1, 2.1.2).** Every list action, filter, bulk action and form on the pages above can be reached
  and used with Tab, Shift+Tab, Enter, Space and the arrow keys, with no keyboard trap; the admin list row menus (Menu
  row actions) open with Enter and close with Escape.
- **Focus order beyond the first 15 controls (2.4.3).** The order follows the page: the action bar, the list toolbar, the
  rows, then the pager; on edit pages, the fields in order, then the sticky bottom action bar.
- **Focus not obscured (2.4.11, new in 2.2).** The sticky `action-bar-bottom` doesn't cover a focused field near the
  bottom of a long edit page.
- **Dragging (2.5.7, new in 2.2).** The dispatch board and the resource planning board move work by dragging. Both have
  a way that needs no dragging (the visit page's Assign form; the planning board's Book Hours form, which W6 and
  `ResourcePlanningBoardTests` use); a person should confirm every drag on those boards has one.
- **Reflow and zoom (1.4.10, 1.4.4).** The boards and wide lists at 320 CSS pixels wide and at 200% zoom.
- **Status messages (4.1.3).** Notices after saving are announced by a screen reader.
