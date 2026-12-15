using System.Security.Claims;
using CrestApps.OrchardCore.Products.Core.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Contents;
using YesSql;

namespace CrestApps.OrchardCore.Products.Core.Services;

/// <summary>
/// Loads a product and saves a change to it as the content editor's buttons do, for every module that changes a product
/// outside its editor (the AI tools of Products, Inventory, Shipping, Marketplace, Markets, Downloads, Memberships,
/// Subscriptions...). A change is saved in a draft or published, as the caller asks; publishing needs <c>PublishContent</c>
/// on the product and is refused while the product has a pending draft, because that would publish someone's unrelated
/// edits. A product never published has only its draft, so a change asked to be published stays in that draft. A
/// published product whose type is not versionable keeps no draft, so a change that is not asked to be published is
/// refused: saving it would take the product out of the shop. The change is checked by the content handlers, and one that
/// is not valid is undone, so nothing of it is saved; what earlier work of the same session saved is kept.
/// </summary>
public sealed class ProductChangeService
{
    /// <summary>
    /// The description of the <c>publish</c> argument of the AI tools that change a product.
    /// </summary>
    public const string PublishDescription = "Left out or true: publish the change at once, which needs the permission to publish the product and is refused while the product has other unpublished changes; for a product never published the change stays in its draft. false to save it in a draft, which the shop shows only once it is published; that is refused for a published product whose type keeps no drafts (it is not versionable), where a change is published at once.";

    private readonly IContentManager _contentManager;
    private readonly IContentDefinitionManager _contentDefinitionManager;
    private readonly IAuthorizationService _authorizationService;
    private readonly IServiceProvider _serviceProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProductChangeService"/> class.
    /// </summary>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="serviceProvider">The services of the scope, for the session the change is written in when there is one.</param>
    public ProductChangeService(
        IContentManager contentManager,
        IContentDefinitionManager contentDefinitionManager,
        IAuthorizationService authorizationService,
        IServiceProvider serviceProvider)
    {
        _contentManager = contentManager;
        _contentDefinitionManager = contentDefinitionManager;
        _authorizationService = authorizationService;
        _serviceProvider = serviceProvider;
    }

    /// <summary>
    /// Gets whether a content type has a part.
    /// </summary>
    /// <param name="type">The content type.</param>
    /// <param name="partName">The part's technical name.</param>
    /// <returns><see langword="true"/> when the type has the part.</returns>
    public static bool HasPart(ContentTypeDefinition type, string partName)
        => type is not null && type.Parts.Any(part => string.Equals(part.PartDefinition?.Name, partName, StringComparison.Ordinal));

    /// <summary>
    /// Loads the latest version of a product: a content item whose type has the Product part.
    /// </summary>
    /// <param name="contentItemId">The product's content item id.</param>
    /// <returns>The product and its type, or the sentence that says why it cannot be used.</returns>
    public async Task<(ContentItem Product, ContentTypeDefinition Type, string Error)> LoadAsync(string contentItemId)
    {
        var item = string.IsNullOrWhiteSpace(contentItemId) ? null : await _contentManager.GetAsync(contentItemId.Trim(), VersionOptions.Latest);
        var type = item is null ? null : await _contentDefinitionManager.GetTypeDefinitionAsync(item.ContentType);

        if (item is null || !HasPart(type, nameof(ProductPart)))
        {
            return (null, null, $"Nothing was done: no product has the content item id '{contentItemId}'. Use listProducts to find it.");
        }

        return (item, type, null);
    }

