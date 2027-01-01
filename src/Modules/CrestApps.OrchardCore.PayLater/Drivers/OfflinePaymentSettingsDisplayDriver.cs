using System.ComponentModel.DataAnnotations;
using CrestApps.OrchardCore.PayLater.Models;
using CrestApps.OrchardCore.PayLater.ViewModels;
using CrestApps.OrchardCore.Transactions.Core;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.PayLater.Drivers;

/// <summary>
/// The Bank transfer section of Settings › Commerce › Offline Payments.
/// </summary>
public sealed class BankTransferSettingsDisplayDriver : SiteDisplayDriver<BankTransferSettings>
{
    private static readonly LocalizationSource _bankTransferSource = LocalizationSource.Create<BankTransferSettingsDisplayDriver>("Bank transfer");

    private const int MaxInstructionsLength = 2000;

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;

    internal readonly IStringLocalizer S;

    public BankTransferSettingsDisplayDriver(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IStringLocalizer<BankTransferSettingsDisplayDriver> stringLocalizer)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    protected override string SettingsGroupId
        => PayLaterConstants.SettingsGroupId;

    /// <inheritdoc/>
    public override IDisplayResult Edit(ISite site, BankTransferSettings settings, BuildEditorContext context)
        => Initialize<BankTransferSettingsViewModel>("BankTransferSettings_Edit", model =>
        {
            model.Enabled = settings.Enabled;
            model.Instructions = settings.Instructions;
            model.NetTermDays = settings.NetTermDays;
            model.RequireSignedIn = settings.RequireSignedIn;
            model.MaxOrderAmount = settings.MaxOrderAmount;
        }).Location(l => l.Zone("Content", "5").Card(_bankTransferSource, "20"))
        .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, TransactionsPermissions.ManageTransactionSettings))
        .OnGroup(SettingsGroupId);

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(ISite site, BankTransferSettings settings, UpdateEditorContext context)
    {
        if (!await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, TransactionsPermissions.ManageTransactionSettings))
        {
            return null;
        }

        var model = new BankTransferSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var instructions = string.IsNullOrWhiteSpace(model.Instructions) ? null : model.Instructions.Trim();

        // Offering a transfer without saying where to send it leaves the buyer with nothing to do.
        if (model.Enabled && instructions is null)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Instructions), S["Add your bank details, so buyers know where to send the money."]);
        }
        else if (instructions?.Length > MaxInstructionsLength)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Instructions), S["Keep the instructions under {0} characters.", MaxInstructionsLength]);
        }
        else if (model.MaxOrderAmount is < 0m)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.MaxOrderAmount), S["The largest order can't be negative."]);
        }
        else
        {
            settings.Enabled = model.Enabled;
            settings.Instructions = instructions;
            settings.NetTermDays = Math.Clamp(model.NetTermDays, 0, 365);
            settings.RequireSignedIn = model.RequireSignedIn;
            settings.MaxOrderAmount = model.MaxOrderAmount;
        }

        return Edit(site, settings, context);
    }
}

/// <summary>
/// The Cash on delivery section of Settings › Commerce › Offline Payments.
/// </summary>
public sealed class CashOnDeliverySettingsDisplayDriver : SiteDisplayDriver<CashOnDeliverySettings>
{
    private static readonly LocalizationSource _cashOnDeliverySource = LocalizationSource.Create<CashOnDeliverySettingsDisplayDriver>("Cash on delivery");

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;
    internal readonly IStringLocalizer S;

    public CashOnDeliverySettingsDisplayDriver(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IStringLocalizer<CashOnDeliverySettingsDisplayDriver> stringLocalizer)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    protected override string SettingsGroupId
        => PayLaterConstants.SettingsGroupId;

    /// <inheritdoc/>
    public override IDisplayResult Edit(ISite site, CashOnDeliverySettings settings, BuildEditorContext context)
        => Initialize<CashOnDeliverySettingsViewModel>("CashOnDeliverySettings_Edit", model =>
        {
            model.Enabled = settings.Enabled;
            model.Instructions = settings.Instructions;
            model.RequireSignedIn = settings.RequireSignedIn;
            model.MaxOrderAmount = settings.MaxOrderAmount;
        }).Location(l => l.Zone("Content", "10").Card(_cashOnDeliverySource, "30"))
        .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, TransactionsPermissions.ManageTransactionSettings))
        .OnGroup(SettingsGroupId);

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(ISite site, CashOnDeliverySettings settings, UpdateEditorContext context)
    {
        if (!await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, TransactionsPermissions.ManageTransactionSettings))
        {
            return null;
        }

        var model = new CashOnDeliverySettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        settings.Enabled = model.Enabled;
        settings.Instructions = string.IsNullOrWhiteSpace(model.Instructions) ? null : model.Instructions.Trim()[..Math.Min(model.Instructions.Trim().Length, 1000)];
        settings.RequireSignedIn = model.RequireSignedIn;

        if (model.MaxOrderAmount is < 0m)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.MaxOrderAmount), S["The largest order can't be negative."]);
        }
        else
        {
            settings.MaxOrderAmount = model.MaxOrderAmount;
        }

        return Edit(site, settings, context);
    }
}
