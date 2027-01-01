---
sidebar_label: Content Access Control
sidebar_position: 4
title: Content Access Control Feature
description: Role-based content access restrictions for Orchard Core content items.
user_manual:
  - user-manual/administration/content-access-control
---

| | |
| --- | --- |
| **Feature Name** | Content Access Control |
| **Feature ID** | `CrestApps.OrchardCore.ContentAccessControl` |

Provides a way to control who can access content items.

<YouTube video="content-access-control" title="Video overview of restricting content by role" />

## Overview

This feature allows you to restrict access to content items based on user roles. It depends on
[Enhanced Roles](roles.md) (`CrestApps.OrchardCore.Roles`) and adds a **Restrict content?** setting
(`RolePickerPartContentAccessControlSettings.IsContentRestricted`) to the `RolePickerPart` settings on a content
type. When it is `true`, the roles picked on each item decide who may view that item. The item editor then labels
the picker *Which roles can see this content* (when the part on the type has no display name of its own), shows
*Any role* while none is picked, and hints *Leave empty so everyone can see it.* (when the part has no hint); every
other role picker keeps its name, *Role Picker*.

How administrators turn the restriction on for a content type and how editors restrict an item is described in the
User Manual: [Restrict Content by Role](../user-manual/administration/content-access-control.md).

## How authorization works

The feature registers `RoleBasedContentItemAuthorizationHandler`, an `IAuthorizationHandler` for
`PermissionRequirement`:

- It acts on every permission that reads or changes a `ContentItem` resource: view, view own, preview, preview own,
  list, clone, clone own, edit, edit own, publish, publish own, delete and delete own, in general or for a securable
  type (such as `View_Handbook`), matched by name. A preview, a clone or the editor shows everything the item
  holds, and a securable type is checked with its own permissions, so without this a restricted item would leak through
  them. An editor outside an item's roles can't open it for editing, publish it or delete it, whatever content
  permission they hold; add editors to one of its roles (or give them the administrator role) to let them change it.
- It collects the role names from every `RolePickerPart` on the content type (named or unnamed) whose settings have
  `IsContentRestricted` set to `true`.
