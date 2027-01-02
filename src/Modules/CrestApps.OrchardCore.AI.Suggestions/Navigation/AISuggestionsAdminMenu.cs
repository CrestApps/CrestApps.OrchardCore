using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.AI.Suggestions.Navigation;

/// <summary>
/// Adds Artificial Intelligence &gt; Suggestions for people who review everyone's suggestions. Everyone else opens
/// their own from the record they asked about.
/// </summary>
public sealed class AISuggestionsAdminMenu : AdminNavigationProvider
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AISuggestionsAdminMenu"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AISuggestionsAdminMenu(IStringLocalizer<AISuggestionsAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        builder
            .Add(S["Artificial intelligence"], ai => ai
                .Add(S["Suggestions"], S["Suggestions"].PrefixPosition(), suggestions => suggestions
                    .AddClass("ai-suggestions")
                    .Id("aiSuggestions")
                    .Action("Index", "AISuggestions", AISuggestionsConstants.Feature.Area)
                    .Permission(AISuggestionsPermissions.ViewAllAISuggestions)
                    .LocalNav()));

        return ValueTask.CompletedTask;
    }
}
