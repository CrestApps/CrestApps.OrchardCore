using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Learning.Recipes;

/// <summary>
/// Describes <see cref="VideoLessonPart"/> to CrestApps Recipes.
/// </summary>
internal sealed class VideoLessonPartSchemaDefinition : PartSchemaDefinitionBase
{
    /// <inheritdoc/>
    public override string Name => nameof(VideoLessonPart);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => Record(
            "The player settings of a video lesson. The video itself is a media field or a video-site field on the same type, and captions are a WebVTT file in a media field.",
            (nameof(VideoLessonPart.RequiredPercent), WholeNumber("The share of the video, from 1 to 100, the learner must watch for the Watched completion mode.")),
            (nameof(VideoLessonPart.Transcript), Text("The transcript, shown under the player.")),
            (nameof(VideoLessonPart.DurationSeconds), WholeNumber("The length of the video in seconds, when known. With it, a share watched is checked against the time since the learner opened the video; without it, the share is the browser's claim and is marked self-reported.", optional: true)));
}
