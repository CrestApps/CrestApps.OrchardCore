using CrestApps.OrchardCore.Core;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Learning.Moodle.Services;

/// <summary>
/// Adds the archive to the admin menu of the people who may read it.
/// </summary>
internal sealed class MoodleArchiveAdminMenu : AdminNavigationProvider
{
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleArchiveAdminMenu"/> class.
    /// </summary>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="stringLocalizer">The localizer.</param>
    public MoodleArchiveAdminMenu(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IStringLocalizer<MoodleArchiveAdminMenu> stringLocalizer)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    protected override async ValueTask BuildAsync(NavigationBuilder builder)
    {
        // A menu item needs every permission it lists, so it asks for the one the person holds.
        var permission = await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, LearningPermissions.ViewLearnerRecords)
            ? LearningPermissions.ViewLearnerRecords
            : LearningPermissions.ManageOwnCourses;

        // Named as Learning's own menu names it, so its icon is kept whichever of the two is merged first.
        builder.Add(S["Learning"], "after", learning => learning
            .Id("learning")
            .AddClass("learning")
            .AddClass("icon-class-fa-solid")
            .AddClass("icon-class-fa-graduation-cap")
            .Add(S["Moodle archive"], S["Moodle archive"].PrefixPosition(), archive => archive
                .Id("learningMoodleArchive")
                .Action("Index", "MoodleArchive", MoodleConstants.ModuleId)
                .Permission(permission)
                .LocalNav()), priority: 1);
    }
}
