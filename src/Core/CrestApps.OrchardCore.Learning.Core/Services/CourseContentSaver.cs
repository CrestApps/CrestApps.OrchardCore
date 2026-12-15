using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Contents;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Learning.Core.Services;

/// <summary>
/// The outcome of a save by <see cref="CourseContentSaver"/>.
/// </summary>
/// <param name="Item">The saved version, or <see langword="null"/> when nothing was saved.</param>
/// <param name="Published">Whether the change was published.</param>
/// <param name="Errors">Why nothing was saved; empty on success.</param>
public sealed record CourseSaveResult(ContentItem Item, bool Published, IReadOnlyList<string> Errors)
{
    /// <summary>
    /// Gets whether the change was saved.
    /// </summary>
    public bool Succeeded => Errors.Count == 0;
}

/// <summary>
/// Saves a change to a course or a course item as the content editor's buttons do, for the authoring AI tools. A
/// published item with no pending draft is published again with the change, which needs <c>PublishContent</c>; a
/// person who may not publish saves the change in a draft. An item never published, or one with a pending draft, gets
/// the change in that draft, which is never published here because that would publish someone's other edits. A change
/// that is not valid is undone, so nothing of it is saved; what earlier tool calls of the chat message saved is kept.
/// </summary>
public sealed class CourseContentSaver
{
    private readonly IContentManager _contentManager;
    private readonly IContentDefinitionManager _contentDefinitionManager;
    private readonly IAuthorizationService _authorizationService;
    private readonly IServiceProvider _services;

    /// <summary>
    /// Initializes a new instance of the <see cref="CourseContentSaver"/> class.
    /// </summary>
    public CourseContentSaver(
        IContentManager contentManager,
        IContentDefinitionManager contentDefinitionManager,
        IAuthorizationService authorizationService,
        IServiceProvider services)
    {
        _contentManager = contentManager;
        _contentDefinitionManager = contentDefinitionManager;
        _authorizationService = authorizationService;
        _services = services;
    }

    /// <summary>
    /// Saves a change.
    /// </summary>
    /// <param name="user">The person saving.</param>
    /// <param name="latest">The latest version of the item.</param>
    /// <param name="saveAsDraft">Whether the person asked to keep the change in a draft.</param>
    /// <param name="alter">The change; it returns the errors that stop the save.</param>
    /// <returns>The outcome.</returns>
    public async Task<CourseSaveResult> SaveAsync(ClaimsPrincipal user, ContentItem latest, bool saveAsDraft, Func<ContentItem, Task<IReadOnlyList<string>>> alter)
    {
        ArgumentNullException.ThrowIfNull(latest);
        ArgumentNullException.ThrowIfNull(alter);

        var published = latest.Published ? latest : await _contentManager.GetAsync(latest.ContentItemId, VersionOptions.Published);
        var hasPendingDraft = published is not null && published.ContentItemVersionId != latest.ContentItemVersionId;
        var definition = await _contentDefinitionManager.GetTypeDefinitionAsync(latest.ContentType);
        var keepsNoDrafts = latest.Published && definition is not null && !definition.IsVersionable();
        var publish = published is not null && !hasPendingDraft && !saveAsDraft;

        if (publish && !await _authorizationService.AuthorizeAsync(user, CommonPermissions.PublishContent, latest))
        {
            if (keepsNoDrafts)
            {
                return Fail("publishing the change needs the permission to publish this item, and its type keeps no drafts to save it in.");
            }

            publish = false;
        }

        if (keepsNoDrafts && !publish)
        {
            return Fail("the item's type keeps no drafts, so a change to a published item is published at once. Leave saveAsDraft out.");
        }

        // The tool calls of one chat message share this session. Write what earlier calls saved first, so a change
        // refused below undoes only itself.
        var session = _services.GetService<ISession>();

        if (session is not null)
        {
            await session.SaveChangesAsync();
        }

        // The content manager keeps the items it loaded before the flush; reading them again would hand back an instance
        // the flushed session no longer tracks, and saving it would fail with "An object with the same identity is already
        // part of this transaction". Forget them so the draft below is read from the store.
        _services.GetService<IContentManagerSession>()?.Clear();

        var item = await _contentManager.GetAsync(latest.ContentItemId, VersionOptions.DraftRequired);
        var errors = await alter(item) ?? [];

        if (errors.Count == 0)
        {
            await _contentManager.UpdateAsync(item);

            var validation = await _contentManager.ValidateAsync(item);

            if (!validation.Succeeded)
            {
                errors = validation.Errors.Select(error => error.ErrorMessage).ToArray();
            }
        }

        if (errors.Count > 0)
        {
            // Undo only this change; the content manager still caches the changed version, so forget it as well.
            if (session is not null)
            {
                await session.ResetAsync();
            }

            _services.GetService<IContentManagerSession>()?.Clear();

            return new CourseSaveResult(null, false, errors);
        }

        if (!publish)
        {
            await _contentManager.SaveDraftAsync(item);

            return new CourseSaveResult(item, false, []);
        }

        if (!await _contentManager.PublishAsync(item))
        {
            return new CourseSaveResult(item, false, []);
        }

        return new CourseSaveResult(item, true, []);
    }

    private static CourseSaveResult Fail(string error)
        => new(null, false, [error]);
}
