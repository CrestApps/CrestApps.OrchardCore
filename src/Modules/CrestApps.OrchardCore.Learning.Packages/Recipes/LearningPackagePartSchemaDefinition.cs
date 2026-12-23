using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Packages.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Learning.Packages.Recipes;

/// <summary>
/// Describes <see cref="LearningPackagePart"/> to CrestApps Recipes.
/// </summary>
internal sealed class LearningPackagePartSchemaDefinition : PartSchemaDefinitionBase
{
    /// <inheritdoc/>
    public override string Name => nameof(LearningPackagePart);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => Record(
            "A learning package in a course outline: the imported package file in the protected store and what its manifest says about the item that is launched. Every value is set by the import, never by the editor.",
            (nameof(LearningPackagePart.PackageFileId), Text("The id of the package file in the protected store, or null before a package is imported.")),
            (nameof(LearningPackagePart.FileName), Text("The name of the file the author uploaded.")),
            (nameof(LearningPackagePart.Standard), Text("The standard of the package, detected from its manifest: Scorm12, Scorm2004ThirdEdition, Scorm2004FourthEdition or Cmi5.")),
            (nameof(LearningPackagePart.ManifestIdentifier), Text("The identifier of the manifest.")),
            (nameof(LearningPackagePart.Title), Text("The title of the package, from its default organization.")),
            (nameof(LearningPackagePart.LaunchItemIdentifier), Text("The identifier of the manifest item that is launched.")),
            (nameof(LearningPackagePart.LaunchItemTitle), Text("The title of the manifest item that is launched.")),
            (nameof(LearningPackagePart.LaunchPath), Text("The path of the launched file inside the package, with xml:base applied.")),
            (nameof(LearningPackagePart.LaunchQuery), Text("The query string the launched file is opened with (the resource's own and the item's parameters), without the leading ?.")),
            (nameof(LearningPackagePart.MasteryScore), DecimalNumber("The SCORM 1.2 mastery score of the launched item (adlcp:masteryscore), from 0 to 100.", optional: true)),
            (nameof(LearningPackagePart.MaxTimeAllowed), Text("The time the learner is allowed: adlcp:maxtimeallowed as a CMITimespan (SCORM 1.2), or the attemptAbsoluteDurationLimit of the item's limit conditions as an ISO 8601 duration (SCORM 2004).")),
            (nameof(LearningPackagePart.TimeLimitAction), Text("What the content does when the time is up (adlcp:timelimitaction, or adlcp:timeLimitAction in SCORM 2004).")),
            (nameof(LearningPackagePart.LaunchData), Text("The launch data of the item (adlcp:datafromlms, or adlcp:dataFromLMS in SCORM 2004).")),
            (nameof(LearningPackagePart.CompletionThreshold), DecimalNumber("The SCORM 2004 completion threshold of the launched item (adlcp:completionThreshold), from 0 to 1; cmi.completion_threshold.", optional: true)),
            (nameof(LearningPackagePart.ScaledPassingScore), DecimalNumber("The SCORM 2004 scaled passing score of the launched item (the imsss:minNormalizedMeasure of its primary objective when it is satisfied by measure), from -1 to 1; cmi.scaled_passing_score.", optional: true)),
            (nameof(LearningPackagePart.ObjectiveIds), TextList("The ids of the SCORM 2004 objectives of the launched item, which a new attempt starts with in cmi.objectives.")),
            (nameof(LearningPackagePart.HasSequencing), Flag("Whether the SCORM 2004 manifest has sequencing information. Sequencing and Navigation are not implemented, so it is not applied.")),
            (nameof(LearningPackagePart.Cmi5), Record(
                "The cmi5 course structure, for a cmi5 package; null for SCORM.",
                (nameof(Cmi5Course.Id), Text("The course id the publisher gave (an IRI).")),
                (nameof(Cmi5Course.Title), Text("The course title.")),
                (nameof(Cmi5Course.Description), Text("The course description.")),
                (nameof(Cmi5Course.Blocks), ListOf(Record(
                    "A block of a cmi5 course.",
                    (nameof(Cmi5Block.Id), Text("The block id the publisher gave.")),
                    (nameof(Cmi5Block.Title), Text("The title.")),
                    (nameof(Cmi5Block.ParentId), Text("The id of the block it is in, or null for a block of the course."))), "The blocks, outer blocks first.")),
                (nameof(Cmi5Course.Aus), ListOf(Record(
                    "An assignable unit (AU) of a cmi5 course: content launched by the LMS, which reports to the LRS.",
                    (nameof(Cmi5Au.Id), Text("The AU id the publisher gave (an IRI), which goes into the statements' grouping.")),
                    (nameof(Cmi5Au.Title), Text("The title.")),
                    (nameof(Cmi5Au.Description), Text("The description.")),
                    (nameof(Cmi5Au.Url), Text("The URL as the course structure gives it.")),
                    (nameof(Cmi5Au.IsAbsolute), Flag("Whether the URL is an absolute https URL rather than a file of the package.")),
                    (nameof(Cmi5Au.Path), Text("The path of the launched file in the package, for a relative URL.")),
                    (nameof(Cmi5Au.Query), Text("The query string of a relative URL, without the leading ?.")),
                    (nameof(Cmi5Au.MoveOn), Text("When the AU is satisfied: Passed, Completed, CompletedAndPassed, CompletedOrPassed or NotApplicable.")),
                    (nameof(Cmi5Au.MasteryScore), DecimalNumber("The scaled score from 0 to 1 a learner must reach to pass, or null.", optional: true)),
                    (nameof(Cmi5Au.LaunchMethod), Text("AnyWindow or OwnWindow.")),
                    (nameof(Cmi5Au.LaunchParameters), Text("The launch parameters, which go into the launch data.")),
                    (nameof(Cmi5Au.EntitlementKey), Text("The entitlement key, which goes into the launch data.")),
                    (nameof(Cmi5Au.ActivityType), Text("The activity type the publisher gave.")),
                    (nameof(Cmi5Au.BlockIds), TextList("The blocks the AU is in, outermost first."))), "The assignable units, in the order of the file.")))),
            (nameof(LearningPackagePart.ScoCount), WholeNumber("How many SCOs the default organization has. Only the first one is launched.")),
            (nameof(LearningPackagePart.FileCount), WholeNumber("How many files the package has.")),
            (nameof(LearningPackagePart.ExpandedSize), WholeNumber("The size of the files once extracted, in bytes.")),
            (nameof(LearningPackagePart.ImportedUtc), UtcDateTime("When the package was imported, in UTC.", optional: true)),
            (nameof(LearningPackagePart.ImportedBy), Text("The user id of the person who imported it.")),
            (nameof(LearningPackagePart.OpenInNewWindow), Flag("Whether the package opens in a window of its own instead of in the page. The window is a page of the site that runs the package as the page does, through the package content host when the site has one.")),
            (nameof(LearningPackagePart.MaxAttempts), WholeNumber("How many attempts a learner has, or null for no limit. Once they are used up, a launch only reviews the package. With a limit or a grading method, a launch after a finished attempt starts a new one.", optional: true)),
            (nameof(LearningPackagePart.GradingMethod), Choice<GradingMethod>("Which attempts set the item's score, or null for the score of the attempt in progress, as a package without attempt settings keeps one attempt that resumes.", optional: true)));
}
