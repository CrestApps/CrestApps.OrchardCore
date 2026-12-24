using CrestApps.OrchardCore.Classifieds.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Classifieds.Recipes;

/// <summary>
/// Describes <see cref="ClassifiedPart"/> to CrestApps Recipes.
/// </summary>
internal sealed class ClassifiedPartSchemaDefinition : PartSchemaDefinitionBase
{
    /// <inheritdoc/>
    public override string Name => nameof(ClassifiedPart);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSettingsCore()
        => Record(
            "The settings of the part on a content type.",
            (nameof(ClassifiedPartSettings), Record(
                "How a content type's posted listings run.",
                (nameof(ClassifiedPartSettings.TermDays), WholeNumber("How many days a listing runs once it's approved, and again each time it's renewed.")),
                (nameof(ClassifiedPartSettings.RequireApproval), Flag("Whether a moderator approves each listing before it's shown.")))));

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => Record(
            "Makes a content type something visitors post from the site: an ad, a directory entry, a property. It's moderated, runs for a term, can be featured or bumped by a paid upgrade, and can have a place, for a search by distance.",
            (nameof(ClassifiedPart.Status), Choice<ClassifiedStatus>("Where the listing stands: waiting for a moderator, shown, rejected or expired.")),
            (nameof(ClassifiedPart.ExpiresUtc), UtcDateTime("When it stops being shown, or null while it waits to be approved.", optional: true)),
            (nameof(ClassifiedPart.FeaturedUntilUtc), UtcDateTime("Until when it's featured: shown first, with a badge.", optional: true)),
            (nameof(ClassifiedPart.BumpedUtc), UtcDateTime("When it was last bumped to the top, as if just posted.", optional: true)),
            (nameof(ClassifiedPart.Place), Text("Where it is, as people read it, such as \"Seattle, WA\".")),
            (nameof(ClassifiedPart.Latitude), DecimalNumber("The latitude of the place, for a search by distance.", optional: true)),
            (nameof(ClassifiedPart.Longitude), DecimalNumber("The longitude of the place, for a search by distance.", optional: true)),
            (nameof(ClassifiedPart.RejectReason), Text("Why a moderator rejected it, or null.")),
            (nameof(ClassifiedPart.PostedUtc), UtcDateTime("When it was posted, in UTC.", optional: true)));
}
