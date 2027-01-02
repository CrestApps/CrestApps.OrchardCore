using CrestApps.OrchardCore.AI.Suggestions.Models;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.AI.Suggestions.ViewModels;

/// <summary>The suggestions list.</summary>
public class AISuggestionListViewModel
{
    public AISuggestionListOptions Options { get; set; } = new();

    public AdminListContext<AISuggestion> List { get; set; }
}
