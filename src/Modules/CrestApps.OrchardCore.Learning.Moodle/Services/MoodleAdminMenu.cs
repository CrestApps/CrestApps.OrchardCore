using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Learning.Moodle.Services;

/// <summary>
/// Adds the move from Moodle under the Learning menu.
/// </summary>
internal sealed class MoodleAdminMenu : AdminNavigationProvider
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleAdminMenu"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The localizer.</param>
    public MoodleAdminMenu(IStringLocalizer<MoodleAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        // Named as Learning's own menu names it, so its icon is kept whichever of the two is merged first.
        builder.Add(S["Learning"], "after", learning => learning
            .Id("learning")
            .AddClass("learning")
            .AddClass("icon-class-fa-solid")
            .AddClass("icon-class-fa-graduation-cap")
            .Add(S["Move from Moodle"], S["Move from Moodle"].PrefixPosition(), move => move
                .Id("learningMoodleMove")
                .Action("Index", "MoodleMoves", MoodleConstants.ModuleId)
                .Permission(MoodlePermissions.MoveFromMoodle)
                .LocalNav()), priority: 1);

        return ValueTask.CompletedTask;
    }
}
