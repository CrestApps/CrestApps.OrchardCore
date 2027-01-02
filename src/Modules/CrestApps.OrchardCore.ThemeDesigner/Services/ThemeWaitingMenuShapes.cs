using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Descriptors;
using OrchardCore.DisplayManagement.Implementation;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// Shows a designer the menu with the changes that wait in its draft, so a design is judged with the links it will have.
/// Visitors, and staff who preview nothing, keep the published menu.
/// </summary>
internal sealed class ThemeWaitingMenuShapes : ShapeTableProvider
{
    public override ValueTask DiscoverAsync(ShapeTableBuilder builder)
    {
        // Orchard Core reads the menu later, when the shape is processed.
        builder.Describe("Menu").OnDisplaying(ShowDraftAsync);

        return ValueTask.CompletedTask;
    }

    private static async Task ShowDraftAsync(ShapeDisplayContext context)
    {
        var services = context.ServiceProvider;

        if (services.GetRequiredService<IHttpContextAccessor>().HttpContext?.User is not { } user ||
            !await services.GetRequiredService<ThemePrivateRendering>().IsPrivateAsync() ||
            await GetContentItemIdAsync(services, context.Shape) is not { Length: > 0 } contentItemId ||
            await services.GetRequiredService<IContentManager>().GetAsync(contentItemId, VersionOptions.Latest) is not { Published: false } draft ||
            !await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(user, CommonPermissions.PreviewContent, draft))
        {
            return;
        }

        // Whatever asks for the published menu on this page gets a copy of the draft. The database never sees it, and its
        // record number is one no stored version has.
        var shown = new ContentItem
        {
            Id = -draft.Id,
            ContentItemId = draft.ContentItemId,
            ContentItemVersionId = draft.ContentItemVersionId,
            ContentType = draft.ContentType,
            DisplayText = draft.DisplayText,
            Owner = draft.Owner,
            Author = draft.Author,
            CreatedUtc = draft.CreatedUtc,
            ModifiedUtc = draft.ModifiedUtc,
            Latest = true,
            Published = true,
        };

        shown.Merge((JsonObject)draft.Content);

        var session = services.GetRequiredService<IContentManagerSession>();

        if (!session.RecallVersionId(shown.Id, out _))
        {
            session.Store(shown);
        }
    }

    private static async Task<string> GetContentItemIdAsync(IServiceProvider services, IShape menu)
        => menu.TryGetProperty("Alias", out object alias) && alias is not null
            ? await services.GetRequiredService<IContentHandleManager>().GetContentItemIdAsync(alias.ToString())
            : menu.TryGetProperty("ContentItemId", out object contentItemId)
                ? contentItemId?.ToString()
                : null;
}
