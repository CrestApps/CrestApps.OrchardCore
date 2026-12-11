using System.Security.Claims;
using CrestApps.OrchardCore.Learning.Assessments.Core.Services;
using CrestApps.OrchardCore.Learning.Assessments.Models;
using CrestApps.OrchardCore.Learning.Assessments.ViewModels;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Records;
using YesSql;

namespace CrestApps.OrchardCore.Learning.Assessments.Services;

/// <summary>
/// Reads a course's gradebook as the Gradebook page shows it and the getCourseGradebook AI tool returns it: who may see
/// which courses (everyone with View learner records, otherwise the courses the person is staff of), the graded items,
/// the grade categories, and every learner's item results and course grade, up to <see cref="MaxRows"/> learners.
/// </summary>
public sealed class GradebookReader
{
    /// <summary>
    /// The most learners a gradebook shows.
    /// </summary>
    public const int MaxRows = 500;

    private readonly EnrollmentStore _enrollmentStore;
    private readonly EnrollmentProgressStore _progressStore;
    private readonly ICourseStructureService _courseStructure;
    private readonly GradeScaleStore _scaleStore;
    private readonly IUserSearchService _userSearchService;
    private readonly IAuthorizationService _authorizationService;
    private readonly ISession _session;

    /// <summary>
    /// Initializes a new instance of the <see cref="GradebookReader"/> class.
    /// </summary>
    public GradebookReader(
        EnrollmentStore enrollmentStore,
        EnrollmentProgressStore progressStore,
        ICourseStructureService courseStructure,
        GradeScaleStore scaleStore,
        IUserSearchService userSearchService,
        IAuthorizationService authorizationService,
        ISession session)
    {
        _enrollmentStore = enrollmentStore;
        _progressStore = progressStore;
        _courseStructure = courseStructure;
        _scaleStore = scaleStore;
        _userSearchService = userSearchService;
        _authorizationService = authorizationService;
        _session = session;
    }

    /// <summary>
    /// Gets the courses whose gradebook a person may see.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <returns><see langword="null"/> for every course; otherwise the ids of the courses the person is staff of, which may be none.</returns>
    public async Task<IReadOnlyCollection<string>> GetCourseScopeAsync(ClaimsPrincipal user)
    {
        if (await _authorizationService.AuthorizeAsync(user, LearningPermissions.ViewLearnerRecords))
        {
            return null;
        }

        return await _courseStructure.GetStaffCourseIdsAsync(user?.FindFirstValue(ClaimTypes.NameIdentifier));
    }

    /// <summary>
    /// Lists the courses of a scope, by title.
    /// </summary>
    /// <param name="scope">The scope <see cref="GetCourseScopeAsync"/> returned.</param>
    /// <returns>The courses.</returns>
    public async Task<IReadOnlyList<ContentItem>> ListCoursesAsync(IReadOnlyCollection<string> scope)
    {
        var courses = await _session.Query<ContentItem, ContentItemIndex>(index => index.Latest && index.ContentType == LearningConstants.ContentTypes.Course)
            .OrderBy(index => index.DisplayText)
            .ListAsync();

        return courses.Where(course => scope is null || scope.Contains(course.ContentItemId)).ToList();
    }

    /// <summary>
    /// Lists the grade scales, by name.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The scales.</returns>
    public async Task<IReadOnlyList<GradeScale>> ListScalesAsync(CancellationToken cancellationToken = default)
        => (await _scaleStore.GetAllAsync(cancellationToken)).OrderBy(scale => scale.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

    /// <summary>
    /// Reads a course's gradebook.
    /// </summary>
    /// <param name="course">The course.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The gradebook.</returns>
    public async Task<Gradebook> ReadAsync(ContentItem course, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(course);

        var outline = await _courseStructure.GetOutlineAsync(course);
        var gradebook = new Gradebook
        {
            Items = outline.Entries
                .Where(entry => entry.Part?.Gradable == true)
                .Select(entry => (entry.Item.ContentItemId, entry.Item.DisplayText, entry.Part.Weight))
                .ToList(),

            // The category columns: a breakdown without progress lists every category, and the items without one last.
            Categories = CourseGradeCalculator.ComputeBreakdown(outline, null).Categories,
        };

        var (count, enrollments) = await _enrollmentStore.PageAsync(new EnrollmentQuery { CourseId = course.ContentItemId }, 1, MaxRows, cancellationToken);
        var progress = (await _progressStore.ListByEnrollmentsAsync(enrollments.Select(enrollment => enrollment.ItemId).ToArray(), cancellationToken))
            .ToDictionary(entry => entry.EnrollmentId, StringComparer.Ordinal);
        var names = (await _userSearchService.GetAsync(enrollments.Select(enrollment => enrollment.UserId).Distinct(StringComparer.Ordinal), cancellationToken))
            .ToDictionary(user => user.UserId, user => string.IsNullOrWhiteSpace(user.DisplayName) ? user.UserName : user.DisplayName, StringComparer.Ordinal);

        gradebook.Truncated = count > enrollments.Count;
        gradebook.Rows = enrollments.Select(enrollment =>
        {
            var row = new GradebookRowViewModel
            {
                Enrollment = enrollment,
                LearnerName = names.TryGetValue(enrollment.UserId, out var name) ? name : enrollment.UserId,
            };

            if (progress.TryGetValue(enrollment.ItemId, out var entry))
            {
                foreach (var item in gradebook.Items)
                {
                    if (entry.Find(item.Id) is { } itemProgress)
                    {
                        row.Items[item.Id] = itemProgress;
                    }
                }
            }

            row.Breakdown = CourseGradeCalculator.ComputeBreakdown(outline, entry);

            return row;
        }).OrderBy(row => row.LearnerName, StringComparer.CurrentCultureIgnoreCase).ToList();

        return gradebook;
    }
}

/// <summary>
/// A course's gradebook.
/// </summary>
public sealed class Gradebook
{
    /// <summary>
    /// Gets or sets the graded items, in outline order.
    /// </summary>
    public IList<(string Id, string Title, decimal Weight)> Items { get; set; } = [];

    /// <summary>
    /// Gets or sets the grade categories.
    /// </summary>
    public IReadOnlyList<GradeCategoryResult> Categories { get; set; } = [];

    /// <summary>
    /// Gets or sets the learners' rows, by name.
    /// </summary>
    public IList<GradebookRowViewModel> Rows { get; set; } = [];

    /// <summary>
    /// Gets or sets whether the course has more learners than the gradebook shows.
    /// </summary>
    public bool Truncated { get; set; }
}
