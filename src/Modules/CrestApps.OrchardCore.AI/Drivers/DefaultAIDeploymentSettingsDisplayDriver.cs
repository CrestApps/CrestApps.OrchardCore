using CrestApps.Core.AI.Deployments;
using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.ServiceIdentity;
using CrestApps.OrchardCore.AI.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AI.Drivers;

/// <summary>
/// Display driver for managing the default AI deployment settings on the site settings page.
/// </summary>
public sealed class DefaultAIDeploymentSettingsDisplayDriver : SiteDisplayDriver<DefaultAIDeploymentSettings>
{
    private static readonly LocalizationSource _defaultDeploymentsSource = LocalizationSource.Create<DefaultAIDeploymentSettingsDisplayDriver>("Default deployments");
    private static readonly LocalizationSource _defaultSpeechDeploymentsSource = LocalizationSource.Create<DefaultAIDeploymentSettingsDisplayDriver>("Default speech deployments");

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;
    private readonly IAIDeploymentManager _deploymentManager;

    protected override string SettingsGroupId => AIConstants.AISettingsGroupId;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultAIDeploymentSettingsDisplayDriver"/> class.
    /// </summary>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="deploymentManager">The AI deployment manager.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public DefaultAIDeploymentSettingsDisplayDriver(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IAIDeploymentManager deploymentManager,
        IStringLocalizer<DefaultAIDeploymentSettingsDisplayDriver> stringLocalizer)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        _deploymentManager = deploymentManager;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(ISite site, DefaultAIDeploymentSettings settings, BuildEditorContext context)
    {
        return Combine(
            Initialize<DefaultAIDeploymentSettingsViewModel>("DefaultAIDeploymentSettings_Edit", async model =>
            {
                model.DefaultChatDeploymentName = await NormalizeDeploymentSelectorAsync(settings.DefaultChatDeploymentName);
                model.DefaultUtilityDeploymentName = await NormalizeDeploymentSelectorAsync(settings.DefaultUtilityDeploymentName);
                model.DefaultEmbeddingDeploymentName = await NormalizeDeploymentSelectorAsync(settings.DefaultEmbeddingDeploymentName);
                model.DefaultImageDeploymentName = await NormalizeDeploymentSelectorAsync(settings.DefaultImageDeploymentName);
                model.DefaultVisionDeploymentName = await NormalizeDeploymentSelectorAsync(settings.DefaultVisionDeploymentName);

                model.ChatDeployments = await _deploymentManager.GetSelectListBySlotAsync(AIDeploymentSlotNames.Chat);
                model.UtilityDeployments = await _deploymentManager.GetSelectListBySlotAsync(AIDeploymentSlotNames.Utility);
                model.EmbeddingDeployments = await _deploymentManager.GetSelectListBySlotAsync(AIDeploymentSlotNames.Embedding);
                model.ImageDeployments = await _deploymentManager.GetSelectListBySlotAsync(AIDeploymentSlotNames.Image);
                model.VisionDeployments = await _deploymentManager.GetSelectListBySlotAsync(AIDeploymentSlotNames.Vision);
            }).Location(l => l.Zone("Content", "2").Card(_defaultDeploymentsSource, "1"))
            .OnGroup(SettingsGroupId)
            .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext.User, AIPermissions.ManageAIProfiles)),
            Initialize<DefaultAIDeploymentSettingsViewModel>("DefaultAISpeechDeploymentSettings_Edit", async model =>
            {
                model.DefaultSpeechToTextDeploymentName = await NormalizeDeploymentSelectorAsync(settings.DefaultSpeechToTextDeploymentName);
                model.DefaultTextToSpeechDeploymentName = await NormalizeDeploymentSelectorAsync(settings.DefaultTextToSpeechDeploymentName);
                model.DefaultTextToSpeechVoiceId = settings.DefaultTextToSpeechVoiceId;
                model.DefaultRealtimeDeploymentName = await NormalizeDeploymentSelectorAsync(settings.DefaultRealtimeDeploymentName);

                model.SpeechToTextDeployments = await _deploymentManager.GetSelectListBySlotAsync(AIDeploymentSlotNames.SpeechToText);
                model.TextToSpeechDeployments = await _deploymentManager.GetSelectListBySlotAsync(AIDeploymentSlotNames.TextToSpeech);
                model.RealtimeDeployments = await _deploymentManager.GetSelectListBySlotAsync(AIDeploymentSlotNames.Realtime);
            }).Location(l => l.Zone("Content", "3").Card(_defaultSpeechDeploymentsSource, "2"))
            .OnGroup(SettingsGroupId)
            .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext.User, AIPermissions.ManageAIProfiles)));
    }

    public override async Task<IDisplayResult> UpdateAsync(ISite site, DefaultAIDeploymentSettings settings, UpdateEditorContext context)
    {
        if (!await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext.User, AIPermissions.ManageAIProfiles))
        {
            return null;
        }

        var model = new DefaultAIDeploymentSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        // Work that names no deployment uses these, so someone who may not choose the role it runs as can't move them.
        var changedSlots = new List<string>();

        if (await HasChangedAsync(settings.DefaultChatDeploymentName, model.DefaultChatDeploymentName))
        {
            changedSlots.Add(AIDeploymentSlotNames.Chat);
        }

        if (await HasChangedAsync(settings.DefaultUtilityDeploymentName, model.DefaultUtilityDeploymentName))
        {
            changedSlots.Add(AIDeploymentSlotNames.Utility);
        }

        var recordLock = _httpContextAccessor.HttpContext.RequestServices?.GetService<AIServiceIdentityRecordLock>();
        var locking = recordLock is null ? [] : await recordLock.GetLockingWorkForDefaultsAsync(changedSlots, _httpContextAccessor.HttpContext.User);

        if (locking.Count > 0)
        {
            var field = changedSlots.Contains(AIDeploymentSlotNames.Chat) ? nameof(model.DefaultChatDeploymentName) : nameof(model.DefaultUtilityDeploymentName);

            context.Updater.ModelState.AddModelError(Prefix, field, S["Work that runs as a role you may not choose uses the default deployment: {0}. It can't be changed until that work runs as a visitor or as a role you may choose.", string.Join(", ", locking)]);

            return Edit(site, settings, context);
        }

        settings.DefaultChatDeploymentName = model.DefaultChatDeploymentName;
        settings.DefaultUtilityDeploymentName = model.DefaultUtilityDeploymentName;
        settings.DefaultEmbeddingDeploymentName = model.DefaultEmbeddingDeploymentName;
        settings.DefaultImageDeploymentName = model.DefaultImageDeploymentName;
        settings.DefaultVisionDeploymentName = model.DefaultVisionDeploymentName;
        settings.DefaultSpeechToTextDeploymentName = model.DefaultSpeechToTextDeploymentName;
        settings.DefaultTextToSpeechDeploymentName = model.DefaultTextToSpeechDeploymentName;
        settings.DefaultTextToSpeechVoiceId = model.DefaultTextToSpeechVoiceId?.Trim();
        settings.DefaultRealtimeDeploymentName = model.DefaultRealtimeDeploymentName;

        return Edit(site, settings, context);
    }

    private async Task<bool> HasChangedAsync(string before, string after)
        => !string.Equals(await NormalizeDeploymentSelectorAsync(before) ?? string.Empty, await NormalizeDeploymentSelectorAsync(after) ?? string.Empty, StringComparison.OrdinalIgnoreCase);

    private async Task<string> NormalizeDeploymentSelectorAsync(string selector)
    {
        if (string.IsNullOrWhiteSpace(selector))
        {
            return selector;
        }

        var deployment = await _deploymentManager.FindByIdAsync(selector);

        return deployment?.Name ?? selector;
    }
}