    /// <summary>
    /// Saves a change to a product as the content editor's buttons do.
    /// </summary>
    /// <param name="caller">The person the change is made for.</param>
    /// <param name="latest">The latest version of the product.</param>
    /// <param name="publish">Whether the caller asked to publish the change.</param>
    /// <param name="alter">The change.</param>
    /// <returns>The saved version and whether it was published, or the sentence that says why nothing was saved.</returns>
    public async Task<(ContentItem Item, bool Published, string Error)> SaveAsync(ClaimsPrincipal caller, ContentItem latest, bool publish, Action<ContentItem> alter)
    {
        ArgumentNullException.ThrowIfNull(latest);
        ArgumentNullException.ThrowIfNull(alter);

        var published = latest.Published ? latest : await _contentManager.GetAsync(latest.ContentItemId, VersionOptions.Published);
        var hasPendingDraft = published is not null && published.ContentItemVersionId != latest.ContentItemVersionId;

        // A type that is not versionable keeps one version: asking for a draft of its published product unpublishes
        // that version (GetAsync with DraftRequired), which takes the product out of the shop.
        var definition = latest.Published
            ? await _contentDefinitionManager.GetTypeDefinitionAsync(latest.ContentType)
            : null;
        var keepsNoDrafts = definition is not null && !definition.IsVersionable();

        if (keepsNoDrafts && !publish)
        {
            return (null, false, $"Nothing was changed: the product type '{latest.ContentType}' keeps no drafts, so a change to a published product is published at once. Pass publish: true to make the change, which needs the permission to publish this product.");
        }

        // A product never published has only its draft: publishing the change would make the whole unfinished draft
        // live, so the change stays in the draft.
        publish = publish && published is not null;

        if (publish && hasPendingDraft)
        {
            return (null, false, "Nothing was changed: the product has unpublished changes, and publishing this change would publish them too. Publish or discard the draft first, or pass publish: false to save the change in the draft.");
        }

        if (publish && !await _authorizationService.AuthorizeAsync(caller, CommonPermissions.PublishContent, latest))
        {
            return (null, false, keepsNoDrafts
                ? $"Nothing was changed: publishing the change needs the permission to publish this product, and the product type '{latest.ContentType}' keeps no drafts to save it in."
                : "Nothing was changed: publishing the change needs the permission to publish this product. Pass publish: false to save it in a draft that a publisher can publish.");
        }

        // Several changes of one request share this session. Write what earlier work saved first, so a change refused
        // below undoes only itself.
        var session = _serviceProvider.GetService<ISession>();

        if (session is not null)
        {
            await session.SaveChangesAsync();
        }

        // The content manager keeps the items it loaded before the flush; reading them again would hand back an instance
        // the flushed session no longer tracks, and saving it would fail with "An object with the same identity is already
        // part of this transaction". Forget them so the draft below is read from the store.
        _serviceProvider.GetService<IContentManagerSession>()?.Clear();

        var item = await _contentManager.GetAsync(latest.ContentItemId, VersionOptions.DraftRequired);

        alter(item);

        await _contentManager.UpdateAsync(item);

        var validation = await _contentManager.ValidateAsync(item);

        if (!validation.Succeeded)
        {
            // Undo only this change: what earlier work saved is already written, and the session stays usable. The
            // content manager still caches the changed version, so forget it as well.
            if (session is not null)
            {
                await session.ResetAsync();
            }

            _serviceProvider.GetService<IContentManagerSession>()?.Clear();

            return (null, false, $"Nothing was saved: the product is not valid. {string.Join(" ", validation.Errors.Select(error => error.ErrorMessage))}");
        }

        if (!publish)
        {
            await _contentManager.SaveDraftAsync(item);

            return (item, false, null);
        }

        if (!await _contentManager.PublishAsync(item))
        {
            return (null, false, "The change was saved in a draft but not published: a publishing rule of the site stopped it. Publish the product from its editor.");
        }

        return (item, true, null);
    }

    /// <summary>
    /// Creates a product of a product type as the content editor's Create page does: the new item is owned by the caller,
    /// who needs <c>EditContent</c> on it (and <c>PublishContent</c> to publish), it is checked by the content handlers
    /// before anything is written, and it is published or saved as a draft, as the caller asks.
    /// </summary>
    /// <param name="caller">The person the product is created for.</param>
    /// <param name="type">The product type, which has the Product part.</param>
    /// <param name="publish">Whether the caller asked to publish the new product.</param>
    /// <param name="alter">Fills the new product in.</param>
    /// <returns>The created product and whether it was published, or the sentence that says why nothing was created.
    /// A product that was created but stopped by a publishing rule comes back with a sentence that says so.</returns>
    public async Task<(ContentItem Item, bool Published, string Error)> CreateAsync(ClaimsPrincipal caller, ContentTypeDefinition type, bool publish, Action<ContentItem> alter)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(alter);

        if (!HasPart(type, nameof(ProductPart)))
        {
            return (null, false, $"Nothing was created: '{type.Name}' is not a product type (it has no Product part).");
        }

        var item = await _contentManager.NewAsync(type.Name);

        // As the Create page: the new item belongs to the caller, so the permissions for one's own content count.
        item.Owner = caller?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        item.Author = caller?.Identity?.Name;

        if (!await _authorizationService.AuthorizeAsync(caller, CommonPermissions.EditContent, item))
        {
            return (null, false, $"Nothing was created: you are not allowed to create {type.DisplayName ?? type.Name} products.");
        }

