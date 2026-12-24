using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Handlers;
using YSession = YesSql.ISession;

namespace CrestApps.OrchardCore.AI.Agent.Contents;

/// <summary>
/// Changes a content item for a tool as the content editor does, so that a change that is not valid undoes only itself. The
/// content manager saves an update before it can be validated, so a refused one is undone, or the draft would keep what the
/// caller was just told is not allowed.
/// </summary>
internal static class ContentItemChange
{
    /// <summary>
    /// What a tool says of a change that was saved, when a rule of the site stopped the item from being published.
    /// </summary>
    public const string NotPublishedMessage = "a publishing rule of the site stopped it, so the change is only in the draft";

    /// <summary>
    /// Loads the content item, changes and saves it, and validates it. When it is not valid nothing of the change is kept.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="contentItemId">The ID of the content item.</param>
    /// <param name="change">Makes the change and returns the item to save.</param>
    /// <param name="versionOptions">The version that takes the change; a draft when not given, as in the content editor.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>
    /// The changed item and whether it is valid; no item when there is none with the ID. Save it as a draft or publish it
    /// when it is valid.
    /// </returns>
    public static async Task<(ContentItem ContentItem, ContentValidateResult Result)> ApplyAsync(
        IServiceProvider services,
        string contentItemId,
        Func<ContentItem, ValueTask<ContentItem>> change,
        VersionOptions versionOptions = null,
        CancellationToken cancellationToken = default)
    {
        var contentManager = services.GetRequiredService<IContentManager>();

        await SaveEarlierWorkAsync(services, cancellationToken);

        var contentItem = await contentManager.GetAsync(contentItemId, versionOptions ?? VersionOptions.DraftRequired);

        if (contentItem is null)
        {
            return (null, null);
        }

        ContentValidateResult result;

        try
        {
            contentItem = await change(contentItem);

            await contentManager.UpdateAsync(contentItem);

            result = await contentManager.ValidateAsync(contentItem);
        }
        catch
        {
            // Asking for the draft of a published item has already added one.
            await UndoAsync(services);

            throw;
        }

        if (!result.Succeeded)
        {
            await UndoAsync(services);
        }

        return (contentItem, result);
    }

    /// <summary>
    /// Writes what the earlier tool calls of the chat message saved, so undoing the next change leaves it alone. The tool
    /// calls of one message share this session.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public static async Task SaveEarlierWorkAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        if (services.GetService<YSession>() is { } session)
        {
            await session.SaveChangesAsync(cancellationToken);
        }

        // The content manager keeps the items it loaded before that, which the session no longer tracks.
        services.GetService<IContentManagerSession>()?.Clear();
    }

    /// <summary>
    /// Undoes what was changed since <see cref="SaveEarlierWorkAsync(IServiceProvider, CancellationToken)"/>.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    public static async Task UndoAsync(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);

        // Reset, not canceled: a canceled session saves nothing more, and the rest of the chat message uses it.
        if (services.GetService<YSession>() is { } session)
        {
            await session.ResetAsync();
        }

        services.GetService<IContentManagerSession>()?.Clear();
    }
}
