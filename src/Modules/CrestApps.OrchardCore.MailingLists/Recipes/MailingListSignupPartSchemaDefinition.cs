using CrestApps.OrchardCore.MailingLists.SignupWidget;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.MailingLists.Recipes;

/// <summary>
/// Describes <see cref="MailingListSignupPart"/> to CrestApps Recipes.
/// </summary>
internal sealed class MailingListSignupPartSchemaDefinition : PartSchemaDefinitionBase
{
    /// <inheritdoc/>
    public override string Name => nameof(MailingListSignupPart);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => Record(
            "A newsletter sign-up form on a page: which lists it offers and what the visitor reads.",
            (nameof(MailingListSignupPart.ListIds), TextList("The ids of the lists the form offers; one list is joined at once, several are offered as checkboxes.")),
            (nameof(MailingListSignupPart.Heading), Text("The heading above the form; empty for none.")),
            (nameof(MailingListSignupPart.Text), Text("The text under the heading; empty for none.")),
            (nameof(MailingListSignupPart.ButtonLabel), Text("The label of the button; empty for the default.")),
            (nameof(MailingListSignupPart.AskForName), Flag("Whether the form asks for the person's name.")),
            (nameof(MailingListSignupPart.SourceName), Text("The name of where the form is, such as footer or blog, kept on the members it signs up so sign-ups can be compared by where they came from; empty for none.")),
            (nameof(MailingListSignupPart.SuccessMessage), Text("What the visitor reads after signing up; empty for the default. It is the same whether or not the address was already on the list.")));
}
