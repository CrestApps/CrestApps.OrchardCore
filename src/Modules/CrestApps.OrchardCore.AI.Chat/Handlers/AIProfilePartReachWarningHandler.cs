using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core.Models;
using CrestApps.OrchardCore.AI.Core.Services;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Handlers;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.DisplayManagement.Notify;

namespace CrestApps.OrchardCore.AI.Chat.Handlers;

/// <summary>
/// Warns the person publishing a content item with an <see cref="AIProfilePart"/>, such as an AI chat widget, when the
/// profile it shows to visitors has tools that are not marked safe for them.
/// </summary>
internal sealed class AIProfilePartReachWarningHandler : ContentHandlerBase
{
    private readonly IServiceProvider _serviceProvider;
    private readonly IContentDefinitionManager _contentDefinitionManager;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIProfilePartReachWarningHandler"/> class.
    /// </summary>
    /// <param name="serviceProvider">The service provider, used to reach the profiles only for items with the part.</param>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    /// <param name="notifier">The notifier.</param>
    /// <param name="htmlLocalizer">The HTML localizer.</param>
    public AIProfilePartReachWarningHandler(
        IServiceProvider serviceProvider,
        IContentDefinitionManager contentDefinitionManager,
        INotifier notifier,
        IHtmlLocalizer<AIProfilePartReachWarningHandler> htmlLocalizer)
    {
        _serviceProvider = serviceProvider;
        _contentDefinitionManager = contentDefinitionManager;
        _notifier = notifier;
        H = htmlLocalizer;
    }

    /// <inheritdoc/>
    public override async Task PublishedAsync(PublishContentContext context)
    {
        var typeDefinition = await _contentDefinitionManager.GetTypeDefinitionAsync(context.ContentItem.ContentType);
        var partNames = typeDefinition?.Parts
            .Where(part => part.PartDefinition?.Name == nameof(AIProfilePart))
            .Select(part => part.Name)
            .ToArray() ?? [];

        if (partNames.Length == 0)
        {
            return;
        }

        var profileManager = _serviceProvider.GetRequiredService<IAIProfileManager>();
        var toolDefinitions = _serviceProvider.GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value;

        foreach (var profileId in partNames
            .Select(partName => context.ContentItem.Get<AIProfilePart>(partName)?.ProfileId)
            .Where(profileId => !string.IsNullOrEmpty(profileId))
            .Distinct(StringComparer.Ordinal))
        {
            var profile = await profileManager.FindByIdAsync(profileId);

            if (profile is null)
            {
                continue;
            }

            var notSafe = AIProfileReach.GetNotSafeForVisitors(profile, toolDefinitions);

            if (notSafe.Count > 0)
            {
                await _notifier.WarningAsync(H["This content item shows the AI profile '{0}' to visitors, and it has {1}, which are not marked safe for them. Remove them from the profile, or use a profile made for visitors.",
                    string.IsNullOrWhiteSpace(profile.DisplayText) ? profile.Name : profile.DisplayText,
                    string.Join(", ", notSafe)]);
            }
        }
    }
}
