using System.Security.Claims;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Learning.Core.Surveys;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using CrestApps.OrchardCore.Records;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Learning.Core.Services;

/// <summary>
/// Makes enrollments a record kind (<see cref="LearningSurveyContexts.EnrollmentKind"/>), so follow-ups and other modules
/// can name one and link to it without referencing Learning. The id is the enrollment's item id. Users who may see
/// enrollments may search them by number.
/// </summary>
public sealed class EnrollmentRecordSource : IRecordSource
{
    private readonly EnrollmentStore _store;
    private readonly ICourseStructureService _courses;
    private readonly IAuthorizationService _authorizationService;
    private readonly LinkGenerator _linkGenerator;
    private readonly IHttpContextAccessor _httpContextAccessor;

    /// <summary>
    /// Initializes a new instance of the <see cref="EnrollmentRecordSource"/> class.
    /// </summary>
    /// <param name="store">The enrollments.</param>
    /// <param name="courses">The courses.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="linkGenerator">The link generator.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    public EnrollmentRecordSource(
        EnrollmentStore store,
        ICourseStructureService courses,
        IAuthorizationService authorizationService,
        LinkGenerator linkGenerator,
        IHttpContextAccessor httpContextAccessor)
    {
        _store = store;
        _courses = courses;
        _authorizationService = authorizationService;
        _linkGenerator = linkGenerator;
        _httpContextAccessor = httpContextAccessor;
    }

    /// <inheritdoc />
    public string Kind => LearningSurveyContexts.EnrollmentKind;

    /// <inheritdoc />
    [JsonIgnore]
    public LocalizationSource DisplayName => LocalizationSource.Create<EnrollmentRecordSource>("Enrollment");

    /// <inheritdoc />
    public async Task<bool> CanSearchAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
        => user is not null && await _authorizationService.AuthorizeAsync(user, LearningPermissions.ViewEnrollments);

    /// <inheritdoc />
    public async Task<IReadOnlyList<RecordSummary>> SearchAsync(RecordSearch search, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(search);

        if (search.Count <= 0 || !await CanSearchAsync(search.User, cancellationToken))
        {
            return [];
        }

        var (_, enrollments) = await _store.PageAsync(new EnrollmentQuery { Number = search.Text }, 1, search.Count, cancellationToken);
        var summaries = new List<RecordSummary>();

        foreach (var enrollment in enrollments)
        {
            summaries.Add(await ToSummaryAsync(enrollment));
        }

        return summaries;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<string, RecordSummary>> GetSummariesAsync(IReadOnlyCollection<string> ids, CancellationToken cancellationToken = default)
    {
        var summaries = new Dictionary<string, RecordSummary>(StringComparer.Ordinal);
        var wanted = ids?.Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).ToArray() ?? [];

        if (wanted.Length == 0)
        {
            return summaries;
        }

        foreach (var enrollment in await _store.GetAsync(wanted, cancellationToken))
        {
            summaries[enrollment.ItemId] = await ToSummaryAsync(enrollment);
        }

        return summaries;
    }

    private async Task<RecordSummary> ToSummaryAsync(Enrollment enrollment)
    {
        var course = (await _courses.GetCourseAsync(enrollment.CourseId))?.DisplayText ?? enrollment.Completion?.CourseTitle;

        return new RecordSummary
        {
            Id = enrollment.ItemId,
            Title = $"{enrollment.Number} {course}".Trim(),
            AdminUrl = _httpContextAccessor.HttpContext is { } httpContext
                ? _linkGenerator.GetPathByAction(httpContext, "Detail", "Enrollments", new { area = LearningConstants.Features.Learning, id = enrollment.ItemId })
                : null,
        };
    }
}
