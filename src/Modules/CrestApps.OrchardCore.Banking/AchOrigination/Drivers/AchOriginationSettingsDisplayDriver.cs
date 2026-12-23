using System.Globalization;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.AchOrigination.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Drivers;

/// <summary>
/// Settings &gt; Banking: the ACH rules the bank confirms, which are the same for every originator.
/// </summary>
internal sealed class AchOriginationSettingsDisplayDriver : SiteDisplayDriver<AchOriginationSettings>
{
    private const int MaxNoticeWindowDays = 60;

    private static readonly LocalizationSource _rulesSource = LocalizationSource.Create<AchOriginationSettingsDisplayDriver>("ACH rules");

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;

    internal readonly IStringLocalizer S;

    public AchOriginationSettingsDisplayDriver(IHttpContextAccessor httpContextAccessor, IAuthorizationService authorizationService, IStringLocalizer<AchOriginationSettingsDisplayDriver> stringLocalizer)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        S = stringLocalizer;
    }

    protected override string SettingsGroupId
        => AchOriginationConstants.SettingsGroupId;

    public override IDisplayResult Edit(ISite site, AchOriginationSettings settings, BuildEditorContext context)
        => Initialize<AchOriginationSettingsViewModel>("AchOriginationSettings_Edit", model =>
        {
            model.SameDayEntryLimit = settings.SameDayEntryLimit.ToString("0.##", CultureInfo.InvariantCulture);
            model.NoticeWindowDays = settings.NoticeWindowDays;
        }).Location(l => l.Zone("Content", "5").Card(_rulesSource, "10"))
            .RenderWhen(IsAllowedAsync)
            .OnGroup(SettingsGroupId);

    public override async Task<IDisplayResult> UpdateAsync(ISite site, AchOriginationSettings settings, UpdateEditorContext context)
    {
        if (!await IsAllowedAsync())
        {
            return null;
        }

        var model = new AchOriginationSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        if (decimal.TryParse(model.SameDayEntryLimit?.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var limit) && limit > 0)
        {
            settings.SameDayEntryLimit = limit;
        }
        else
        {
            context.Updater.ModelState.AddModelError(Prefix + "." + nameof(model.SameDayEntryLimit), S["Enter the amount with digits and a period, such as 1000000.00."]);
        }

        if (model.NoticeWindowDays is >= 1 and <= MaxNoticeWindowDays)
        {
            settings.NoticeWindowDays = model.NoticeWindowDays;
        }
        else
        {
            context.Updater.ModelState.AddModelError(Prefix + "." + nameof(model.NoticeWindowDays), S["Enter a number of banking days from 1 to {0}.", MaxNoticeWindowDays]);
        }

        return Edit(site, settings, context);
    }

    private Task<bool> IsAllowedAsync()
        => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, AchOriginationPermissions.ManageAchOriginators);
}
