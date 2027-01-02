using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Suggestions;

/// <summary>
/// The permissions of AI Suggestions. A person always sees and decides the suggestions written for them; asking for one
/// needs <see cref="RequestAISuggestions"/>, and the other permissions reach everyone's.
/// </summary>
public static class AISuggestionsPermissions
{
    /// <summary>
    /// Ask an AI model for a suggestion, from a record's page or through an AI tool. Every request calls a model, which
    /// costs money and sends the record to it, so it is granted apart from the rights on the record, which the kind also
    /// checks. A workflow asks as the site and needs none.
    /// </summary>
    public static readonly Permission RequestAISuggestions = new(
        "RequestAISuggestions",
        LocalizationSource.Create("Ask for AI suggestions", typeof(AISuggestionsPermissions)),
        isSecurityCritical: true);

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
    public static IEnumerable<Permission> All { get; } = [RequestAISuggestions, ViewAllAISuggestions, ManageAISuggestions];
}
