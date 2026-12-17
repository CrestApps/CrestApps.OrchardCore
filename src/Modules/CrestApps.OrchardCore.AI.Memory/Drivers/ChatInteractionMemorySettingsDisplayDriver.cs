using CrestApps.Core.AI.Memory;
using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Memory.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Environment.Options;
using OrchardCore.Localization;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AI.Memory.Drivers;

/// <summary>
/// Display driver for the chat interaction memory settings shape.
/// </summary>
public sealed class ChatInteractionMemorySettingsDisplayDriver : SiteDisplayDriver<MemoryMetadata>
{
    private static readonly LocalizationSource _memorySource = LocalizationSource.Create<ChatInteractionMemorySettingsDisplayDriver>("Memory");

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;
    private readonly ISiteService _siteService;
    private readonly IOptionsUpdateNotifier _optionsUpdateNotifier;

    protected override string SettingsGroupId => AIConstants.AISettingsGroupId;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChatInteractionMemorySettingsDisplayDriver"/> class.
    /// </summary>
    /// <param name="httpContextAccessor">The http context accessor.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="siteService">The site service.</param>
    /// <param name="optionsUpdateNotifier">The options update notifier.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ChatInteractionMemorySettingsDisplayDriver(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        ISiteService siteService,
        IOptionsUpdateNotifier optionsUpdateNotifier,
        IStringLocalizer<ChatInteractionMemorySettingsDisplayDriver> stringLocalizer)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        _siteService = siteService;
        _optionsUpdateNotifier = optionsUpdateNotifier;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(ISite site, MemoryMetadata settings, BuildEditorContext context)
    {
        return Initialize<ChatInteractionMemorySettingsViewModel>("ChatInteractionMemorySettings_Edit", async model =>
        {
            model.EnableUserMemory = settings.EnableUserMemory ?? true;
            model.HasIndexProfile = !string.IsNullOrEmpty((await _siteService.GetSettingsAsync<AIMemorySettings>()).IndexProfileName);
        }).Location(l => l.Zone("Content", "6").Card(_memorySource, "1"))
        .OnGroup(SettingsGroupId)
        .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext.User, AIPermissions.ManageChatInteractionSettings));
    }

    public override async Task<IDisplayResult> UpdateAsync(ISite site, MemoryMetadata settings, UpdateEditorContext context)
    {
        if (!await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext.User, AIPermissions.ManageChatInteractionSettings))
        {
            return null;
        }

        var model = new ChatInteractionMemorySettingsViewModel();
        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var settingsChanged = (settings.EnableUserMemory ?? true) != model.EnableUserMemory;
        settings.EnableUserMemory = model.EnableUserMemory;

        if (settingsChanged)
        {
            _optionsUpdateNotifier.RequestUpdate<ChatInteractionMemoryOptions>();
        }

        return Edit(site, settings, context);
    }
}
