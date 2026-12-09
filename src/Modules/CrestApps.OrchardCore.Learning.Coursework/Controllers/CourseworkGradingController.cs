using System.Globalization;
using System.Security.Claims;
using CrestApps.OrchardCore.Learning.Assessments;
using CrestApps.OrchardCore.Learning.Assessments.Core.Services;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Coursework.Core.Services;
using CrestApps.OrchardCore.Learning.Coursework.Models;
using CrestApps.OrchardCore.Learning.Coursework.Services;
using CrestApps.OrchardCore.Learning.Coursework.ViewModels;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.ContentManagement;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Learning.Coursework.Controllers;

/// <summary>
/// The grading pages of coursework: the submissions of a coursework item, and one submission with its text, files and
/// the rubric or points to grade it. Who may grade is decided by <see cref="GradingScope"/>, as for quiz attempts:
/// everyone with Grade assessments, or the course's graders, instructors and assistants with Manage the courses you
/// teach. Grading graded work again also needs Override grades and a reason.
/// </summary>
[Admin]
public sealed class CourseworkGradingController : Controller
{
    private readonly ISubmissionService _submissions;
    private readonly CourseworkGrading _grading;
    private readonly CourseworkErrorText _errorText;
    private readonly ICourseStructureService _courseStructure;
    private readonly IEnrollmentStore _enrollments;
    private readonly IUserSearchService _userSearchService;
    private readonly INotifier _notifier;
    private readonly IDisplayManager<SubmissionGradingViewModel> _displayManager;
    private readonly IUpdateModelAccessor _updateModelAccessor;

    internal readonly IHtmlLocalizer H;

    /// <summary>
    /// Initializes a new instance of the <see cref="CourseworkGradingController"/> class.
    /// </summary>
    public CourseworkGradingController(
        ISubmissionService submissions,
        CourseworkGrading grading,
        CourseworkErrorText errorText,
        ICourseStructureService courseStructure,
        IEnrollmentStore enrollments,
        IUserSearchService userSearchService,
        INotifier notifier,
        IDisplayManager<SubmissionGradingViewModel> displayManager,
        IUpdateModelAccessor updateModelAccessor,
        IHtmlLocalizer<CourseworkGradingController> htmlLocalizer)
    {
        _submissions = submissions;
        _grading = grading;
        _errorText = errorText;
        _courseStructure = courseStructure;
        _enrollments = enrollments;
        _userSearchService = userSearchService;
        _notifier = notifier;
        _displayManager = displayManager;
        _updateModelAccessor = updateModelAccessor;
        H = htmlLocalizer;
    }

    /// <summary>
    /// Lists the submissions of a coursework item, newest first.
    /// </summary>
    /// <param name="courseworkId">The coursework item.</param>
    /// <param name="pagerParameters">The pager parameters.</param>
    /// <param name="pagerOptions">The pager options.</param>
    /// <param name="shapeFactory">The shape factory.</param>
    /// <returns>The list.</returns>
    [HttpGet]
    [Admin("learning/coursework/{courseworkId}/submissions", "LearningCourseworkSubmissions")]
    public async Task<IActionResult> Index(string courseworkId, PagerParameters pagerParameters, [FromServices] IOptions<PagerOptions> pagerOptions, [FromServices] IShapeFactory shapeFactory)
    {
        var coursework = await _grading.FindCourseworkAsync(courseworkId);

        if (coursework is null)
        {
            return NotFound();
        }

        if (!await _grading.CanListAsync(User, coursework))
        {
            return Forbid();
        }

        var courseId = _courseStructure.GetCourseId(coursework);

        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var (count, items) = await _submissions.ListByCourseworkAsync(coursework.ContentItemId, (pager.Page - 1) * pager.PageSize, pager.PageSize, HttpContext.RequestAborted);
        var names = await NamesAsync(items.Select(item => item.UserId));
        var isSignOff = coursework.FindPart<CourseworkPart>()?.SubmissionType == CourseworkSubmissionType.SignOff;

        return View(new CourseworkSubmissionsViewModel
        {
            Coursework = coursework,
            IsSignOff = isSignOff,
            SignOffLearners = isSignOff && !string.IsNullOrEmpty(courseId) ? await SignOffLearnersAsync(courseId) : [],
            List = new AdminListContext<SubmissionRow>
            {
                Source = items.Select(item => new SubmissionRow
                {
                    Submission = item,
                    LearnerName = names.TryGetValue(item.UserId ?? string.Empty, out var name) ? name : item.UserId,
                }).ToList(),
                Pager = await shapeFactory.PagerAsync(pager, count, new RouteValueDictionary { ["courseworkId"] = coursework.ContentItemId }),
            },
        });
    }

