using System.Globalization;
using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.Banking.BankDebits.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Banking.BankDebits.Drivers;

/// <summary>
/// Edits the settings of bank debits under Settings, Bank debits.
/// </summary>
internal sealed class BankDebitSettingsDisplayDriver : SiteDisplayDriver<BankDebitSettings>
{
    private static readonly LocalizationSource _debitsSource = LocalizationSource.Create<BankDebitSettingsDisplayDriver>("Debits");
    private static readonly LocalizationSource _checksSource = LocalizationSource.Create<BankDebitSettingsDisplayDriver>("Checking accounts with small deposits");

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="BankDebitSettingsDisplayDriver"/> class.
    /// </summary>
    /// <param name="httpContextAccessor">The signed-in person.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public BankDebitSettingsDisplayDriver(IHttpContextAccessor httpContextAccessor, IAuthorizationService authorizationService, IStringLocalizer<BankDebitSettingsDisplayDriver> stringLocalizer)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    protected override string SettingsGroupId
        => BankDebitsConstants.SettingsGroupId;

    /// <inheritdoc />
    public override IDisplayResult Edit(ISite site, BankDebitSettings settings, BuildEditorContext context)
        => Combine(
            Initialize<BankDebitSettingsViewModel>("BankDebitSettings_Edit", model => Fill(model, settings))
                .Location(l => l.Zone("Content", "5").Card(_debitsSource, "10"))
                .RenderWhen(IsAllowedAsync)
                .OnGroup(SettingsGroupId),
            Initialize<BankDebitSettingsViewModel>("BankDebitSettingsChecks_Edit", model => Fill(model, settings))
                .Location(l => l.Zone("Content", "5").Card(_checksSource, "20"))
                .RenderWhen(IsAllowedAsync)
                .OnGroup(SettingsGroupId));

    /// <inheritdoc />
    public override async Task<IDisplayResult> UpdateAsync(ISite site, BankDebitSettings settings, UpdateEditorContext context)
    {
        if (!await IsAllowedAsync())
        {
            return null;
        }

        var model = new BankDebitSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        CheckRange(nameof(model.ClearingDays), model.ClearingDays, BankDebitSettings.MinClearingDays, BankDebitSettings.MaxClearingDays, context);
        CheckRange(nameof(model.MaxRepresentments), model.MaxRepresentments, 0, BankDebitSettings.MaxRepresentmentLimit, context);
        CheckRange(nameof(model.RepresentmentDelayDays), model.RepresentmentDelayDays, 0, BankDebitSettings.MaxRepresentmentDelayDays, context);
        CheckRange(nameof(model.CheckTries), model.CheckTries, 1, BankDebitSettings.MaxCheckTries, context);
        CheckRange(nameof(model.CheckDays), model.CheckDays, 1, BankDebitSettings.MaxCheckDays, context);
        CheckRange(nameof(model.MaxChecksPerAccount), model.MaxChecksPerAccount, 1, BankDebitSettings.MaxChecksPerAccountLimit, context);

        decimal? maxAmount = null;

        if (!string.IsNullOrWhiteSpace(model.MaxAmount))
        {
            if (decimal.TryParse(model.MaxAmount.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var most) && most > 0)
            {
                maxAmount = most;
            }
            else
            {
                context.Updater.ModelState.AddModelError(Prefix + "." + nameof(model.MaxAmount), S["Enter the amount with digits and a period, such as 5000.00, or leave it empty."]);
            }
        }

        if (!BankDebitSettings.IsEntryDescription(model.EntryDescription))
        {
            context.Updater.ModelState.AddModelError(Prefix + "." + nameof(model.EntryDescription), S["Enter at most {0} letters, digits and spaces. RETRY PYMT, REVERSAL and ACCTVERIFY have a meaning of their own.", BankDebitSettings.MaxEntryDescriptionLength]);
        }

        settings.ClearingDays = model.ClearingDays;
        settings.MaxRepresentments = model.MaxRepresentments;
        settings.RepresentmentDelayDays = model.RepresentmentDelayDays;
        settings.MaxAmount = maxAmount;
        settings.EntryDescription = model.EntryDescription?.Trim().ToUpperInvariant();
        settings.KeepAuthorizationAfterCorrection = model.KeepAuthorizationAfterCorrection;
        settings.CheckTries = model.CheckTries;
        settings.CheckDays = model.CheckDays;
        settings.MaxChecksPerAccount = model.MaxChecksPerAccount;

        return Edit(site, settings, context);
    }

    private void CheckRange(string name, int value, int least, int most, UpdateEditorContext context)
    {
        if (value < least || value > most)
        {
            context.Updater.ModelState.AddModelError(Prefix + "." + name, S["Enter a number from {0} to {1}.", least, most]);
        }
    }

    private static void Fill(BankDebitSettingsViewModel model, BankDebitSettings settings)
    {
        model.ClearingDays = settings.ClearingDays;
        model.MaxRepresentments = settings.MaxRepresentments;
        model.RepresentmentDelayDays = settings.RepresentmentDelayDays;
        model.MaxAmount = settings.MaxAmount?.ToString("0.##", CultureInfo.InvariantCulture);
        model.EntryDescription = settings.EntryDescription;
        model.KeepAuthorizationAfterCorrection = settings.KeepAuthorizationAfterCorrection;
        model.CheckTries = settings.CheckTries;
        model.CheckDays = settings.CheckDays;
        model.MaxChecksPerAccount = settings.MaxChecksPerAccount;
    }

    private Task<bool> IsAllowedAsync()
        => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, BankDebitsPermissions.ManageBankDebits);
}
