using System.Security.Claims;
using CrestApps.OrchardCore.Learning.Programs.Core;
using CrestApps.OrchardCore.Learning.Programs.Core.Services;
using CrestApps.OrchardCore.Learning.Programs.Models;
using CrestApps.OrchardCore.Learning.Programs.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;

namespace CrestApps.OrchardCore.Learning.Programs.Services;

/// <summary>
/// Why a learning path action was refused.
/// </summary>
public enum LearningPathRefusal
{
    /// <summary>
    /// The action was allowed.
    /// </summary>
    None,

    /// <summary>
    /// There is no such learning path.
    /// </summary>
    NotFound,

    /// <summary>
    /// The person may not do it.
    /// </summary>
    Forbidden,

    /// <summary>
    /// The path holds a course a learner can't enroll in on their own (it needs a key or an approval).
    /// </summary>
    CourseNotOpen,
}

/// <summary>
/// What the learning path pages and the path editor do, for the pages and the AI tools alike: who may list and start
/// people on a path (Edit content on the path and Manage enrollments on each of its courses), starting a person or
/// oneself, and applying the course sets the path editor posts.
/// </summary>
public sealed class LearningPathAdmin
{
    private readonly IAuthorizationService _authorizationService;
    private readonly IContentManager _contentManager;
    private readonly ILearningPathService _paths;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="LearningPathAdmin"/> class.
    /// </summary>
    public LearningPathAdmin(
        IAuthorizationService authorizationService,
        IContentManager contentManager,
        ILearningPathService paths,
        IStringLocalizer<LearningPathAdmin> stringLocalizer)
    {
        _authorizationService = authorizationService;
        _contentManager = contentManager;
        _paths = paths;
        S = stringLocalizer;
    }

    /// <summary>
    /// Finds a path whose people the user may list and start. Listing who is on a path and starting people enrolls them
    /// in its courses: it needs the right to manage the enrollments of each of them, not only to edit the path.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="pathId">The path's content item id.</param>
    /// <param name="options">The version to load: the latest to list, the published one to start.</param>
    /// <returns>The path, or why it is refused.</returns>
    public async Task<(ContentItem Path, LearningPathRefusal Refusal)> FindManagedAsync(ClaimsPrincipal user, string pathId, VersionOptions options)
    {
        var path = string.IsNullOrEmpty(pathId) ? null : await _contentManager.GetAsync(pathId, options);

        if (path is null || !path.Has<LearningPathPart>())
        {
            return (null, LearningPathRefusal.NotFound);
        }

        if (!await _authorizationService.AuthorizeAsync(user, CommonPermissions.EditContent, path)
            || !await LearningPathAccess.CanManageEnrollmentsAsync(_authorizationService, user, path.TryGet<LearningPathPart>(out var part) ? part : new LearningPathPart()))
        {
            return (null, LearningPathRefusal.Forbidden);
        }

        return (path, LearningPathRefusal.None);
    }

    /// <summary>
    /// Starts a person on a path the user manages, which enrolls them in its first stage.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="pathId">The path.</param>
    /// <param name="userId">The person to start.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The result, or why it is refused.</returns>
    public async Task<(LearningPathStartResult Result, LearningPathRefusal Refusal)> StartForUserAsync(ClaimsPrincipal user, string pathId, string userId, CancellationToken cancellationToken = default)
    {
        var (path, refusal) = await FindManagedAsync(user, pathId, VersionOptions.Published);

        if (refusal != LearningPathRefusal.None)
        {
            return (null, refusal);
        }

        var result = await _paths.StartAsync(new LearningPathStartRequest { PathId = path.ContentItemId, UserId = userId, Actor = user?.Identity?.Name, Source = ProgramsConstants.PathSource }, cancellationToken);

        return (result, LearningPathRefusal.None);
    }

    /// <summary>
    /// Starts the signed-in user on a published path that allows self-start and that they may see. Starting a path on
    /// one's own must not enter a course that needs a key or an approval.
    /// </summary>
    /// <param name="user">The signed-in user.</param>
    /// <param name="pathId">The path.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The result, or why it is refused.</returns>
    public async Task<(LearningPathStartResult Result, LearningPathRefusal Refusal)> StartSelfAsync(ClaimsPrincipal user, string pathId, CancellationToken cancellationToken = default)
    {
        var userId = user?.FindFirstValue(ClaimTypes.NameIdentifier);
        var path = string.IsNullOrEmpty(userId) || string.IsNullOrEmpty(pathId) ? null : await _contentManager.GetAsync(pathId, VersionOptions.Published);

        if (path is null || !path.TryGet<LearningPathPart>(out var part) || !part.AllowSelfStart || !await _authorizationService.AuthorizeAsync(user, CommonPermissions.ViewContent, path))
        {
            return (null, LearningPathRefusal.NotFound);
        }

        if (!await LearningPathAccess.AllCoursesOpenAsync(_contentManager, part))
        {
            return (null, LearningPathRefusal.CourseNotOpen);
        }

        var result = await _paths.StartAsync(new LearningPathStartRequest { PathId = path.ContentItemId, UserId = userId, Actor = user.Identity?.Name, Source = ProgramsConstants.PathSource }, cancellationToken);

        return (result, LearningPathRefusal.None);
    }

    /// <summary>
    /// Applies the course sets and the self-start choice the path editor posts: empty rows are dropped, the first set
    /// starts the path, a set needs courses and an "at least" set a count between 1 and its number of courses.
    /// </summary>
    /// <param name="part">The path's part.</param>
    /// <param name="sets">The posted sets.</param>
    /// <param name="allowSelfStart">Whether people may start the path themselves.</param>
    /// <returns>The errors; the part is changed either way, as the editor does.</returns>
    public IReadOnlyList<string> ApplySets(LearningPathPart part, IEnumerable<LearningPathSetEditViewModel> sets, bool allowSelfStart)
    {
        ArgumentNullException.ThrowIfNull(part);

        var errors = new List<string>();
        var applied = new List<LearningPathCourseSet>();

        foreach (var set in sets ?? [])
        {
            var courseIds = set.CourseIds?.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal).ToList() ?? [];

            if (courseIds.Count == 0 && string.IsNullOrWhiteSpace(set.Title))
            {
                continue;
            }

            if (courseIds.Count == 0)
            {
                errors.Add(S["The set '{0}' has no courses.", set.Title]);
            }

            if (set.Join == LearningPathSetJoin.AtLeast && (set.MinimumCount < 1 || set.MinimumCount > courseIds.Count))
            {
                errors.Add(S["The set '{0}' asks for between 1 and {1} courses.", set.Title ?? string.Empty, courseIds.Count]);
            }

            applied.Add(new LearningPathCourseSet
            {
                Id = string.IsNullOrWhiteSpace(set.Id) ? IdGenerator.GenerateId() : set.Id,
                Title = set.Title?.Trim(),
                Connector = applied.Count == 0 ? LearningPathConnector.Then : set.Connector,
                Join = set.Join,
                MinimumCount = set.Join == LearningPathSetJoin.AtLeast ? set.MinimumCount : 0,
                CourseIds = courseIds,
            });
        }

        part.Sets = applied;
        part.AllowSelfStart = allowSelfStart;

        return errors;
    }
}
