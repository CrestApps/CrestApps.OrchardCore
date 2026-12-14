using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Integrations.Rmm.Core.Services;
using CrestApps.OrchardCore.Integrations.Rmm.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;
using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Integrations.Rmm.Portability;

/// <summary>
/// The entry names of the RMM recipe steps.
/// </summary>
internal static class RmmRecipeEntries
{
    public const string Connections = "Connections";

    public const string Mappings = "Mappings";

    public static string Text(JsonObject data, string name)
        => data[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    public static JsonSchemaBuilder Entries(string description, params (string Name, JsonSchemaBuilder Schema)[] properties)
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Array)
            .Items(new JsonSchemaBuilder()
                .Type(SchemaValueType.Object)
                .Properties([("ItemId", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The id; omit it to match by name or create one.")), .. properties])
                .AdditionalProperties(true))
            .Description(description);

    public static JsonSchemaBuilder String(string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description(description);

    public static JsonSchemaBuilder Boolean(string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description(description);
}

/// <summary>
/// Creates or updates RMM connections, matched by <c>ItemId</c>, else by <c>Name</c>. Credentials are not in the step:
/// they stay in the data connection the entry names.
/// </summary>
internal sealed class RmmConnectionsRecipeStep : CatalogRecipeStep<RmmConnection>
{
    public RmmConnectionsRecipeStep(ICatalogManager<RmmConnection> manager)
        : base(RmmConstants.RecipeSteps.Connections, RmmRecipeEntries.Connections, manager)
    {
    }

    protected override async ValueTask<RmmConnection> FindExistingAsync(string id, JsonObject data)
    {
        if (!string.IsNullOrEmpty(id) && await Manager.FindByIdAsync(id) is { } connection)
        {
            return connection;
        }

        var name = RmmRecipeEntries.Text(data, nameof(RmmConnection.Name));

        return string.IsNullOrEmpty(name)
            ? null
            : (await Manager.GetAllAsync()).FirstOrDefault(candidate => string.Equals(candidate.Name, name, StringComparison.OrdinalIgnoreCase));
    }
}

/// <summary>
/// Creates or updates account mappings, matched by <c>ItemId</c>, else by connection and organization.
/// </summary>
internal sealed class RmmAccountMappingsRecipeStep : CatalogRecipeStep<RmmAccountMapping>
{
    private readonly RmmAccountMappingStore _store;

    public RmmAccountMappingsRecipeStep(ICatalogManager<RmmAccountMapping> manager, RmmAccountMappingStore store)
        : base(RmmConstants.RecipeSteps.AccountMappings, RmmRecipeEntries.Mappings, manager)
    {
        _store = store;
    }

    protected override async ValueTask<RmmAccountMapping> FindExistingAsync(string id, JsonObject data)
        => !string.IsNullOrEmpty(id) && await Manager.FindByIdAsync(id) is { } mapping
            ? mapping
            : await _store.FindAsync(RmmRecipeEntries.Text(data, nameof(RmmAccountMapping.ConnectionId)), RmmRecipeEntries.Text(data, nameof(RmmAccountMapping.ExternalOrganizationId)));
}

/// <summary>The schema of the <c>RmmConnections</c> recipe step.</summary>
internal sealed class RmmConnectionsRecipeStepSchema : RecipeStepSchemaBase
{
    public override string Name => RmmConstants.RecipeSteps.Connections;

    protected override JsonSchema CreateSchema()
        => RecipeStepSchemaBuilders.BuildNamedStep(
            Name,
            [
                (RmmRecipeEntries.Connections, RmmRecipeEntries.Entries(
                    "The RMM connections to create or update by id or name. Credentials stay in the data connection.",
                    ("Name", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The name.")),
                    ("Provider", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The provider's technical name, such as NinjaOne.")),
                    ("DataConnectionId", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The HTTP API data connection with the tool's address, credentials and WebhookSecret.")),
                    ("Enabled", RmmRecipeEntries.Boolean("Whether it syncs devices and takes webhooks.")),
                    ("DeskId", RmmRecipeEntries.String("The desk of alerts from mapped organizations.")),
                    ("TriageDeskId", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The desk of alerts nobody mapped.")),
                    ("AutoResolve", RmmRecipeEntries.Boolean("Whether a ticket is solved when its alert clears.")),
                    ("AssetTypeId", RmmRecipeEntries.String("The asset type of new devices; empty to create no assets.")))),
            ],
            [RmmRecipeEntries.Connections]);
}

/// <summary>The schema of the <c>RmmAccountMappings</c> recipe step.</summary>
internal sealed class RmmAccountMappingsRecipeStepSchema : RecipeStepSchemaBase
{
    public override string Name => RmmConstants.RecipeSteps.AccountMappings;

    protected override JsonSchema CreateSchema()
        => RecipeStepSchemaBuilders.BuildNamedStep(
            Name,
            [
                (RmmRecipeEntries.Mappings, RmmRecipeEntries.Entries(
                    "The account mappings to create or update by id, or by connection and organization.",
                    ("ConnectionId", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The connection.")),
                    ("ExternalOrganizationId", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The organization's id in the tool.")),
                    ("ExternalOrganizationName", RmmRecipeEntries.String("The organization's name in the tool.")),
                    ("AccountId", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The account.")),
                    ("DeskId", RmmRecipeEntries.String("The desk of the organization's alerts; empty for the connection's.")))),
            ],
            [RmmRecipeEntries.Mappings]);
}

/// <summary>Exports every RMM connection.</summary>
public sealed class RmmConnectionsDeploymentStep : DeploymentStep
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<RmmConnectionsDeploymentStep>("Integrations");
    private static readonly LocalizationSource _title = LocalizationSource.Create<RmmConnectionsDeploymentStep>("RMM connections");

    /// <inheritdoc/>
    public override string Name => RmmConstants.RecipeSteps.Connections;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Category => _category;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Title => _title;
}

/// <summary>Exports every RMM account mapping.</summary>
public sealed class RmmAccountMappingsDeploymentStep : DeploymentStep
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<RmmAccountMappingsDeploymentStep>("Integrations");
    private static readonly LocalizationSource _title = LocalizationSource.Create<RmmAccountMappingsDeploymentStep>("RMM account mappings");

    /// <inheritdoc/>
    public override string Name => RmmConstants.RecipeSteps.AccountMappings;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Category => _category;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Title => _title;
}

internal sealed class RmmConnectionsDeploymentSource : CatalogDeploymentSource<RmmConnectionsDeploymentStep, RmmConnection>
{
    public RmmConnectionsDeploymentSource(ICatalogManager<RmmConnection> manager)
        : base(RmmRecipeEntries.Connections, manager)
    {
    }
}

internal sealed class RmmAccountMappingsDeploymentSource : CatalogDeploymentSource<RmmAccountMappingsDeploymentStep, RmmAccountMapping>
{
    public RmmAccountMappingsDeploymentSource(ICatalogManager<RmmAccountMapping> manager)
        : base(RmmRecipeEntries.Mappings, manager)
    {
    }
}

internal sealed class RmmConnectionsDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(RmmConnectionsDeploymentStep);

    protected override string DisplayText => "RMM connections";

    protected override string Description => "Exports every RMM connection, without credentials (they stay in data connections).";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}

internal sealed class RmmAccountMappingsDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(RmmAccountMappingsDeploymentStep);

    protected override string DisplayText => "RMM account mappings";

    protected override string Description => "Exports every RMM account mapping.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
