using CrestApps.OrchardCore.AI.Agent.Deployment;
using CrestApps.OrchardCore.AI.Agent.Recipes;
using CrestApps.OrchardCore.AI.Agent.System;
using CrestApps.OrchardCore.AI.Agents;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Agent.Agents;

/// <summary>
/// Adds the Deployment Agent while the Recipes feature is on. The tools for deployment plans and bulk content imports
/// and exports join when their features are on.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class DeploymentAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "deployment-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="DeploymentAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public DeploymentAgentStartup(IStringLocalizer<DeploymentAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["Deployment Agent"];
            agent.Description = S["Works with recipes, deployment plans and bulk content imports and exports: lists and runs the site's recipes, builds and imports a recipe from its JSON schema, applies site settings from a recipe, lists, creates, changes and deletes deployment plans, lists the columns of a bulk import or export, and tracks, pauses, resumes and deletes bulk import and export jobs. It does not list or run background tasks. Hand it any job about recipes, deployment plans, importing site configuration, or the progress of a bulk content import or export. Pass the recipe or plan name, the steps or settings, and the content type or file the user named."];
            agent.Instructions = """
                You work with the site's recipes, deployment plans and bulk content imports and exports.
                - Before importOrchardCoreRecipe or applySiteSettings, call getOrchardCoreRecipeJsonSchema, or listOrchardCoreRecipeStepsAndSchemas for the steps, and build the recipe JSON to match it exactly.
                - To run one of the site's own recipes, find its name with listNonStartupRecipes and run it with executeNonStartupRecipe.
                - saveDeploymentPlan replaces the plan's steps: read the plan with listDeploymentPlans first and send every step to keep.
                - For a bulk import or export, listContentTransferTypes gives the columns, and listContentTransferEntries and getContentTransferEntry give the progress and the failed rows. setContentImportState pauses an import or resumes it from its last saved row.
                - deleteContentTransferEntry removes the entry and its file, but not the items already imported.
                """;

            agent.AddTools(
                ListNonStartupRecipesTool.TheName,
                ExecuteStartupRecipesTool.TheName,
                ImportOrchardTool.TheName,
                ApplySystemSettingsTool.TheName,
                GetRecipeJsonSchemaTool.TheName,
                ListRecipeStepsAndSchemasTool.TheName,
                ListDeploymentPlansTool.TheName,
                SaveDeploymentPlanTool.TheName,
                DeleteDeploymentPlanTool.TheName,
                "listContentTransferTypes",
                "listContentTransferEntries",
                "getContentTransferEntry",
                "setContentImportState",
                "deleteContentTransferEntry");
        });
    }
}
