# CrestApps Resources

Extends the Resources module with additional reusable scripts and stylesheets.

## Features

| Feature | Id | Description |
| --- | --- | --- |
| CrestApps Resources | `CrestApps.OrchardCore.Resources` | Extends the Resources module with additional reusable scripts and stylesheets. |

Enable a feature under **Configuration > Features**, or with the `Feature` step of a recipe.

## Public form protection

Any form anyone may post (a ticket form, a newsletter sign-up) renders two shapes by name and checks the post on the server:

- `PublicFormTrap`: a hidden, off-screen input named `PublicFormTrap.FieldName` (`website`) that people never fill. A post with a value in it is dropped (`PublicFormTrap.IsTrapped`).
- `PublicFormChallenge`: the shape of each configured `IPublicFormChallenge` that implements `IPublicFormChallengeShape`, nothing when none is set up. With Orchard Core's **ReCaptcha** feature on and its keys set, this feature registers the ReCaptcha challenge, so the shape shows the ReCaptcha widget; the form calls `VerifyAsync` on every configured challenge.

Limit how often a visitor may post with an Orchard Core Rate Limits group on the action (`RateLimitGroupAttribute` and `RateLimitsOptions.AddGroupRateLimit`).

## Repeater

The `crestapps-repeater` script gives a list edited in a form **Add** and **Remove** buttons instead of pre-created blank rows: a `[data-repeater]` section with its rows in `[data-repeater-rows]`, each `[data-repeater-row]` carrying a hidden `<prefix>.Index` field, a `<template data-repeater-template>` row with `__KEY__` for the key, and `[data-repeater-add]`/`[data-repeater-remove]` buttons. It starts the pickers of a new row. Include it with `<script asp-name="crestapps-repeater" at="Foot"></script>`. See [Repeater](../../CrestApps.Docs/docs/modules/resources.md#repeater) for the markup contract, a Razor example and how the post binds.

## Admin list filters

The `CommerceAdminListFilters` shape (made with `IShapeFactory.CreateAdminListFiltersAsync`) renders the filters at the end of an admin list's toolbar, and the `crestapps-admin-list-filters` script (earlier named `commerce-admin-list`, which still works) submits the filter form when one changes. A theme overrides one list's filters with `CommerceAdminListFilters-{ListName}.cshtml`. They moved here from Commerce Foundation, so a module that is not part of commerce lists its records without depending on Commerce.

## Record links

Typed links between records of any modules (`IRecordLinkService`, kinds registered with `AddRecordLinkKind`), stored in this feature's `RecordLinks` collection, with the `RecordLinks` view component, a `RecordLinks` recipe step, a **Record links** deployment step and data source, and the **Record Link Created**/**Record Link Removed** workflow events and **Link Records**/**Unlink Records** tasks. See [Record links](../../CrestApps.Docs/docs/modules/resources.md#record-links).

## Documentation

See [Resources](../../CrestApps.Docs/docs/modules/resources.md) in the technical manual.