        if (publish && !await _authorizationService.AuthorizeAsync(caller, CommonPermissions.PublishContent, item))
        {
            return (null, false, "Nothing was created: publishing the product needs the permission to publish it. Pass publish: false to create it as a draft that a publisher can publish.");
        }

        alter(item);

        var validation = await _contentManager.ValidateAsync(item);

        if (!validation.Succeeded)
        {
            return (null, false, $"Nothing was created: the product is not valid. {string.Join(" ", validation.Errors.Select(error => error.ErrorMessage))}");
        }

        if (!await _contentManager.CreateAsync(item, VersionOptions.Draft))
        {
            return (null, false, "Nothing was created: a rule of the site stopped the product from being created.");
        }

        if (!publish)
        {
            return (item, false, null);
        }

        if (!await _contentManager.PublishAsync(item))
        {
            return (item, false, "The product was created as a draft but not published: a publishing rule of the site stopped it. Publish it from its editor.");
        }

        return (item, true, null);
    }

    /// <summary>
    /// Publishes a product's latest version, as the content list's Publish action does. It needs <c>PublishContent</c> on
    /// the product.
    /// </summary>
    /// <param name="caller">The person the change is made for.</param>
    /// <param name="latest">The latest version of the product.</param>
    /// <returns><see langword="null"/> when the product was published, or the sentence that says why not.</returns>
    public async Task<string> PublishAsync(ClaimsPrincipal caller, ContentItem latest)
    {
        ArgumentNullException.ThrowIfNull(latest);

        if (!await _authorizationService.AuthorizeAsync(caller, CommonPermissions.PublishContent, latest))
        {
            return "Nothing was changed: publishing the product needs the permission to publish it.";
        }

        if (latest.Published)
        {
            return "Nothing was changed: the product is published already and has no unpublished changes.";
        }

        return await _contentManager.PublishAsync(latest)
            ? null
            : "Nothing was published: a publishing rule of the site stopped it. Publish the product from its editor.";
    }

    /// <summary>
    /// Takes a product off sale by unpublishing it, as the content list's Unpublish action does: its published version
    /// becomes a draft, so the shop no longer shows or sells it. It needs <c>PublishContent</c> on the product.
    /// </summary>
    /// <param name="caller">The person the change is made for.</param>
    /// <param name="latest">The latest version of the product.</param>
    /// <returns><see langword="null"/> when the product was unpublished, or the sentence that says why not.</returns>
    public async Task<string> UnpublishAsync(ClaimsPrincipal caller, ContentItem latest)
    {
        ArgumentNullException.ThrowIfNull(latest);

        if (!await _authorizationService.AuthorizeAsync(caller, CommonPermissions.PublishContent, latest))
        {
            return "Nothing was changed: unpublishing the product needs the permission to publish it.";
        }

        var published = latest.Published ? latest : await _contentManager.GetAsync(latest.ContentItemId, VersionOptions.Published);

        if (published is null)
        {
            return "Nothing was changed: the product is not published, so it is not on sale.";
        }

        return await _contentManager.UnpublishAsync(published)
            ? null
            : "Nothing was changed: a rule of the site stopped the product from being unpublished.";
    }

    /// <summary>
    /// Deletes a product with all its versions, as the content list's Delete action does. Orders keep what they recorded
    /// of it. It needs <c>DeleteContent</c> on the product.
    /// </summary>
    /// <param name="caller">The person the change is made for.</param>
    /// <param name="latest">The latest version of the product.</param>
    /// <returns><see langword="null"/> when the product was deleted, or the sentence that says why not.</returns>
    public async Task<string> DeleteAsync(ClaimsPrincipal caller, ContentItem latest)
    {
        ArgumentNullException.ThrowIfNull(latest);

        if (!await _authorizationService.AuthorizeAsync(caller, CommonPermissions.DeleteContent, latest))
        {
            return "Nothing was deleted: deleting the product needs the permission to delete it.";
        }

        return await _contentManager.RemoveAsync(latest)
            ? null
            : "Nothing was deleted: a rule of the site stopped the product from being deleted.";
    }

    /// <summary>
    /// Gets the service from a tool's services, or makes one from them when the host did not register it.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The service.</returns>
    public static ProductChangeService From(IServiceProvider services)
        => ActivatorUtilities.GetServiceOrCreateInstance<ProductChangeService>(services);
}
