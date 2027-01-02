using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.Tickets.Templates;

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
