using CrestApps.Core;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Claude.Models;
using CrestApps.Core.AI.Claude.Services;
using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Chat.Claude.Services;
using CrestApps.OrchardCore.AI.Chat.Claude.Settings;
using CrestApps.OrchardCore.AI.Chat.Claude.ViewModels;
using CrestApps.OrchardCore.AI.Core.ViewModels;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AI.Chat.Claude.Drivers;

internal sealed class AIProfileTemplateClaudeDisplayDriver : DisplayDriver<AIProfileTemplate>
{
    private static readonly LocalizationSource _parametersSource = LocalizationSource.Create<AIProfileTemplateClaudeDisplayDriver>("Parameters");

    private readonly ClaudeClientService _claudeClientService;
    private readonly ISiteService _siteService;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIProfileTemplateClaudeDisplayDriver"/> class.
    /// </summary>
    /// <param name="claudeClientService">The claude client service.</param>
    /// <param name="siteService">The site service.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIProfileTemplateClaudeDisplayDriver(
        ClaudeClientService claudeClientService,
        ISiteService siteService,
        IStringLocalizer<AIProfileTemplateClaudeDisplayDriver> stringLocalizer)
    {
        _claudeClientService = claudeClientService;
        _siteService = siteService;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(AIProfileTemplate template, BuildEditorContext context)
    {
        return Initialize<EditClaudeProfileViewModel>("AIProfileTemplateClaudeConfig_Edit", async model =>
        {
            var claudeSettings = template.GetOrCreate<ClaudeSessionMetadata>();

            model.ClaudeModel = claudeSettings.ClaudeModel;
            model.ClaudeEffortLevel = claudeSettings.EffortLevel;

            var siteSettings = await _siteService.GetSettingsAsync<ClaudeSettings>();
            model.IsClaudeConfigured = siteSettings.IsConfigured(await _siteService.GetSettingsAsync<ClaudeSecretSettings>());
            model.AvailableModels = await LoadModelsAsync(siteSettings, model.ClaudeModel);
        }).Location(l => l.Zone("Content", "3").Card(_parametersSource, "5"))
        .RenderWhen(() => Task.FromResult(template.Source == AITemplateSources.Profile));
    }

    public override async Task<IDisplayResult> UpdateAsync(AIProfileTemplate template, UpdateEditorContext context)
    {
        if (template.Source != AITemplateSources.Profile)
        {
            return null;
        }

        var model = new EditClaudeProfileViewModel();
        var connectionModel = new AIProfileTemplateConnectionViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);
        await context.Updater.TryUpdateModelAsync(connectionModel, Prefix);

        if (string.Equals(connectionModel.OrchestratorName, ClaudeOrchestrator.OrchestratorName, StringComparison.OrdinalIgnoreCase))
        {
            template.Put(new ClaudeSessionMetadata
            {
                ClaudeModel = model.ClaudeModel,
                EffortLevel = model.ClaudeEffortLevel,
            });
        }
        else
        {
            template.Remove<ClaudeSessionMetadata>();
        }

        return Edit(template, context);
    }

    private async Task<IList<SelectListItem>> LoadModelsAsync(ClaudeSettings siteSettings, string selectedModel)
    {
        if (siteSettings.AuthenticationType != ClaudeAuthenticationType.ApiKey ||
            string.IsNullOrWhiteSpace(siteSettings.ProtectedApiKey))
        {
            return ClaudeModelSelectListFactory.Build([], selectedModel, siteSettings.DefaultModel);
        }

        var models = await _claudeClientService.ListModelsAsync();
        return ClaudeModelSelectListFactory.Build(models, selectedModel, siteSettings.DefaultModel);
    }
}
