using CrestApps.OrchardCore.AI.Suggestions.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.AI.Suggestions.ViewModels;

/// <summary>The filters of the suggestions list.</summary>
public class AISuggestionListOptions
{
    public string Kind { get; set; }

    public AISuggestionStatus? Status { get; set; }

    [BindNever]
    public List<SelectListItem> Kinds { get; set; } = [];

    [BindNever]
    public List<SelectListItem> Statuses { get; set; } = [];
}
