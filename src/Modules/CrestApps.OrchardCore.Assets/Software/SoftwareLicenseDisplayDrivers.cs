using CrestApps.OrchardCore.Assets.Core.Services;
using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.Parties.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Modules;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets.Software;

/// <summary>
/// A row of the software license list, in both layouts.
/// </summary>
internal sealed class SoftwareLicenseRowDisplayDriver : DisplayDriver<SoftwareLicenseRow>
{
    public override IDisplayResult Display(SoftwareLicenseRow row, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return null;
        }

        if (context.Shape is Shape shape)
        {
            shape.Classes.Add("item");
        }

        return Combine(
            View("SoftwareLicenseRow_Fields_SummaryAdmin", row)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("SoftwareLicenseRow_Tags_SummaryAdmin", row)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Details:5"),
            View("SoftwareLicenseRow_Buttons_SummaryAdmin", row).Location("Actions:5"));
    }
}

/// <summary>
/// The software license editor, in two cards: the license and where it is used.
/// </summary>
internal sealed class SoftwareLicenseDisplayDriver : DisplayDriver<SoftwareLicense>
{
    private static readonly LocalizationSource _licenseSource = LocalizationSource.Create<SoftwareLicenseDisplayDriver>("License");
    private static readonly LocalizationSource _accountAndAssetsSource = LocalizationSource.Create<SoftwareLicenseDisplayDriver>("Account and assets");

    internal readonly IStringLocalizer S;

    public SoftwareLicenseDisplayDriver(IStringLocalizer<SoftwareLicenseDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(SoftwareLicense license, BuildEditorContext context)
        => Combine(
            Initialize<SoftwareLicenseEditViewModel>("SoftwareLicenseFields_Edit", model => Fill(model, license))
                .Location(l => l.Zone("Content", "1").Card(_licenseSource, "10")),
            Initialize<SoftwareLicenseEditViewModel>("SoftwareLicenseAssignment_Edit", model => Fill(model, license))
                .Location(l => l.Zone("Content", "2").Card(_accountAndAssetsSource, "20")));

    public override async Task<IDisplayResult> UpdateAsync(SoftwareLicense license, UpdateEditorContext context)
    {
        var model = new SoftwareLicenseEditViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        license.Number = Blank(model.Number);
        license.Product = Blank(model.Product);
        license.Version = Blank(model.Version);
        license.Publisher = Blank(model.Publisher);
        license.Reference = Blank(model.Reference);
        license.Seats = model.Seats;
        license.ExpiresOn = model.ExpiresOn;
        license.Notes = Blank(model.Notes);
        license.AccountId = PartyRef.TryParse(model.Account, out var account) && account.Kind == PartyKinds.Account ? account.Id : null;
        license.AssetIds = [.. (model.AssetIds ?? []).SelectMany(value => value?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? []).Distinct(StringComparer.Ordinal)];

        return Edit(license, context);
    }

    private static void Fill(SoftwareLicenseEditViewModel model, SoftwareLicense license)
    {
        model.Number = license.Number;
        model.Product = license.Product;
        model.Version = license.Version;
        model.Publisher = license.Publisher;
        model.Reference = license.Reference;
        model.Seats = license.Seats;
        model.ExpiresOn = license.ExpiresOn;
        model.Notes = license.Notes;
        model.Account = string.IsNullOrEmpty(license.AccountId) ? null : new PartyRef(PartyKinds.Account, license.AccountId).ToString();
        model.AssetIds = [.. license.AssetIds ?? []];
    }

    private static string Blank(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

/// <summary>
/// The Software Licenses card of an asset's page: the licenses installed on it.
/// </summary>
internal sealed class AssetSoftwareLicensesDisplayDriver : DisplayDriver<Asset>
{
    private readonly SoftwareLicenseStore _licenses;
    private readonly ILocalClock _localClock;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public AssetSoftwareLicensesDisplayDriver(SoftwareLicenseStore licenses, ILocalClock localClock, IHttpContextAccessor httpContextAccessor)
    {
        _licenses = licenses;
        _localClock = localClock;
        _httpContextAccessor = httpContextAccessor;
    }

    public override async Task<IDisplayResult> DisplayAsync(Asset asset, BuildDisplayContext context)
    {
        if (context.DisplayType != OrchardCoreConstants.DisplayType.DetailAdmin || string.IsNullOrEmpty(asset.ItemId))
        {
            return null;
        }

        var licenses = await _licenses.ListByAssetAsync(asset.ItemId, _httpContextAccessor.HttpContext?.RequestAborted ?? default);

        if (licenses.Count == 0)
        {
            return null;
        }

        var today = DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);

        return Initialize<AssetSoftwareLicensesViewModel>("AssetSoftwareLicenses", model =>
        {
            model.Licenses = licenses;
            model.Today = today;
        }).Location(OrchardCoreConstants.DisplayType.DetailAdmin, "Content:20");
    }
}
