using System.Globalization;
using CrestApps.OrchardCore.Ach.Services;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.AchOrigination.ViewModels;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Banking.Services;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Drivers;

/// <summary>
/// The rows of the ACH originators list and the originator's form.
/// </summary>
internal sealed class AchOriginatorProfileDisplayDriver : DisplayDriver<AchOriginatorProfile>
{
    private static readonly LocalizationSource _originatorSource = LocalizationSource.Create<AchOriginatorProfileDisplayDriver>("The originator");
    private static readonly LocalizationSource _bankSource = LocalizationSource.Create<AchOriginatorProfileDisplayDriver>("What your bank gave you");
    private static readonly LocalizationSource _sendingSource = LocalizationSource.Create<AchOriginatorProfileDisplayDriver>("Sending");
    private static readonly LocalizationSource _limitsSource = LocalizationSource.Create<AchOriginatorProfileDisplayDriver>("Limits");
    private static readonly LocalizationSource _ratesSource = LocalizationSource.Create<AchOriginatorProfileDisplayDriver>("Return rate alerts");

    private readonly IBankAccountManager _bankAccounts;
    private readonly IEnumerable<IAchFileTransport> _transports;

    internal readonly IStringLocalizer S;

    public AchOriginatorProfileDisplayDriver(IBankAccountManager bankAccounts, IEnumerable<IAchFileTransport> transports, IStringLocalizer<AchOriginatorProfileDisplayDriver> stringLocalizer)
    {
        _bankAccounts = bankAccounts;
        _transports = transports;
        S = stringLocalizer;
    }

