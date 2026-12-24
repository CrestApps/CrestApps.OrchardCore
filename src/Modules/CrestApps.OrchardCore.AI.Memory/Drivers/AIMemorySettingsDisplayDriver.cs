using CrestApps.Core.AI.Memory;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Memory.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Environment.Options;
using OrchardCore.Indexing;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AI.Memory.Drivers;

/// <summary>
/// Display driver for the AI memory settings shape.
/// </summary>
public sealed class AIMemorySettingsDisplayDriver : SiteDisplayDriver<AIMemorySettings>
{
    private static readonly LocalizationSource _memorySource = LocalizationSource.Create<AIMemorySettingsDisplayDriver>("Memory");

    private readonly IIndexProfileStore _indexProfileStore;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;
    private readonly IOptionsUpdateNotifier _optionsUpdateNotifier;

    internal readonly IStringLocalizer S;

    protected override string SettingsGroupId => AIConstants.AISettingsGroupId;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIMemorySettingsDisplayDriver"/> class.
    /// </summary>
    /// <param name="indexProfileStore">The index profile store.</param>
    /// <param name="httpContextAccessor">The http context accessor.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="optionsUpdateNotifier">The options update notifier.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIMemorySettingsDisplayDriver(
        IIndexProfileStore indexProfileStore,
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IOptionsUpdateNotifier optionsUpdateNotifier,
        IStringLocalizer<AIMemorySettingsDisplayDriver> stringLocalizer)
    {
        _indexProfileStore = indexProfileStore;
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        _optionsUpdateNotifier = optionsUpdateNotifier;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(ISite site, AIMemorySettings settings, BuildEditorContext context)
    {
        return Initialize<AIMemorySettingsViewModel>("AIMemorySettings_Edit", async model =>
        {
            model.IndexProfileName = settings.IndexProfileName;
            model.TopN = settings.TopN;
            model.IndexProfiles = (await _indexProfileStore.GetByTypeAsync(MemoryConstants.IndexingTaskType))
            .Select(x => new SelectListItem(x.Name, x.Name));
        }).Location(l => l.Zone("Content", "6").Card(_memorySource, "1"))
        .OnGroup(SettingsGroupId)
        .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext.User, AIPermissions.ManageAIProfiles));
    }

    public override async Task<IDisplayResult> UpdateAsync(ISite site, AIMemorySettings settings, UpdateEditorContext context)
    {
        if (!await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext.User, AIPermissions.ManageAIProfiles))
        {
            return null;
        }

        var model = new AIMemorySettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var indexProfileName = string.IsNullOrWhiteSpace(model.IndexProfileName)
        ? null
        : model.IndexProfileName;
        var topN = Math.Clamp(model.TopN, 1, 20);
        var settingsChanged =
            !string.Equals(settings.IndexProfileName, indexProfileName, StringComparison.Ordinal) ||
            settings.TopN != topN;

        settings.IndexProfileName = indexProfileName;

        if (!string.IsNullOrWhiteSpace(settings.IndexProfileName))
        {
            var indexProfile = await _indexProfileStore.FindByNameAsync(settings.IndexProfileName);

            if (indexProfile is null || !string.Equals(indexProfile.Type, MemoryConstants.IndexingTaskType, StringComparison.OrdinalIgnoreCase))
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.IndexProfileName), S["Invalid index profile."]);
            }
        }

        settings.TopN = topN;

        if (!context.Updater.ModelState.IsValid)
        {
            return Edit(site, settings, context);
        }

        if (settingsChanged)
        {
            _optionsUpdateNotifier.RequestUpdate<AIMemoryOptions>();
        }

        return Edit(site, settings, context);
    }
}
