---
sidebar_label: Templated e-mails
title: Templated e-mails
description: "The shared templated e-mail sender in CrestApps.OrchardCore.Core: kinds of e-mail a site can write its own Liquid template of, grouped by the module that sends them, sources that keep those templates, the built e-mail as {{ Content }}, a layout per group, and sending in the recipient's culture."
---

A module that sends people e-mails of a kind (an inspection's *booked*, an order's confirmation) builds the e-mail in code and lets the site write over it in Liquid. `CrestApps.OrchardCore.Core` holds the shared pieces; Commerce renders its templates through them.

| Piece | Holds |
| --- | --- |
| `CrestApps.OrchardCore.Emails` (Abstractions) | `TemplatedEmail`, `TemplatedEmailContent`, `TemplatedEmailContext`, `TemplatedEmailMessage`, `TemplatedEmailTemplate`, `TemplatedEmailOverride`, `TemplatedEmailKind`, `TemplatedEmailOptions`, `TemplatedEmailCulture`, `ITemplatedEmailSender`, `ITemplatedEmailTemplates`, `ITemplatedEmailTemplateSource` and `AddTemplatedEmailKind` |
| `CrestApps.OrchardCore.Core.Emails` (Core) | `TemplatedEmailSender`, `LiquidTemplatedEmailTemplates`, `AddTemplatedEmails()` and `AddTemplatedEmailTemplateSource<T>()` |
| `CrestApps.OrchardCore.Core.Liquid` (Core) | `LiquidModelValues`: a record as the plain values Liquid reads |

## Sending

```csharp
await sender.SendAsync(
    new TemplatedEmail
    {
        Kind = "inspection-booked",
        To = requester.Email,
        Models = new Dictionary<string, object> { ["Inspection"] = inspection },
        Culture = requester.Culture,
        Reference = inspection.Number,
    },
    async cancellationToken => new TemplatedEmailContent
    {
        Subject = S["We got your request"],
        Html = await RenderAsync(inspection, cancellationToken),
        Values = new Dictionary<string, string> { ["InspectionUrl"] = url },
    });
```

The sender builds the content in the e-mail's culture, passes an e-mail with a kind through `ITemplatedEmailTemplates`, and sends it with Orchard Core's e-mail service when the Email feature is on. It returns whether the e-mail went; a send that fails is logged and never throws, so a mail server that's down never undoes what the e-mail is about. `CanSend` says whether the site can send e-mail at all.

### Sending an e-mail that must not be lost

`ITemplatedEmailSender` tries once. For an e-mail a person waits for (a confirmation link, a requester notice), use `ITemplatedEmailOutbox` instead: depend on the **E-mail Outbox** feature (`TemplatedEmailOutboxConstants.Feature`, `CrestApps.OrchardCore.EmailOutbox`, enabled by the features that send through it) and call `SendAsync` with the same arguments. Don't call `AddTemplatedEmailOutbox()` from your own feature: only the E-mail Outbox feature registers the outbox, because Orchard Core gives each type one feature in a map the whole host shares and lets a data migration belong to only one, so a second feature registering the outbox's migration takes down the tenant that starts it after the first. The outbox renders the e-mail once with the site's template for its kind, stores it in the caller's unit of work and tries it at once; when the e-mail service does not take it, a background task tries again after 5 minutes, 15 minutes, an hour, 4 hours and 12 hours, then gives it up. `TemplatedEmail.Source` (a `RecordRef`) and `Properties` travel with the stored e-mail, and an `ITemplatedEmailOutboxObserver` (`AddTemplatedEmailOutboxObserver<T>()`) hears when an e-mail is delivered, retried or given up. Return `null` from the build function to skip the e-mail. The first try happens before the caller commits, so send once the change the e-mail is about is sure to commit. For privacy erasure, `ITemplatedEmailOutboxStore` deletes stored e-mails by source or by recipient. Sent and given-up e-mails are removed after 30 days. Tickets and Mailing Lists send through it.

## Kinds, groups and sources

A module lists the kinds of e-mail a site can write over, in a group named after it:

```csharp
services
    .AddTemplatedEmailKind("Inspections", "inspection-booked", LocalizationSource.Create<Startup>("Inspection booked"), LocalizationSource.Create<Startup>("{{ InspectionUrl }}: the link to the inspection"))
    .AddTemplatedEmailTemplateSource<InspectionEmailTemplateSource>();
```

The module keeps the site's templates where it likes, such as its settings, and returns them from its `ITemplatedEmailTemplateSource`: the kind's template when it's on, the group's layout and any values every template of the group reads. `LiquidTemplatedEmailTemplates` asks the sources in turn and renders what the first one that knows the kind gives; a kind no source knows goes as built.

In a template the built HTML is `{{ Content }}`, the subject `{{ Subject }}`, the site's name `{{ SiteName }}`, each model by its name with its properties as written (`{{ Inspection.Number }}`), and each value by its name. A template's body replaces the built HTML, and the text part follows it; a layout goes around the HTML. Templates render with restricted Liquid: they read only these values, never Orchard's request, user or site objects, and need no Liquid feature. Dates show in the site's (or the user's) time zone and culture: `date`, `format_date` and `local` move a stored UTC time there, and `t` localizes a text with its arguments. Fluid's standard filters are kept; a template that uses any other filter is refused when it is saved. A template that doesn't parse or fails to render gives the built e-mail.

## Editing a module's templates

A module whose site templates live in its settings uses the shared editor rather than writing its own: its settings driver fills a `TemplatedEmailTemplatesEditorViewModel` with `TemplatedEmailTemplatesEditor.Build` (one template per kind of its group, and the layout), renders the `TemplatedEmailTemplatesEditor` shape (Resources), and reads it back with `TemplatedEmailTemplatesEditor.Apply`, which keeps the templates of kinds no feature registers now and reports each part that can't be used by its field name. Tickets edits its requester messages this way (**Settings** → **Service Desk**, **Notification templates**).

## Commerce

`ICommerceEmailSender` and `ICommerceEmailTemplates` keep their signatures, so the store's call sites don't change. `CommerceEmailSender` sends through Orchard Core's e-mail service itself, since it also carries copies, blind copies, attachments and a result with the reason a send failed, which `TemplatedEmailSender` doesn't yet; `LiquidCommerceEmailTemplates` renders the store's templates of `OrderEmailTemplateSettings` (**Settings** → **Commerce** → **Emails**) through `LiquidTemplatedEmailTemplates` with `CommerceEmailTemplateSource`, which adds `{{ StoreName }}`. The store's layout only wraps commerce e-mails.
