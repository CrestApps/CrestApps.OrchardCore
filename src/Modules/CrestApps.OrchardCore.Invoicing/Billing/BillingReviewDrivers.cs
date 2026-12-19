using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Invoicing.ViewModels;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Invoicing.Billing;

/// <summary>
/// A row of the billing review queue, in both list layouts: its checkbox, what it is and for whom, its state and source,
/// its amount, and its actions.
/// </summary>
public sealed class BillingReviewRowDisplayDriver : DisplayDriver<BillingReviewRow>
{
    /// <inheritdoc/>
    public override Task<IDisplayResult> DisplayAsync(BillingReviewRow row, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return Task.FromResult<IDisplayResult>(null);
        }

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = $"{row.Item.Description} {row.Item.PartyName}".ToLowerInvariant();
        }

        return CombineAsync(
            View("BillingReviewRow_Checkbox_SummaryAdmin", row)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Checkbox:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Select:1"),
            View("BillingReviewRow_Fields_SummaryAdmin", row)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("BillingReviewRow_Tags_SummaryAdmin", row)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Details:5"),
            View("BillingReviewRow_Meta_SummaryAdmin", row)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Amount:5"),
            View("BillingReviewRow_Buttons_SummaryAdmin", row).Location("Actions:5"),
            View("BillingReviewRow_ActionsMenu_SummaryAdmin", row).Location("ActionsMenu:10"));
    }
}

/// <summary>
/// The billing review card of <b>Settings &gt; Commerce &gt; Invoicing</b>: the default grouping of invoices and the cut-off
/// day posting starts at.
/// </summary>
public sealed class BillingReviewSettingsDisplayDriver : SiteDisplayDriver<BillingReviewSettings>
{
    private static readonly LocalizationSource _billingReviewSource = LocalizationSource.Create<BillingReviewSettingsDisplayDriver>("Billing review");

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;
    private readonly IEnumerable<IInvoiceGroupingPolicy> _policies;

    internal readonly IStringLocalizer S;

    public BillingReviewSettingsDisplayDriver(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IEnumerable<IInvoiceGroupingPolicy> policies,
        IStringLocalizer<BillingReviewSettingsDisplayDriver> stringLocalizer)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        _policies = policies;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    protected override string SettingsGroupId
        => InvoicingConstants.SettingsGroupId;

    /// <inheritdoc/>
    public override IDisplayResult Edit(ISite site, BillingReviewSettings settings, BuildEditorContext context)
        => Initialize<BillingReviewSettingsViewModel>("BillingReviewSettings_Edit", model =>
        {
            model.DefaultGroupingPolicy = settings.DefaultGroupingPolicy;
            model.DefaultCutOffDays = settings.DefaultCutOffDays;
            model.Policies = InvoiceGroupingChoices.Of(_policies, S, settings.DefaultGroupingPolicy, withDefault: false);
        }).Location(l => l.Zone("Content", "5").Card(_billingReviewSource, "25"))
        .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, InvoicingPermissions.ManageInvoicingSettings))
        .OnGroup(SettingsGroupId);

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(ISite site, BillingReviewSettings settings, UpdateEditorContext context)
    {
        if (!await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, InvoicingPermissions.ManageInvoicingSettings))
        {
            return null;
        }

        var model = new BillingReviewSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        if (model.DefaultCutOffDays is < 0 or > 366)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.DefaultCutOffDays), S["The cut-off day must be 0 to 366 days before today."]);
        }

        settings.DefaultGroupingPolicy = string.IsNullOrWhiteSpace(model.DefaultGroupingPolicy) ? InvoicingConstants.BillingReview.CombinedPolicy : model.DefaultGroupingPolicy;
        settings.DefaultCutOffDays = model.DefaultCutOffDays;

        return Edit(site, settings, context);
    }
}

/// <summary>
/// The invoice grouping an account chooses (plan M17), kept on the account.
/// </summary>
public sealed class AccountInvoicingPart : ContentPart
{
    /// <summary>
    /// Gets or sets the name of the account's invoice grouping policy, or <see langword="null"/> for the site's default.
    /// </summary>
    public string InvoiceGroupingPolicy { get; set; }
}

/// <summary>
/// The Invoicing card of an account's editor: how its billable work is grouped into invoices.
/// </summary>
public sealed class AccountInvoiceGroupingDisplayDriver : ContentDisplayDriver
{
    private static readonly LocalizationSource _invoicingSource = LocalizationSource.Create<AccountInvoiceGroupingDisplayDriver>("Invoicing");

