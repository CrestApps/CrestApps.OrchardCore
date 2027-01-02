using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Reports.DataSources;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Deployment;
using OrchardCore.Modules;
using OrchardCore.Recipes.Models;
using OrchardCore.Recipes.Services;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Invoicing.Estimates;

/// <summary>
/// Imports the estimates a recipe lists under <c>Estimates</c>: a sent estimate keeps its number, one the site already
/// sent is kept as it is, a draft is replaced.
/// </summary>
internal sealed class EstimatesStep : NamedRecipeStepHandler
{
    private readonly InvoicingDocumentImporter _importer;
    private readonly IEstimateStore _estimates;

    public EstimatesStep(InvoicingDocumentImporter importer, IEstimateStore estimates)
        : base(EstimatesDeploymentStep.StepName)
    {
        _importer = importer;
        _estimates = estimates;
    }

    protected override async Task HandleAsync(RecipeExecutionContext context)
    {
        var result = await _importer.ImportEstimatesAsync(CatalogRecipeSections.Section(context.Step, EstimatesDeploymentStep.EntriesName).Select(entry => (JsonObject)entry.DeepClone()), _estimates);

        foreach (var error in result.Errors)
        {
            context.Errors.Add(error);
        }
    }
}
