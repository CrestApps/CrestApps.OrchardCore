using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Tickets.Drivers;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Modules;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Tickets.Templates;

/// <summary>
/// The row and the editor of a ticket template: its General, Ticket, Fields and Checklist, and Child Tickets cards.
/// </summary>
[Feature(TicketsConstants.Features.Templates)]
internal sealed class TicketTemplateDisplayDriver : TicketSettingsDisplayDriverBase<TicketTemplate>
{
    // Empty rows the editor offers for new child tickets.
    private const int BlankChildRows = 3;

    private readonly IContentDefinitionManager _contentDefinitionManager;
    private readonly ICatalog<TicketDesk> _desks;
    private readonly ICatalog<TicketPriority> _priorities;
    private readonly ICatalog<TicketStatus> _statuses;
    private readonly ITicketCategoryService _categories;

    internal readonly IStringLocalizer S;

    public TicketTemplateDisplayDriver(
        IContentDefinitionManager contentDefinitionManager,
        ICatalog<TicketDesk> desks,
        ICatalog<TicketPriority> priorities,
        ICatalog<TicketStatus> statuses,
        ITicketCategoryService categories,
        IStringLocalizer<TicketTemplateDisplayDriver> stringLocalizer)
    {
        _contentDefinitionManager = contentDefinitionManager;
        _desks = desks;
        _priorities = priorities;
        _statuses = statuses;
        _categories = categories;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    protected override string Column => "Type";

    /// <inheritdoc/>
    public override IDisplayResult Edit(TicketTemplate template, BuildEditorContext context)
        => Combine(
            Initialize<TicketTemplateViewModel>("TicketTemplateFields_Edit", model => PopulateAsync(template, model))
                .Location(l => l.Zone("Content", "1").Card(S["General"], "10")),
            Initialize<TicketTemplateViewModel>("TicketTemplateTicket_Edit", model => PopulateAsync(template, model))
                .Location(l => l.Zone("Content", "2").Card(S["Ticket"], "20")),
            Initialize<TicketTemplateViewModel>("TicketTemplateContent_Edit", model => PopulateAsync(template, model))
                .Location(l => l.Zone("Content", "3").Card(S["Fields and Checklist"], "30")),
            Initialize<TicketTemplateViewModel>("TicketTemplateChildren_Edit", model => PopulateAsync(template, model))
                .Location(l => l.Zone("Content", "4").Card(S["Child Tickets"], "40")));

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(TicketTemplate template, UpdateEditorContext context)
    {
        var model = new TicketTemplateViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        template.Name = model.Name?.Trim();
        template.Description = Clean(model.Description);
        template.TicketType = Clean(model.TicketType);
        template.Subject = Clean(model.Subject);
        template.Body = Clean(model.Body);
        template.CategoryId = Clean(model.CategoryId);
        template.DeskId = Clean(model.DeskId);
        template.TeamId = Clean(model.TeamId);
        template.PriorityId = Clean(model.PriorityId);
        template.StatusId = Clean(model.StatusId);
        template.EstimatedMinutes = model.EstimatedMinutes;
        template.ChecklistItems = [.. (model.Checklist ?? string.Empty).Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0)];
        template.Children = [.. (model.Children ?? []).Where(child => !string.IsNullOrWhiteSpace(child.Subject)).Select(child => new TicketTemplateChild
        {
            Subject = child.Subject.Trim(),
            Body = Clean(child.Body),
            TeamId = Clean(child.TeamId),
            PriorityId = Clean(child.PriorityId),
            EstimatedMinutes = child.EstimatedMinutes,
            TicketType = Clean(child.TicketType),
            AssigneeId = Clean(child.AssigneeId),
        })];

        if (string.IsNullOrWhiteSpace(model.FieldValues))
        {
            template.FieldValues = null;
        }
        else
        {
            try
            {
                template.FieldValues = JsonNode.Parse(model.FieldValues) as JsonObject;

                if (template.FieldValues is null)
                {
                    context.Updater.ModelState.AddModelError(Prefix, nameof(model.FieldValues), S["Write the field values as a JSON object."]);
                }
            }
            catch (JsonException)
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.FieldValues), S["The field values aren't valid JSON."]);
            }
        }

        return Edit(template, context);
    }

    private async ValueTask PopulateAsync(TicketTemplate template, TicketTemplateViewModel model)
    {
        model.Name = template.Name;
        model.Description = template.Description;
        model.TicketType = template.TicketType;
        model.Subject = template.Subject;
        model.Body = template.Body;
        model.CategoryId = template.CategoryId;
        model.DeskId = template.DeskId;
        model.TeamId = template.TeamId;
        model.PriorityId = template.PriorityId;
        model.StatusId = template.StatusId;
        model.EstimatedMinutes = template.EstimatedMinutes;
        model.FieldValues = template.FieldValues?.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        model.Checklist = string.Join(Environment.NewLine, template.ChecklistItems ?? []);
        model.Children = [.. (template.Children ?? []).Select(child => new TicketTemplateChildViewModel
        {
            Subject = child.Subject,
            Body = child.Body,
            TeamId = child.TeamId,
            PriorityId = child.PriorityId,
            EstimatedMinutes = child.EstimatedMinutes,
            TicketType = child.TicketType,
            AssigneeId = child.AssigneeId,
        })];

        for (var i = 0; i < BlankChildRows; i++)
        {
            model.Children.Add(new TicketTemplateChildViewModel());
        }

        var types = (await _contentDefinitionManager.ListTypeDefinitionsAsync())
            .Where(type => type.Parts.Any(part => part.PartDefinition.Name == TicketsConstants.PartName))
            .OrderBy(type => type.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        model.TicketTypes = [.. types.Select(type => new SelectListItem(type.DisplayName, type.Name, type.Name == template.TicketType))];
        model.Desks = [.. (await _desks.GetAllAsync()).OrderBy(desk => desk.Name, StringComparer.CurrentCultureIgnoreCase).Select(desk => new SelectListItem(desk.Name, desk.ItemId, desk.ItemId == template.DeskId))];
        model.Priorities = [.. (await _priorities.GetAllAsync()).OrderByDescending(priority => priority.Rank).Select(priority => new SelectListItem(priority.Name, priority.ItemId))];
        model.Statuses = [.. (await _statuses.GetAllAsync()).OrderBy(status => status.Order).Select(status => new SelectListItem(status.Name, status.ItemId, status.ItemId == template.StatusId))];

        // The categories of every ticket type, each under its type's name; the template's own type is checked on save.
        var categories = new List<SelectListItem>();

        foreach (var type in types)
        {
            var group = new SelectListGroup { Name = type.DisplayName };

            foreach (var category in await _categories.ListAsync(type.Name))
            {
                categories.Add(new SelectListItem(category.PathText, category.Id, category.Id == template.CategoryId) { Group = group });
            }
        }

        model.Categories = categories;
    }

    private static string Clean(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

/// <summary>
/// The editor of a ticket template.
/// </summary>
public class TicketTemplateViewModel
{
    public string Name { get; set; }

    public string Description { get; set; }

    public string TicketType { get; set; }

    public string Subject { get; set; }

    public string Body { get; set; }

    public string CategoryId { get; set; }

    public string DeskId { get; set; }

    public string TeamId { get; set; }

    public string PriorityId { get; set; }

    public string StatusId { get; set; }

    public int? EstimatedMinutes { get; set; }

    public string FieldValues { get; set; }

    public string Checklist { get; set; }

    public List<TicketTemplateChildViewModel> Children { get; set; } = [];

    [Microsoft.AspNetCore.Mvc.ModelBinding.BindNever]
    public List<SelectListItem> TicketTypes { get; set; } = [];

    [Microsoft.AspNetCore.Mvc.ModelBinding.BindNever]
    public List<SelectListItem> Categories { get; set; } = [];

    [Microsoft.AspNetCore.Mvc.ModelBinding.BindNever]
    public List<SelectListItem> Desks { get; set; } = [];

    [Microsoft.AspNetCore.Mvc.ModelBinding.BindNever]
    public List<SelectListItem> Priorities { get; set; } = [];

    [Microsoft.AspNetCore.Mvc.ModelBinding.BindNever]
    public List<SelectListItem> Statuses { get; set; } = [];
}

/// <summary>
/// A child ticket row of the template editor.
/// </summary>
public class TicketTemplateChildViewModel
{
    public string Subject { get; set; }

    public string Body { get; set; }

    public string TeamId { get; set; }

    public string PriorityId { get; set; }

    public int? EstimatedMinutes { get; set; }

    public string TicketType { get; set; }

    public string AssigneeId { get; set; }
}