    public override Task<IDisplayResult> DisplayAsync(AchOriginatorProfile profile, BuildDisplayContext context)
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
            View("AchOriginatorProfile_Fields_SummaryAdmin", profile)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("AchOriginatorProfile_Tags_SummaryAdmin", profile)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Details:5"),
            View("AchOriginatorProfile_Buttons_SummaryAdmin", profile).Location("Actions:5"),
            View("AchOriginatorProfile_ActionsMenu_SummaryAdmin", profile).Location("ActionsMenu:10"));
    }

    public override IDisplayResult Edit(AchOriginatorProfile profile, BuildEditorContext context)
        => Combine(
            Initialize<AchOriginatorProfileViewModel>("AchOriginatorProfileFields_Edit", async model =>
            {
                Populate(model, profile);
                model.BankAccountOptions = await BankAccountOptionsAsync(profile);
            }).Location(l => l.Zone("Content", "1").Card(_originatorSource, "10")),
            Initialize<AchOriginatorProfileViewModel>("AchOriginatorProfileBank_Edit", model => Populate(model, profile))
                .Location(l => l.Zone("Content", "2").Card(_bankSource, "20")),
            Initialize<AchOriginatorProfileViewModel>("AchOriginatorProfileSending_Edit", model =>
            {
                Populate(model, profile);
                model.TransportOptions = TransportOptions(profile);
            }).Location(l => l.Zone("Content", "3").Card(_sendingSource, "30")),
            Initialize<AchOriginatorProfileViewModel>("AchOriginatorProfileLimits_Edit", model => Populate(model, profile))
                .Location(l => l.Zone("Content", "4").Card(_limitsSource, "40")),
            Initialize<AchOriginatorProfileViewModel>("AchOriginatorProfileRates_Edit", model => Populate(model, profile))
                .Location(l => l.Zone("Content", "5").Card(_ratesSource, "50")));

    public override async Task<IDisplayResult> UpdateAsync(AchOriginatorProfile profile, UpdateEditorContext context)
    {
        var model = new AchOriginatorProfileViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        profile.Name = Clean(model.Name);
        profile.IsEnabled = model.IsEnabled;
        profile.BankAccountId = Clean(model.BankAccountId);
        profile.CompanyName = Clean(model.CompanyName);
        profile.CompanyIdentification = Clean(model.CompanyIdentification);
        profile.CompanyEntryDescription = Clean(model.CompanyEntryDescription)?.ToUpperInvariant();
        profile.CompanyDiscretionaryData = Clean(model.CompanyDiscretionaryData);
        profile.ImmediateOrigin = Clean(model.ImmediateOrigin);
        profile.ImmediateOriginName = Clean(model.ImmediateOriginName);
        profile.ImmediateDestination = Clean(model.ImmediateDestination);
        profile.ImmediateDestinationName = Clean(model.ImmediateDestinationName);
        profile.OriginatingRoutingNumber = Clean(model.OriginatingRoutingNumber);
        profile.IncludeOffset = model.IncludeOffset;
        profile.AllowSameDay = model.AllowSameDay;
        profile.TransportName = Clean(model.TransportName);
        profile.MaxFileCredits = Amount(model.MaxFileCredits, nameof(model.MaxFileCredits), context);
        profile.MaxDayCredits = Amount(model.MaxDayCredits, nameof(model.MaxDayCredits), context);
        profile.MaxFileDebits = Amount(model.MaxFileDebits, nameof(model.MaxFileDebits), context);
        profile.MaxDayDebits = Amount(model.MaxDayDebits, nameof(model.MaxDayDebits), context);
        profile.UnauthorizedReturnRateLimit = Rate(model.UnauthorizedReturnRateLimit, profile.UnauthorizedReturnRateLimit, nameof(model.UnauthorizedReturnRateLimit), context);
        profile.AdministrativeReturnRateLimit = Rate(model.AdministrativeReturnRateLimit, profile.AdministrativeReturnRateLimit, nameof(model.AdministrativeReturnRateLimit), context);
        profile.OverallReturnRateLimit = Rate(model.OverallReturnRateLimit, profile.OverallReturnRateLimit, nameof(model.OverallReturnRateLimit), context);

        return Edit(profile, context);
    }

    private static void Populate(AchOriginatorProfileViewModel model, AchOriginatorProfile profile)
    {
        model.Name = profile.Name;
        model.IsEnabled = profile.IsEnabled;
        model.BankAccountId = profile.BankAccountId;
        model.CompanyName = profile.CompanyName;
        model.CompanyIdentification = profile.CompanyIdentification;
        model.CompanyEntryDescription = profile.CompanyEntryDescription;
        model.CompanyDiscretionaryData = profile.CompanyDiscretionaryData;
        model.ImmediateOrigin = profile.ImmediateOrigin;
        model.ImmediateOriginName = profile.ImmediateOriginName;
        model.ImmediateDestination = profile.ImmediateDestination;
        model.ImmediateDestinationName = profile.ImmediateDestinationName;
        model.OriginatingRoutingNumber = profile.OriginatingRoutingNumber;
        model.IncludeOffset = profile.IncludeOffset;
        model.AllowSameDay = profile.AllowSameDay;
        model.TransportName = profile.TransportName;
        model.MaxFileCredits = Text(profile.MaxFileCredits);
        model.MaxDayCredits = Text(profile.MaxDayCredits);
        model.MaxFileDebits = Text(profile.MaxFileDebits);
        model.MaxDayDebits = Text(profile.MaxDayDebits);
        model.UnauthorizedReturnRateLimit = Text(profile.UnauthorizedReturnRateLimit);
        model.AdministrativeReturnRateLimit = Text(profile.AdministrativeReturnRateLimit);
        model.OverallReturnRateLimit = Text(profile.OverallReturnRateLimit);
    }

    private async Task<IList<SelectListItem>> BankAccountOptionsAsync(AchOriginatorProfile profile)
        =>
        [
            new SelectListItem(S["Choose a bank account"], string.Empty),
            .. (await _bankAccounts.ListByOwnersAsync([default]))
                .Where(account => account.ItemId == profile.BankAccountId || (BankAccountKinds.IsDeposit(account.Kind) && account.Status != BankAccountStatus.Closed))
                .OrderBy(account => account.Name, StringComparer.OrdinalIgnoreCase)
                .Select(account => new SelectListItem(account.Name, account.ItemId, account.ItemId == profile.BankAccountId)),
        ];

    private IList<SelectListItem> TransportOptions(AchOriginatorProfile profile)
        =>
        [
            new SelectListItem(S["By hand: download the file and upload it on the bank's site"], string.Empty, string.IsNullOrEmpty(profile.TransportName)),
            .. _transports
                .Where(transport => transport.Name != ManualAchFileTransport.TransportName)
                .Select(transport => new SelectListItem(transport.DisplayName, transport.Name, transport.Name == profile.TransportName)),
        ];

    private decimal? Amount(string value, string field, UpdateEditorContext context)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        if (decimal.TryParse(value.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount))
        {
            return amount;
        }

        context.Updater.ModelState.AddModelError(Prefix + "." + field, S["Enter the amount with digits and a period, such as 50000.00."]);

        return null;
    }

    private decimal Rate(string value, decimal current, string field, UpdateEditorContext context)
    {
        if (decimal.TryParse(value?.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var rate))
        {
            return rate;
        }

        context.Updater.ModelState.AddModelError(Prefix + "." + field, S["Enter the percentage with digits and a period, such as 0.5."]);

        return current;
    }

    private static string Text(decimal? value)
        => value?.ToString("0.####", CultureInfo.InvariantCulture);

    private static string Clean(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
