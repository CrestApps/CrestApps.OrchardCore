using System.Text.Json.Nodes;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Tickets.Drivers;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Tickets.Templates;

/// <summary>
/// The row and the editor of a ticket template: its General, Ticket, Fields and Checklist, and Child Tickets cards.
/// </summary>
[Feature(TicketsConstants.Features.Templates)]
internal sealed class TicketTemplateDisplayDriver : TicketSettingsDisplayDriverBase<TicketTemplate>
{
    private static readonly LocalizationSource _generalSource = LocalizationSource.Create<TicketTemplateDisplayDriver>("General");
    private static readonly LocalizationSource _ticketSource = LocalizationSource.Create<TicketTemplateDisplayDriver>("Ticket");
    private static readonly LocalizationSource _fieldsAndChecklistSource = LocalizationSource.Create<TicketTemplateDisplayDriver>("Fields and checklist");
    private static readonly LocalizationSource _childTicketsSource = LocalizationSource.Create<TicketTemplateDisplayDriver>("Child tickets");

    // The prefix of the ticket type's field editors on the template's editor.
    internal const string FieldsPrefix = "TemplateFields";

    private readonly IContentDefinitionManager _contentDefinitionManager;
    private readonly IContentManager _contentManager;
    private readonly IContentItemDisplayManager _contentItemDisplayManager;
    private readonly ICatalog<TicketDesk> _desks;
    private readonly ICatalog<TicketPriority> _priorities;
    private readonly ICatalog<TicketStatus> _statuses;
    private readonly ITicketCategoryService _categories;

    internal readonly IStringLocalizer S;

    public TicketTemplateDisplayDriver(
        IContentDefinitionManager contentDefinitionManager,
        IContentManager contentManager,
        IContentItemDisplayManager contentItemDisplayManager,
        ICatalog<TicketDesk> desks,
        ICatalog<TicketPriority> priorities,
        ICatalog<TicketStatus> statuses,
        ITicketCategoryService categories,
        IStringLocalizer<TicketTemplateDisplayDriver> stringLocalizer)
    {
        _contentDefinitionManager = contentDefinitionManager;
        _contentManager = contentManager;
        _contentItemDisplayManager = contentItemDisplayManager;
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
                .Location(l => l.Zone("Content", "1").Card(_generalSource, "10")),
            Initialize<TicketTemplateViewModel>("TicketTemplateTicket_Edit", model => PopulateAsync(template, model))
                .Location(l => l.Zone("Content", "2").Card(_ticketSource, "20")),
            Initialize<TicketTemplateViewModel>("TicketTemplateContent_Edit", async model =>
            {
                await PopulateAsync(template, model);
                model.FieldsEditor = await BuildFieldsEditorAsync(template, context.Updater);
            })
                .Location(l => l.Zone("Content", "3").Card(_fieldsAndChecklistSource, "30")),
            Initialize<TicketTemplateViewModel>("TicketTemplateChildren_Edit", model => PopulateAsync(template, model))
                .Location(l => l.Zone("Content", "4").Card(_childTicketsSource, "40")));

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(TicketTemplate template, UpdateEditorContext context)
    {
        var model = new TicketTemplateViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var savedType = template.TicketType;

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

        // The field values are those of the type the template was saved with, whose field editors the form showed; a
        // template given another type starts that type's fields empty.
        if (!string.Equals(savedType, template.TicketType, StringComparison.Ordinal))
        {
            template.FieldValues = null;
        }
        else if (await TypeWithFieldsAsync(template.TicketType) is { } type)
        {
            var item = await NewFieldsItemAsync(template, type);

            await _contentItemDisplayManager.UpdateEditorAsync(item, context.Updater, isNew: true, groupId: string.Empty, htmlFieldPrefix: FieldsPrefix);

            // A template may leave a field the ticket type requires empty: the agent fills it in on the ticket.
            foreach (var key in context.Updater.ModelState.Keys.Where(key => key.StartsWith(FieldsPrefix + ".", StringComparison.Ordinal)).ToList())
            {
                context.Updater.ModelState.Remove(key);
            }

            template.FieldValues = FieldValuesOf(item, type);
        }

        return Edit(template, context);
    }

