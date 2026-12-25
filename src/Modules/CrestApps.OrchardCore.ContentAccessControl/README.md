# Content Access Control

Enables you to control access to your content by assigning specific roles, ensuring only authorized users can view or manage items.

## Features

| Feature | Id | Description |
| --- | --- | --- |
| Content Access Control | `CrestApps.OrchardCore.ContentAccessControl` | Enables you to control access to your content by assigning specific roles, ensuring only authorized users can view or manage items. |

Enable a feature under **Configuration > Features**, or with the `Feature` step of a recipe.

A restricted item is refused to whoever isn't in its roles when they view, preview, clone, edit, publish or delete it, and it is left out of
list parts, taxonomy term pages, displayed content picker fields, the `list_items`, `list_count` and
`content_item_id` Liquid filters, query results, GraphQL lists and picker fields,
sitemaps, RSS feeds and the search results page; lists are filtered in their query, so their pages stay full. Its
search document carries its roles: rebuild the search indexes after enabling the feature. Search engines can't skip
an item, a query that pages itself (its own `LIMIT`) can return a short page, and Orchard's static Razor list helpers
can't be filtered (use `IContainerService` instead): see **Known gaps** in the documentation.

## Dependencies

Enabling a feature of this module enables the features it depends on:

- [`CrestApps.OrchardCore.Roles`](../CrestApps.OrchardCore.Roles/README.md)

## Documentation

See [Content Access Control Feature](../../CrestApps.Docs/docs/modules/content-access-control.md) in the technical manual.
