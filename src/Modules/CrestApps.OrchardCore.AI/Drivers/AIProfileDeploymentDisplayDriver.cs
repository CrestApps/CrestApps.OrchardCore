using CrestApps.Core.AI.Deployments;
using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.ViewModels;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AI.Drivers;

internal sealed class AIProfileDeploymentDisplayDriver : DisplayDriver<AIProfile>
{
    private static readonly LocalizationSource _deploymentsAndInteractionsSource = LocalizationSource.Create<AIProfileDeploymentDisplayDriver>("Deployments and interactions");

    private readonly IAIDeploymentManager _deploymentManager;
    private readonly ISiteService _siteService;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIProfileDeploymentDisplayDriver"/> class.
    /// </summary>
    /// <param name="deploymentManager">The manager for retrieving AI deployments.</param>
    /// <param name="siteService">The site service for accessing site settings.</param>
    /// <param name="aiOptions">The AI configuration options.</param>
    /// <param name="stringLocalizer">The string localizer for this driver.</param>
    public AIProfileDeploymentDisplayDriver(
        IAIDeploymentManager deploymentManager,
        ISiteService siteService,
        IStringLocalizer<AIProfileDisplayDriver> stringLocalizer)
    {
        _deploymentManager = deploymentManager;
        _siteService = siteService;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(AIProfile profile, BuildEditorContext context)
    {
        // Render the chat and utility deployment selectors as separate shapes so the metadata-driven model
        // parameter editors (for example reasoning effort) can be injected immediately after each selection.
        async ValueTask PopulateAsync(EditProfileDeploymentViewModel model)
        {
            var settings = await _siteService.GetSettingsAsync<DefaultAIDeploymentSettings>();
            model.ChatDeploymentName = profile.ChatDeploymentName;
            model.UtilityDeploymentName = profile.UtilityDeploymentName;
            model.ShowMissingDefaultChatDeploymentWarning = string.IsNullOrEmpty(settings.DefaultChatDeploymentName);
            model.ShowMissingDefaultUtilityDeploymentWarning = string.IsNullOrEmpty(settings.DefaultUtilityDeploymentName);

            // The chat deployment is the text model this profile talks to, so the picker offers the chat slot
            // only -- a speech-to-speech model cannot answer a typed turn. The model that carries a spoken
            // conversation is named separately, on the chat mode editor. The utility slot serves background
            // text work and so stays text-only too.
            model.ChatDeployments = (await _deploymentManager.GetAllBySlotAsync(AIDeploymentSlotNames.Chat)).ToSelectList(S["Standalone"].Value);

            model.UtilityDeployments = (await _deploymentManager.GetAllBySlotAsync(AIDeploymentSlotNames.Utility)).ToSelectList(S["Standalone"].Value);
        }

        return Combine(
            Initialize<EditProfileDeploymentViewModel>("AIProfileChatDeployment_Edit", PopulateAsync)
                .Location(l => l.Zone("Content", "1").Card(_deploymentsAndInteractionsSource, "2")),
            Initialize<EditProfileDeploymentViewModel>("AIProfileUtilityDeployment_Edit", PopulateAsync)
                .Location(l => l.Zone("Content", "2").Card(_deploymentsAndInteractionsSource, "2")));
    }

    public override async Task<IDisplayResult> UpdateAsync(AIProfile profile, UpdateEditorContext context)
    {
        var model = new EditProfileDeploymentViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        profile.ChatDeploymentName = model.ChatDeploymentName;
        profile.UtilityDeploymentName = model.UtilityDeploymentName;

        return Edit(profile, context);
    }

}
