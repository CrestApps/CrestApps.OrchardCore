using System.Globalization;
using CrestApps.OrchardCore.Learning.Core.Moodle;
using CrestApps.OrchardCore.Learning.Models;

namespace CrestApps.OrchardCore.Learning.Assessments.Core.Moodle;

/// <summary>
/// Maps the completion criteria of a Moodle course onto the course's completion rules.
/// </summary>
public static class MoodleCourseCompletion
{
    /// <summary>
    /// Sets the completion rules of a course from its Moodle criteria. When the backup does not say what the criteria are,
    /// a new course never completes, so nobody completes it by mistake, and a course imported before keeps its rules.
    /// </summary>
    /// <param name="part">The course.</param>
    /// <param name="course">The Moodle course.</param>
    /// <param name="isNew">Whether the course is imported for the first time.</param>
    public static void Apply(CoursePart part, MoodleCourse course, bool isNew)
    {
        ArgumentNullException.ThrowIfNull(part);
        ArgumentNullException.ThrowIfNull(course);

        if (course.CompletionCriteriaMissing && !isNew)
        {
            return;
        }

        var criteria = part.CompletionCriteria
            .Where(rule => rule.Name is not (LearningRuleNames.MinimumGrade or LearningRuleNames.StaffApproval))
            .ToList();

        if (course.CompletionCriteria.FirstOrDefault(criterion => criterion.Type == MoodleCompletionCriterion.Grade && criterion.GradePass is > 0) is { } grade)
        {
            var max = course.GradeMax is > 0 ? course.GradeMax.Value : 100;
            var rule = new LearningRuleSettings { Name = LearningRuleNames.MinimumGrade };
            rule.Values["Grade"] = Math.Clamp(Math.Round(grade.GradePass.Value / max * 100, 2), 0, 100).ToString("0.##", CultureInfo.InvariantCulture);
            criteria.Add(rule);
        }

        // Manual completion by a role becomes approval by the course staff in the matching role.
        if (course.CompletionCriteria.FirstOrDefault(criterion => criterion.Type == MoodleCompletionCriterion.Role) is { } role)
        {
            var approval = new LearningRuleSettings { Name = LearningRuleNames.StaffApproval };

            if (MoodleCompletion.StaffRole(role.RoleShortName) is { } staffRole)
            {
                approval.Values["Role"] = staffRole;
            }

            criteria.Add(approval);
        }

        part.CompletionCriteria = criteria;

        // A Moodle course without completion criteria never completes.
        part.NeverCompletes = course.CompletionCriteria.Count == 0;
    }
}
