using CrestApps.OrchardCore.AI.Core;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Records;
using OrchardCore.Contents;
using YesSql;
using YSession = YesSql.ISession;

namespace CrestApps.OrchardCore.AI.Agent.Contents;

/// <summary>
/// Finds the content item a call would make a second time. When one call of a batch fails, a model tends to send the whole
/// batch again, and the site then shows each item twice.
/// </summary>
internal static class ContentItemDuplicate
{
    /// <summary>
    /// Finds a content item of the same content type and title that the caller may edit.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="contentItem">The new content item, as it would be saved.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What to tell the model, or <see langword="null"/> when there is no such item.</returns>
    public static async Task<string> FindAsync(IServiceProvider services, ContentItem contentItem, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(contentItem);

        var contentType = contentItem.ContentType;
        var title = contentItem.DisplayText?.Trim();

        // The index keeps titles up to its own length, and a longer one isn't in it.
        if (string.IsNullOrEmpty(title) || title.Length > ContentItemIndex.MaxDisplayTextSize)
        {
            return null;
        }

        var session = services.GetRequiredService<YSession>();
        await session.FlushAsync(cancellationToken);

        var existing = await session
            .Query<ContentItem, ContentItemIndex>(index => index.ContentType == contentType && index.DisplayText == title && index.Latest)
            .FirstOrDefaultAsync(cancellationToken);

        // Someone who may not change that item isn't told about it.
        if (existing is null ||
            !await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(AIModuleTools.GetCaller(services), CommonPermissions.EditContent, existing))
        {
            return null;
        }

        return $"Nothing was saved: there is already a '{contentType}' with the title '{title}', with the ID '{existing.ContentItemId}' ({(existing.Published ? "published" : "a draft")}). An earlier call may have made it, so do not make it again under another title or path. To change it, send its ContentItemId. Set createAnother to true only when the site needs two with this title.";
    }
}
