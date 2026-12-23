using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.FollowUps.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.FollowUps.Drivers;

/// <summary>
/// Settings &gt; Follow-ups: the card below the kinds with how long ended follow-ups are kept.
/// </summary>
public sealed class FollowUpRetentionSettingsDisplayDriver : SiteDisplayDriver<FollowUpSettings>
{
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="FollowUpRetentionSettingsDisplayDriver"/> class.
    /// </summary>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public FollowUpRetentionSettingsDisplayDriver(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IStringLocalizer<FollowUpRetentionSettingsDisplayDriver> stringLocalizer)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    protected override string SettingsGroupId => FollowUpsConstants.SettingsGroupId;

    /// <inheritdoc/>
    public override IDisplayResult Edit(ISite site, FollowUpSettings settings, BuildEditorContext context)
        => Initialize<FollowUpRetentionSettingsViewModel>("FollowUpRetentionSettings_Edit", model => model.RetentionDays = Math.Clamp(settings.RetentionDays, 0, FollowUpSettings.MaxRetentionDays))
            .Location(l => l.Zone("Content", "1").Card(LocalizationSource.Create<FollowUpRetentionSettingsDisplayDriver>("Ended follow-ups"), "10000"))
            .RenderWhen(CanManageAsync)
            .OnGroup(SettingsGroupId);

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(ISite site, FollowUpSettings settings, UpdateEditorContext context)
    {
        if (!await CanManageAsync())
        {
            return null;
        }

        var model = new FollowUpRetentionSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        if (model.RetentionDays is { } days and >= 0 and <= FollowUpSettings.MaxRetentionDays)
        {
            settings.RetentionDays = days;
        }
        else
        {
            context.Updater.ModelState.AddModelError(Prefix + "." + nameof(model.RetentionDays), S["Write how many days ended follow-ups are kept, from 1 to {0}, or 0 to keep them forever.", FollowUpSettings.MaxRetentionDays]);
        }

        return Edit(site, settings, context);
    }

    private async Task<bool> CanManageAsync()
        => await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, FollowUpsPermissions.ManageFollowUpSettings);
}
