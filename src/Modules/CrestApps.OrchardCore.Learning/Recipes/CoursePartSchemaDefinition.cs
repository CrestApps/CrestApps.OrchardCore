using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Learning.Recipes;

/// <summary>
/// Describes <see cref="CoursePart"/> to CrestApps Recipes.
/// </summary>
internal sealed class CoursePartSchemaDefinition : PartSchemaDefinitionBase
{
    /// <inheritdoc/>
    public override string Name => nameof(CoursePart);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => Record(
            "Marks a content type as a course: its code, enrollment settings, completion criteria, prerequisites, pass mark and staff. The outline is in CourseOutlinePart; the title, body, cover and categories are Orchard parts and fields. The language comes from Orchard's localization part.",
            (nameof(CoursePart.Code), Text("The course code, such as SAFE-101.")),
            (nameof(CoursePart.Summary), Text("A short summary shown in the catalog.")),
            (nameof(CoursePart.Level), Text("The level, an open string such as Beginner.")),
            (nameof(CoursePart.EstimatedMinutes), WholeNumber("The estimated effort, in minutes.", optional: true)),
            (nameof(CoursePart.EnrollmentMode), Choice<EnrollmentMode>("How a learner gets into the course on their own.")),
            (nameof(CoursePart.AccessDays), WholeNumber("How many days a self enrollment gives access, or null for no end.", optional: true)),
            (nameof(CoursePart.StartsUtc), UtcDateTime("When the course starts, in UTC, or null when it is open from the start. Before it, learners see the course and may enroll, but cannot open its items.", optional: true)),
            (nameof(CoursePart.EndsUtc), UtcDateTime("When the course ends, in UTC, or null for no end. As in Moodle, the end date does not lock the course: learners keep their access, and the course is shown as ended instead of in progress.", optional: true)),
            (nameof(CoursePart.SourceIdentifier), Text("Where the course was imported from, such as moodle:1a2b3c4d:course:12, so importing it again updates it; null for a course made on the site.")),
            (nameof(CoursePart.PassMark), DecimalNumber("The course pass mark as a percentage, or null when the course has no grade.", optional: true)),
            (nameof(CoursePart.GradeCategories), ListOf(Record(
                "A gradebook category of a course, such as Homework or Exams: the gradable items in it are averaged together, after their lowest scores are dropped, and the category counts in the course grade with its own weight.",
                (nameof(GradeCategory.Id), Text("The id, generated when the category is added and kept while it exists. Course items name it in GradeCategoryId.")),
                (nameof(GradeCategory.Name), Text("The name shown in the editors and the gradebook.")),
                (nameof(GradeCategory.Weight), DecimalNumber("The weight of the category in the course grade; more than zero.")),
                (nameof(GradeCategory.DropLowest), WholeNumber("How many of the lowest scores of the category are left out of it. At least one item of the category always counts."))), "The gradebook categories. Empty means the course grade is the weighted mean of the gradable items.")),
            (nameof(CoursePart.Prerequisites), ListOf(Record(
                "Something a learner must hold before enrolling in a course: another course completed, a certification or a skill.",
                (nameof(CoursePrerequisite.Kind), Text("The kind, an open string such as Course, Certification or Skill.")),
                (nameof(CoursePrerequisite.Id), Text("The id of the course, certification or skill."))), "What a learner must hold before enrolling.")),
            (nameof(CoursePart.CompletionCriteria), ListOf(Record(
                "The settings of one open rule on a course or course item: a release rule or a completion criterion. The name picks the registered rule; the values are its settings as text, so a recipe can carry them.",
                (nameof(LearningRuleSettings.Name), Text("The name of the registered rule.")),
                (nameof(LearningRuleSettings.Values), MapOf(RecipeStepSchemaBuilders.String(), "The settings of the rule."))), "The completion criteria beyond \"all required items\". All of them must be met.")),
            (nameof(CoursePart.NeverCompletes), Flag("Whether the course has no completion criteria: it never completes, while the learner's progress is still kept (a Moodle course without completion criteria).")),
            (nameof(CoursePart.ItemsInOrder), Flag("Whether learners take the items in order: each item opens only once every required item before it, in outline order, is complete. Optional items never block. It is the shortcut for an \"After completing\" release rule on every item.")),
            (nameof(CoursePart.Staff), ListOf(Record(
                "A person on the staff of a course, by user id only. With Staff on, the editor picks staff members with the Instructor capability and stores their linked user.",
                (nameof(CourseStaffMember.UserId), Text("The user id.")),
                (nameof(CourseStaffMember.Role), Text("The role, an open string such as Instructor, Assistant, Grader or Observer."))), "The staff of the course.")));
}
