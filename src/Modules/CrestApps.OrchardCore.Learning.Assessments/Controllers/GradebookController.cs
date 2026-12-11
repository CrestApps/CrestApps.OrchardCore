using CrestApps.OrchardCore.Learning.Assessments.Services;
using CrestApps.OrchardCore.Learning.Assessments.ViewModels;
using CrestApps.OrchardCore.Learning.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Admin;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Assessments.Controllers;

/// <summary>
/// The gradebook of a course: every learner and the score of every graded item, the score of each gradebook category
/// with the items it dropped, and the course grade on a grade scale.
/// </summary>
[Admin]
[Feature(AssessmentsConstants.Features.Gradebook)]
public sealed class GradebookController : Controller
{
    private readonly GradebookReader _reader;
    private readonly ICourseStructureService _courseStructure;

    /// <summary>
    /// Initializes a new instance of the <see cref="GradebookController"/> class.
    /// </summary>
    /// <param name="reader">The gradebook reader.</param>
    /// <param name="courseStructure">The course structure reader.</param>
    public GradebookController(
        GradebookReader reader,
        ICourseStructureService courseStructure)
    {
        _reader = reader;
        _courseStructure = courseStructure;
    }

    /// <summary>
    /// Shows the gradebook of a course: every learner's graded items and course grade, as percentages or on a scale.
    /// </summary>
    /// <param name="model">The chosen course and scale.</param>
    /// <returns>The page.</returns>
    [HttpGet]
    [Admin("learning/gradebook", "LearningGradebook")]
    public async Task<IActionResult> Index(GradebookViewModel model)
    {
        var scope = await _reader.GetCourseScopeAsync(User);

        if (scope is { Count: 0 })
        {
            return Forbid();
        }

        var courses = await _reader.ListCoursesAsync(scope);

        model.CourseOptions = courses
            .Select(course => new SelectListItem(course.DisplayText, course.ContentItemId, course.ContentItemId == model.CourseId))
            .ToList();

        var scales = await _reader.ListScalesAsync(HttpContext.RequestAborted);

        model.ScaleOptions = scales.Select(scale => new SelectListItem(scale.Name, scale.ItemId, scale.ItemId == model.ScaleId)).ToList();
        model.Scale = scales.FirstOrDefault(scale => scale.ItemId == model.ScaleId);

        if (string.IsNullOrEmpty(model.CourseId) || model.CourseOptions.All(option => option.Value != model.CourseId))
        {
            model.CourseId = null;

            return View(model);
        }

        var course = await _courseStructure.GetCourseAsync(model.CourseId);

        if (course is null)
        {
            return NotFound();
        }

        var gradebook = await _reader.ReadAsync(course, HttpContext.RequestAborted);

        model.CourseTitle = course.DisplayText;
        model.Items = gradebook.Items;
        model.Categories = gradebook.Categories;
        model.Truncated = gradebook.Truncated;
        model.Rows = gradebook.Rows;

        return View(model);
    }
}