- If the user is in any of those roles, a view permission (`ViewContent` or the type's `View_{Type}`)
  succeeds; listing, previewing, cloning, editing, publishing and deleting still need their own permission, which this
  handler never grants. If
  roles were collected and the user is in none of them, the handler fails every reading permission. If no roles were
  picked, the item is not restricted.
- An older version (an audit trail snapshot, say) and a draft are also checked against the roles of the item's
  current published and latest versions, so opening or restoring a version can't remove or widen the restriction.
  Viewing the live (published) version meets only its own roles: a role change saved in a draft takes effect on the
  live page when the draft is published.
- **Authenticated** stands for anyone signed in and **Anonymous** for a visitor, though Orchard Core never puts
  either role in a user's claims: an item restricted to Authenticated opens for every signed-in user, one restricted
  to Anonymous only for visitors, and one restricted to both for everyone. `ContentAccessRoles` (in
  `CrestApps.OrchardCore.Roles.Core`) works out a reader's roles this way (`GetReaderRoles`, `IsInAnyRole`), so code
  that filters restricted content matches the handler.
- It runs even when another handler already succeeded the requirement, as the permission handler does for everyone
  who has **View content**, anonymous visitors included: a restricted item is refused to whoever isn't in its roles.
  Users in the Administrator role see every item.

## Where restricted items are left out

Beyond the item's own page, a restricted item is kept out of the other places that show content. Lists are filtered
in their query with `ContentAccessRoleIndex` (see [Filtering lists and searches in SQL](#filtering-lists-and-searches-in-sql)),
so a page of a list is still a full page and its pager and item count only count what the reader can open:

| Surface | How | Needs |
| --- | --- | --- |
| List parts (a blog's posts, any `ListPart`) | `ContentAccessContainerService` wraps Orchard Core's `IContainerService`: a list of published items keeps, in its query, to what the reader may open, for both the newer/older pager and the numbered pager with its item count. The admin's lists of latest, draft and own items go to Orchard Core's service unchanged. | Lists (`OrchardCore.Lists`) |
| `list_items` and `list_count` Liquid filters | Replaced by filters with Orchard Core's names and queries, kept to what the reader may open. | Lists (`OrchardCore.Lists`) |
| Taxonomy term pages | `ContentAccessTaxonomyListFilter` (`IContentsTaxonomyListFilter`) keeps a term's items to what the reader may open, in the query, so the term's pager counts only those. | Taxonomies (`OrchardCore.Taxonomies`) |
| Queries (the Liquid `query` filter, the Razor `QueryAsync` and `ContentQueryAsync` helpers, the queries API, GraphQL SQL queries, scripts) | `RestrictedContentQueryManager` wraps `IQueryManager` and removes from a query's results each restricted item whose roles leave the reader out, and each raw row (a SQL query returning columns, a search query returning documents) whose `ContentItemId` names such an item. A query run outside a request (a workflow, a background task, an AI tool in a background session) is filtered as an anonymous visitor's. Items of types that aren't restricted come back as Orchard Core returns them; see [Queries and their own paging](#queries-and-their-own-paging) for rows that name no item. A query owns its paging, so a page can come back short: see [Queries and their own paging](#queries-and-their-own-paging). | Queries Core (`OrchardCore.Queries.Core`) |
| GraphQL content type list queries | `ContentAccessGraphQLFilter` (an `IGraphQLFilter<ContentItem>`) keeps the query to what the reader may open, so `first` and `skip` page through what the reader can see; Orchard Core still checks `ViewContent` on every item it returns. | GraphQL (`OrchardCore.Apis.GraphQL`) |
| GraphQL `contentItem` | Orchard Core checks `ViewContent` on the item, so this handler refuses a restricted one. | GraphQL |
| GraphQL `listPart { contentItems }` | `ContentAccessListItemsResolver` replaces the field's resolver with the same query of the list's published items, kept to what the reader may open, so `first` and `skip` page through what the reader can see; each item is still checked. | Lists and GraphQL |
| Content picker fields (displayed) | Orchard Core's template loads the picked items by their ids with no check. `RestrictedContentPickerShapeEvents` (an `IShapeDisplayEvents`) checks the field's ids against `ContentAccessRoleIndex` in one query before the field renders (a published item of a restricted type whose roles aren't indexed yet is left out for everyone but administrators) and hands the template a copy of the field holding only the allowed ids, in the order picked. The item itself isn't changed, and the editor still shows every pick. | Content Fields (`OrchardCore.ContentFields`) |
| `content_item_id` Liquid filter (how templates load a picker's items, or an item by its id) | Replaced by a filter with Orchard Core's name that checks the ids against the role index before loading and checks each item against its roles: a restricted item the reader may not open is left out of a list, in the order given, and a single one comes back empty. Other items come back as Orchard Core returns them. | Contents (`OrchardCore.Contents`) |
| Liquid `Content` object: `Content.ContentItemId[id]`, `Content.ContentItemVersionId[versionId]`, `Content.Latest[handle]` and handles (`Content["alias:about"]`, `Content["slug:blog/post"]`) | Every member of Orchard Core's `Content` object that loads an item is registered again over Orchard Core's with the same checks: a restricted item, or a version of one (a draft included, as `ContentItemVersionId` and `Latest` return), that the reader may not open comes back empty. A version must be open to the reader both by its own roles and by those of the item's published version. | Contents (`OrchardCore.Contents`) |
| `ContentItem` shape by handle (`{% shape "ContentItem", handle: "alias:members-area" %}`, `<shape type="ContentItem" handle="..." />`) | Orchard Core's shape loads and renders the item its `Handle` or `Alias` names. `RestrictedContentItemShapeEvents` resolves the handle before the shape is processed (`ContentItem` in any case, and its alternates such as `ContentItem__Teaser`) and clears it when the reader may not open the item or the check fails, so the shape renders nothing. A content picker field whose check fails is shown empty. | Contents (`OrchardCore.Contents`) |
| GraphQL content picker fields (`contentItems`, `contentItemIds`) | The fields' resolvers are wrapped: the picked ids are checked against the role index first, so their paging arguments page through what the reader can open. | Content Fields and GraphQL |
| Sitemaps | `RestrictedContentSitemapFilter` (`ISitemapContentItemExtendedMetadataProvider`) leaves every restricted item out. A sitemap is built once and cached for everyone, so the item is left out whoever asks. | Sitemaps (`OrchardCore.Sitemaps`) |
| RSS feeds | `RestrictedContentFeedItemBuilder` wraps the feed item builder and removes each item the reader may not view. The feed of a list the reader may not view (a members-only blog) is emptied, its title and description included. | Feeds (`OrchardCore.Feeds`) |
| Search results page | `RestrictedContentSearchService` wraps every provider's `ISearchService` (Lucene, Elasticsearch, Azure AI Search) and removes the items the searcher may not view. The page window the search page asks for is kept; when it holds restricted hits, the hits right after it refill it, read in batches that double in length, until the page is full, the index has no more, or the request has read `MaxScannedHits` hits from the page's first one (3,000 by default; see [Configuration](#configuration)). Past the limit the page shows the hits found so far; Orchard's search page offers a next page only after a full one, so the searcher refines the terms to see past it. Each batch is checked against `ContentAccessRoleIndex` in one query before anything is loaded, so only about a page of items is loaded and authorized. The hits that refilled a page show again at the top of the next one. | Search (`OrchardCore.Search`) |
| Product listing pages | `ContentAccessListRestriction` (`IContentListRestriction`) names the restricted products the visitor may not open, in one query of the role index, and the listing's search leaves them out, in the database or in a search server's index. Every page is full, and the total, the pager and the filter counts and ranges are those of the products the visitor can open. Each card is still checked. See [Products the visitor may not open](products.md#products-the-visitor-may-not-open). | Product Listing (`CrestApps.OrchardCore.Products.Listing`) |
| Catalog API, `GET products` | The search leaves out the products the caller may not open, and each product is checked, as in `GET products/{id}`. The total counts what the caller can open. | Catalog API (`CrestApps.OrchardCore.Products.Api`) |
| Products for AI agents | The UCP catalog (search, lookup and product) holds what a visitor who isn't signed in may open, since a platform shows it to anyone. The `searchStoreProducts` and `getStoreProduct` AI tools hold what their caller may open. | UCP Catalog and Cart, Agentic Commerce |
| The products of a grouped product | Its page lists the ones the visitor may open. | Carts |
| `listProducts` AI tool | Its query keeps the products its caller may open, as the content tools do, and each version it lists is checked with its own roles. | Products, AI Agent |
| AI content tools (`searchForContentItems`, `listContentItems` and the tools that find an item by its title) | `ContentAccessListRestriction` (`IContentListRestriction` in `CrestApps.OrchardCore.Core`) keeps their query to what the person the assistant acts for may open, so counts and pages are right. A draft whose own roles leave that person out is left out before the items are counted and paged. A search checks at most 1,000 unpublished versions (drafts, and old versions when it lists those) of restricted content types: when it finds more, it lists the ones changed last and leaves the older ones out, and a narrower search finds those. The result has a note about this limit for everyone a restriction applies to, whatever was found. | AI Agent (`CrestApps.OrchardCore.AI.Agent`) |
| Search index | `ContentAccessIndexHandler` adds each role of a restricted item to its document as the keyword field `Content.ContentAccessControl.RoleNames`, so a query, an AI data source or a custom search page can filter by the reader's roles. | Indexing (`OrchardCore.Indexing`) |
| Preview and clone | The handler refuses `PreviewContent` and `CloneContent` on a restricted item. | |
| Edit, publish and delete | The handler refuses `EditContent`, `PublishContent` and `DeleteContent` (and their own and per-type forms) on a restricted item to whoever isn't in its roles. | |

Members of an item's roles, users in the Administrator role and items of types that are not restricted are listed as
before. A list, a search or a query run with no request (a background task, a workflow) is filtered as an anonymous
visitor's: only restricted items are left out, others come back as Orchard Core returns them.

### Rebuild the indexes

- **Search indexes:** the role field is written when an item is next indexed, so documents indexed before the feature
  was enabled carry no roles until the index is rebuilt (**Search > Indexes > Rebuild**).
- **The role index (`ContentAccessRoleIndex`):** filled when the feature is first enabled and kept up to date as items
  are saved. `ContentAccessDefinitionManager` wraps the content definition manager, so whenever a content type is
  stored with a different restriction (**Restrict content?** turned on or off, or a restricting role picker added or
  removed) the type's published items are indexed again once the definition is saved, however the type was changed:
  the type editor, a recipe or deployment's content definition step, or code in a migration. The
  request that changes the type indexes its items right after it is saved, and keeps how far it got in a resumable
  step (`RestrictedTypesReindexStep`), which is asked for in the transaction that saves the type. If the site stops,
  or an item fails, the background task goes on from there about two minutes later. Only one of them indexes the items
  of a type at a time (a distributed lock per type), and a type that changes again meanwhile starts again from its first
  item. While that runs, a
  published item of a type just restricted is left out of lists for everyone but administrators (it fails closed).
  Just before a batch is written, the items deleted, unpublished or replaced since they were read are left alone, and
  the others are saved with a concurrency check: a batch an editor saved meanwhile is read again, and on the last try
  each item is saved on its own, skipping one that still conflicts (it is indexed when next saved). An item that can't
  be read or saved, such as one with a value another module's index can't hold, doesn't hold back the others of its batch.
  The next runs try the batch again, in case the database was busy or an index table was missing. After five runs the
  items that still fail are skipped and logged with their ids, and the work goes on with the next batch. A batch
  whose items all fail is never skipped: it is tried until it works. A delete or a
  discarded draft in the instant between that check and the write can still be overwritten, as Orchard Core saves
  those without a concurrency check. Each item indexed again is queued for the search indexes, so the AI knowledge
  bases built from them copy it again with its new visibility.
- **Upgrading:** an item published before its type was restricted, before the type got a second role picker, or
  restricted to a role name longer than 255 characters has missing or outdated rows, and lists and searches would hide
  it even from the people allowed to see it. So every restricted item is indexed again, whether or not its roles are
  still defined, and queued for the search indexes as above. The work (`RestrictedItemsReindexStep`) runs in the
  background, up to 2,000 items a minute, and goes on from where it got to if the site stops. Until an item is indexed,
  lists and searches leave it out for everyone but administrators.

### Known gaps

- **Search engines can't skip an item:** Orchard Core's indexing has no hook that leaves an item out of an index, so a
  restricted item is still indexed (with its roles). Anything that queries the index directly (the Lucene or
  Elasticsearch query APIs) must filter on `Content.ContentAccessControl.RoleNames` itself.
- **Orchard's Razor list helpers can't be filtered:** `Orchard.QueryListItemsAsync`, `Orchard.QueryListItemsCountAsync`,
  `Orchard.QueryCategorizedContentItemsAsync` and `Orchard.QueryContentItemsAsync` are static extension methods that
  query the request's YesSql session themselves and hand the items straight to the template: no service, filter or
  event runs between the query and the template, so a module can neither add to their query nor filter what they
  return. A Razor template that lists items for readers who may not see all of them uses the filtered services
  instead: inject `IContainerService` and call `QueryContainedItemsAsync` and `GetItemCountAsync` for a list's items
  and their count, `IContentsTaxonomyListQueryService.QueryAsync` for a term's items, or render the list part's shape.
  `Orchard.GetTaxonomyTermAsync` and `Orchard.GetInheritedTermsAsync` return taxonomy terms, which live in the taxonomy
  and are not restricted.
- **Items loaded by id in code:** a Razor template that loads items itself (`Orchard.GetContentItemsByIdAsync`, which
  is a static helper like the list helpers above, or `IContentManager.GetAsync`) gets them unchecked; it checks
  `ViewContent` before showing one. A taxonomy field holds terms, which live in the taxonomy and are not restricted.
  A localization set content picker shows the item of the reader's culture for each picked set, unchecked.
- **Query rows without a `ContentItemId`:** a saved query that returns raw rows naming no item (columns, aggregates)
  comes back unfiltered: see **Raw rows** in [Queries and their own paging](#queries-and-their-own-paging).
- **Role names compare in SQL:** the list filters match role names in the database, so a role saved with a casing
  other than the role's own name matches only on a case-insensitive collation (SQL Server's default; not SQLite or
  PostgreSQL). The picker saves the roles' own names.
- **The editor's live preview** (`PreviewController.Draft`) builds an item from the posted editor and checks the
  permission without the item; it is reached only from an editor the user could already open.

## Configuration

The search page's limit is read from the tenant's configuration (`appsettings.json`, in the `OrchardCore` section of
the host or the tenant), described in the module's `ConfigurationSchema.json`:

```json
{
  "OrchardCore": {
    "CrestApps": {
      "ContentAccessControl": {
        "Search": {
          "MaxScannedHits": 3000
        }
      }
    }
  }
}
```

`MaxScannedHits` is the most hits one search request reads, from the first hit of the page asked for, to fill a page
whose hits the searcher may not view. A higher limit fills more pages behind long runs of restricted hits; each read
is one search and one query of the role index.

## Queries and their own paging

A query (SQL, Lucene or Elasticsearch) owns its paging: its `LIMIT`, `size` or `from` is in its own text. Its results
are filtered after it ran, so a query that asks for ten rows returns fewer to a reader outside the roles of some of
them, never a restricted item, and the same rows to members and administrators. The feature doesn't add the role
filter to a query's text: a SQL query is free-form (joins, unions, subqueries, raw columns), so a condition can't be
added to it safely, and the search queries are each engine's own JSON. A template that must show a full page asks
for more rows than it shows and takes the first ones, or lists the items with a filtered surface instead (a list
part, a term page, the `list_items` Liquid filter, or the search page).

**Raw rows.** A query that returns rows rather than content items (a SQL query returning columns such as
`DisplayText`, a Lucene or Elasticsearch query with **Return content items** off) can't be checked like an item. A row
that carries a `ContentItemId` column or field (SQL rows selecting it, search documents) is left out when that item is
restricted from the reader, failing closed for a published item of a restricted type whose roles aren't indexed yet.
**A row without a `ContentItemId` is returned as it is, whatever it holds:** a query that selects a restricted type's
columns or aggregates must select `ContentItemId` too, or be run only by roles that may see every item (its
`ExecuteApi_` permission, and templates shown only to them).

## Filtering lists and searches in SQL

Authorizing each item is fine for one page, but a list or a search of a restricted type would have to load every
item to drop the ones its reader can't open. The feature keeps `ContentAccessRoleIndex` (in
`CrestApps.OrchardCore.Roles.Core.Indexes`) for that: a row for each role allowed to read each published item of a
restricted type (`ContentItemId`, `ContentType`, `RoleName`). A role name longer than the column (255 characters) is kept as its first characters, a `~` and a hash of the whole name (`ContentAccessRoleIndex.ToIndexedRoleName`), so query with the reader's roles in that form (`ContentAccessRoles.GetIndexedReaderRoles`). An item with no role picked is open to everyone, so it
gets two rows, `Anonymous` and `Authenticated`. Drafts and items of types that are not restricted get no row. When
the feature is first enabled, a background step (`RestrictedItemsReindexStep`) indexes the published items that were restricted before. The list
parts, taxonomy term pages, list Liquid filters, GraphQL lists and the search page above all filter with it.

Keep a query of published items to what its reader may open with a subquery on the index, matched on the content
item id against the reader's roles:

```csharp
var roles = ContentAccessRoles.GetIndexedReaderRoles(User);
var query = session.QueryIndex<MyArticleIndex>();

if (!ContentAccessRoles.SeesEverything(User))
{
    query = query.Where(index => index.ContentItemId.IsIn<ContentAccessRoleIndex>(
        row => row.ContentItemId,
        row => row.RoleName.IsIn(roles)));
}
```

Only use it for a content type that has a restricted `RolePickerPart`: items of other types have no row and would
never be found. A query that mixes types also lets through the items of the types that are not restricted, as the
feature's own list filters do (`index.ContentType.IsNotIn(restrictedTypes) || ...`). The
[Knowledge Base](knowledge-base.md) filters the help center, its search and its suggestions this way. A module that
depends on the index declares the `CrestApps.OrchardCore.ContentAccessControl` feature
(`ContentAccessControlConstants.Feature`) as a dependency.

### Lists of another module

A module that lists content items applies every registered `IContentListRestriction` (`CrestApps.OrchardCore.Core.Security`) instead of depending on this one; this module registers `ContentAccessListRestriction`:

- `GetReadablePredicateAsync` gives a predicate for a YesSql query of `ContentItemIndex`.
- `GetHiddenIdsAsync` (also as an extension that asks every registered restriction at once) gives the ids of the published items of some content types that the reader may not open, for a search that doesn't query the content items, such as one of a search server's index. It is one query, and none when no listed type is restricted or the reader is an administrator. It throws when the ids can't be read, so let the error through instead of searching without them. The list can be long: a store with thousands of members-only products gets thousands of ids.
- `IsReadableAsync` checks one version of an item, such as a draft.

A feature with a rule of its own that hides single items registers another `IContentListRestriction`, and the same lists follow it.

## AI knowledge bases

An AI knowledge base built from a content index answers anyone allowed to query its profile, without this module's
checks. So the module registers `ContentAccessIndexedDocumentVisibility` as an `IIndexedDocumentVisibility`: the AI data
source sync leaves out every item restricted to roles that leave out `Anonymous`, and removes one restricted after it was
indexed. A published item of a restricted type whose roles aren't indexed yet is left out too, until they are, as in lists.
Items with no role picked, and items of types without a restricting role picker, stay in. See
[Restricted content stays out](../ai/data-sources/index.md#restricted-content-stays-out).

## Restrict a content type in code

You can attach the part and set **Restrict content?** using the content definitions user interface or a migration.

Here is an example of how to create or update a content type named `CustomContentType`, whose items are restricted to the roles picked on them. "Administrator" is left out of the picker because administrators see every item anyway. Keep "Authenticated" in it to let an editor open an item to everyone signed in.

```csharp
internal sealed class CustomContentTypeMigrations : DataMigration
{
    private readonly IContentDefinitionManager _contentDefinitionManager;

    public CustomContentTypeMigrations(IContentDefinitionManager contentDefinitionManager)
    {
        _contentDefinitionManager = contentDefinitionManager;
    }

    public async Task<int> CreateAsync()
    {
        await _contentDefinitionManager.AlterTypeDefinitionAsync("CustomContentType", type => type
            .WithPart<RolePickerPart>(part => part
                .WithDisplayName("Limit access to selected roles")
                .WithSettings(new RolePickerPartContentAccessControlSettings
                {
                    // Set the `Restrict content?` setting to `true` to enable the access control.
                    IsContentRestricted = true,
                })
                .WithSettings(new RolePickerPartSettings
                {
                    AllowSelectMultiple = true,
                    Required = true,
                    Hint = "Select one or more roles",
                    ExcludedRoles = ["Administrator"],
                })
            )
        );

        return 1;
    }
}
```

Finally, register this migration:

```csharp
public sealed class Startup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDataMigration<CustomContentTypeMigrations>();
    }
}
```
