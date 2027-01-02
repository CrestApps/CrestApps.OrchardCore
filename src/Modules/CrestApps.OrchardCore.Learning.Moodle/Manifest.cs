using CrestApps.OrchardCore;
using CrestApps.OrchardCore.ContentTransfer;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning;
using CrestApps.OrchardCore.Learning.Assessments;
using CrestApps.OrchardCore.Learning.Coursework;
using CrestApps.OrchardCore.Learning.Moodle;
using CrestApps.OrchardCore.Learning.Packages;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "Learning Moodle",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version
)]

[assembly: Feature(
    Id = MoodleConstants.ImportFeature,
    Name = "Learning Moodle Import",
    Description = "Imports Moodle course backups (.mbz, zip or tar.gz) through Bulk Import on the Course type: the course in its category with its dates, enrolment and completion, its sections, and an item for each SCORM package, quiz (a survey with its questions and question banks), feedback, choice, file, link and page. Each activity, question or setting it does not import is reported as a failed row, and importing a course again updates it.",
    Category = "Learning",
    Dependencies =
    [
        AssessmentsConstants.Features.Assessments,
        PackagesConstants.Features.Scorm,
        LearningConstants.Features.CourseCategories,
        ContentTransferConstants.Feature.ModuleId,
        OrchardCoreFeatureIds.Media,
    ]
)]

[assembly: Feature(
    Id = MoodleConstants.MoveFeature,
    Name = "Move from Moodle",
    Description = "Moves a Moodle site here from course backups made with people: the people, their roles, the course categories and courses, the enrolments, completions and grades, and the quiz attempts, answers, package attempts and submitted work, each with its dates. A dry run tells first what would happen, every record gets an outcome in a report, and nobody is told of anything while it runs.",
    Category = "Learning",
    Dependencies =
    [
        MoodleConstants.ImportFeature,
        CourseworkConstants.Feature,
        ImportLedgerConstants.Feature,
    ]
)]
