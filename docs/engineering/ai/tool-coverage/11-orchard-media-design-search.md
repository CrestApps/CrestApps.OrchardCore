# Orchard Core: media, design, search and queries

<!-- current-registrations -->

## Current registrations for issue 1412

The original audit below records design decisions at the time. This table lists current visible functions by registering feature, with the common namespace omitted. Agents are listed when their tool set intersects the row. See the [current roster](../../../../src/CrestApps.Docs/docs/ai/agent.md#built-in-agent-roster) and [function reference](../../../../src/CrestApps.Docs/docs/ai/tools.md) for the full lists.

| Feature | Functions | Agents |
| --- | --- | --- |
| AI.Agent | `deleteIndexProfile`, `deleteMedia`, `deleteQuery`, `deleteSitemap`, `deleteUrlRewriteRule`, `getIndexProfile`, `getMediaFile`, `getMediaStorageOptions`, `getRobotsTxt`, `getTemplate`, `importMediaFromUrl`, `inspectContentItemShapes`, `listAdminSchemes`, `listIndexProfiles`, `listMediaFiles`, `listMediaProfiles`, `listPlacements`, `listQueries`, `listShortcodes`, `listSitemaps`, `listTemplates`, `listThemes`, `listUrlRewriteRules`, `moveMediaFiles`, `purgeMediaCache`, `purgeSitemapCache`, `rebuildIndexProfile`, `resetIndexProfile`, `runAdHocQuery`, `runQuery`, `saveAdminScheme`, `saveIndexProfile`, `saveMediaProfile`, `savePlacement`, `saveQuery`, `saveShortcodeTemplate`, `saveSitemap`, `saveSitemapIndex`, `saveTemplate`, `saveUrlRewriteRule`, `searchIndex`, `setDefaultAdminScheme`, `setTheme`, `synchronizeIndexProfile`, `updateIndexProfileSettings` | `admin-design-agent`, `media-agent`, `search-agent`, `seo-agent`, `site-design-agent` |
| Seo | `configureContentTypeSchemaOrg`, `configureSiteStructuredData`, `getContentItemStructuredData`, `getSchemaOrgOptions` | `seo-agent` |

<!-- end current-registrations -->

Part of the [AI tool coverage plan](README.md). Status: built in pull request #1334, as recorded in [status.md](status.md), which also says where a tool is narrower than this file. What is left is in [issue #1412](https://github.com/CrestApps/CrestApps.OrchardCore/issues/1412), parts O5, O6 and O14. The design rules, the permission and approval model and the test plan that apply to every tool below are in [01-foundation.md](01-foundation.md) and [03-testing.md](03-testing.md); the final agent roster is in [02-agents.md](02-agents.md) and wins over the agent notes in this file.

Checkout inspected: `the Orchard Core repository` at commit `47c0c2c1` (main, 2026-11-16). State of this checkout that matters for the plan:

- Indexing is unified. `OrchardCore.Indexing` owns the only index list page (**Search → Indexes**, `IndexProfile` entities, one editor extended by provider display drivers). `OrchardCore.Lucene` and `OrchardCore.Elasticsearch` no longer have index list pages, only a "Run query" page each (Elasticsearch also has an "Index info" page). `OrchardCore.AzureAI` has no controller at all.
- The Media library API is a set of minimal-API endpoints (`api/media/*`, files in `OrchardCore.Media/Endpoints/Api/`) behind the `MediaApi` authorization policy (cookie by default, bearer optional). `Controllers/AdminController.cs` only serves the gallery page, the read-only Options page and `GetPermittedStorage`.
- There is no "upload from URL" or "create file from text" in the Media UI. The UI only uploads files from the admin's computer (chunked upload or TUS). Import from a URL and from Base64 exists only in the `media` recipe step. The two tools proposed below (`importMediaFromUrl`, `saveMediaTextFile`) are the chat equivalents of the upload button.
- No tool exists today for anything in this group (checked every `AddCoreAITool<` in `CrestApps.OrchardCore`). The only existing route is `importOrchardCoreRecipe` with the recipe steps listed per module.

Conventions used in the tables: every `deleteX`, `moveX`, `synchronizeX` and `rebuildX` tool accepts one or more identifiers (the UI has bulk actions for all of them). Permission is the Orchard permission `Name` string; the C# constant is given when the two differ.

## Media library — `OrchardCore.Media` (also affected by `OrchardCore.Media.Security`, `OrchardCore.Media.Slugify`, `OrchardCore.Media.Tus`, `OrchardCore.Media.SignalR`)

**What an admin can do in the UI:**

- **Media → Library** (`ManageMediaContent`): browse the folder tree, list files of a folder (optionally filtered by extension), see a file's size, type, date and public URL, upload files (chunked, or resumable with TUS), create a folder, delete a folder (recursive), delete one or several files, rename a file, move one or several files to another folder, copy a file. Folders cannot be renamed or moved (no endpoint).
- **Settings → Media → Options** (`ViewMediaOptions`): read-only page showing `MediaOptions` from configuration (allowed and restricted extensions, max file size, supported sizes, CDN base URL, cache days, assets path, users folder, chunk size, temp file lifetime).
- **Settings → Media → API** (`ManageMediaApiSettings`): choose cookie or bearer authentication for the Media API.
- Per-folder access: every endpoint checks `ManageMediaContent` plus `ManageMediaFolder` with the path as resource. `ManageMediaFolderAuthorizationHandler` maps the path to `ManageMediaContent` (normal folders), `ManageAttachedMediaFieldsFolder` (the `mediafields` folder), `ManageOwnMediaContent` (the user's own folder under `MediaOptions.AssetsUsersFolder`) or `ManageOthersMediaContent` (other users' folders). With Secure Media enabled it also requires `ViewMediaContent` on the path, and one dynamic permission `ViewMediaContent_{folder}` exists per top-level folder; those are granted in the Roles UI (another group).
- Attached media: a `MediaField` with the "Attached" editor uploads to a per-user temp folder and, on save, `AttachedMediaFieldFileService` moves the file to `mediafields/{ContentType}/{ContentItemId}/{hash}.ext`; the folder is deleted with the content item.

**Already covered:** content tools cover the value of a `MediaField` (`Paths`, `MediaTexts`) on a content item. Recipe steps usable through `importOrchardCoreRecipe`: `media` (`Files[]` with `TargetPath` and one of `Base64`, `SourcePath`, `SourceUrl`; always overwrites and always allows restricted extensions), `move-attached-media-fields` (moves library files referenced by "Attached" media fields into the content item folders; there is no UI for it). Nothing covers list, read, move, copy or delete.

**Settings groups:** `MediaApiSettings` / group `mediaApi` / permission `ManageMediaApiSettings` / secrets: none. Changing `AuthenticationScheme` calls `IShellReleaseManager.RequestRelease()` (tenant reload) and changes how the Media API authenticates, so the generic `updateSiteSettings` should treat this group as Security. `MediaTokenSettings.HashKey` is stored in site settings without any settings page (generated by `MediaTokenSettingsUpdater`); the generic settings tools must never list or return it.

| Tool | Kind | Approval | Permission | Description | Agent |
| --- | --- | --- | --- | --- | --- |
| `listMediaFiles` | Read | no | `ManageMediaContent` (`MediaPermissions.ManageMedia`) and `ManageMediaFolder` on the path | Lists the sub-folders and files of a media folder (the root when no path is given), with optional name and extension filter, recursion and paging; each file has its path, size, MIME type, date and public URL. Use it to find a file's path before using it in content or before moving or deleting it. | MediaAgent |
| `getMediaFile` | Read | no | `ManageMediaContent` and `ManageMediaFolder` on the path | Returns one media file's details and public URL and, when asked, its text content (text, Markdown, PDF, Word and PowerPoint when the matching media indexing feature is enabled; small plain-text files otherwise). Use it to check that a file exists or to read a document stored in the library. | MediaAgent |
| `getMediaOptions` | Read | no | `ViewMediaOptions` | Returns the media configuration: allowed and restricted file extensions, maximum upload size, supported image sizes, CDN base URL, which storage and media features are enabled and the remaining permitted storage. Call it before importing a file to know whether its extension and size will be accepted. | MediaAgent |
| `createMediaFolder` | Write | no | `ManageMediaContent` and `ManageMediaFolder` on the new path | Creates a folder under the given parent folder of the media library. Fails when a folder or file with that name exists or when the parent is a system folder (attached media or users folder). | MediaAgent |
| `importMediaFromUrl` | External | yes | `ManageMediaContent` and `ManageMediaFolder` on the target folder; `UploadRestrictedMedia` when the extension is restricted | Downloads a file from a public http(s) URL and stores it in a media folder, returning its media path and public URL. Use it when the user gives a link to an image or document; the extension must be allowed, the size within the upload limit, and an existing file is only replaced when `overwrite` is set. | MediaAgent |
| `saveMediaTextFile` | Security | yes | `ManageMediaContent` and `ManageMediaFolder` on the target folder; `UploadRestrictedMedia` when the extension is restricted | Creates a text-based media file (for example .csv, .svg, .css or .js) from the supplied text and returns its path and public URL; replaces an existing file only when `overwrite` is set. The extension must be allowed for the user, and the file is served publicly from the site, so never put secrets or unreviewed script in it. | MediaAgent |
| `moveMediaFile` | Write | no | `ManageMediaContent` and `ManageMediaFolder` on each source and target path; `UploadRestrictedMedia` when the new extension is restricted | Moves or renames media files: give each file's current path and its new path (same folder with a new name to rename). Content that references the old path is not updated, so report the references that need fixing; fails when the target exists or the new extension is not allowed. | MediaAgent |
| `copyMediaFile` | Write | no | `ManageMediaContent` and `ManageMediaFolder` on the source and target path; `UploadRestrictedMedia` when the new extension is restricted | Copies a media file to a new path and returns the copy's path and public URL. Fails when the target exists or its extension is not allowed. | MediaAgent |
| `deleteMediaFile` | Destructive | yes | `ManageMediaContent` and `ManageMediaFolder` on each path | Permanently deletes one or more media files by path. There is no recycle bin and content that references the files will show broken media, so confirm the exact paths first. | MediaAgent |
| `deleteMediaFolder` | Destructive | yes | `ManageMediaContent` and `ManageMediaFolder` on the path | Permanently deletes a media folder and everything inside it. The root folder and the system folders (attached media, users) cannot be deleted. | MediaAgent |

**Implementation notes:**

- Services: `IMediaFileStore` (`GetDirectoryContentAsync`, `GetFilesAsync`, `GetDirectoriesAsync`, `GetFileInfoAsync`, `GetDirectoryInfoAsync`, `TryCreateDirectoryAsync`, `MoveFileAsync`, `CopyFileAsync`, `TryDeleteFileAsync`, `TryDeleteDirectoryAsync`, `GetFileStreamAsync`, `MapPathToPublicUrl`, `GetPermittedStorageAsync`), `FileCreationService` with the `CreateFileFromStreamAsync(fileCreationService, path, stream, length, contentType, cancellationToken)` extension (runs the `IFileEventHandler` pipeline; use it rather than the raw store method), `IMediaNameNormalizerService` (slugifies names when `OrchardCore.Media.Slugify` is on), `IOptions<MediaOptions>`, `IContentTypeProvider`, optional `IMediaFileStoreCache` (pre-cache after create or move on remote stores), `IAuthorizationService` with `MediaPermissions.ManageMediaFolder` and the path as resource. All of these are in `OrchardCore.Media.Abstractions`, `OrchardCore.Media.Core` or `OrchardCore.FileStorage.Abstractions`, so no module reference is needed for the file tools.
- Gap: all the business rules live in private static endpoint handlers (`Endpoints/Api/*.cs`) and cannot be called. The tools must repeat them: the permission pair, the special-folder checks (`AttachedMediaFieldFileService.MediaFieldsFolder` = `mediafields`, `MediaOptions.AssetsUsersFolder`), invalid folder name characters (`/`, `\`), "already exists" checks for file and folder, the extension check (`MediaOptions.AllowedFileExtensions`, plus `RestrictedFileExtensions` only with `UploadRestrictedMedia`; the `IsFileExtensionAllowed` helper is `internal`), and relative-path validation (`MediaFileStorePathHelper` is `internal`; reject rooted paths and `..` segments).
- Gap: `MediaDirectoryTreeCache` (singleton, public, but in the `OrchardCore.Media` module assembly) is only invalidated by the create-folder and delete-folder endpoints. A tool that creates or deletes a folder through `IMediaFileStore` without calling `Invalidate()` leaves the Media Library folder tree stale.
- `importMediaFromUrl` must not reuse the `media` recipe step: that step uses a plain `IHttpClientFactory.CreateClient()` with no host restriction, no size limit, `overwrite: true` and `hasAdditionalPermission: true`. The tool needs its own client: http/https only, block loopback, private and link-local addresses (server-side request forgery), enforce `MediaOptions.MaxFileSize`, timeout, extension taken from the target path and checked against the options.
- Default configuration (`MediaOptionsConfiguration`): allowed extensions are images, office documents, `.pdf`, `.csv`, audio and video; restricted are `.css`, `.js`, `.svg`. `.txt`, `.md`, `.json` and `.html` are not allowed unless configured. The default Editor role has `UploadRestrictedMedia` (flagged `isSecurityCritical` in code), which is why `saveMediaTextFile` is Security with approval: with defaults its main use is CSS, JavaScript and SVG served from the site origin.
- Moving or renaming breaks references: `MediaField.Paths` and HTML/Markdown bodies store the path as text and nothing tracks usage. The tool result should say so.
- Text extraction for `getMediaFile`: `IOptions<MediaFileIndexingOptions>.GetRegisteredMediaFileTextProvider(extension)` then `IMediaFileTextProvider.GetTextAsync(path, stream)`; providers exist for `.txt` and `.md` (`OrchardCore.Media.Indexing.Text`), `.pdf` (`OrchardCore.Media.Indexing.Pdf`), `.docx` and `.pptx` (`OrchardCore.Media.Indexing.OpenXML`). Cap the returned text.
- Attached media through content tools: `createOrUpdateContentItem` can only write library paths into `MediaField.Paths`; the attach workflow (`HandleFilesOnFieldUpdateAsync`) runs only in `MediaFieldDisplayDriver`. For an "Attached" field, follow with the `move-attached-media-fields` recipe step. The media tools should refuse to move or delete inside `mediafields` unless the user holds `ManageAttachedMediaFieldsFolder` (the handler already enforces it).
- Binary upload of a file the user attaches in the chat is not possible with these tools (see Open questions).

**Test prompts:**

- "What's in the media folder `blog/2026`? Just the images."
- "Download https://example.com/press/logo.png into the media folder `brand` and give me its URL."
- "Rename `brand/logo-old.png` to `brand/logo-2025.png` and move everything in `tmp` to `archive/tmp`."
- "Delete the folder `archive/tmp` from the media library."

## Media profiles — `OrchardCore.Media`

**What an admin can do in the UI:**

- **Media → Profiles** (`ManageMediaProfiles`): list and search profiles, create, edit (including rename), delete one, bulk delete. A profile has name, hint, width, height (from `MediaOptions.SupportedSizes`, or a custom size when `UseTokenizedQueryString` is on), resize mode (Default, Max, Crop, Pad, BoxPad, Min, Stretch), format (Default, Gif, Jpg, Png, WebP), quality, background color and auto-orient.

**Already covered:** recipe step `MediaProfiles` (create or update; usable through `importOrchardCoreRecipe`). Listing and deleting are not covered.

| Tool | Kind | Approval | Permission | Description | Agent |
| --- | --- | --- | --- | --- | --- |
| `listMediaProfiles` | Read | no | `ManageMediaProfiles` | Lists the media profiles (named image resize presets) with their width, height, mode, format, quality and background color. Use it to find a profile name to use in templates, shortcodes or media fields. | MediaAgent |
| `saveMediaProfile` | Write | no | `ManageMediaProfiles` | Creates or updates a media profile (name, hint, width, height, resize mode, format, quality, background color, auto-orient) and can rename an existing one. Width and height must be one of the supported sizes unless tokenized query strings are enabled. | MediaAgent |
| `deleteMediaProfile` | Destructive | yes | `ManageMediaProfiles` | Deletes one or more media profiles by name. Images that still reference a deleted profile are served without the profile's resize commands. | MediaAgent |

**Implementation notes:** `MediaProfilesManager` (`GetMediaProfilesDocumentAsync`, `UpdateMediaProfileAsync`, `RemoveMediaProfileAsync`) and the `MediaProfile` model are in the `OrchardCore.Media` module assembly, not in a core library (see the cross-cutting gap in Open questions). `UpdateMediaProfileAsync` lower-cases the name. Rename in the UI is remove then update. The size validation (supported sizes, custom sizes only with `MediaOptions.UseTokenizedQueryString`, which defaults to true) lives in `MediaProfilesController` and must be repeated. Without a module reference, `saveMediaProfile` can be implemented with the `MediaProfiles` recipe step, but list and delete cannot.

**Test prompts:**

- "Which media profiles do we have?"
- "Create a media profile called `card` that crops to 480 by 240 in WebP at quality 80."
- "Remove the `old-banner` media profile."

## Media cache — `OrchardCore.Media.Cache`

**What an admin can do in the UI:**

- **Settings → Media → Cache** (`ManageAssetCache`): see whether a remote media store cache is configured and press **Purge**.

**Already covered:** nothing. The two cleanup background tasks ("Remote Media Cache Cleaner", "Resized Media Cache Cleaner") run on their own schedule; running or configuring them belongs to the Background Tasks module (another group).

| Tool | Kind | Approval | Permission | Description | Agent |
| --- | --- | --- | --- | --- | --- |
| `purgeMediaCache` | Write | no | `ManageAssetCache` | Purges the local cache of files fetched from remote media storage (Amazon S3 or Azure Blob); files are fetched again on the next request. Only works when a remote media store is enabled and configured. | MediaAgent |

**Implementation notes:** `IMediaFileStoreCache.PurgeAsync()` returns `true` when there were errors. The service is not registered when no remote store is configured (the controller resolves it with `GetService`), so return a clear "not configured" message. No data is lost, hence Write and not Destructive; the cost is extra downloads from the remote store afterwards.

**Test prompts:**

- "Purge the media cache."
- "Images from blob storage look outdated, clear the local asset cache."

## Templates — `OrchardCore.Templates`, `OrchardCore.AdminTemplates`

**What an admin can do in the UI:**

- **Design → Templates** (`ManageTemplates` and `ManageLiquidTemplates`): list and search templates, create, edit (name, description, Liquid content, rename), delete, bulk delete, live preview of an unsaved template against a content item URL (`PreviewController`).
- **Design → Admin Templates** (`ManageAdminTemplates` and `ManageLiquidTemplates`, feature `OrchardCore.AdminTemplates`): the same list and editor for templates applied in the admin.
- Shortcut links on the content type, content part and type-part editors that open the template editor with a suggested name: `{Stereotype}__{ContentType}` and `{Stereotype}_Summary__{ContentType}` (stereotype defaults to `Content`), `{PartName}` and `{PartName}_Summary`, `{ContentType}__{PartName}` and `{ContentType}_Summary__{PartName}`.

**Already covered:** recipe steps `Templates` and `AdminTemplates` (create or update; usable through `importOrchardCoreRecipe`). Listing, reading and deleting are not covered.

| Tool | Kind | Approval | Permission | Description | Agent |
| --- | --- | --- | --- | --- | --- |
| `listTemplates` | Read | no | `ManageLiquidTemplates` and `ManageTemplates` (site scope) or `ManageAdminTemplates` (admin scope) | Lists the Liquid shape templates stored in the database for the site or for the admin, with name and description and an optional name filter. Use it to see which shapes are already overridden before adding a template. | DesignAgent |
| `getTemplate` | Read | no | same as `listTemplates` | Returns the Liquid content and description of one site or admin template by name. | DesignAgent |
| `saveTemplate` | Security | yes | same as `listTemplates` | Creates or updates a Liquid template that overrides a shape for the site or the admin (for example `Content__BlogPost` or `Content_Summary__Article`), validating the Liquid syntax first; can rename an existing template. Templates run on every matching render and can output raw markup and read site data, so only save Liquid the user asked for and say which shape it replaces. | DesignAgent |
| `deleteTemplate` | Destructive | yes | same as `listTemplates` | Deletes one or more site or admin templates by name; the shape is rendered again by the theme's or module's own template. | DesignAgent |

**Implementation notes:**

- Services: `TemplatesManager` and `AdminTemplatesManager` (`GetTemplatesDocumentAsync`, `LoadTemplatesDocumentAsync`, `UpdateTemplateAsync(name, Template { Content, Description })`, `RemoveTemplateAsync`). Both, and the `Template` model, live in the `OrchardCore.Templates` module assembly. `Permissions.ManageTemplates` and `AdminTemplatesPermissions.ManageAdminTemplates` are also declared in the module assembly; `ManageLiquidTemplates` is in `OrchardCore.Liquid.Abstractions`.
- The controller checks two permissions for every action (`IsAuthorizedAsync`): `ManageLiquidTemplates` plus the scope permission. All three are flagged `isSecurityCritical` in code, and the default Editor role has `ManageTemplates` and `ManageLiquidTemplates`.
- `TemplateController` does not validate Liquid syntax on save (only name uniqueness and non-empty content). The tool should call `ILiquidTemplateManager.Validate(template, out errors)` and refuse invalid Liquid. Empty content is rejected in the UI with a hint to use Placements to hide a shape; keep that message.
- Rename is remove then update. The admin scope only has an effect when `OrchardCore.AdminTemplates` is enabled (`AdminTemplatesShapeBindingResolver` is registered by that feature), although the manager is registered by the base feature.
- Risk: a template is code. It can emit unencoded HTML and script to every visitor, call saved queries (including SQL queries) and read content regardless of the viewer's permissions, and a broken template for a layout-level shape can take the front end down; an admin template can break the admin UI itself, including the chat widget used to fix it.
- Not exposed: the live preview (`PreviewController.Render`, which renders a published content item with the unsaved template). See Open questions for a `renderLiquid` tool.

**Test prompts:**

- "Which shapes do we override with templates?"
- "Show me the `Content__BlogPost` template."
- "Add a template for the Article summary that shows the title as a link and the first 200 characters of the body."
- "Delete the admin template `Navigation`."

## Placements — `OrchardCore.Placements`, `OrchardCore.Placements.FileStorage`

**What an admin can do in the UI:**

- **Design → Placements** (`ManagePlacements`): list and search shape types that have placement rules, create rules for a shape type, edit the rules as a JSON array of nodes, delete one, bulk delete. Saving an empty array deletes the entry.
- Shortcut links on the content part, type-part and part-field editors that open the placement editor pre-filled for that shape (display type, content type, content part, differentiator).

**Already covered:** recipe step `Placements` (create or replace per shape type; usable through `importOrchardCoreRecipe`). Listing and deleting are not covered.

| Tool | Kind | Approval | Permission | Description | Agent |
| --- | --- | --- | --- | --- | --- |
| `listPlacements` | Read | no | `ManagePlacements` | Lists the shape types that have placement rules stored for the site, with their rule nodes (place, displayType, differentiator, alternates, wrappers, shape and the contentType or contentPart filters). Use it before changing where a part or field is rendered. | DesignAgent |
| `savePlacement` | Write | no | `ManagePlacements` | Creates or replaces the placement rules of one shape type; every node needs at least one of place, shape, alternates or wrappers and can be limited by displayType, differentiator, contentType or contentPart. Use it to move, re-wrap or hide (place `-`) a part or field without writing a template. | DesignAgent |
| `deletePlacement` | Destructive | yes | `ManagePlacements` | Deletes all stored placement rules of one or more shape types, restoring the placement defined by the theme and modules. | DesignAgent |

**Implementation notes:** `PlacementsManager` (`ListShapePlacementsAsync`, `GetShapePlacementsAsync`, `UpdateShapePlacementsAsync`, `RemoveShapePlacementsAsync`) and `Permissions.ManagePlacements` are in the `OrchardCore.Placements` module assembly; `PlacementNode` (JSON names `place`, `displayType`, `differentiator`, `alternates`, `wrappers`, `shape`, plus a `Filters` dictionary) is in `OrchardCore.DisplayManagement`. The "node must not be empty" check (`IsEmpty`) and the "create must not overwrite" check are in `AdminController` and must be repeated. With `OrchardCore.Placements.FileStorage` the same manager writes to a file store (`FilePlacementsStore`) instead of the database; no tool difference. A wrong placement can hide editors or parts site-wide but is fully reversible, hence Write.

**Test prompts:**

- "Which placement overrides exist?"
- "Hide the TitlePart on the detail view of BlogPost."
- "Put the `Subtitle` text field of Article before the body in the summary display."
- "Remove the placement rules for `HtmlBodyPart`."

## Shortcodes — `OrchardCore.Shortcodes`, `OrchardCore.Shortcodes.Templates`

**What an admin can do in the UI:**

- **Design → Shortcodes** (`ManageShortcodeTemplates`, feature `OrchardCore.Shortcodes.Templates`): list and search shortcode templates, create, edit (name, Liquid content, hint, usage HTML, default value, categories, rename), delete, bulk delete.
- In any HTML or Markdown editor: a shortcode picker that lists every available shortcode (code-defined such as `image`, `asset_url`, `locale`, and template-based) with hint, usage and default value. No permission check on the catalog in code.

**Already covered:** recipe step `ShortcodeTemplates` (create or update, sanitizes `Usage`; usable through `importOrchardCoreRecipe`). Listing and deleting are not covered.

| Tool | Kind | Approval | Permission | Description | Agent |
| --- | --- | --- | --- | --- | --- |
| `listShortcodes` | Read | no | none in code for the catalog; `ManageShortcodeTemplates` to include template content | Lists every shortcode available on the site (built-in and template-based) with its hint, usage, default value and categories, and the Liquid content of template-based ones. Use it to learn which shortcodes can be used in HTML or Markdown bodies before writing content. | DesignAgent |
| `saveShortcodeTemplate` | Security | yes | `ManageShortcodeTemplates` | Creates or updates a shortcode template: name, Liquid content, hint, usage, default value and categories. The Liquid is validated and the shortcode becomes usable in every content body, overriding a built-in shortcode with the same name. | DesignAgent |
| `deleteShortcodeTemplate` | Destructive | yes | `ManageShortcodeTemplates` | Deletes one or more shortcode templates by name. Check first whether content still uses the shortcode. | DesignAgent |

**Implementation notes:** `IShortcodeDescriptorManager.GetShortcodeDescriptors()` (in `OrchardCore.Shortcodes.Abstractions`) gives the full catalog; `ShortcodeTemplatesManager` and the `ShortcodeTemplate` model are in the `OrchardCore.Shortcodes` module assembly. `ShortcodesPermissions.ManageShortcodeTemplates` is in the abstractions package and is flagged `isSecurityCritical`; the default Editor role has it. Rules in `AdminController` to repeat: name must parse as a single shortcode (`ShortcodesParser`), unique name, non-empty content, `ILiquidTemplateManager.Validate`, `IHtmlSanitizerService.Sanitize` on `Usage`; the manager lower-cases the name. Template shortcodes are registered before code shortcodes (`Order => -10`) so they override them.

**Test prompts:**

- "Which shortcodes can I use in a blog post body?"
- "Create a shortcode `[cta]` that renders its content inside a Bootstrap primary button linking to the `url` argument."
- "Delete the `oldbanner` shortcode."

## Themes — `OrchardCore.Themes`

**What an admin can do in the UI:**

- **Design → Themes** (`ApplyTheme`): see all themes with the current site theme and current admin theme, **Make current** (sets the site or admin theme depending on the theme's `admin` manifest tag and enables its feature if needed), **Reset** the site theme or the admin theme, **Enable** or **Disable** a theme feature.

**Already covered:** recipe step `Themes` (`Site`, `Admin`; usable through `importOrchardCoreRecipe`) sets the current themes. Nothing else: the existing feature tools (`listSiteFeature`, `searchSiteFeature`, `getSiteFeature`, `enableSiteFeature`, `disableSiteFeature`) all filter themes out with `!feature.IsTheme()`, so they can neither show nor enable or disable a theme.

| Tool | Kind | Approval | Permission | Description | Agent |
| --- | --- | --- | --- | --- | --- |
| `listThemes` | Read | no | `ApplyTheme` | Lists the installed themes, saying for each whether it is a site or an admin theme and whether it is enabled, and which theme is currently used for the site and for the admin. Use it before changing the theme. | DesignAgent |
| `setTheme` | Write | no | `ApplyTheme` | Makes a theme the current site or admin theme (enabling it when needed), resets the current site or admin theme, or enables or disables a theme without making it current, depending on `action`. Making a theme current applies immediately to every visitor (site theme) or every admin user (admin theme); a theme that is current cannot be disabled. | DesignAgent |

**Implementation notes:** `ISiteThemeService` (`GetSiteThemeAsync`, `SetSiteThemeAsync`) is in the `OrchardCore.Themes` module assembly; `IAdminThemeService` is in `OrchardCore.Admin.Abstractions`; `IShellFeaturesManager` for the list and for enabling and disabling (`EnableFeaturesAsync` / `DisableFeaturesAsync` with `force: true`, as the controller does). The list logic (themes are features with `IsTheme()`, not always-enabled, not dependency-only, without the `hidden` manifest tag; admin theme = manifest tag `admin`) lives in `AdminController.Index` and must be extracted. For "make current" keep the controller's order: set the theme first and enable the feature last (its comment says this avoids using services of the shell that is disposed after the feature change). The four actions (`makeCurrent`, `reset`, `enable`, `disable`) are folded into one tool because they take the same argument and are all reversible; refusing to disable the current theme is an addition, the UI code does not check it. `Permissions.ApplyTheme` is declared in the module assembly and is the only permission the UI checks, including for enable and disable (the feature tools check `ManageFeatures` for other features). Switching the site theme is reversible but changes the whole public site at once; whether that deserves approval is an open question.

**Test prompts:**

- "Which theme is the site using right now?"
- "Switch the site to the Blog theme."
- "Reset the admin theme to the default."
- "Disable the Agency theme, we don't use it."

## Indexing — `OrchardCore.Indexing`, `OrchardCore.Indexing.Worker`

**What an admin can do in the UI:**

- **Search → Indexes** (`ManageIndexes`): list and search index profiles of every provider; create one by choosing a provider and source type (for example "Content in Lucene", "Content in Elasticsearch", "Content in Azure AI Search"); edit (display name; for the `Content` type: indexed content types, culture, index latest or published; provider part: analyzer, store source data, default search fields, query analyzer, allow Lucene query syntax or Elasticsearch search type); **Synchronize**, **Reset**, **Rebuild**, **Delete** (with force) per row and as bulk actions.
- `OrchardCore.Indexing.Worker` only adds the "Indexes Content Updater" background task (every minute).
- One dynamic permission `QueryIndex_{name}` per index profile (granted in Roles).

**Already covered:** recipe steps `CreateOrUpdateIndexProfile`, `ResetIndex`, `RebuildIndex` (usable through `importOrchardCoreRecipe`). Listing, reading, synchronizing and deleting are not covered. Which parts and fields of a content type are included in an index (`LuceneContentIndexSettings`, `ElasticContentIndexSettings`, `AzureAISearchContentIndexSettings` on type-parts and part-fields) are content definition settings, already reachable with `applyContentTypeDefinitionFromRecipe`.

| Tool | Kind | Approval | Permission | Description | Agent |
| --- | --- | --- | --- | --- | --- |
| `listIndexProfiles` | Read | no | `ManageIndexes` | Lists the search index profiles (name, provider, type, index name, indexed content types, created date) with an optional name or provider filter, and the provider and type combinations available to create a new one. Use it to find an index before searching, querying or rebuilding it. | SearchAgent |
| `getIndexProfile` | Read | no | `ManageIndexes` | Returns one index profile with all its settings (content types, culture, latest or published, analyzer, default search fields) and the names of the indexed fields. Use it before writing a search query or changing the profile. | SearchAgent |
| `saveIndexProfile` | Write | no | `ManageIndexes` | Creates an index profile for a provider and type (for example Lucene and Content) or updates an existing one by id or name, using the same JSON shape as the `CreateOrUpdateIndexProfile` recipe step. Creating also creates the physical index and starts indexing in the background; the index name, provider and type cannot be changed afterwards. | SearchAgent |
| `synchronizeIndexProfile` | Write | no | `ManageIndexes` | Triggers a background synchronization of one or more indexes, or with `reset` re-indexes every item from the beginning while keeping the existing entries. Use it when search results are stale; use `rebuildIndexProfile` only when the index structure changed. | SearchAgent |
| `rebuildIndexProfile` | Destructive | yes | `ManageIndexes` | Deletes and recreates the physical index of one or more index profiles and re-indexes everything in the background. Search on those indexes returns incomplete results until indexing finishes. | SearchAgent |
| `deleteIndexProfile` | Destructive | yes | `ManageIndexes` | Deletes one or more index profiles together with their physical indexes. Check first that no saved query, the site search settings or a content picker uses the index. | SearchAgent |

**Implementation notes:**

- Services (all in `OrchardCore.Indexing.Abstractions` / `OrchardCore.Indexing.Core`): `IIndexProfileManager` (`PageAsync`, `GetAllAsync`, `FindByIdAsync`, `FindByNameAsync`, `NewAsync(providerName, type, JsonNode data)`, `ValidateAsync`, `CreateAsync`, `UpdateAsync(profile, data)`, `DeleteAsync`, `ResetAsync`, `SynchronizeAsync`), the keyed `IIndexManager` per provider (`CreateAsync`, `RebuildAsync`, `DeleteAsync`, `ExistsAsync`), `IOptions<IndexingOptions>` (`Sources`, `Providers`).
- The sequences are only in `AdminController` and the recipe steps and must be repeated: create = `NewAsync` → `ValidateAsync` → `IIndexProfileManager.CreateAsync` → `IIndexManager.CreateAsync` (delete the profile again when it returns false) → `SynchronizeAsync`; reset = `ResetAsync` → `UpdateAsync` → `SynchronizeAsync`; rebuild = `ResetAsync` → `UpdateAsync` → `IIndexManager.RebuildAsync` → `SynchronizeAsync`; delete = `ExistsAsync` / `IIndexManager.DeleteAsync` then `IIndexProfileManager.DeleteAsync` (the UI's force option deletes the profile even when the provider index cannot be removed). `RebuildIndexStep` takes the distributed lock `IndexingService-{id}`; the tool should do the same.
- On update, drop `IndexName`, `ProviderName` and `Type` from the data: `DefaultIndexProfileHandler.PopulateAsync` would overwrite them, whereas the UI only sets the index name on creation.
- Field names for `getIndexProfile`: `LuceneIndexMetadata.IndexMappings.Fields`, `ElasticsearchIndexMetadata.IndexMappings` (`GetFieldPaths()`), `AzureAISearchIndexMetadata.IndexMappings` (`AzureFieldKey`). The Elasticsearch "Index info" page (`ElasticsearchIndexManager.GetIndexInfoAsync`, permission `ManageElasticIndexes`) can be folded into `getIndexProfile` as an optional detail.
- For Elasticsearch and Azure AI Search the create, rebuild and delete calls go to an external service; they are kept as Write and Destructive here (see Open questions).

**Test prompts:**

- "Which search indexes exist and what do they index?"
- "Create a Lucene index called `blog` for published BlogPost and Article items."
- "Search results are missing yesterday's posts, resync the `blog` index."
- "Rebuild the `site-search` index."

## Search — `OrchardCore.Search`

**What an admin can do in the UI:**

- **Settings → Search → Site Search** (`ManageSearchSettings`): choose the default index profile, the search page title and the input placeholder.
- Front end: `/search/{index?}?terms=` runs a plain-text search against an index (`QuerySearchIndex` with the index profile as resource, which the dynamic `QueryIndex_{name}` satisfies) and lists the matching content items with highlights.
- `SearchFormPart` (a content part for a search form widget).

**Already covered:** the search settings through the generic site settings tools; `SearchFormPart` through the content tools; deployment step "Search Settings". `searchForContentItems` searches the content store, not a search index, so it does not show what visitors find.

**Settings groups:** `SearchSettings` / group `search` / permission `ManageSearchSettings` / secrets: none.

| Tool | Kind | Approval | Permission | Description | Agent |
| --- | --- | --- | --- | --- | --- |
| `searchIndex` | Read | no | `QuerySearchIndex` on the index profile (`IndexingPermissions.QuerySearchIndex`, satisfied by `QueryIndex_{name}` or `ManageIndexes`) | Runs a plain-text search against an index profile (the default site search index when none is named) the way the site's search page does, and returns the matching content items with highlights, paged. Use it to check what visitors find for a term or to verify an index after indexing. | SearchAgent |

**Implementation notes:** resolve the keyed `ISearchService` by `indexProfile.ProviderName` and call `SearchAsync(indexProfile, terms, start, size)`; `SearchResult` has `ContentItemIds`, `Highlights`, `Latest`, `Success`, `TotalCount`. Load the items (published, or latest when `Latest` is true) to return display text and id, as `SearchController` does. Search services are registered only when `OrchardCore.Search` is enabled together with a provider (`LuceneSearchService`, `ElasticsearchService`, `AzureAISearchService`). This is the only way to query an Azure AI Search index from a tool.

**Test prompts:**

- "What does site search return for 'pricing'?"
- "Search the `blog` index for 'orchard' and show the first five hits."
- "Set the default search index to `site-search`." (generic settings tools, group `search`)

## Lucene — `OrchardCore.Lucene` (also `OrchardCore.Search.Lucene` obsolete alias, `OrchardCore.Search.Lucene.Worker`, `OrchardCore.Search.Lucene.ContentPicker`)

**What an admin can do in the UI:**

- **Search → Queries → Run Lucene Query** (`ManageLuceneIndexes`): pick a Lucene index, type a JSON query (Elasticsearch-like DSL, Liquid allowed) and JSON parameters, run it and see the documents, count and elapsed time.
- Provider section in the index profile editor (analyzer, store source data, default search fields, query analyzer, allow Lucene queries) and "Lucene" as a source for saved queries; index settings on type-parts and fields in the content type editor; a Lucene content picker editor for `ContentPickerField`.
- API: `api/lucene/content` and `api/lucene/documents` (`QueryLuceneApi`).

**Already covered:** index management by the Indexing tools above; legacy recipe steps `lucene-index`, `lucene-index-reset`, `lucene-index-rebuild` (usable through `importOrchardCoreRecipe`); saved Lucene queries by the Queries tools below; content definition settings by `applyContentTypeDefinitionFromRecipe`.

| Tool | Kind | Approval | Permission | Description | Agent |
| --- | --- | --- | --- | --- | --- |
| `runSearchQuery` | Read | no | `ManageLuceneIndexes` for a Lucene index, `ManageElasticIndexes` for an Elasticsearch index | Runs an ad-hoc JSON query (Elasticsearch-style DSL, with optional Liquid parameters) against a Lucene or Elasticsearch index profile and returns the matching documents and the count. Use it to test a query before saving it with `saveQuery`; not available for Azure AI Search indexes. | SearchAgent |

**Implementation notes:** the admin page logic (`ILuceneIndexStore.SearchAsync`, `LuceneAnalyzerManager`, `ILuceneQueryService`) is private to `AdminController`. The simplest route without a module reference is the one `LuceneApiController` uses: `IQueryManager.NewAsync(LuceneQuerySource.SourceName)` with `LuceneQueryMetadata { Index, Template }` (or the `data` overload with `Index` and `Template`), `ReturnContentItems = false`, then `ExecuteQueryAsync(query, parameters)`. Check first that the index profile exists and belongs to the provider. One tool serves both providers by reading `indexProfile.ProviderName`. The Worker feature only adds a background task and the ContentPicker feature only a field editor: no tools.

**Test prompts:**

- "Run a match-all query on the `blog` Lucene index and show five documents."
- "Query the `blog` index for documents whose `Content.ContentItem.ContentType` is BlogPost, newest first."

## Elasticsearch — `OrchardCore.Elasticsearch` (also `OrchardCore.Search.Elasticsearch` obsolete alias, `OrchardCore.Search.Elasticsearch.Worker`, `OrchardCore.Search.Elasticsearch.ContentPicker`)

**What an admin can do in the UI:**

- **Search → Queries → Run Elasticsearch Query** (`ManageElasticIndexes`, menu only shown when the connection is configured): same query runner as Lucene.
- **Index info** page per Elasticsearch index profile (`ManageElasticIndexes`): raw index information as JSON.
- Provider section in the index profile editor (analyzer, store source data, search type, default query, default search fields, query analyzer), "Elasticsearch" as a saved query source, index settings in the content type editor, an Elasticsearch content picker editor.
- API: `api/elasticsearch/content` and `api/elasticsearch/documents` (`QueryElasticsearchApi`).
- The connection (URL, credentials, index prefix, analyzers, token filters) is configuration only (`ElasticsearchConnectionOptions`, section `Search:Elasticsearch`); there is no settings page.

**Already covered:** index management by the Indexing tools; legacy recipe steps `ElasticIndexSettings`, `elastic-index-reset`, `elastic-index-rebuild`; saved queries by the Queries tools; ad-hoc queries by `runSearchQuery` (defined under Lucene, not a second tool); index info folded into `getIndexProfile`.

| Tool | Kind | Approval | Permission | Description | Agent |
| --- | --- | --- | --- | --- | --- |
| (no additional tool; `runSearchQuery` and `getIndexProfile` cover this module) | | | | | |

**Implementation notes:** for Elasticsearch `runSearchQuery` uses `ElasticsearchQuerySource.SourceName` with `ElasticsearchQueryMetadata { Index, Template }` through `IQueryManager`, mirroring `ElasticsearchApiController`. `ElasticsearchPermissions.ManageElasticIndexes` is implied by `ManageIndexes`. When `ElasticsearchConnectionOptions.ConfigurationExists()` is false the tool should say that Elasticsearch is not configured (the UI shows a "NotConfigured" view).

**Test prompts:**

- "Run this Elasticsearch query against the `products` index: { \"query\": { \"match\": { \"Content.ContentItem.DisplayText\": \"chair\" } } }."
- "Show me the mapping of the `products` Elasticsearch index."

## Azure AI Search — `OrchardCore.AzureAI` (also `OrchardCore.Search.AzureAI` obsolete alias)

**What an admin can do in the UI:**

- **Settings → Search → Azure AI Search** (menu shown with `ManageIndexes`, the editor itself requires `ManageAzureAISearchSettings`; hidden entirely when `AzureAISearchDefaultOptions.DisableUIConfiguration` is set): use custom configuration or the one from appsettings, endpoint, authentication type (Default, Managed Identity, API Key), identity client id, API key or a secret reference.
- Provider section in the index profile editor (analyzer, query analyzer, default search fields) and an "Included" index setting on type-parts and fields in the content type editor.
- With `OrchardCore.Secrets`: a row on the secret migration page that moves the stored API key into a secret.
- No query runner page and no saved query source for this provider in this checkout.

**Already covered:** index management by the Indexing tools; legacy recipe steps `azureai-index-create`, `azureai-index-reset`, `azureai-index-rebuild`; plain-text search by `searchIndex`; settings by the generic site settings tools.

**Settings groups:** `AzureAISearchDefaultSettings` / group `azureAISearch` / permission `ManageAzureAISearchSettings` / secrets: `ApiKey` (stored protected with Data Protection; mask it), `ApiKeySecretName` is a reference to a secret, not a secret itself. Saving calls `IOptionsUpdateNotifier.RequestUpdate<AzureAISearchDefaultOptions>()`. The API key must be written through the same protector (`AzureAISearchDefaultOptionsConfigurations.ProtectorName`), not as plain text.

| Tool | Kind | Approval | Permission | Description | Agent |
| --- | --- | --- | --- | --- | --- |
| (no dedicated tool) | | | | | |

**Implementation notes:** `AzureAISearchPermissions.ManageAzureAISearchSettings` is defined in `OrchardCore.AzureAI.Core` but no `IPermissionProvider` in this checkout returns it (searched the whole `src` tree), so it cannot be granted to a role in the Roles UI; whether that is intended is unverified. The generic settings tool must honour `DisableUIConfiguration` (the driver returns nothing in that case).

**Test prompts:**

- "Is Azure AI Search configured from appsettings or from the admin?" (generic settings tools, group `azureAISearch`)
- "Create an Azure AI Search index for Product items." (`saveIndexProfile`)

## Queries — `OrchardCore.Queries`, `OrchardCore.Queries.Core`, `OrchardCore.Queries.Sql`

**What an admin can do in the UI:**

- **Search → Queries → All Queries** (`ManageQueries`): list and search saved queries, create one for a source (Sql, Lucene, Elasticsearch), edit (name, optional JSON schema, template, index for search sources, return content items or documents), delete, bulk delete; each row links to the matching "Run query" page with the template loaded.
- **Search → Queries → Run SQL Query** (`ManageSqlQueries`, feature `OrchardCore.Queries.Sql`): type a SQL template (Liquid allowed) and JSON parameters, run it against the tenant database and see the generated raw SQL, the rows and the elapsed time.
- API: `api/queries/{name}` executes a saved query (`ExecuteApi_{name}`, implied by `ExecuteApiAll` and `ManageQueries`). Saved queries are also callable from Liquid (`Queries.Name | query`), Razor, scripts and as GraphQL fields.

**Already covered:** recipe step `Queries` (create or update; usable through `importOrchardCoreRecipe`). Listing, deleting and running are not covered.

| Tool | Kind | Approval | Permission | Description | Agent |
| --- | --- | --- | --- | --- | --- |
| `listQueries` | Read | no | `ManageQueries` | Lists the saved queries with name, source (Sql, Lucene, Elasticsearch), template, target index, result schema and whether they return content items, plus the query sources enabled on the site; supports a name filter and paging. Use it to find a query to run or edit. | SearchAgent |
| `saveQuery` | Security | yes | `ManageQueries`, and also `ManageSqlQueries` when the source is Sql | Creates or updates a saved query: name, source, template (a SQL SELECT or a JSON search query, Liquid allowed), index for search sources, optional result schema and the return-content-items flag. A saved query becomes callable from Liquid, GraphQL and `api/queries/{name}`, so test the template first with `runSqlQuery` or `runSearchQuery`. | SearchAgent |
| `deleteQuery` | Destructive | yes | `ManageQueries` | Deletes one or more saved queries by name. Templates, GraphQL clients and API consumers that call them will stop getting results. | SearchAgent |
| `runQuery` | Read | no | `ExecuteApi_{name}` (`QueryPermissions.CreatePermissionForQuery(name)`, implied by `ExecuteApiAll` and `ManageQueries`) | Executes a saved query by name with optional parameters and returns its rows or content items. Use it to answer data questions with queries an administrator already defined. | SearchAgent |
| `runSqlQuery` | Security | yes | `ManageSqlQueries` | Runs an ad-hoc read-only SQL SELECT (Orchard SQL dialect, table prefix applied automatically, optional parameters) against the site's database and returns the rows. It can read any table, including user and settings records, so use it only for an explicit reporting or diagnostics request and always limit the rows. | SearchAgent |

**Implementation notes:**

- Services: `IQueryManager` (`ListQueriesAsync`, `PageQueriesAsync`, `GetQueryAsync`, `NewAsync(source, JsonNode data)`, `UpdateAsync(query, data)`, `SaveAsync`, `DeleteQueryAsync`, `ExecuteQueryAsync(query, parameters)`) in `OrchardCore.Queries.Abstractions`; `IQuerySource` services give the enabled sources. The data shape for every source is `{ Name, Source, Schema, ReturnContentItems, Template, Index }` (`SqlQueryHandler`, `LuceneQueryHandler`, `ElasticsearchQueryHandler` read `Template` and `Index` from the data).
- Validation only in display drivers, to repeat: name required and equal to `ToSafeName()`, unique name, schema must be JSON (`QueryDisplayDriver`); template required, index required for search sources; for Sql, `SqlParser.Validate` when the template has no Liquid, and a warning when it has Liquid output expressions (`SqlLiquidOutputExpressionDetector`). Edit with a new name is delete then update.
- SQL is SELECT-only: `SqlParser` rejects anything else ("Only SELECT statements are supported.") and rewrites table names with the tenant prefix. It is still a raw read of the tenant database: the `Document` table holds user records with password hashes, site settings and other modules' data, and no content permission applies. `ManageSqlQueries` is flagged `isSecurityCritical`, and the default Editor role has it. Hence Security with approval, a forced row limit, and no other tool that can run unreviewed SQL without approval.
- That is also why `saveQuery` is Security with approval for every source: otherwise the model could save a Sql query and run it through `runQuery` without approval. The UI lets a user with only `ManageQueries` save a Sql query; the tool is stricter on purpose.
- `runSqlQuery` without a module reference: `IQueryManager.NewAsync("Sql", data with Template)` then `ExecuteQueryAsync`. Drawback: `SqlQuerySource` logs parse errors and returns an empty result. To return parse errors and the generated SQL like the admin page does, the tool needs `SqlParser` (public class, `Validate` is internal) from the `OrchardCore.Queries` module assembly.
- `runQuery` should cap the number of returned rows and the size of each row.

**Test prompts:**

- "Which saved queries do we have and what do they run against?"
- "Run the `RecentBlogPosts` query with size 5."
- "How many content items of each type are there? Use SQL."
- "Save a Lucene query `LatestArticles` on the `blog` index that returns the ten newest Article items."

## GraphQL — `OrchardCore.Apis.GraphQL`

**What an admin can do in the UI:**

- **Tools → GraphiQL** (`ExecuteGraphQL`): an in-browser IDE to explore the schema and run GraphQL queries against the endpoint (`/api/graphql` by default). Mutations additionally need `ExecuteGraphQLMutations`. Limits (max depth, complexity, number of results, expose exceptions) are configuration only (section `Apis:GraphQL`).

**Already covered:** nothing. `searchForContentItems` and `getContentItemById` cover simple content reads.

| Tool | Kind | Approval | Permission | Description | Agent |
| --- | --- | --- | --- | --- | --- |
| `runGraphQLQuery` | Read | no | `ExecuteGraphQL` | Executes a GraphQL query (introspection included) with optional variables against the site's GraphQL schema and returns the JSON result. Use it for structured content reads that need nested fields, filters or several types at once; mutations are rejected. | SearchAgent |

**Implementation notes:** the execution logic is private to `GraphQLMiddleware.ExecuteAsync` and must be extracted or repeated: `ISchemaFactory.GetSchemaAsync()`, `IDocumentExecuter.ExecuteAsync` with `DocumentValidator.CoreRules` plus every registered `IValidationRule` (`MaxNumberOfResultsValidationRule`, `RequiresPermissionValidationRule`) plus a `ComplexityValidationRule` built from `GraphQLSettings`, `UserContext = settings.BuildUserContext(httpContext)`, `User`, `RequestServices`, and the `IDocumentExecutionListener` for data loaders. The tool needs the GraphQL.NET package and `OrchardCore.Apis.GraphQL.Abstractions`. Reject operations of type mutation in the tool (the core schema drops the Mutation root when no module adds fields; none were found in this checkout). `ExecuteGraphQL` is implied by `ExecuteGraphQLMutations`, which only the Administrator role has by default. Named queries (`INamedQueryProvider`) can be supported with an optional argument.

**Test prompts:**

- "With GraphQL, list the title and author of the five newest blog posts."
- "What fields does the GraphQL schema expose for the Article type?"

## No tools needed

| Module | Reason | Settings group (if any) |
| --- | --- | --- |
| `OrchardCore.Media.AmazonS3` (`OrchardCore.Media.AmazonS3`, `.ImageCache`, obsolete `.ImageSharpImageCache`) | Storage provider configured only in appsettings. The only page is read-only **Settings → Media → Amazon S3 Options** (bucket name, base path, create bucket; permission `ViewAmazonS3MediaOptions`). `getMediaOptions` reports that the feature is enabled. | none |
| `OrchardCore.Media.Azure` (`OrchardCore.Media.Azure.Storage`, `.ImageCache`, obsolete `.ImageSharpImageCache`) | Storage provider configured only in appsettings. The only page is read-only **Settings → Media → Azure Blob Options** (container, base path, create or remove container flags, connection string shown only as Configured or Not Configured; permission `ViewAzureMediaOptions`). Never return the connection string. | none |
| `OrchardCore.Media.Indexing.OpenXML` | No UI. Registers text extraction for `.docx` and `.pptx`; `getMediaFile` uses it when enabled. | none |
| `OrchardCore.Media.Indexing.Pdf` | No UI. Registers text extraction for `.pdf`; `getMediaFile` uses it when enabled. | none |
| `OrchardCore.Media` sub-features `OrchardCore.Media.Slugify`, `OrchardCore.Media.Tus`, `OrchardCore.Media.SignalR`, `OrchardCore.Media.Security`, `OrchardCore.Media.Indexing`, `OrchardCore.Media.Indexing.Text` | Behaviour switches with no admin page of their own (name slugging, resumable upload transport, live gallery updates, per-folder view permissions granted in Roles, media text indexing). Enabled and disabled with the existing feature tools. | none |
| `OrchardCore.Liquid` (`OrchardCore.Liquid`, `OrchardCore.Liquid.Core`) | No admin page. Provides the Liquid engine, filters, `LiquidPart` and `LiquidField`, which are content edits covered by the content tools. Note for those tools: `LiquidContentAuthorizationHandler` fails edit and publish permissions on content types containing a Liquid part or field unless the user has `ManageLiquidTemplates`, and the part handler validates the Liquid syntax. | none |
| `OrchardCore.Resources` | Always-enabled rendering infrastructure (resource manifest, Liquid `script`, `style`, `link`, `meta` tags). Options come from configuration (section `Resources`). | none |
| `OrchardCore.Rules` | No controller and no menu. Supplies condition types (All, Any, Boolean, Homepage, Url, Culture, Role, Javascript, IsAuthenticated, IsAnonymous, ContentType) and operators that the Layers module edits through its own `LayerRuleController`. Any rule tool belongs to the Layers group; the condition catalog is `ConditionOptions`. | none |
| `OrchardCore.Scripting` | Always-enabled JavaScript engine and global methods for workflows, recipes and rule conditions. No UI and no way to run a script from the admin. | none |
| `OrchardCore.OpenApi` (`OrchardCore.OpenApi`, `.SwaggerUI`, `.ReDocUI`, `.ScalarUI`) | One settings page (**Settings → OpenApi**); the documentation UIs are enabled as features with the existing feature tools. | `OpenApiSettings` / group `openapi` / permission `ManageOpenApi` / secrets: none. Every save calls `IShellReleaseManager.RequestRelease()` (tenant reload), and `AllowAnonymousSchemaAccess` opens the API schema to anonymous users, so the generic `updateSiteSettings` should treat this group as Security. |

## Proposed agents for this group

| Agent | Purpose (one sentence) | Tools | Could merge with |
| --- | --- | --- | --- |
| `MediaAgent` | Manages the media library: finds, imports, moves, copies and deletes files and folders, and manages media profiles and the media cache. | `listMediaFiles`, `getMediaFile`, `getMediaOptions`, `createMediaFolder`, `importMediaFromUrl`, `saveMediaTextFile`, `moveMediaFile`, `copyMediaFile`, `deleteMediaFile`, `deleteMediaFolder`, `listMediaProfiles`, `saveMediaProfile`, `deleteMediaProfile`, `purgeMediaCache` (14) | ContentAgent would stay under 25 only if it takes just the two read tools (`listMediaFiles`, `getMediaFile`), which it should have anyway; a full merge would give ContentAgent 31 tools. Could absorb other file-like areas (for example downloads or document stores from CrestApps modules). |
| `DesignAgent` | Changes how the site is rendered: Liquid templates for the site and the admin, placement rules, shortcode templates and the current themes. | `listTemplates`, `getTemplate`, `saveTemplate`, `deleteTemplate`, `listPlacements`, `savePlacement`, `deletePlacement`, `listShortcodes`, `saveShortcodeTemplate`, `deleteShortcodeTemplate`, `listThemes`, `setTheme` (12) | The layout areas of other groups (Layers and widgets, menus, admin menu, custom CSS or site-wide HTML injection settings) as one "site design" agent. |
| `SearchAgent` | Manages search indexes and saved queries and runs searches and queries (index, SQL, GraphQL) to answer data questions. | `listIndexProfiles`, `getIndexProfile`, `saveIndexProfile`, `synchronizeIndexProfile`, `rebuildIndexProfile`, `deleteIndexProfile`, `searchIndex`, `runSearchQuery`, `listQueries`, `saveQuery`, `deleteQuery`, `runQuery`, `runSqlQuery`, `runGraphQLQuery` (14) | Can be split into an index agent (first 8) and a query agent (last 6). The query half could merge with the generic `data-analyst` agent or with a reporting agent. |

## Open questions

- Module-assembly dependency. `CrestApps.OrchardCore.AI.Agent` references only abstractions and core packages and mirrors Orchard permissions in `OrchardCorePermissions` to avoid module references, and the repository rule in `CrestApps.OrchardCore/CLAUDE.md` says module code never uses a type from another module assembly. In this group these services and models exist only inside module assemblies: `TemplatesManager`, `AdminTemplatesManager`, `Template` (OrchardCore.Templates); `PlacementsManager` (OrchardCore.Placements); `ShortcodeTemplatesManager`, `ShortcodeTemplate` (OrchardCore.Shortcodes); `MediaProfilesManager`, `MediaProfile`, `MediaDirectoryTreeCache`, `AttachedMediaFieldFileService` (OrchardCore.Media); `ISiteThemeService` (OrchardCore.Themes); `SqlParser` (OrchardCore.Queries). So 16 of the 40 tools need a decision (the 4 template, 3 placement, 2 shortcode-template, 3 media-profile and 2 theme tools, and the 2 folder tools for the tree-cache invalidation), and two more are limited without it (`listShortcodes` cannot return template content, `runSqlQuery` cannot return parse errors): reference the module packages (against that rule), resolve by reflection, implement saves through the recipe steps (which leaves list, get and delete without a route), or get the managers moved to core libraries upstream in Orchard Core. Permissions declared in module assemblies and therefore to be mirrored by name: `ManageTemplates`, `ManageAdminTemplates`, `ManagePlacements`, `ApplyTheme`, `ViewAmazonS3MediaOptions`, `ViewAzureMediaOptions`.
- `importOrchardCoreRecipe` bypasses the per-area checks proposed here: with one permission (`ManageRecipes`) and one approval it can run `media` (any URL, overwrite, restricted extensions), `Templates`, `AdminTemplates`, `ShortcodeTemplates`, `Queries` (including Sql) and `Themes`. Should that tool refuse or separately confirm these step names once dedicated tools exist?
- Approval for high-impact but reversible writes. By the brief's rule `setTheme`, `savePlacement`, `saveIndexProfile`, `synchronizeIndexProfile` and `purgeMediaCache` are Write without approval. `setTheme` changes the whole public site at once, and for Elasticsearch and Azure AI Search `saveIndexProfile` and `rebuildIndexProfile` call an external (possibly billed) service. Should any of these be raised to approval?
- `runSqlQuery` is classified Security with approval although it only reads, because it bypasses every content and user permission and can return password hashes and stored settings. Confirm that classification, and decide whether the tool should also refuse some tables or columns, and what the row limit is.
- `saveQuery` requires approval for all sources to close the "save a Sql query, then run it with `runQuery`" path. The alternative is a no-approval `saveQuery` limited to search sources plus a separate approved `saveSqlQuery`.
- `saveMediaTextFile` is Security with approval because, with the default options, the text extensions it can write are mostly the restricted ones (`.css`, `.js`, `.svg`). The alternative is a no-approval tool that refuses restricted extensions, which with defaults would only write `.csv`.
- Uploading a file the user attaches in the chat is the main Media UI action and is not covered: it needs the chat attachment (binary) to be reachable from a tool. Is there a mechanism for that (for example the AI documents feature), so a `saveMediaFileFromAttachment` tool can be added?
- A `renderLiquid` (or template preview) tool would let the model test a template against a content item before `saveTemplate`, as the UI preview does. Rendering arbitrary Liquid on the server reads data without permission checks, so it would be Security with approval. Wanted?
- Default role grants make the Security tools reachable by Editors: the default Editor stereotype has `ManageTemplates`, `ManageLiquidTemplates`, `ManageShortcodeTemplates`, `ManageQueries`, `ManageSqlQueries` and `UploadRestrictedMedia`. Is approval enough, or should these tools be limited to profiles used by administrators?
- `ManageAzureAISearchSettings` is not returned by any permission provider in this checkout, while the menu entry uses `ManageIndexes`. Which permission should the generic settings tool check for group `azureAISearch`?
- The existing tools read (for example `DisableFeatureTool`) do not call `IAuthorizationService` for the Orchard permission inside the tool; access is gated per tool by `AIPermissions.AccessAITool`. The Permission column above assumes each new tool checks the listed permission for the calling user, and for media with the path as resource. Confirm that this is the intended pattern (unverified for all existing tools).
- Read tools that other agents need: `listMediaFiles`, `getMediaFile`, `listMediaProfiles` and `listShortcodes` are needed by ContentAgent to fill media fields and write bodies. Should they be listed on both agents, or ticked directly on the main assistant?
