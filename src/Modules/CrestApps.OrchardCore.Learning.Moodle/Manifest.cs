using CrestApps.OrchardCore;
using CrestApps.OrchardCore.ContentTransfer;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning;
using CrestApps.OrchardCore.Learning.Assessments;
using CrestApps.OrchardCore.Learning.Coursework;
using CrestApps.OrchardCore.Learning.Moodle;
using CrestApps.OrchardCore.Learning.Packages;
using CrestApps.OrchardCore.Outreach;
using CrestApps.OrchardCore.Users;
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
    Description = "Moves a Moodle site here from course backups made with people: the people, their roles, the course categories and courses, the enrolments, completions and grades, and the quiz attempts, answers, package attempts, submitted work, certificates, badges, competencies and learning plans, each with its dates. What has no place here goes to the Moodle archive. A dry run tells first what would happen, every record gets an outcome in a report, and nobody is told of anything while it runs. Afterwards it invites the people by email to sign in.",
    Category = "Learning",
    Dependencies =
    [
        MoodleConstants.ImportFeature,
        MoodleConstants.ArchiveFeature,
        CourseworkConstants.Feature,
        ImportLedgerConstants.Feature,
        OutreachConstants.Feature,
        UsersConstants.Feature.Area,
    ]
)]

[assembly: Feature(
    Id = MoodleConstants.ArchiveFeature,
    Name = "Moodle Archive",
    Description = "Shows the people who teach a course what was kept of it from Moodle and has no place in a course here: forum topics with their posts, glossaries, wikis, databases, books, lessons and folders, each with who wrote it, when, and its files. They can search it. Move from Moodle fills it, and it stays when that feature is turned off.",
    Category = "Learning",
    Dependencies =
    [
        LearningConstants.Features.Learning,
        OrchardCoreFeatureIds.Resources,
    ]
)]

[assembly: Feature(
    Id = MoodleConstants.AddressesFeature,
    Name = "Moodle Addresses",
    Description = "Leads the old addresses of a Moodle site that moved here to their new pages: courses, activities, files, categories, the own profile, sign-in, and the check of a certificate or a badge. A page that has no counterpart is explained. It says nothing about a course the visitor may not see.",
    Category = "Learning",
    Dependencies =
    [
        MoodleConstants.MoveFeature,
    ]
)]
