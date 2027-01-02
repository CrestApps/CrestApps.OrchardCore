using CrestApps.OrchardCore.AI.Suggestions.Models;

namespace CrestApps.OrchardCore.AI.Suggestions.ViewModels;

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
