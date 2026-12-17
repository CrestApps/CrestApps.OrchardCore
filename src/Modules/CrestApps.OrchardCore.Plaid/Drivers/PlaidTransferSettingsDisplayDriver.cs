using CrestApps.OrchardCore.Plaid.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Plaid.Drivers;

/// <summary>
/// The Transfer card of the Plaid settings page: the network, whether accounts entered by number are paid, the ledger
/// and how early a batch may be sent.
/// </summary>
internal sealed class PlaidTransferSettingsDisplayDriver : SiteDisplayDriver<PlaidTransferSettings>
{
    private static readonly LocalizationSource _transferSource = LocalizationSource.Create<PlaidTransferSettingsDisplayDriver>("Transfer");

    private const int MaxDaysEarlyLimit = 10;

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;

    internal readonly IStringLocalizer S;

    public PlaidTransferSettingsDisplayDriver(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IStringLocalizer<PlaidTransferSettingsDisplayDriver> stringLocalizer)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        S = stringLocalizer;
    }

    protected override string SettingsGroupId
        => PlaidConstants.SettingsGroupId;

    public override IDisplayResult Edit(ISite site, PlaidTransferSettings settings, BuildEditorContext context)
        => Initialize<PlaidTransferSettingsViewModel>("PlaidTransferSettings_Edit", model =>
        {
            model.SameDayAch = settings.SameDayAch;
            model.SendToAccountsEnteredByNumber = settings.SendToAccountsEnteredByNumber;
            model.LedgerId = settings.LedgerId;
            model.MaxDaysEarly = settings.MaxDaysEarly;
        })
            .Location(l => l.Zone("Content", "8").Card(_transferSource, "40"))
            .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, PlaidPermissions.ManagePlaidSettings))
            .OnGroup(SettingsGroupId);

    public override async Task<IDisplayResult> UpdateAsync(ISite site, PlaidTransferSettings settings, UpdateEditorContext context)
    {
        if (!await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, PlaidPermissions.ManagePlaidSettings))
        {
            return null;
        }

        var model = new PlaidTransferSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        if (model.MaxDaysEarly is < 0 or > MaxDaysEarlyLimit)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.MaxDaysEarly), S["Enter a number of days from 0 to {0}.", MaxDaysEarlyLimit]);
        }

        if (context.Updater.ModelState.IsValid)
        {
            settings.SameDayAch = model.SameDayAch;
            settings.SendToAccountsEnteredByNumber = model.SendToAccountsEnteredByNumber;
            settings.LedgerId = string.IsNullOrWhiteSpace(model.LedgerId) ? null : model.LedgerId.Trim();
            settings.MaxDaysEarly = model.MaxDaysEarly;
        }

        return Edit(site, settings, context);
    }
}

/// <summary>
/// The values of the Transfer card.
/// </summary>
public class PlaidTransferSettingsViewModel
{
    /// <summary>
    /// Gets or sets whether money goes by Same Day ACH.
    /// </summary>
    public bool SameDayAch { get; set; }

    /// <summary>
    /// Gets or sets whether accounts that were not linked through Plaid are paid by their numbers.
    /// </summary>
    public bool SendToAccountsEnteredByNumber { get; set; }

    /// <summary>
    /// Gets or sets the Plaid Ledger, or empty for the default.
    /// </summary>
    public string LedgerId { get; set; }

    /// <summary>
    /// Gets or sets how many days before its arrival date a batch may be sent.
    /// </summary>
    public int MaxDaysEarly { get; set; } = 3;
}
