using System.Globalization;
using System.Text.Json;
using CrestApps.OrchardCore.Banking.Core.Services;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Banking.Services;
using CrestApps.OrchardCore.Banking.ViewModels;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.Localization;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Banking.Drivers;

internal sealed class BankAccountDisplayDriver : DisplayDriver<BankAccount>
{
    private static readonly LocalizationSource _theAccountSource = LocalizationSource.Create<BankAccountDisplayDriver>("The account");
    private static readonly LocalizationSource _bankSource = LocalizationSource.Create<BankAccountDisplayDriver>("Bank");
    private static readonly LocalizationSource _verificationSource = LocalizationSource.Create<BankAccountDisplayDriver>("Verification");

    private readonly IBankAccountService _bankAccountService;
    private readonly IPartyDirectory _partyDirectory;
    private readonly IEnumerable<IUserPartySource> _userPartySources;
    private readonly IHttpContextAccessor _httpContextAccessor;

    internal readonly IStringLocalizer S;

    public BankAccountDisplayDriver(
        IBankAccountService bankAccountService,
        IPartyDirectory partyDirectory,
        IEnumerable<IUserPartySource> userPartySources,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<BankAccountDisplayDriver> stringLocalizer)
    {
        _bankAccountService = bankAccountService;
        _partyDirectory = partyDirectory;
        _userPartySources = userPartySources;
        _httpContextAccessor = httpContextAccessor;
        S = stringLocalizer;
    }

