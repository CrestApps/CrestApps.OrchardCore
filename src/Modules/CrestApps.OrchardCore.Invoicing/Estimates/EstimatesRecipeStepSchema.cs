using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Invoicing.Recipes;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Reports.DataSources;
using Json.Schema;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Deployment;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Invoicing.Estimates;

internal sealed class EstimatesRecipeStepSchema : IRecipeStep
{
    private JsonSchema _cached;

    public string Name => EstimatesDeploymentStep.StepName;

    public ValueTask<JsonSchema> GetSchemaAsync(CancellationToken cancellationToken = default)
    {
        _cached ??= new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                ("name", new JsonSchemaBuilder().Type(SchemaValueType.String).Const(EstimatesDeploymentStep.StepName).Description("Recipe step discriminator. Must be 'Estimates'.")),
                (EstimatesDeploymentStep.EntriesName, new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                        [
                            ("ItemId", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The estimate's 26-character id. A draft with this id is replaced; a sent estimate with this id is kept as it is.")),
                            ("Number", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The estimate's number, kept as it is. Required on a sent estimate.")),
                            ("Status", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Integer).Description("Draft, Sent, Accepted, Declined, Expired, Canceled, Invoiced or PendingApproval.")),
                            ("ExpiryDate", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The last day it can be accepted, yyyy-MM-dd.")),
                            .. InvoicingDocumentSchema.GetDocumentMembers(),
                            .. InvoicingDocumentSchema.GetEstimateMembers(),
                        ])
                        .Required("ItemId")
                        .AdditionalProperties(true))
                    .Description("The estimates to import, as an Estimates deployment step writes them.")))
            .Required("name", EstimatesDeploymentStep.EntriesName)
            .AdditionalProperties(true)
            .Build();

        return ValueTask.FromResult(_cached);
    }
}
