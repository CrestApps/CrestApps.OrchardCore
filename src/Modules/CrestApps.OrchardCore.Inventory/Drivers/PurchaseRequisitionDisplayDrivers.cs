using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Inventory.ViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Inventory.Drivers;

/// <summary>
/// Renders a purchase requisition as a row of Commerce › Requisitions, in both layouts (List and Grid).
/// </summary>
internal sealed class PurchaseRequisitionDisplayDriver : DisplayDriver<PurchaseRequisition>
{
    private readonly IPurchaseRequisitionAccessService _access;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public PurchaseRequisitionDisplayDriver(IPurchaseRequisitionAccessService access, IHttpContextAccessor httpContextAccessor)
    {
        _access = access;
        _httpContextAccessor = httpContextAccessor;
    }

    public override async Task<IDisplayResult> DisplayAsync(PurchaseRequisition requisition, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return null;
        }

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = $"{requisition.Number} {requisition.Title}".Trim().ToLowerInvariant();
        }

        var canEdit = await _access.CanEditAsync(_httpContextAccessor.HttpContext?.User, requisition);

        void Fill(PurchaseRequisitionRowViewModel model)
        {
            model.Requisition = requisition;
            model.CanEdit = canEdit;
        }

        return Combine(
            Initialize<PurchaseRequisitionRowViewModel>("PurchaseRequisition_Fields_SummaryAdmin", Fill)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            Initialize<PurchaseRequisitionRowViewModel>("PurchaseRequisition_Status_SummaryAdmin", Fill)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Status:1"),
            Initialize<PurchaseRequisitionRowViewModel>("PurchaseRequisition_Meta_SummaryAdmin", Fill)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Items:1"),
            Initialize<PurchaseRequisitionRowViewModel>("PurchaseRequisition_Description_SummaryAdmin", Fill)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Description:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:5"),
            Initialize<PurchaseRequisitionRowViewModel>("PurchaseRequisition_Buttons_SummaryAdmin", Fill).Location("Actions:5"));
    }
}

/// <summary>
/// Builds the editor of a purchase requisition, its fields grouped in cards by placement.
/// </summary>
internal sealed class PurchaseRequisitionEditDisplayDriver : DisplayDriver<PurchaseRequisitionEditViewModel>
{
    private static readonly LocalizationSource _detailsSource = LocalizationSource.Create<PurchaseRequisitionEditDisplayDriver>("Details");
    private static readonly LocalizationSource _itemsSource = LocalizationSource.Create<PurchaseRequisitionEditDisplayDriver>("Items");

    internal readonly IStringLocalizer S;

    public PurchaseRequisitionEditDisplayDriver(IStringLocalizer<PurchaseRequisitionEditDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(PurchaseRequisitionEditViewModel model, BuildEditorContext context)
    {
        var results = new List<IDisplayResult>
        {
            Initialize<PurchaseRequisitionEditViewModel>("PurchaseRequisitionDetails_Edit", m => Populate(model, m))
                .Location(l => l.Zone("Content", "1").Card(_detailsSource, "10")),
        };

        if (!context.IsNew)
        {
            results.Add(Initialize<PurchaseRequisitionEditViewModel>("PurchaseRequisitionLines_Edit", m => Populate(model, m))
                .Location(l => l.Zone("Content", "2").Card(_itemsSource, "20")));
        }

        return Combine(results.ToArray());
    }

    public override async Task<IDisplayResult> UpdateAsync(PurchaseRequisitionEditViewModel model, UpdateEditorContext context)
    {
        await context.Updater.TryUpdateModelAsync(
            model,
            Prefix,
            m => m.Title,
            m => m.DemandTicket,
            m => m.AccountId,
            m => m.Currency,
            m => m.LocationId,
            m => m.NeededBy,
            m => m.Note);

        return Edit(model, context);
    }

    // The fields keep the names the page posts, which the controller reads.
    protected override void BuildPrefix(PurchaseRequisitionEditViewModel model, string htmlFieldPrefix)
    {
        Prefix = htmlFieldPrefix ?? string.Empty;
    }

    private static void Populate(PurchaseRequisitionEditViewModel source, PurchaseRequisitionEditViewModel model)
    {
        model.RequisitionId = source.RequisitionId;
        model.Title = source.Title;
        model.DemandTicket = source.DemandTicket;
        model.AccountId = source.AccountId;
        model.Currency = source.Currency;
        model.LocationId = source.LocationId;
        model.NeededBy = source.NeededBy;
        model.Note = source.Note;
        model.Lines = source.Lines;
        model.AddStockItemIds = source.AddStockItemIds;
        model.Requisition = source.Requisition;
        model.Locations = source.Locations;
        model.Currencies = source.Currencies;
        model.Suppliers = source.Suppliers;
        model.AccountSearchEndpoint = source.AccountSearchEndpoint;
        model.AccountJson = source.AccountJson;
        model.SearchEndpoint = source.SearchEndpoint;
        model.CanPickTicket = source.CanPickTicket;
        model.DemandUrl = source.DemandUrl;
        model.CanEdit = source.CanEdit;
        model.CanManage = source.CanManage;
    }
}
