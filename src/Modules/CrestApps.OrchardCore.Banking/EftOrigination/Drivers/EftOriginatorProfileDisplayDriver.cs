using CrestApps.OrchardCore.Banking.EftOrigination.Core;
using CrestApps.OrchardCore.Banking.EftOrigination.Models;
using CrestApps.OrchardCore.Banking.EftOrigination.ViewModels;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Banking.Services;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Banking.EftOrigination.Drivers;

/// <summary>
/// The rows of the EFT originators list and the originator's form.
/// </summary>
internal sealed class EftOriginatorProfileDisplayDriver : DisplayDriver<EftOriginatorProfile>
{
    private static readonly LocalizationSource _originatorSource = LocalizationSource.Create<EftOriginatorProfileDisplayDriver>("The originator");
    private static readonly LocalizationSource _bankSource = LocalizationSource.Create<EftOriginatorProfileDisplayDriver>("What your bank gave you");
    private static readonly LocalizationSource _limitsSource = LocalizationSource.Create<EftOriginatorProfileDisplayDriver>("Limits");

    private readonly IBankAccountManager _bankAccounts;

    internal readonly IStringLocalizer S;

    public EftOriginatorProfileDisplayDriver(IBankAccountManager bankAccounts, IStringLocalizer<EftOriginatorProfileDisplayDriver> stringLocalizer)
    {
        _bankAccounts = bankAccounts;
        S = stringLocalizer;
    }

    public override Task<IDisplayResult> DisplayAsync(EftOriginatorProfile profile, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return Task.FromResult<IDisplayResult>(null);
        }

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = profile.Name?.ToLowerInvariant() ?? string.Empty;
        }

        return CombineAsync(
            View("EftOriginatorProfile_Fields_SummaryAdmin", profile)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("EftOriginatorProfile_Tags_SummaryAdmin", profile)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Details:5"),
            View("EftOriginatorProfile_Buttons_SummaryAdmin", profile).Location("Actions:5"),
            View("EftOriginatorProfile_ActionsMenu_SummaryAdmin", profile).Location("ActionsMenu:10"));
    }

    public override IDisplayResult Edit(EftOriginatorProfile profile, BuildEditorContext context)
        => Combine(
            Initialize<EftOriginatorProfileViewModel>("EftOriginatorProfileFields_Edit", async model =>
            {
                Populate(model, profile);
                model.BankAccountOptions = await BankAccountOptionsAsync(profile);
            }).Location(l => l.Zone("Content", "1").Card(_originatorSource, "10")),
            Initialize<EftOriginatorProfileViewModel>("EftOriginatorProfileBank_Edit", model => Populate(model, profile))
                .Location(l => l.Zone("Content", "2").Card(_bankSource, "20")),
            Initialize<EftOriginatorProfileViewModel>("EftOriginatorProfileLimits_Edit", model => Populate(model, profile))
                .Location(l => l.Zone("Content", "3").Card(_limitsSource, "30")));

    public override async Task<IDisplayResult> UpdateAsync(EftOriginatorProfile profile, UpdateEditorContext context)
    {
        var model = new EftOriginatorProfileViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        profile.Name = Clean(model.Name);
        profile.IsEnabled = model.IsEnabled;
        profile.BankAccountId = Clean(model.BankAccountId);
        profile.OriginatorId = Clean(model.OriginatorId);
        profile.DestinationDataCentre = Clean(model.DestinationDataCentre);
        profile.ShortName = Clean(model.ShortName);
        profile.LongName = Clean(model.LongName);
        profile.DirectClearerUserId = Clean(model.DirectClearerUserId);
        profile.TransactionCode = Clean(model.TransactionCode);
        profile.FirstFileCreationNumber = model.FirstFileCreationNumber;
        profile.MaxFileCredits = model.MaxFileCredits;

        return Edit(profile, context);
    }

    private static void Populate(EftOriginatorProfileViewModel model, EftOriginatorProfile profile)
    {
        model.Name = profile.Name;
        model.IsEnabled = profile.IsEnabled;
        model.BankAccountId = profile.BankAccountId;
        model.OriginatorId = profile.OriginatorId;
        model.DestinationDataCentre = profile.DestinationDataCentre;
        model.ShortName = profile.ShortName;
        model.LongName = profile.LongName;
        model.DirectClearerUserId = profile.DirectClearerUserId;
        model.TransactionCode = profile.TransactionCode;
        model.FirstFileCreationNumber = profile.FirstFileCreationNumber;
        model.MaxFileCredits = profile.MaxFileCredits;
    }

    private async Task<IList<SelectListItem>> BankAccountOptionsAsync(EftOriginatorProfile profile)
        =>
        [
            new SelectListItem(S["Choose a bank account"], string.Empty),
            .. (await _bankAccounts.ListByOwnersAsync([default]))
                .Where(account => account.ItemId == profile.BankAccountId || (BankAccountKinds.IsDeposit(account.Kind) && EftBankAccounts.IsCanadian(account) && account.Status != BankAccountStatus.Closed))
                .OrderBy(account => account.Name, StringComparer.OrdinalIgnoreCase)
                .Select(account => new SelectListItem(account.Name, account.ItemId, account.ItemId == profile.BankAccountId)),
        ];

    private static string Clean(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
