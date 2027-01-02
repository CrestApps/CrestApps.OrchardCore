using CrestApps.Core.Services;
using CrestApps.OrchardCore.Banking.EftOrigination.Models;
using CrestApps.OrchardCore.Banking.EftOrigination.Services;
using CrestApps.OrchardCore.Banking.EftOrigination.ViewModels;
using CrestApps.OrchardCore.Banking.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Banking.EftOrigination.Drivers;

/// <summary>
/// The Bank files (EFT) card on one of the business's own bank accounts an EFT file format reaches: which originator sends
/// files from it.
/// </summary>
internal sealed class BankAccountEftOriginatorDisplayDriver : DisplayDriver<BankAccount>
{
    private static readonly LocalizationSource _bankFilesSource = LocalizationSource.Create<BankAccountEftOriginatorDisplayDriver>("Bank files (EFT)");

    private readonly INamedCatalog<EftOriginatorProfile> _profiles;
    private readonly IEftFileService _files;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;

    public BankAccountEftOriginatorDisplayDriver(
        INamedCatalog<EftOriginatorProfile> profiles,
        IEftFileService files,
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService)
    {
        _profiles = profiles;
        _files = files;
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
    }

    public override IDisplayResult Edit(BankAccount account, BuildEditorContext context)
    {
        // Only on the business's own saved accounts in the admin editor, never on a person's own account page.
        if (context.IsNew || !account.Owner.IsEmpty || !BankAccountKinds.IsDeposit(account.Kind) || !string.IsNullOrEmpty(context.GroupId) || _files.ListFormats(account).Count == 0)
        {
            return null;
        }

        return Initialize<BankAccountEftOriginatorViewModel>("BankAccountEftOriginator_Edit", async model =>
        {
            var profile = (await _profiles.GetAllAsync())
                .Where(entry => entry.BankAccountId == account.ItemId)
                .OrderByDescending(entry => entry.IsEnabled)
                .FirstOrDefault();

            model.BankAccountId = account.ItemId;
            model.ProfileId = profile?.ItemId;
            model.ProfileName = profile?.Name;
            model.IsEnabled = profile?.IsEnabled == true;
        }).Location(l => l.Zone("Content", "21").Card(_bankFilesSource, "51"))
            .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, EftOriginationPermissions.ManageEftOriginators));
    }
}
