using CrestApps.OrchardCore.FollowUps.Services;
using CrestApps.OrchardCore.Records;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement.Handlers;

namespace CrestApps.OrchardCore.FollowUps.Handlers;

/// <summary>
/// Cancels the follow-ups of a content item when it is removed, in the removal's own transaction.
/// </summary>
public sealed class FollowUpContentHandler : ContentHandlerBase
{
    private readonly IServiceProvider _serviceProvider;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="FollowUpContentHandler"/> class.
    /// </summary>
    /// <param name="serviceProvider">
    /// The services. The follow-up service is taken from it when an item is removed, since what it uses may need the
    /// content manager this handler is part of.
    /// </param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public FollowUpContentHandler(IServiceProvider serviceProvider, IStringLocalizer<FollowUpContentHandler> stringLocalizer)
    {
        _serviceProvider = serviceProvider;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override async Task RemovedAsync(RemoveContentContext context)
    {
        if (context.NoActiveVersionLeft)
        {
            await _serviceProvider.GetRequiredService<IFollowUpService>()
                .CancelAllAsync(new RecordRef(RecordKinds.ContentItem, context.ContentItem.ContentItemId), S["The record was deleted."]);
        }
    }
}
