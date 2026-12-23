using CrestApps.OrchardCore.Downloads.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Downloads.Recipes;

/// <summary>
/// Describes <see cref="DigitalFilesPart"/> to CrestApps Recipes.
/// </summary>
internal sealed class DigitalFilesPartSchemaDefinition : PartSchemaDefinitionBase
{
    /// <inheritdoc/>
    public override string Name => nameof(DigitalFilesPart);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => Record(
            "The files a buyer of the product gets. They are kept in the private file store, never in the media library, so nobody reaches them except through a buyer's download link.",
            (nameof(DigitalFilesPart.Files), ListOf(Record(
                "A file in the private store.",
                (nameof(DigitalFile.FileId), Text("The id of the file in the private file store.")),
                (nameof(DigitalFile.FileName), Text("The name the buyer downloads the file under.")),
                (nameof(DigitalFile.Size), WholeNumber("The size of the file, in bytes."))), "The files, already stored on the site. The DigitalFiles step adds files to a product.")),
            (nameof(DigitalFilesPart.DownloadLimit), WholeNumber("How many times a buyer can download each file, or null to use the site's setting. Zero means no limit.", optional: true)),
            (nameof(DigitalFilesPart.LinkLifetimeDays), WholeNumber("How many days a buyer's links work, or null to use the site's setting. Zero means they never expire.", optional: true)));
}