    public override Task<IDisplayResult> DisplayAsync(BankAccount account, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return Task.FromResult<IDisplayResult>(null);
        }

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = account.Name?.ToLowerInvariant() ?? string.Empty;
        }

        return CombineAsync(
            View("BankAccount_Fields_SummaryAdmin", account)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("BankAccount_Description_SummaryAdmin", account)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Description:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Account:5"),
            View("BankAccount_Tags_SummaryAdmin", account)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Status:5"),
            View("BankAccount_Buttons_SummaryAdmin", account).Location("Actions:5"),
            View("BankAccount_ActionsMenu_SummaryAdmin", account).Location("ActionsMenu:10"));
    }

    public override Task<IDisplayResult> EditAsync(BankAccount account, BuildEditorContext context)
        => EditAsync(account, MaskedNumber(account), context);

    private async Task<IDisplayResult> EditAsync(BankAccount account, string maskedNumber, BuildEditorContext context)
    {
        var isOwn = context.GroupId == BankAccountEditorGroups.Own;
        var ownOptions = isOwn ? await GetOwnOwnerOptionsAsync(account.Owner) : [];
        var ownerJson = "[]";

        if (!isOwn && !account.Owner.IsEmpty)
        {
            var name = await _partyDirectory.GetNameAsync(account.Owner) ?? account.Owner.Id;

            ownerJson = JsonSerializer.Serialize(new[] { new { value = account.Owner.ToString(), text = $"{name} ({account.Owner.Kind})" } });
        }

        void Populate(BankAccountViewModel model)
        {
            model.IsNew = context.IsNew;
            model.IsOwnAccount = isOwn;
            model.Name = account.Name;
            model.Owner = account.Owner.ToString();
            model.OwnerInitialItemsJson = ownerJson;
            model.OwnOwnerOptions = ownOptions;
            model.HolderName = account.HolderName;
            model.Kind = account.Kind;
            model.Country = account.Country;
            model.Currency = account.Currency;
            model.BankName = account.BankName;
            model.RoutingNumber = account.RoutingNumber;
            model.MaskedAccountNumber = maskedNumber;
            model.AccountNumberLastFour = account.AccountNumberLastFour;
            model.Status = account.Status;
            model.ShownStatus = account.Status;
            model.ShownNumbersVersion = NumbersVersion(account);
            model.ShownRoutingNumber = account.RoutingNumber;
            model.ShownKind = account.Kind;
            model.StatusReason = account.StatusReason;
            model.KindOptions =
            [
                new SelectListItem(S["Checking"], nameof(BankAccountKind.Checking), account.Kind == BankAccountKind.Checking),
                new SelectListItem(S["Savings"], nameof(BankAccountKind.Savings), account.Kind == BankAccountKind.Savings),
                new SelectListItem(S["Credit card"], nameof(BankAccountKind.CreditCard), account.Kind == BankAccountKind.CreditCard),
                new SelectListItem(S["Line of credit"], nameof(BankAccountKind.LineOfCredit), account.Kind == BankAccountKind.LineOfCredit),
                new SelectListItem(S["Cash"], nameof(BankAccountKind.Cash), account.Kind == BankAccountKind.Cash),
                new SelectListItem(S["Other"], nameof(BankAccountKind.Other), account.Kind == BankAccountKind.Other),
            ];
            model.StatusOptions = StatusOptions(account.Status);
        }

        var group = context.GroupId ?? string.Empty;

        return Combine(
            Initialize<BankAccountViewModel>("BankAccountFields_Edit", Populate)
                .Location(l => l.Zone("Content", "1").Card(_theAccountSource, "10"))
                .OnGroup(group),
            Initialize<BankAccountViewModel>("BankAccountBank_Edit", Populate)
                .Location(l => l.Zone("Content", "2").Card(_bankSource, "20"))
                .OnGroup(group),
            Initialize<BankAccountViewModel>("BankAccountVerification_Edit", Populate)
                .Location(l => l.Zone("Content", "3").Card(_verificationSource, "30"))
                .RenderWhen(() => Task.FromResult(!context.IsNew))
                .OnGroup(group));
    }

    public override async Task<IDisplayResult> UpdateAsync(BankAccount account, UpdateEditorContext context)
    {
        var isOwn = context.GroupId == BankAccountEditorGroups.Own;
        var model = new BankAccountViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var kind = account.Kind;

        account.Name = Clean(model.Name);
        account.HolderName = Clean(model.HolderName);

        // The page posts the kind it showed. The bank may have corrected it since, and nobody changed it back.
        var hasChosenKind = model.Kind != model.ShownKind;

        if (hasChosenKind)
        {
            account.Kind = model.Kind;
        }

        account.Country = Clean(model.Country)?.ToUpperInvariant();
        account.Currency = Clean(model.Currency)?.ToUpperInvariant();
        account.BankName = Clean(model.BankName);

        if (isOwn)
        {
            await UpdateOwnOwnerAsync(account, model, context);
        }
        else
        {
            await UpdateOwnerAsync(account, model, context);
        }

        var status = account.Status;
        var routingNumber = account.RoutingNumber;
        var accountNumber = account.AccountNumber;
        var maskedNumber = MaskedNumber(account);
        var numbersVersion = NumbersVersion(account);

        // The same goes for the routing number it showed.
        var typedRoutingNumber = string.Equals(Clean(model.RoutingNumber), Clean(model.ShownRoutingNumber), StringComparison.Ordinal) ? null : model.RoutingNumber;

        // Whoever types one of the two numbers means it with the other one they saw. The account must not get a pair nobody
        // entered.
        var typedHalfOfOthers = string.IsNullOrWhiteSpace(typedRoutingNumber) != string.IsNullOrWhiteSpace(model.AccountNumber)
            && (model.ShownNumbersVersion ?? 0) != numbersVersion;
        var numberErrors = typedHalfOfOthers
            ? [new BankAccountNumberError(nameof(model.AccountNumber), S["The account's numbers changed since you opened this page. Check the routing number, then enter the account number again."])]
            : _bankAccountService.ApplyNumbers(account, typedRoutingNumber, model.AccountNumber);

        if (typedHalfOfOthers)
        {
            ShowNumbers();
        }

        foreach (var error in numberErrors)
        {
            context.Updater.ModelState.AddModelError(Prefix + "." + error.Field, error.Message);
        }

        // A refused number already says what to fix. A payee's account is added with its numbers, since it exists to be
        // paid; one of the business's own accounts may wait for them until a check line, a bank file or a disbursement
        // needs them.
        if (numberErrors.Count == 0 && !BankAccountNumbers.HasNumbers(account) && ((context.IsNew && !account.Owner.IsEmpty) || isOwn))
        {
            context.Updater.ModelState.AddModelError(Prefix + "." + nameof(model.AccountNumber), S["Enter the routing and account numbers."]);
        }

        // An account the site doesn't hold the number of may be known by its last digits; the full number replaces them.
        if (!isOwn && account.AccountNumber is not { HasValue: true })
        {
            var lastFour = Clean(model.AccountNumberLastFour);

            if (BankAccountNumbers.IsValidLastFour(lastFour))
            {
                account.AccountNumberLastFour = lastFour;
            }
            else
            {
                context.Updater.ModelState.AddModelError(Prefix + "." + nameof(model.AccountNumberLastFour), S["Enter at most the last four letters or digits of the account number."]);
            }
        }

        // Only a status somebody chose changes the account. The form posts the status it showed too, because the account may
        // have failed or been corrected since, and other numbers make it unverified.
        if (!isOwn && !context.IsNew && model.Status != status && model.Status != model.ShownStatus)
        {
            var hasNewNumbers = numberErrors.Count > 0 || !string.Equals(routingNumber, account.RoutingNumber, StringComparison.Ordinal) || !ReferenceEquals(accountNumber, account.AccountNumber);

            // Whoever verifies the account checked the numbers they saw.
            var sawOtherNumbers = model.Status == BankAccountStatus.Verified && model.ShownNumbersVersion != numbersVersion;
            string refusal = null;

            if (sawOtherNumbers)
            {
                refusal = S["The account's numbers changed since you opened this page. Check the account with the numbers it has now, then set it to verified."];
            }
            else if (model.ShownStatus != status)
            {
                refusal = S["The status changed to {0} since you opened this page. Check whether your choice is still right, then save again.", StatusText(status)];
            }
            else if (hasNewNumbers && model.Status == BankAccountStatus.Verified)
            {
                refusal = S["Save the new numbers first. Then check the account and set it to verified."];
            }

            if (refusal is not null)
            {
                context.Updater.ModelState.AddModelError(Prefix + "." + nameof(model.Status), refusal);

                // The page is shown again with what was typed, but with what the account is now. Whoever read the message may
                // save their choice, unless the list doesn't offer it any more or it was made for other numbers.
                Show(nameof(model.ShownStatus), status.ToString());
                ShowNumbers();

                if (sawOtherNumbers || hasNewNumbers || !BankAccountStatuses.Transitions.CanMove(status, model.Status))
                {
                    Show(nameof(model.Status), status.ToString());
                }

                if (numberErrors.Count == 0 && !ReferenceEquals(accountNumber, account.AccountNumber))
                {
                    context.Updater.ModelState.AddModelError(Prefix + "." + nameof(model.AccountNumber), S["Enter the account number again. The page never shows it."]);
                }
            }
            else if (!_bankAccountService.TrySetStatus(account, model.Status, Clean(model.StatusReason)))
            {
                context.Updater.ModelState.AddModelError(Prefix + "." + nameof(model.Status), S["The account can't move to that status."]);
            }
        }

        return await EditAsync(account, maskedNumber, context);

        void Show(string field, string value)
            => context.Updater.ModelState.SetModelValue(Prefix + "." + field, value, value);

        void ShowNumbers()
        {
            Show(nameof(model.ShownNumbersVersion), numbersVersion.ToString(CultureInfo.InvariantCulture));
            Show(nameof(model.ShownRoutingNumber), routingNumber);
            Show(nameof(model.ShownKind), kind.ToString());

            if (typedRoutingNumber is null)
            {
                Show(nameof(model.RoutingNumber), routingNumber);
            }

            if (!hasChosenKind)
            {
                Show(nameof(model.Kind), kind.ToString());
            }
        }
    }

    // The first numbers of an account don't count as changed ones, but nobody saw them before.
    private static long NumbersVersion(BankAccount account)
        => BankAccountNumbers.HasNumbers(account) ? BankAccountNumberHistory.VersionOf(account) : 0;

    private static string MaskedNumber(BankAccount account)
        => account.AccountNumber is { HasValue: true } ? BankAccountNumbers.Masked(account) : null;

    private async Task UpdateOwnerAsync(BankAccount account, BankAccountViewModel model, UpdateEditorContext context)
    {
        if (string.IsNullOrWhiteSpace(model.Owner))
        {
            account.Owner = default;

            return;
        }

        // The owner must be a kind of party a module provides, and a party that exists.
        if (!PartyRef.TryParse(model.Owner.Trim(), out var owner)
            || !_partyDirectory.Kinds.Contains(owner.Kind, StringComparer.Ordinal)
            || string.IsNullOrEmpty(await _partyDirectory.GetNameAsync(owner)))
        {
            context.Updater.ModelState.AddModelError(Prefix + "." + nameof(model.Owner), S["Choose who owns the account."]);

            return;
        }

        account.Owner = owner;
    }

    private async Task UpdateOwnOwnerAsync(BankAccount account, BankAccountViewModel model, UpdateEditorContext context)
    {
        var parties = await GetUserPartiesAsync();

        // A person may only own an account as one of the parties they are.
        if (PartyRef.TryParse(model.Owner?.Trim(), out var owner) && parties.Contains(owner))
        {
            account.Owner = owner;
        }
        else if (account.Owner.IsEmpty || !parties.Contains(account.Owner))
        {
            context.Updater.ModelState.AddModelError(Prefix + "." + nameof(model.Owner), S["Choose whose account it is."]);
        }
    }

    private async Task<IList<SelectListItem>> GetOwnOwnerOptionsAsync(PartyRef selected)
    {
        var parties = await GetUserPartiesAsync();
        var names = await _partyDirectory.GetNamesAsync(parties);

        return parties
            .Select(party => new SelectListItem(
                party.Kind == PartyKinds.User ? S["Me ({0})", names.GetValueOrDefault(party) ?? party.Id].Value : $"{names.GetValueOrDefault(party) ?? party.Id} ({party.Kind})",
                party.ToString(),
                party == selected))
            .ToList();
    }

    private async Task<IReadOnlyList<PartyRef>> GetUserPartiesAsync()
    {
        var userId = _httpContextAccessor.HttpContext?.User?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;

        return await UserParties.GetAsync(_userPartySources, userId);
    }

    private List<SelectListItem> StatusOptions(BankAccountStatus current)
        => [.. StatusValues(current).Select(status => new SelectListItem(StatusText(status), status.ToString(), status == current))];

    // The one the account has is first: the browser shows the first one when a refused page still names a status that isn't
    // offered any more.
    internal static IReadOnlyList<BankAccountStatus> StatusValues(BankAccountStatus current)
        => [current, .. BankAccountStatuses.Transitions.Next(current).Order()];

    private string StatusText(BankAccountStatus status)
        => status switch
        {
            BankAccountStatus.Unverified => S["Unverified"],
            BankAccountStatus.VerificationSent => S["Verification sent"],
            BankAccountStatus.Verified => S["Verified"],
            BankAccountStatus.Failed => S["Failed"],
            BankAccountStatus.Closed => S["Closed"],
            _ => status.ToString(),
        };

    private static string Clean(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
