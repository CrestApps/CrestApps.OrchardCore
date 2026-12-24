using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.DataSources.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Environment.Options;
using OrchardCore.Localization;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AI.DataSources.Drivers;

/// <summary>
/// Display driver for the AI data source settings shape.
/// </summary>
public sealed class AIDataSourceSettingsDisplayDriver : SiteDisplayDriver<AIDataSourceSettings>
{
    private static readonly LocalizationSource _dataSourcesSource = LocalizationSource.Create<AIDataSourceSettingsDisplayDriver>("Data sources");

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;
    private readonly IOptionsUpdateNotifier _optionsUpdateNotifier;

    protected override string SettingsGroupId => AIConstants.AISettingsGroupId;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIDataSourceSettingsDisplayDriver"/> class.
    /// </summary>
    /// <param name="httpContextAccessor">The http context accessor.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="optionsUpdateNotifier">The options update notifier.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIDataSourceSettingsDisplayDriver(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IOptionsUpdateNotifier optionsUpdateNotifier,
        IStringLocalizer<AIDataSourceSettingsDisplayDriver> stringLocalizer)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        _optionsUpdateNotifier = optionsUpdateNotifier;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(ISite site, AIDataSourceSettings settings, BuildEditorContext context)
    {
        return Initialize<AIDataSourceSettingsViewModel>("AIDataSourceSettings_Edit", model =>
        {
            model.DefaultStrictness = settings.DefaultStrictness;
            model.DefaultTopNDocuments = settings.DefaultTopNDocuments;
        }).Location(l => l.Zone("Content", "4").Card(_dataSourcesSource, "1"))
        .OnGroup(SettingsGroupId)
        .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext.User, AIPermissions.ManageAIProfiles));
    }

    public override async Task<IDisplayResult> UpdateAsync(ISite site, AIDataSourceSettings settings, UpdateEditorContext context)
    {
        if (!await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext.User, AIPermissions.ManageAIProfiles))
        {
            return null;
        }

        var model = new AIDataSourceSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var defaultStrictness = Math.Clamp(model.DefaultStrictness, 1, 5);
        var defaultTopNDocuments = Math.Clamp(model.DefaultTopNDocuments, 3, 20);
        var settingsChanged =
            settings.DefaultStrictness != defaultStrictness ||
            settings.DefaultTopNDocuments != defaultTopNDocuments;

        settings.DefaultStrictness = defaultStrictness;
        settings.DefaultTopNDocuments = defaultTopNDocuments;

        if (settingsChanged)
        {
            _optionsUpdateNotifier.RequestUpdate<AIDataSourceOptions>();
        }

        return Edit(site, settings, context);
    }
}
