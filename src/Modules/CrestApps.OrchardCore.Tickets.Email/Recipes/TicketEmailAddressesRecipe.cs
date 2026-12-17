using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using CrestApps.OrchardCore.Tickets.Email.Models;
using Json.Schema;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Localization;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Tickets.Email.Recipes;

/// <summary>
/// Creates or updates the e-mail address mappings, matched by id or name.
/// </summary>
internal sealed class TicketEmailAddressesRecipeStep : CatalogRecipeStep<TicketEmailAddress>
{
    /// <summary>
    /// The name of the step's list of records.
    /// </summary>
    public const string EntriesName = "Addresses";

    public TicketEmailAddressesRecipeStep(ICatalogManager<TicketEmailAddress> manager)
        : base(TicketsEmailConstants.RecipeStep, EntriesName, manager)
    {
    }
}

/// <summary>
/// The schema of the <c>TicketEmailAddresses</c> recipe step.
/// </summary>
internal sealed class TicketEmailAddressesRecipeStepSchema : RecipeStepSchemaBase
{
    public override string Name => TicketsEmailConstants.RecipeStep;

    protected override JsonSchema CreateSchema()
        => RecipeStepSchemaBuilders.BuildNamedStep(
            Name,
            [
                (TicketEmailAddressesRecipeStep.EntriesName, new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            ("ItemId", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The mapping id; omit it to create one.")),
                            ("Name", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The name shown in the list.")),
                            ("AddressId", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The id of the Omnichannel address with the Email capability.")),
                            ("DeskId", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The id of the desk new tickets are filed under.")),
                            ("TicketType", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The ticket type (content type) of new tickets; empty for the default.")),
                            ("CreateContacts", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether an unknown sender becomes a contact.")),
                            ("Enabled", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether the address's mail is turned into tickets.")),
                            ("CreatedUtc", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Format(Formats.DateTime).Description("When it was created, in UTC.")),
                            ("ModifiedUtc", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Format(Formats.DateTime).Description("When it last changed, in UTC.")),
                            ("Properties", new JsonSchemaBuilder().Type(SchemaValueType.Object | SchemaValueType.Null).Description("More values of the mapping, by name.")))
                        .Required("Name", "AddressId", "DeskId")
                        .AdditionalProperties(true))
                    .Description("The e-mail address mappings to create or update by id.")),
            ],
            [TicketEmailAddressesRecipeStep.EntriesName]);
}

/// <summary>
/// Writes every e-mail address mapping into a deployment plan's recipe.
/// </summary>
internal sealed class TicketEmailAddressesDeploymentSource : CatalogDeploymentSource<TicketEmailAddressesDeploymentStep, TicketEmailAddress>
{
    public TicketEmailAddressesDeploymentSource(ICatalogManager<TicketEmailAddress> manager)
        : base(TicketEmailAddressesRecipeStep.EntriesName, manager)
    {
    }
}

/// <summary>
/// Exports every e-mail address mapping.
/// </summary>
public sealed class TicketEmailAddressesDeploymentStep : DeploymentStep
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<TicketEmailAddressesDeploymentStep>("Tickets");
    private static readonly LocalizationSource _title = LocalizationSource.Create<TicketEmailAddressesDeploymentStep>("Ticket e-mail addresses");

    /// <inheritdoc/>
    public override string Name => TicketsEmailConstants.RecipeStep;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Category => _category;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Title => _title;
}

/// <summary>
/// Shows the e-mail address mappings deployment step.
/// </summary>
internal sealed class TicketEmailAddressesDeploymentStepDisplayDriver : DisplayDriver<DeploymentStep, TicketEmailAddressesDeploymentStep>
{
    private static readonly LocalizationSource _exportSource = LocalizationSource.Create<TicketEmailAddressesDeploymentStepDisplayDriver>("Export");

    internal readonly IStringLocalizer S;

    public TicketEmailAddressesDeploymentStepDisplayDriver(IStringLocalizer<TicketEmailAddressesDeploymentStepDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override IDisplayResult Display(TicketEmailAddressesDeploymentStep step, BuildDisplayContext context)
        => Combine(
            View("TicketEmailAddressesDeploymentStep_Summary", step).Location("Summary", "Content"),
            View("TicketEmailAddressesDeploymentStep_Thumbnail", step).Location("Thumbnail", "Content"));

    public override IDisplayResult Edit(TicketEmailAddressesDeploymentStep step, BuildEditorContext context)
        => View("TicketEmailAddressesDeploymentStep_Fields_Edit", step).Location(l => l.Zone("Content", "1").Card(_exportSource, "10"));
}

/// <summary>
/// The schema of the e-mail address mappings deployment step.
/// </summary>
internal sealed class TicketEmailAddressesDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(TicketEmailAddressesDeploymentStep);

    protected override string DisplayText => "Ticket e-mail addresses";

    protected override string Description => "Exports every e-mail address mapped to a desk.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
