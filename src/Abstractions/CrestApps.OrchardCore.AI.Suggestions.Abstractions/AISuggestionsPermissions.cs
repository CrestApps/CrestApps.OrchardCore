using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Suggestions;

/// <summary>
/// The permissions of AI Suggestions. A person always sees and decides the suggestions written for them; these
/// permissions reach everyone's.
/// </summary>
public static class AISuggestionsPermissions
{
    /// <summary>
    /// Accept, reject or undo anyone's AI suggestion, such as a triage applied on its own.
    /// </summary>
    public static readonly Permission ManageAISuggestions = new(
        "ManageAISuggestions",
        LocalizationSource.Create("Decide or undo any AI suggestion", typeof(AISuggestionsPermissions)),
        isSecurityCritical: true);

    /// <summary>
    /// See every person's AI suggestions, in the list and the data set, with what each model answered.
    /// </summary>
    public static readonly Permission ViewAllAISuggestions = new(
        "ViewAllAISuggestions",
        LocalizationSource.Create("View every AI suggestion", typeof(AISuggestionsPermissions)),
        [ManageAISuggestions],
        isSecurityCritical: true);

    /// <summary>
    /// Gets every permission of AI Suggestions.
    /// </summary>
    public static IEnumerable<Permission> All { get; } = [ViewAllAISuggestions, ManageAISuggestions];
}
