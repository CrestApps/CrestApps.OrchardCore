using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Invoicing.ViewModels;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Drivers;

/// <summary>
/// Edits the agreement billing settings under <b>Settings &gt; Agreements &gt; Billing</b>.
/// </summary>
public sealed class AgreementBillingSettingsDisplayDriver : SiteDisplayDriver<AgreementBillingSettings>
{
    private static readonly LocalizationSource _collectionSource = LocalizationSource.Create<AgreementBillingSettingsDisplayDriver>("Collection");
    private static readonly LocalizationSource _invoicesSource = LocalizationSource.Create<AgreementBillingSettingsDisplayDriver>("Invoices");

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;
    private readonly IPaymentTermManager _paymentTerms;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgreementBillingSettingsDisplayDriver"/> class.
    /// </summary>
    /// <param name="httpContextAccessor">The accessor for the signed-in user.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="paymentTerms">The payment terms.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AgreementBillingSettingsDisplayDriver(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IPaymentTermManager paymentTerms,
        IStringLocalizer<AgreementBillingSettingsDisplayDriver> stringLocalizer)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        _paymentTerms = paymentTerms;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    protected override string SettingsGroupId
        => AgreementInvoicingConstants.SettingsGroupId;

    /// <inheritdoc/>
    public override IDisplayResult Edit(ISite site, AgreementBillingSettings settings, BuildEditorContext context)
        => Combine(
            CardShape("AgreementBillingSettingsCollection_Edit", settings, "1", _collectionSource, "10"),
            CardShape("AgreementBillingSettingsInvoices_Edit", settings, "2", _invoicesSource, "20"));

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(ISite site, AgreementBillingSettings settings, UpdateEditorContext context)
    {
        if (!await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, AgreementInvoicingPermissions.ManageAgreementBillingSettings))
        {
            return null;
        }

        var model = new AgreementBillingSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        if (!Enum.IsDefined(model.DefaultCollectionMode))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.DefaultCollectionMode), S["Choose how agreements are collected."]);
        }

        if (!string.IsNullOrWhiteSpace(model.PaymentTermId) && await _paymentTerms.FindByIdAsync(model.PaymentTermId) is null)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.PaymentTermId), S["This payment term doesn't exist any more. Choose another."]);
        }

        settings.DefaultCollectionMode = model.DefaultCollectionMode;
        settings.PaymentTermId = string.IsNullOrWhiteSpace(model.PaymentTermId) ? null : model.PaymentTermId;
        settings.SendInvoices = model.SendInvoices;
        settings.CreditUnusedDays = model.CreditUnusedDays;

        return Edit(site, settings, context);
    }

    private ShapeResult CardShape(string shapeType, AgreementBillingSettings settings, string position, LocalizationSource card, string cardPosition)
        => Initialize<AgreementBillingSettingsViewModel>(shapeType, async model =>
        {
            model.DefaultCollectionMode = settings.DefaultCollectionMode;
            model.PaymentTermId = settings.PaymentTermId;
            model.SendInvoices = settings.SendInvoices;
            model.CreditUnusedDays = settings.CreditUnusedDays;
            model.PaymentTerms = [.. (await _paymentTerms.GetEnabledAsync()).Select(term => new SelectListItem(term.Name, term.ItemId))];
        }).Location(l => l.Zone("Content", position).Card(card, cardPosition))
        .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, AgreementInvoicingPermissions.ManageAgreementBillingSettings))
        .OnGroup(SettingsGroupId);
}
