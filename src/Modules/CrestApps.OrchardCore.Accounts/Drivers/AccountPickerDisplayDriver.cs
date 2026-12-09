using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.Accounts.ViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Accounts.Drivers;

/// <summary>
/// Lets a record that can belong to an account, such as a contact, be placed in an account, moved to another one, or
/// taken out of one. Orchard
/// Core's list part only places an item in a list when it is created from inside the list, so this editor writes
/// the same <c>ContainedPart</c> the list part uses rather than keeping a relationship of its own.
/// </summary>
internal sealed class AccountPickerDisplayDriver : ContentDisplayDriver
{
    private readonly AccountPickerRules _rules;
    private readonly IContentManager _contentManager;
    private readonly IHttpContextAccessor _httpContextAccessor;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AccountPickerDisplayDriver"/> class.
    /// </summary>
    /// <param name="rules">The picker's rules, shared with the AI tool.</param>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AccountPickerDisplayDriver(
        AccountPickerRules rules,
        IContentManager contentManager,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<AccountPickerDisplayDriver> stringLocalizer)
    {
        _rules = rules;
        _contentManager = contentManager;
        _httpContextAccessor = httpContextAccessor;
        S = stringLocalizer;
    }

    /// <summary>
    /// Gives the picker fields their own prefix, so they cannot collide with another content-wide editor.
    /// </summary>
    protected override void BuildPrefix(ContentItem model, string htmlFieldPrefix)
    {
        Prefix = string.IsNullOrEmpty(htmlFieldPrefix) ? "AccountPicker" : $"{htmlFieldPrefix}.AccountPicker";
    }

    public override async Task<IDisplayResult> DisplayAsync(ContentItem contentItem, BuildDisplayContext context)
    {
        var (accountId, accountType) = AccountPickerRules.GetContainer(contentItem);

        if (string.IsNullOrEmpty(accountId) ||
            !await _rules.IsAccountTypeAsync(accountType) ||
            !await _rules.AppliesToAsync(contentItem.ContentType))
        {
            return null;
        }

        return Initialize<AccountPickerViewModel>("AccountPicker_SummaryAdmin", async model =>
        {
            var account = await _contentManager.GetAsync(accountId, VersionOptions.Latest);

            model.AccountContentItemId = accountId;
            model.AccountDisplayText = account?.DisplayText;
        }).Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:3")
        .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Title:15");
    }

    public override async Task<IDisplayResult> EditAsync(ContentItem contentItem, BuildEditorContext context)
    {
        if (!await _rules.AppliesToAsync(contentItem.ContentType))
        {
            return null;
        }

        var (accountId, accountType) = GetCurrentAccount(contentItem);

        // An item kept in a list that is not an account belongs to that list; this editor leaves it alone.
        if (await _rules.IsHeldByAnotherListAsync(accountType))
        {
            return null;
        }

        return Initialize<AccountPickerViewModel>("AccountPicker_Edit", async model =>
        {
            model.AccountContentItemId = accountId;

            if (!string.IsNullOrEmpty(accountId))
            {
                var account = await _contentManager.GetAsync(accountId, VersionOptions.Latest);

                model.AccountDisplayText = account?.DisplayText ?? accountId;
            }
        }).Location("Parts:0");
    }

    public override async Task<IDisplayResult> UpdateAsync(ContentItem contentItem, UpdateEditorContext context)
    {
        if (!await _rules.AppliesToAsync(contentItem.ContentType))
        {
            return null;
        }

        var (_, currentAccountType) = GetCurrentAccount(contentItem);

        if (await _rules.IsHeldByAnotherListAsync(currentAccountType))
        {
            return null;
        }

        var model = new AccountPickerViewModel();

        if (!await context.Updater.TryUpdateModelAsync(model, Prefix) || !model.Rendered)
        {
            return await EditAsync(contentItem, context);
        }

        if (string.IsNullOrWhiteSpace(model.AccountContentItemId))
        {
            AccountPickerRules.Remove(contentItem);

            return await EditAsync(contentItem, context);
        }

        // The record can only be placed in an account its editor may see, the same accounts the picker's search offers.
        if (await _rules.FindAccountAsync(model.AccountContentItemId, _httpContextAccessor.HttpContext?.User) is not { } account)
        {
            context.Updater.ModelState.AddModelError(Prefix + "." + nameof(model.AccountContentItemId), S["The selected account no longer exists."]);

            return await EditAsync(contentItem, context);
        }

        AccountPickerRules.Place(contentItem, account);

        return await EditAsync(contentItem, context);
    }

    private (string AccountId, string AccountType) GetCurrentAccount(ContentItem contentItem)
    {
        var current = AccountPickerRules.GetContainer(contentItem);

        if (!string.IsNullOrEmpty(current.AccountId))
        {
            return current;
        }

        // A new item created from inside an account carries the account in the query string until it is saved.
        var query = _httpContextAccessor.HttpContext?.Request.Query;
        var containerId = query?["ListPart.ContainerId"].ToString();

        if (!string.IsNullOrEmpty(containerId))
        {
            return (containerId, query["ListPart.ContainerContentType"].ToString());
        }

        return (null, null);
    }
}
