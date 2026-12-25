using CrestApps.OrchardCore.AI.Suggestions.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Admin;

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

/// <summary>The suggestions list.</summary>
public class AISuggestionListViewModel
{
    public AISuggestionListOptions Options { get; set; } = new();

    public AdminListContext<AISuggestion> List { get; set; }
}

/// <summary>A suggestion's page.</summary>
public class AISuggestionViewModel
{
    public AISuggestion Suggestion { get; set; }

    public string KindName { get; set; }

    public string SubjectUrl { get; set; }

    public string UserName { get; set; }

    public string DecidedByName { get; set; }

    public bool CanDecide { get; set; }

    public bool CanUndo { get; set; }

    public bool Editable { get; set; }

    public IReadOnlyList<KeyValuePair<string, string>> Fields { get; set; } = [];
}
