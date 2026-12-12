using System.ComponentModel.DataAnnotations;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.ContentManagement.Display.Models;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Inventory.Suppliers;

/// <summary>
/// The Supplier tab of an account: on the editor, whether the account is a supplier and how to order from it; on the
/// account's page, the same with its newest purchase orders, for those who may view inventory.
/// </summary>
internal sealed class SupplierPartDisplayDriver : ContentPartDisplayDriver<SupplierPart>
{
    /// <summary>
    /// The tab of the account's page and editor the supplier shapes go in.
    /// </summary>
    public const string Tab = "Supplier";

    private const int RecentOrders = 10;

    private readonly IPurchaseOrderStore _orders;
    private readonly IAuthorizationService _authorizationService;
    private readonly IHttpContextAccessor _httpContextAccessor;

    internal readonly IStringLocalizer S;

    public SupplierPartDisplayDriver(
        IPurchaseOrderStore orders,
        IAuthorizationService authorizationService,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<SupplierPartDisplayDriver> stringLocalizer)
    {
        _orders = orders;
        _authorizationService = authorizationService;
        _httpContextAccessor = httpContextAccessor;
        S = stringLocalizer;
    }

    public override IDisplayResult Display(SupplierPart part, BuildPartDisplayContext context)
        => Initialize<SupplierPartViewModel>("SupplierPart_DetailAdmin", async model =>
        {
            Fill(model, part);

            if (await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, InventoryPermissions.ViewInventory))
            {
                model.CanViewPurchaseOrders = true;
                model.PurchaseOrders = await _orders.ListBySupplierAccountAsync(part.ContentItem.ContentItemId, RecentOrders);
            }
        })
        .RenderWhen(() => Task.FromResult(part.IsSupplier))
        .Location(OrchardCoreConstants.DisplayType.DetailAdmin, AccountPageTabs.Location(Tab));

    public override IDisplayResult Edit(SupplierPart part, BuildPartEditorContext context)
        => Initialize<SupplierPartViewModel>(GetEditorShapeType(context), model => Fill(model, part))
            .Location(AccountPageTabs.EditorLocation(Tab));

    public override async Task<IDisplayResult> UpdateAsync(SupplierPart part, UpdatePartEditorContext context)
    {
        var model = new SupplierPartViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        if (model.LeadTimeDays is < 0 or > 365)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.LeadTimeDays), S["The lead time is from 0 to 365 days."]);
        }

        if (!string.IsNullOrWhiteSpace(model.OrderEmail) && !new EmailAddressAttribute().IsValid(model.OrderEmail.Trim()))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.OrderEmail), S["Enter a valid e-mail address for purchase orders."]);
        }

        part.IsSupplier = model.IsSupplier;
        part.SupplierCode = Clean(model.SupplierCode, 50);
        part.OrderEmail = Clean(model.OrderEmail, 254);
        part.AccountNumber = Clean(model.AccountNumber, 100);
        part.LeadTimeDays = model.LeadTimeDays;
        part.Currency = Clean(model.Currency, 3)?.ToUpperInvariant();

        return Edit(part, context);
    }

    private static void Fill(SupplierPartViewModel model, SupplierPart part)
    {
        model.AccountId = part.ContentItem?.ContentItemId;
        model.IsSupplier = part.IsSupplier;
        model.SupplierCode = part.SupplierCode;
        model.OrderEmail = part.OrderEmail;
        model.AccountNumber = part.AccountNumber;
        model.LeadTimeDays = part.LeadTimeDays;
        model.Currency = part.Currency;
    }

    private static string Clean(string value, int length)
        => StringTruncation.TruncateOrNull(value?.Trim(), length);
}

/// <summary>
/// The supplier tab of an account.
/// </summary>
public sealed class SupplierPartViewModel
{
    public bool IsSupplier { get; set; }

    public string SupplierCode { get; set; }

    public string OrderEmail { get; set; }

    public string AccountNumber { get; set; }

    public int? LeadTimeDays { get; set; }

    public string Currency { get; set; }

    [BindNever]
    public string AccountId { get; set; }

    [BindNever]
    public bool CanViewPurchaseOrders { get; set; }

    [BindNever]
    public IReadOnlyList<PurchaseOrder> PurchaseOrders { get; set; } = [];
}