    private readonly IEnumerable<IInvoiceGroupingPolicy> _policies;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;

    internal readonly IStringLocalizer S;

    public AccountInvoiceGroupingDisplayDriver(
        IEnumerable<IInvoiceGroupingPolicy> policies,
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IStringLocalizer<AccountInvoiceGroupingDisplayDriver> stringLocalizer)
    {
        _policies = policies;
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override bool CanHandleModel(ContentItem contentItem)
        => contentItem.Has<AccountPart>();

    /// <inheritdoc/>
    public override IDisplayResult Edit(ContentItem contentItem, BuildEditorContext context)
        => Initialize<AccountInvoiceGroupingViewModel>("AccountInvoiceGrouping_Edit", model =>
        {
            var current = contentItem.TryGet<AccountInvoicingPart>(out var part) ? part.InvoiceGroupingPolicy : null;

            model.InvoiceGroupingPolicy = current;
            model.Policies = InvoiceGroupingChoices.Of(_policies, S, current, withDefault: true);
        }).Location(l => l
            .Zone("Parts", "1")
            .Tab(AccountPageTabs.Invoices, AccountPageTabs.GetPosition(AccountPageTabs.Invoices).ToString(System.Globalization.CultureInfo.InvariantCulture))
            .Card(_invoicingSource, "1"))
        .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, InvoicingPermissions.ReviewBilling));

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(ContentItem contentItem, UpdateEditorContext context)
    {
        if (!await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, InvoicingPermissions.ReviewBilling))
        {
            return null;
        }

        var model = new AccountInvoiceGroupingViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var policy = string.IsNullOrWhiteSpace(model.InvoiceGroupingPolicy) ? null : model.InvoiceGroupingPolicy.Trim();

        contentItem.Alter<AccountInvoicingPart>(part => part.InvoiceGroupingPolicy = policy);

        return Edit(contentItem, context);
    }
}

/// <summary>
/// Gives an account's billing profile the invoice grouping chosen on the account.
/// </summary>
public sealed class AccountInvoiceGroupingProfileSource : IPartyBillingProfileSource
{
    private readonly IContentManager _contentManager;

    public AccountInvoiceGroupingProfileSource(IContentManager contentManager)
    {
        _contentManager = contentManager;
    }

    /// <inheritdoc/>
    public string Kind => PartyKinds.Account;

    /// <inheritdoc/>
    public async Task ContributeAsync(PartyRef party, PartyBillingProfile profile, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);

        if (party.IsEmpty)
        {
            return;
        }

        var account = await _contentManager.GetAsync(party.Id, VersionOptions.Published)
            ?? await _contentManager.GetAsync(party.Id, VersionOptions.Latest);

        if (account is not null && account.TryGet<AccountInvoicingPart>(out var part) && part.InvoiceGroupingPolicy is { Length: > 0 } policy)
        {
            profile.InvoiceGroupingPolicy = policy;
        }
    }
}

/// <summary>
/// The choices of an invoice grouping select.
/// </summary>
public static class InvoiceGroupingChoices
{
    /// <summary>
    /// Lists the grouping policies to choose from, with names people read.
    /// </summary>
    /// <param name="policies">The registered policies.</param>
    /// <param name="S">The string localizer.</param>
    /// <param name="selected">The chosen policy.</param>
    /// <param name="withDefault">Whether to offer the site's default first.</param>
    /// <returns>The choices.</returns>
    public static List<SelectListItem> Of(IEnumerable<IInvoiceGroupingPolicy> policies, IStringLocalizer S, string selected, bool withDefault)
    {
        ArgumentNullException.ThrowIfNull(S);

        var choices = new List<SelectListItem>();

        if (withDefault)
        {
            choices.Add(new SelectListItem(S["The site's default"], string.Empty, string.IsNullOrEmpty(selected)));
        }

        foreach (var policy in (policies ?? []).DistinctBy(policy => policy.Name, StringComparer.OrdinalIgnoreCase))
        {
            var text = policy.Name switch
            {
                InvoicingConstants.BillingReview.CombinedPolicy => S["One invoice for all work"].Value,
                InvoicingConstants.BillingReview.SubjectPolicy => S["One invoice per ticket or work order"].Value,
                "Agreement" => S["One invoice per agreement"].Value,
                "Project" => S["One invoice per project"].Value,
                _ => policy.Name,
            };

            choices.Add(new SelectListItem(text, policy.Name, string.Equals(policy.Name, selected, StringComparison.OrdinalIgnoreCase)));
        }

        return choices;
    }
}
