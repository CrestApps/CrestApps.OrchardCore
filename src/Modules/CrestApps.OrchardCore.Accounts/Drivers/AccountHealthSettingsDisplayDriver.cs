using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Accounts.Navigation;
using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.Accounts.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Accounts.Drivers;

/// <summary>
/// Settings > Accounts: the weight of each account health signal the enabled modules give.
/// </summary>
internal sealed class AccountHealthSettingsDisplayDriver : SiteDisplayDriver<AccountHealthSettings>
{
    private static readonly LocalizationSource _accountHealthSource = LocalizationSource.Create<AccountHealthSettingsDisplayDriver>("Account health");

    private readonly IAccountHealthService _health;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;

    internal readonly IStringLocalizer S;

    public AccountHealthSettingsDisplayDriver(
        IAccountHealthService health,
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IStringLocalizer<AccountHealthSettingsDisplayDriver> stringLocalizer)
    {
        _health = health;
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        S = stringLocalizer;
    }

    protected override string SettingsGroupId
        => AccountSettingsAdminMenu.GroupId;

    public override IDisplayResult Edit(ISite site, AccountHealthSettings settings, BuildEditorContext context)
        => Initialize<AccountHealthSettingsViewModel>("AccountHealthSettings_Edit", model =>
        {
            model.Weights = [.. _health.Describe().Select(signal => new AccountHealthWeightViewModel
            {
                Key = signal.Key,
                Name = signal.Name,
                Weight = settings.Weights.TryGetValue(signal.Key, out var weight) ? weight : AccountHealthSettings.DefaultWeight,
            })];
        }).Location(l => l.Zone("Content", "1").Card(_accountHealthSource, "1"))
        .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, AccountsPermissions.ManageAccountSettings))
        .OnGroup(SettingsGroupId);

    public override async Task<IDisplayResult> UpdateAsync(ISite site, AccountHealthSettings settings, UpdateEditorContext context)
    {
        if (!await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, AccountsPermissions.ManageAccountSettings))
        {
            return null;
        }

        var model = new AccountHealthSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var known = _health.Describe().Select(signal => signal.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var row in model.Weights ?? [])
        {
            if (string.IsNullOrEmpty(row.Key) || !known.Contains(row.Key))
            {
                continue;
            }

            if (row.Weight is < 0 or > AccountHealthSettings.MaxWeight)
            {
                context.Updater.ModelState.AddModelError($"{Prefix}.{nameof(model.Weights)}", S["A weight is a whole number from 0 to {0}.", AccountHealthSettings.MaxWeight]);

                continue;
            }

            settings.Weights[row.Key] = row.Weight;
        }

        return Edit(site, settings, context);
    }
}
