using CrestApps.Core.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.Tickets.ViewModels;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.ContentManagement.Display.Models;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Tickets.Drivers;

/// <summary>
/// Edits the service catalog values of a ticket category, on its taxonomy term (decision D-14): the approval before work,
/// the fulfilment template, the accounts it is offered to and the price customers read. Each value left empty comes from
/// the category above.
/// </summary>
internal sealed class TicketCategoryCatalogDisplayDriver : ContentPartDisplayDriver<TicketCategoryPart>
{
    private const int MaxSteps = 3;
    private const int MaxPriceLength = 100;

    private readonly ICatalog<TicketStatus> _statuses;
    private readonly IServiceProvider _services;

    public TicketCategoryCatalogDisplayDriver(ICatalog<TicketStatus> statuses, IServiceProvider services)
    {
        _statuses = statuses;
        _services = services;
    }

    public override IDisplayResult Edit(TicketCategoryPart part, BuildPartEditorContext context)
        => Initialize<TicketCategoryCatalogViewModel>("TicketCategoryCatalog_Edit", async model =>
        {
            model.ApprovalWaitingStatusId = part.ApprovalWaitingStatusId;
            model.ApprovalSteps = [.. (part.ApprovalSteps ?? []).Take(MaxSteps).Select(step => new TicketApprovalStepViewModel
            {
                Name = step.Name,
                ApproverIds = [.. step.ApproverIds ?? []],
                RequesterManager = step.RequesterManager,
                AccountAdministrators = step.AccountAdministrators,
            })];

            while (model.ApprovalSteps.Count < MaxSteps)
            {
                model.ApprovalSteps.Add(new TicketApprovalStepViewModel());
            }

            model.FulfilmentTemplateId = part.FulfilmentTemplateId;
            model.Accounts = [.. (part.AccountIds ?? []).Select(id => new PartyRef(PartyKinds.Account, id).ToString())];
            model.DisplayedPrice = part.DisplayedPrice;
            model.Statuses = [.. (await _statuses.GetAllAsync())
                .Where(status => status.Category is TicketStatusCategory.Pending or TicketStatusCategory.OnHold)
                .OrderBy(status => status.Order)
                .Select(status => new SelectListItem(status.Name, status.ItemId, status.ItemId == part.ApprovalWaitingStatusId))];

            // The fulfilment template is offered when ticket templates are on.
            if (_services.GetService<ITicketTemplateService>() is { } templates)
            {
                model.CanFulfil = true;
                model.Templates = [.. (await templates.ListAsync()).Select(template => new SelectListItem(template.Name, template.ItemId, template.ItemId == part.FulfilmentTemplateId))];
            }
        }).Location("Content:20");

    public override async Task<IDisplayResult> UpdateAsync(TicketCategoryPart part, UpdatePartEditorContext context)
    {
        var model = new TicketCategoryCatalogViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        part.ApprovalSteps = [.. (model.ApprovalSteps ?? [])
            .Take(MaxSteps)
            .Select(step => new TicketApprovalStepDefinition
            {
                Name = string.IsNullOrWhiteSpace(step.Name) ? null : step.Name.Trim(),
                ApproverIds = [.. (step.ApproverIds ?? []).Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal)],
                RequesterManager = step.RequesterManager,
                AccountAdministrators = step.AccountAdministrators,
            })
            .Where(step => step.ApproverIds.Count > 0 || step.RequesterManager || step.AccountAdministrators)];
        part.ApprovalWaitingStatusId = part.ApprovalSteps.Count > 0 ? Blank(model.ApprovalWaitingStatusId) : null;
        part.AccountIds = [.. (model.Accounts ?? [])
            .Select(value => PartyRef.TryParse(value, out var party) && party.Kind == PartyKinds.Account ? party.Id : null)
            .Where(id => !string.IsNullOrEmpty(id))
            .Distinct(StringComparer.Ordinal)];

        var price = Blank(model.DisplayedPrice);
        part.DisplayedPrice = price?.Length > MaxPriceLength ? price[..MaxPriceLength] : price;

        // A site without ticket templates keeps the template chosen before.
        if (_services.GetService<ITicketTemplateService>() is not null)
        {
            part.FulfilmentTemplateId = Blank(model.FulfilmentTemplateId);
        }

        return Edit(part, context);
    }

    private static string Blank(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

/// <summary>
/// The service catalog values of a ticket category.
/// </summary>
public class TicketCategoryCatalogViewModel
{
    public List<TicketApprovalStepViewModel> ApprovalSteps { get; set; } = [];

    public string ApprovalWaitingStatusId { get; set; }

    public string FulfilmentTemplateId { get; set; }

    public List<string> Accounts { get; set; } = [];

    public string DisplayedPrice { get; set; }

    [BindNever]
    public bool CanFulfil { get; set; }

    [BindNever]
    public List<SelectListItem> Templates { get; set; } = [];

    [BindNever]
    public List<SelectListItem> Statuses { get; set; } = [];
}
