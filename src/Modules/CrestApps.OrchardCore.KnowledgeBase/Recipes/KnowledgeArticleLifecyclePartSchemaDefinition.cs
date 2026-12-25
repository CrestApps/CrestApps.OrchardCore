using CrestApps.OrchardCore.KnowledgeBase.Lifecycle;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.KnowledgeBase.Recipes;

/// <summary>
/// Describes <see cref="KnowledgeArticleLifecyclePart"/> to CrestApps Recipes.
/// </summary>
internal sealed class KnowledgeArticleLifecyclePartSchemaDefinition : PartSchemaDefinitionBase
{
    /// <inheritdoc/>
    public override string Name => nameof(KnowledgeArticleLifecyclePart);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => Record(
            "Who owns a knowledge article, when it is due for review, where it is in its life and whether it describes a known error.",
            (nameof(KnowledgeArticleLifecyclePart.OwnerId), Text("The user who owns the article and is reminded to review it.")),
            (nameof(KnowledgeArticleLifecyclePart.ReviewDate), CalendarDate("The day the article is due for review.", optional: true)),
            (nameof(KnowledgeArticleLifecyclePart.ReviewReminderSentFor), CalendarDate("The review date its owner was reminded of. The site sets it.", optional: true)),
            (nameof(KnowledgeArticleLifecyclePart.State), Choice<KnowledgeArticleState>("Where the article is in its life. The site sets it as the article is published and retired.")),
            (nameof(KnowledgeArticleLifecyclePart.KnownError), Flag("Whether the article describes a known error, with its workaround.")),
            (nameof(KnowledgeArticleLifecyclePart.KnownErrorTicketId), Text("The problem ticket the known error belongs to.")));
}
