using CrestApps.Core.Services;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Surveys.Models;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Learning.Surveys.Core.Evaluations;

/// <summary>
/// Finds the evaluation rules of a course.
/// </summary>
public sealed class EvaluationRuleMatcher
{
    private readonly ICatalog<EvaluationRule> _rules;
    private readonly IContentManager _contentManager;
    private readonly CourseCategoryService _categories;

    /// <summary>
    /// Initializes a new instance of the <see cref="EvaluationRuleMatcher"/> class.
    /// </summary>
    /// <param name="rules">The rules.</param>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="categories">The course categories.</param>
    public EvaluationRuleMatcher(ICatalog<EvaluationRule> rules, IContentManager contentManager, CourseCategoryService categories)
    {
        _rules = rules;
        _contentManager = contentManager;
        _categories = categories;
    }

    /// <summary>
    /// Lists the rules that are on and for a course: those that name it, those that name one of its categories or a category
    /// above it, and those that name neither.
    /// </summary>
    /// <param name="courseId">The course.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The rules.</returns>
    public async Task<IReadOnlyList<EvaluationRule>> ListForCourseAsync(string courseId, CancellationToken cancellationToken = default)
    {
        var rules = (await _rules.GetAllAsync(cancellationToken)).Where(rule => rule.Enabled).ToArray();

        if (rules.Length == 0 || string.IsNullOrEmpty(courseId))
        {
            return [];
        }

        HashSet<string> categories = null;
        var matches = new List<EvaluationRule>();

        foreach (var rule in rules)
        {
            var hasCourses = rule.CourseIds is { Count: > 0 };
            var hasCategories = rule.CategoryIds is { Count: > 0 };

            if ((!hasCourses && !hasCategories)
                || (hasCourses && rule.CourseIds.Contains(courseId))
                || (hasCategories && (categories ??= await CategoriesOfAsync(courseId)).Overlaps(rule.CategoryIds)))
            {
                matches.Add(rule);
            }
        }

        return matches;
    }

    private async Task<HashSet<string>> CategoriesOfAsync(string courseId)
    {
        var course = await _contentManager.GetAsync(courseId) ?? await _contentManager.GetAsync(courseId, VersionOptions.Latest);
        var ids = new HashSet<string>(StringComparer.Ordinal);

        if (course is null)
        {
            return ids;
        }

        var tree = await _categories.GetTreeAsync();

        foreach (var id in await _categories.GetCategoryIdsAsync(course))
        {
            ids.Add(id);
            ids.UnionWith(tree?.Find(id)?.AncestorIds ?? []);
        }

        return ids;
    }
}
