using CrestApps.OrchardCore.Customers.Core;
using CrestApps.OrchardCore.Customers.Models;
using CrestApps.OrchardCore.Customers.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Customers.Drivers;

/// <summary>
/// Settings > Commerce > Rewards: how customers earn loyalty points and what they're worth.
/// </summary>
public sealed class LoyaltySettingsDisplayDriver : CustomerSettingsDisplayDriverBase<LoyaltySettings>
{
    private static readonly LocalizationSource _loyaltyPointsSource = LocalizationSource.Create<LoyaltySettingsDisplayDriver>("Loyalty points");

    internal readonly IStringLocalizer S;

    public LoyaltySettingsDisplayDriver(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IStringLocalizer<LoyaltySettingsDisplayDriver> stringLocalizer)
        : base(httpContextAccessor, authorizationService)
    {
        S = stringLocalizer;
    }

    protected override string SettingsGroupId
        => CustomersConstants.LoyaltySettingsGroupId;

    public override IDisplayResult Edit(ISite site, LoyaltySettings settings, BuildEditorContext context)
        => Initialize<LoyaltySettingsViewModel>("LoyaltySettings_Edit", model =>
        {
            model.ProgramName = settings.ProgramName;
            model.PointsPerUnit = settings.PointsPerUnit;
            model.PointValue = settings.PointValue;
            model.MinimumPointsToRedeem = settings.MinimumPointsToRedeem;
        }).Location(l => l.Zone("Content", "1").Card(_loyaltyPointsSource, "10"))
        .RenderWhen(CanManageCustomersAsync)
        .OnGroup(SettingsGroupId);

    public override async Task<IDisplayResult> UpdateAsync(ISite site, LoyaltySettings settings, UpdateEditorContext context)
    {
        if (!await CanManageCustomersAsync())
        {
            return null;
        }

        var model = new LoyaltySettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        if (model.PointsPerUnit < 0m)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.PointsPerUnit), S["Enter 0 or more points."]);
        }

        if (model.PointValue <= 0m)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.PointValue), S["Enter what a point is worth, more than zero."]);
        }

        if (model.MinimumPointsToRedeem < 1)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.MinimumPointsToRedeem), S["Enter 1 or more points."]);
        }

        if (context.Updater.ModelState.IsValid)
        {
            settings.ProgramName = string.IsNullOrWhiteSpace(model.ProgramName) ? null : model.ProgramName.Trim();
            settings.PointsPerUnit = model.PointsPerUnit;
            settings.PointValue = model.PointValue;
            settings.MinimumPointsToRedeem = model.MinimumPointsToRedeem;
        }

        return Edit(site, settings, context);
    }
}