    /// <summary>
    /// Opens the sign-off of a learner for coursework that takes no hand-in, and goes to its grading page.
    /// </summary>
    /// <param name="courseworkId">The coursework item.</param>
    /// <param name="enrollmentId">The learner's enrollment.</param>
    /// <returns>The grading page, or back to the list with why it was refused.</returns>
    [HttpPost]
    [Admin("learning/coursework/{courseworkId}/sign-off", "LearningCourseworkSignOff")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SignOff(string courseworkId, string enrollmentId)
    {
        var coursework = await _grading.FindCourseworkAsync(courseworkId);

        if (coursework is null)
        {
            return NotFound();
        }

        var result = await _grading.StartSignOffAsync(User, coursework, enrollmentId, HttpContext.RequestAborted);

        if (result is null)
        {
            return Forbid();
        }

        if (result.Succeeded)
        {
            return RedirectToAction(nameof(Submission), new { id = result.Submission.ItemId });
        }

        await _notifier.WarningAsync(H["{0}", _errorText.ForSignOff(result.Error)]);

        return RedirectToAction(nameof(Index), new { courseworkId = coursework.ContentItemId });
    }

    /// <summary>
    /// Shows a submission with its text, files and the form to grade it or return it.
    /// </summary>
    /// <param name="id">The submission.</param>
    /// <returns>The page.</returns>
    [HttpGet]
    [Admin("learning/coursework/submissions/{id}", "LearningCourseworkGradeSubmission")]
    public async Task<IActionResult> Submission(string id)
    {
        var submission = await FindGradableAsync(id);

        if (submission is null)
        {
            return NotFound();
        }

        var model = await BuildAsync(new SubmissionGradingViewModel(), submission, fill: true);

        model.Editor = await _displayManager.BuildEditorAsync(model, _updateModelAccessor.ModelUpdater, isNew: false);

        return View(model);
    }

    /// <summary>
    /// Grades a submission.
    /// </summary>
    /// <param name="id">The submission.</param>
    /// <param name="model">The grade.</param>
    /// <returns>Back to the submission.</returns>
    [HttpPost]
    [Admin("learning/coursework/submissions/{id}/grade", "LearningCourseworkGrade")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Grade(string id, SubmissionGradingViewModel model)
    {
        var submission = await FindGradableAsync(id);

        if (submission is null)
        {
            return NotFound();
        }

        if (submission.Status == SubmissionStatus.Graded && !await _grading.CanOverrideAsync(User))
        {
            return Forbid();
        }

        if (!GradePoints.TryParse(model.Points, out var points))
        {
            ModelState.AddModelError(nameof(model.Points), H["The points must be a number, such as 7.5 or 7,5."].Value);

            return await SubmissionWithEditorAsync(model, submission);
        }

        var result = await _grading.GradeAsync(User, submission, model.Choices, points, model.Feedback, model.Reason, HttpContext.RequestAborted);

        if (result.Error == SubmissionErrors.OverrideRequired)
        {
            return Forbid();
        }

        if (result.Succeeded)
        {
            await _notifier.SuccessAsync(H["The grade is saved. It counts in the course grade."]);

            return RedirectToAction(nameof(Submission), new { id });
        }

        ModelState.AddModelError(string.Empty, _errorText.ForGrader(result.Error).Value);

        return await SubmissionWithEditorAsync(model, result.Submission ?? submission);
    }

    /// <summary>
    /// Returns a submission to the learner to hand in again.
    /// </summary>
    /// <param name="id">The submission.</param>
    /// <param name="model">The feedback.</param>
    /// <returns>Back to the submission.</returns>
    [HttpPost]
    [Admin("learning/coursework/submissions/{id}/return", "LearningCourseworkReturn")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Return(string id, SubmissionGradingViewModel model)
    {
        var submission = await FindGradableAsync(id);

        if (submission is null)
        {
            return NotFound();
        }

        if (submission.Status == SubmissionStatus.Graded && !await _grading.CanOverrideAsync(User))
        {
            return Forbid();
        }

        var result = await _grading.ReturnAsync(User, submission, model.Feedback, HttpContext.RequestAborted);

        if (result.Error == SubmissionErrors.OverrideRequired)
        {
            return Forbid();
        }

        if (result.Succeeded)
        {
            await _notifier.SuccessAsync(H["The work was returned to the learner to hand in again."]);

            return RedirectToAction(nameof(Submission), new { id });
        }

        ModelState.AddModelError(string.Empty, _errorText.ForGrader(result.Error).Value);

        return await SubmissionWithEditorAsync(model, result.Submission ?? submission);
    }

    // The page again after a refusal: the form as it was posted, its editor bound from the post.
    private async Task<IActionResult> SubmissionWithEditorAsync(SubmissionGradingViewModel model, Submission submission)
    {
        await BuildAsync(model, submission, fill: false);

        model.Editor = await _displayManager.UpdateEditorAsync(model, _updateModelAccessor.ModelUpdater, isNew: false);

        return View(nameof(Submission), model);
    }

    private async Task<SubmissionGradingViewModel> BuildAsync(SubmissionGradingViewModel model, Submission submission, bool fill)
    {
        var details = await _grading.GetDetailsAsync(User, submission, HttpContext.RequestAborted);

        model.Submission = submission;
        model.Coursework = details.Coursework;
        model.Part = details.Part;
        model.Rubric = details.Rubric;
        model.EarlierAttempts = details.EarlierAttempts;
        model.CanGrade = details.CanGrade;
        model.DaysLate = details.DaysLate;
        model.LatePenaltyPercent = details.LatePenaltyPercent;
        model.Names = await NamesAsync(submission.History.Select(grade => grade.GraderId)
            .Concat(submission.History.Select(grade => grade.ReplacedBy))
            .Append(submission.GraderId)
            .Append(submission.ReturnedBy)
            .Append(submission.UserId));
        model.LearnerName = model.Names.TryGetValue(submission.UserId ?? string.Empty, out var name) ? name : submission.UserId;

        if (fill)
        {
            model.Feedback = submission.Feedback;
            model.Points = submission.Points?.ToString(CultureInfo.InvariantCulture);
            model.Choices = new Dictionary<string, string>(submission.RubricChoices ?? [], StringComparer.Ordinal);
        }

        foreach (var file in submission.Files)
        {
            model.FileUrls[file.FileId] = Url.RouteUrl("LearningCourseworkFile", new { id = submission.ItemId, fileId = file.FileId });
        }

        return model;
    }

    // The course's active learners a grader may sign off, by name; the page lists at most 1,000.
    private async Task<IList<SelectListItem>> SignOffLearnersAsync(string courseId)
    {
        var (_, enrollments) = await _enrollments.PageAsync(new EnrollmentQuery { CourseId = courseId, Status = EnrollmentStatus.Active }, 1, 1000, HttpContext.RequestAborted);
        var names = await NamesAsync(enrollments.Select(enrollment => enrollment.UserId));

        return enrollments
            .Select(enrollment => new SelectListItem(names.TryGetValue(enrollment.UserId ?? string.Empty, out var name) ? name : enrollment.UserId, enrollment.ItemId))
            .OrderBy(item => item.Text, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private async Task<Submission> FindGradableAsync(string id)
    {
        return await _grading.FindGradableAsync(User, id, HttpContext.RequestAborted);
    }

    private async Task<IDictionary<string, string>> NamesAsync(IEnumerable<string> userIds)
        => (await _userSearchService.GetAsync(userIds.Where(userId => !string.IsNullOrEmpty(userId)).Distinct(StringComparer.Ordinal), HttpContext.RequestAborted))
            .ToDictionary(user => user.UserId, user => string.IsNullOrWhiteSpace(user.DisplayName) ? user.UserName : user.DisplayName, StringComparer.Ordinal);
}
