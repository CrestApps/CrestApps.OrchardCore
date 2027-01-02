using CrestApps.OrchardCore.SiteBackups.Core;
using CrestApps.OrchardCore.SiteBackups.Models;
using CrestApps.OrchardCore.SiteBackups.Services;
using CrestApps.OrchardCore.SiteBackups.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.SiteBackups.Drivers;

/// <summary>
/// Edits how often sites are backed up and how long the backups are kept, and shows where they are kept.
/// </summary>
internal sealed class SiteBackupSettingsDisplayDriver : SiteDisplayDriver<SiteBackupSettings>
{
    /// <summary>
    /// The group of the settings.
    /// </summary>
    public const string GroupId = "siteBackups";

    private const int MaxHours = 24 * 31;
    private const int MaxDays = 3_650;
    private const int MaxWeeks = 520;
    private const int MaxMonths = 120;

    private static readonly LocalizationSource _placeSource = LocalizationSource.Create<SiteBackupSettingsDisplayDriver>("Where backups are kept");
    private static readonly LocalizationSource _scheduleSource = LocalizationSource.Create<SiteBackupSettingsDisplayDriver>("Schedule");
    private static readonly LocalizationSource _retentionSource = LocalizationSource.Create<SiteBackupSettingsDisplayDriver>("How long backups are kept");
    private static readonly LocalizationSource _drillSource = LocalizationSource.Create<SiteBackupSettingsDisplayDriver>("Weekly try");

    private readonly ISiteBackupService _service;
    private readonly ISiteRestoreService _restoreService;
    private readonly SiteBackupText _text;
    private readonly SiteBackupsOptions _options;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SiteBackupSettingsDisplayDriver"/> class.
    /// </summary>
    /// <param name="service">Looks whether backups can be taken.</param>
    /// <param name="restoreService">The restores.</param>
    /// <param name="text">Says why not.</param>
    /// <param name="options">The host's configuration.</param>
    /// <param name="httpContextAccessor">The request.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SiteBackupSettingsDisplayDriver(
        ISiteBackupService service,
        ISiteRestoreService restoreService,
        SiteBackupText text,
        IOptions<SiteBackupsOptions> options,
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IStringLocalizer<SiteBackupSettingsDisplayDriver> stringLocalizer)
    {
        _service = service;
        _restoreService = restoreService;
        _text = text;
        _options = options.Value;
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    protected override string SettingsGroupId => GroupId;

    /// <inheritdoc/>
    public override IDisplayResult Edit(ISite site, SiteBackupSettings settings, BuildEditorContext context)
        => Combine(
            Initialize<SiteBackupsStateViewModel>("SiteBackupSettingsPlace_Edit", FillPlaceAsync)
                .Location(l => l.Zone("Content", "1").Card(_placeSource, "10"))
                .RenderWhen(AuthorizeAsync)
                .OnGroup(GroupId),
            Initialize<SiteBackupSettingsViewModel>("SiteBackupSettingsSchedule_Edit", model => model.EveryHours = settings.EveryHours)
                .Location(l => l.Zone("Content", "2").Card(_scheduleSource, "20"))
                .RenderWhen(AuthorizeAsync)
                .OnGroup(GroupId),
            Initialize<SiteBackupSettingsViewModel>("SiteBackupSettingsRetention_Edit", model =>
            {
                model.KeepAllDays = settings.KeepAllDays;
                model.KeepDays = settings.KeepDays;
                model.KeepWeeks = settings.KeepWeeks;
                model.KeepMonths = settings.KeepMonths;
            })
                .Location(l => l.Zone("Content", "3").Card(_retentionSource, "30"))
                .RenderWhen(AuthorizeAsync)
                .OnGroup(GroupId),
            Initialize<SiteDrillSettingsViewModel>("SiteBackupSettingsDrill_Edit", async model =>
            {
                model.TryWeekly = settings.TryWeekly;
                model.Newest = await _restoreService.FindNewestDrillAsync(_httpContextAccessor.HttpContext?.RequestAborted ?? default);
                model.Problem = model.Newest?.Error is { } error ? _text.Describe(error).Value : null;
            })
                .Location(l => l.Zone("Content", "4").Card(_drillSource, "40"))
                .RenderWhen(AuthorizeAsync)
                .OnGroup(GroupId));

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(ISite site, SiteBackupSettings settings, UpdateEditorContext context)
    {
        if (!await AuthorizeAsync())
        {
            return null;
        }

        var model = new SiteBackupSettingsViewModel();
        await context.Updater.TryUpdateModelAsync(model, Prefix);

        settings.EveryHours = Read(model.EveryHours, settings.EveryHours, 0, MaxHours, nameof(model.EveryHours));
        settings.KeepAllDays = Read(model.KeepAllDays, settings.KeepAllDays, 1, MaxDays, nameof(model.KeepAllDays));
        settings.KeepDays = Read(model.KeepDays, settings.KeepDays, 0, MaxDays, nameof(model.KeepDays));
        settings.KeepWeeks = Read(model.KeepWeeks, settings.KeepWeeks, 0, MaxWeeks, nameof(model.KeepWeeks));
        settings.KeepMonths = Read(model.KeepMonths, settings.KeepMonths, 0, MaxMonths, nameof(model.KeepMonths));

        var drill = new SiteDrillSettingsViewModel();
        await context.Updater.TryUpdateModelAsync(drill, Prefix);
        settings.TryWeekly = drill.TryWeekly;

        return Edit(site, settings, context);

        int Read(int? value, int previous, int least, int most, string name)
        {
            if (value >= least && value <= most)
            {
                return value.Value;
            }

            context.Updater.ModelState.AddModelError(Prefix, name, S["Enter a number from {0} to {1}.", least, most]);

            return previous;
        }
    }

    private async ValueTask FillPlaceAsync(SiteBackupsStateViewModel model)
    {
        model.Folder = _options.Folder;
        model.Problem = await _service.CheckAsync(_httpContextAccessor.HttpContext?.RequestAborted ?? default) is { } error
            ? _text.Describe(error).Value
            : null;
    }

    private Task<bool> AuthorizeAsync()
        => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, SiteBackupsPermissions.ManageSiteBackups);
}
