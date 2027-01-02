using CrestApps.Core.Services;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.AchOrigination.ViewModels;
using CrestApps.OrchardCore.Banking.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Drivers;

/// <summary>
/// The Bank files (ACH) card on one of the business's own American bank accounts: which originator sends files from it.
/// </summary>
internal sealed class BankAccountOriginatorDisplayDriver : DisplayDriver<BankAccount>
{
    private static readonly LocalizationSource _bankFilesSource = LocalizationSource.Create<BankAccountOriginatorDisplayDriver>("Bank files (ACH)");

    private readonly INamedCatalog<AchOriginatorProfile> _profiles;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;

    public BankAccountOriginatorDisplayDriver(INamedCatalog<AchOriginatorProfile> profiles, IHttpContextAccessor httpContextAccessor, IAuthorizationService authorizationService)
    {
        _profiles = profiles;
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
    }

    public override IDisplayResult Edit(BankAccount account, BuildEditorContext context)
    {
        // Only on the business's own saved accounts in the admin editor, never on a person's own account page.
        if (context.IsNew || !account.Owner.IsEmpty || !BankAccountKinds.IsDeposit(account.Kind) || !string.IsNullOrEmpty(context.GroupId) || !IsAmerican(account))
        {
            return null;
        }

        return Initialize<BankAccountOriginatorViewModel>("BankAccountOriginator_Edit", async model =>
        {
            var profile = (await _profiles.GetAllAsync())
                .Where(entry => entry.BankAccountId == account.ItemId)
                .OrderByDescending(entry => entry.IsEnabled)
                .FirstOrDefault();

            model.BankAccountId = account.ItemId;
            model.ProfileId = profile?.ItemId;
            model.ProfileName = profile?.Name;
            model.IsEnabled = profile?.IsEnabled == true;
        }).Location(l => l.Zone("Content", "20").Card(_bankFilesSource, "50"))
            .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, AchOriginationPermissions.ManageAchOriginators));
    }

    // ACH moves United States dollars between American banks only.
    private static bool IsAmerican(BankAccount account)
        => string.Equals(account.Country, BankingConstants.Countries.UnitedStates, StringComparison.OrdinalIgnoreCase)
            && string.Equals(account.Currency, "USD", StringComparison.OrdinalIgnoreCase);
}
