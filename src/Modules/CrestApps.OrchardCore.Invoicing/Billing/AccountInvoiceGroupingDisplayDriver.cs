using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Invoicing.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Invoicing.Billing;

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
