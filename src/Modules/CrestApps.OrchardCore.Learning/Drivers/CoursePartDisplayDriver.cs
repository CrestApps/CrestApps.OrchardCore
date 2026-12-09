using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Core.Surveys;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using CrestApps.OrchardCore.Learning.ViewModels;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.ContentManagement.Display.Models;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Learning.Drivers;

/// <summary>
/// The editor of the course part: code, summary, dates, enrollment, completion criteria, gradebook categories,
/// prerequisites and staff. The dates are entered in the person's time zone and kept in UTC.
/// </summary>
internal sealed class CoursePartDisplayDriver : ContentPartDisplayDriver<CoursePart>
{
    private readonly CourseEditorOptions _editorOptions;
    private readonly CourseSettingsEditor _settingsEditor;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ICourseStructureService _courseStructure;
    private readonly IServiceProvider _serviceProvider;

    internal readonly IStringLocalizer S;

    public CoursePartDisplayDriver(
        CourseEditorOptions editorOptions,
        CourseSettingsEditor settingsEditor,
        IHttpContextAccessor httpContextAccessor,
        ICourseStructureService courseStructure,
        IServiceProvider serviceProvider,
        IStringLocalizer<CoursePartDisplayDriver> stringLocalizer)
    {
        _editorOptions = editorOptions;
        _settingsEditor = settingsEditor;
        _httpContextAccessor = httpContextAccessor;
        _courseStructure = courseStructure;
        _serviceProvider = serviceProvider;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(CoursePart part, BuildPartEditorContext context)
    {
        return Initialize<CoursePartViewModel>(GetEditorShapeType(context), async model =>
        {
            var courseId = part.ContentItem.ContentItemId;

            model.CanChangeEnrollmentSettings = await _settingsEditor.CanChangeEnrollmentSettingsAsync(_httpContextAccessor.HttpContext?.User, courseId);
            await _settingsEditor.FillAsync(model, part);
            model.NoGradeSource = (model.MinimumGrade is not null || model.PassMark is not null) && part.ContentItem.Id != 0 && !await HasGradeSourceAsync(part);

            model.ApprovalRoleOptions =
            [
                new SelectListItem(S["Anyone who manages the enrollments"], string.Empty, string.IsNullOrEmpty(model.ApprovalRole)),
                new SelectListItem(S["Instructors of the course"], LearningConstants.CourseStaffRoles.Instructor, model.ApprovalRole == LearningConstants.CourseStaffRoles.Instructor),
                new SelectListItem(S["Assistants of the course"], LearningConstants.CourseStaffRoles.Assistant, model.ApprovalRole == LearningConstants.CourseStaffRoles.Assistant),
                new SelectListItem(S["Graders of the course"], LearningConstants.CourseStaffRoles.Grader, model.ApprovalRole == LearningConstants.CourseStaffRoles.Grader),
                new SelectListItem(S["Observers of the course"], LearningConstants.CourseStaffRoles.Observer, model.ApprovalRole == LearningConstants.CourseStaffRoles.Observer),
            ];

            // A role no course staff role matches (from a Moodle import) stays chosen, so saving the course keeps it.
            if (!string.IsNullOrEmpty(model.ApprovalRole) && !model.ApprovalRoleOptions.Any(option => option.Value == model.ApprovalRole))
            {
                model.ApprovalRoleOptions.Add(new SelectListItem(S["Course staff in the role {0} (no course staff role has this name)", model.ApprovalRole], model.ApprovalRole, true));
            }

            model.ItemOptions = await _editorOptions.GetItemOptionsAsync(courseId, null, S["No final assessment"], model.FinalItemId);
            model.PrerequisiteCoursesJson = await _editorOptions.GetChosenCoursesJsonAsync(model.PrerequisiteCourseIds);
            model.EnrollmentModeOptions =
            [
                new SelectListItem(S["Closed: staff, pipelines and workflows enroll learners"], nameof(EnrollmentMode.Closed), part.EnrollmentMode == EnrollmentMode.Closed),
                new SelectListItem(S["Open: a signed-in learner enrolls at once"], nameof(EnrollmentMode.Open), part.EnrollmentMode == EnrollmentMode.Open),
                new SelectListItem(S["Enrollment key: a learner enrolls with the key"], nameof(EnrollmentMode.Key), part.EnrollmentMode == EnrollmentMode.Key),
                new SelectListItem(S["Approval: a learner asks and waits for approval"], nameof(EnrollmentMode.Approval), part.EnrollmentMode == EnrollmentMode.Approval),
            ];
        });
    }

    public override async Task<IDisplayResult> UpdateAsync(CoursePart part, UpdatePartEditorContext context)
    {
        var model = new CoursePartViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        // The checks and the rules of who may change the staff, the enrollment mode and the key live in the settings
        // editor, which the authoring AI tools use too.
        var errors = await _settingsEditor.UpdateAsync(part, model, _httpContextAccessor.HttpContext?.User, () => context.Updater.ModelState.IsValid);

        foreach (var error in errors)
        {
            context.Updater.ModelState.AddModelError(Prefix + "." + error.Field, error.Message);
        }

        return Edit(part, context);
    }

    // Whether anything in the course can give a score toward the course grade, by the one rule the grade itself follows
    // (CourseGradeCalculator.HasNoGradeSource: gradable items with a weight, in a gradebook category that weighs more than
    // 0), with every item whose survey is anonymous taken as completion-only, since an anonymous survey records the
    // learner's completion only (R10-Mi4). Without one, every learner's course grade is empty, so the minimum course grade
    // is met without a check and the pass mark decides nothing (see MinimumGradeCriterion).
    private async Task<bool> HasGradeSourceAsync(CoursePart part)
    {
        var outline = await _courseStructure.GetOutlineAsync(part.ContentItem);

        if (outline is null)
        {
            return false;
        }

        var completionOnly = new EnrollmentProgress();

        if (_serviceProvider.GetService<ISurveyManager>() is { } surveys)
        {
            var owners = outline.Entries
                .Where(entry => entry.Part?.Gradable == true && !string.IsNullOrEmpty(entry.Item?.ContentItemId))
                .Select(entry => entry.Item.ContentItemId)
                .Distinct(StringComparer.Ordinal)
                .Select(LearningSurveyContexts.Owner)
                .ToList();

            if (owners.Count > 0)
            {
                foreach (var survey in await surveys.ListByOwnersAsync(owners))
                {
                    if (survey?.Access?.Anonymity == AnonymityMode.Anonymous && survey.Owner is { } owner)
                    {
                        completionOnly.Items.Add(new CourseItemProgress { ContentItemId = owner.Id, CompletionOnly = true });
                    }
                }
            }
        }

        return !CourseGradeCalculator.HasNoGradeSource(outline, completionOnly);
    }
}