    /// <summary>
    /// Returns the field values of a content item of the template's type, as the template keeps them: each part that has
    /// fields, with the values of its fields, the way the ticket holds them. Parts without fields (the title, the ticket's
    /// own values) are left out.
    /// </summary>
    /// <param name="item">The item the field editors were applied to.</param>
    /// <param name="type">The ticket type.</param>
    /// <returns>The values, or <see langword="null"/> when there are none.</returns>
    internal static JsonObject FieldValuesOf(ContentItem item, ContentTypeDefinition type)
    {
        var values = new JsonObject();
        var content = JObject.FromObject(item);

        foreach (var typePart in type.Parts.Where(typePart => typePart.PartDefinition.Fields.Any()))
        {
            if (content[typePart.Name] is not JsonObject part)
            {
                continue;
            }

            var fields = new JsonObject();

            foreach (var field in typePart.PartDefinition.Fields)
            {
                if (part[field.Name] is { } value)
                {
                    fields[field.Name] = value.DeepClone();
                }
            }

            if (fields.Count > 0)
            {
                values[typePart.Name] = fields;
            }
        }

        return values.Count > 0 ? values : null;
    }

    // The ticket type's field editors, filled with the template's values: the parts' own editors (the title, which is the
    // template's subject, and the ticket's values) are left out.
    private async Task<IShape> BuildFieldsEditorAsync(TicketTemplate template, IUpdateModel updater)
    {
        if (await TypeWithFieldsAsync(template.TicketType) is not { } type)
        {
            return null;
        }

        var editor = await _contentItemDisplayManager.BuildEditorAsync(await NewFieldsItemAsync(template, type), updater, isNew: true, groupId: string.Empty, htmlFieldPrefix: FieldsPrefix);

        editor.Properties.Remove("Actions");

        foreach (var zone in editor.Properties.Values.OfType<Shape>())
        {
            foreach (var name in zone.Items.OfType<IShape>().Where(shape => shape.Metadata.Type?.EndsWith("Part_Edit", StringComparison.Ordinal) == true).Select(shape => shape.Metadata.Name).ToList())
            {
                zone.Remove(name);
            }
        }

        return editor;
    }

    private async Task<ContentTypeDefinition> TypeWithFieldsAsync(string ticketType)
        => string.IsNullOrEmpty(ticketType)
            || await _contentDefinitionManager.GetTypeDefinitionAsync(ticketType) is not { } type
            || !type.Parts.Any(typePart => typePart.PartDefinition.Fields.Any())
                ? null
                : type;

    private async Task<ContentItem> NewFieldsItemAsync(TicketTemplate template, ContentTypeDefinition type)
    {
        var item = await _contentManager.NewAsync(type.Name);

        if (template.FieldValues is not null)
        {
            item.Merge(template.FieldValues.DeepClone());
        }

        return item;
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
        model.HasFieldValues = template.FieldValues is { Count: > 0 };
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

    /// <summary>
    /// Gets or sets the ticket type's field editors, filled with the template's values; <see langword="null"/> when the
    /// template has no type yet or its type has no fields.
    /// </summary>
    [Microsoft.AspNetCore.Mvc.ModelBinding.BindNever]
    public IShape FieldsEditor { get; set; }

    /// <summary>
    /// Gets or sets whether the template keeps field values.
    /// </summary>
    [Microsoft.AspNetCore.Mvc.ModelBinding.BindNever]
    public bool HasFieldValues { get; set; }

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

/// <summary>
/// A child ticket of the template editor, as one row of its repeater.
/// </summary>
/// <param name="Prefix">The list's field name.</param>
/// <param name="Key">The row's key, or <c>__KEY__</c> in the repeater's template.</param>
/// <param name="Row">The child ticket.</param>
/// <param name="Editor">The template editor, for its ticket types and priorities.</param>
public sealed record TicketTemplateChildRowEditor(string Prefix, string Key, TicketTemplateChildViewModel Row, TicketTemplateViewModel Editor);
