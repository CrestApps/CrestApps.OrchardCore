---
name: crestapps-email-html-editor
description: >
  Puts the shared EmailHtmlEditor shape (CrestApps Resources) on an admin page that edits an HTML e-mail body with
  Liquid, such as a newsletter, a campaign or an e-mail template, so it gets Orchard Core's Monaco editor with HTML and
  Liquid completion and a live, sandboxed preview of the e-mail, and writes the owning module's preview endpoint that
  renders it. Covers the shape's properties, the endpoint's request and JSON answer, rendering for a made-up recipient
  through the same renderer as the real e-mails, permissions and antiforgery, the Liquid feature dependency, and what
  not to do (another textarea, code editor or preview frame, unsandboxed HTML, a real person's data). Use whenever a
  view edits an HTML e-mail body.
license: Apache-2.0
metadata:
  author: CrestApps Team
  version: "1.0"
---

# CrestApps e-mail HTML editor

The `EmailHtmlEditor` shape in **CrestApps Resources** (`src/Modules/CrestApps.OrchardCore.Resources/Views/EmailHtmlEditor.cshtml`,
script `Assets/js/email-html-editor.js`, style `Assets/css/email-html-editor.css`, resources `email-html-editor`) is the one
editor of an HTML e-mail body. Never write another `<textarea>` with a preview, another Monaco or CodeMirror set-up, or
another preview frame for an e-mail body. Marketing campaigns are the reference implementation
(`src/Modules/CrestApps.OrchardCore.Marketing`: `Views/CampaignEmail.Edit.cshtml`,
`Controllers/CampaignsAdminController.Preview`, `Services/CampaignService.RenderPreviewAsync`). The docs page is
`src/CrestApps.Docs/docs/modules/resources.md#e-mail-html-editor`.

## 1. Depend on what the shape needs

| What | Required | Why |
| --- | --- | --- |
| The `ResourcesConstants.Feature.Area` feature, and a project reference to `CrestApps.OrchardCore.Resources` with `PrivateAssets="none"` | Yes | The shape, its script and its style live there. |
| `OrchardCoreFeatureIds.Liquid` | When the body is Liquid | Orchard Core defines the `liquid-intellisense` resource only while its Liquid feature is on. The shape checks for it, so the editor still works without it, but with no Liquid completion. |

## 2. Render the shape in the view

```cshtml
@await DisplayAsync(await New.EmailHtmlEditor(
    InputName: Html.NameFor(m => m.Body).ToString(),
    InputId: Html.IdFor(m => m.Body).ToString(),
    Value: Model.Body,
    PreviewUrl: Url.Action("Preview", "MyAdmin", new { area = "My.Module" }),
    PostFields: $"{Html.NameFor(m => m.Subject)}",
    Rows: 14))
```

| Property | Required | Notes |
| --- | --- | --- |
| `InputName` | Yes | The body posts under it, from a plain textarea, so the form binds it as before. |
| `InputId` | No | For the `<label for>`; defaults to the name with dots replaced by underscores. |
| `Value` | No | The body. |
| `PreviewUrl` | No | Without it, only the code editor shows. |
| `PostFields` | No | Names of other form fields the preview needs (the subject, an audience), separated by spaces. A change to one refreshes the preview. |
| `Rows`, `Disabled` | No | The textarea's rows; a disabled textarea. Monaco is read-only inside a `<fieldset disabled>` too. |

Keep the validation `<span>` and the hints in the view, under the shape. The shape draws no card or fieldset, so it is
safe inside a card placed by a display driver (`tests/js/lint/admin-edit-views-place-cards.test.js`).

## 3. Write the preview endpoint in the owning module

Only the owning module knows the e-mail's Liquid values, so it renders the preview.

- `[HttpPost]` action on the module's admin controller. Authorize the same permission as the editor; the script posts
  the form's `__RequestVerificationToken`.
- It receives `body` and the fields named in `PostFields`, as form values.
- Check the Liquid first with `ILiquidTemplateManager.Validate(text, out var errors)`. Answer a bad template with
  `400` and `{ "errors": ["…"] }`, never a 500; catch a render-time exception the same way.
- Render through the **same method the real e-mails use** (Marketing: `CampaignService.RenderAsync`), so the preview
  is what is sent, unsubscribe footer included.
- Render for a **made-up recipient** (Marketing: `CampaignCustomer.Sample`, Alex Sample), never a real customer, member
  or user, and with a placeholder unsubscribe link (`#unsubscribe`) rather than a signed one per keystroke.
- A choice that only shapes the preview is a plain field of the form, named in `PostFields`, and not a field of the
  record: Marketing's **Preview as** (`PreviewAs`) renders for Alex Sample or for someone who gave no name, so a
  greeting written around a name can be checked before the e-mail is sent.
- Answer `{ "subject": "…", "html": "…" }` with `Json(...)`.

## 4. What the script does (do not repeat it)

- Monaco in its `liquid` language, with Orchard Core's `ConfigureLiquidIntellisense` once per page, following the
  admin theme (`data-bs-theme`), and the textarea kept in step for the form post.
- A debounced (400 ms) `POST` of the body and `PostFields`, aborting the request still running, showing only the latest
  answer, and errors above the preview.
- The HTML goes into an `<iframe sandbox="">` through the `srcdoc` property: no script runs, and nothing in the e-mail
  can reach the admin page or its cookies. Never put e-mail HTML into the admin page itself.
- **Code**, **Side by Side** (default on screens 992 px and wider) and **Preview** views, and **Desktop** / **Mobile**
  preview widths.

## 5. Checklist

- [ ] Feature dependency on Resources (and Liquid for Liquid bodies), project reference with `PrivateAssets="none"`.
- [ ] The view renders `New.EmailHtmlEditor(...)`; no other editor or preview markup.
- [ ] The preview endpoint authorizes, validates the Liquid, renders through the real e-mail renderer for a made-up
      recipient, and answers `{ subject, html }` or `400 { errors }`.
- [ ] Docs: the module's page says the body is edited with the shared editor and links
      `resources.md#e-mail-html-editor`.
