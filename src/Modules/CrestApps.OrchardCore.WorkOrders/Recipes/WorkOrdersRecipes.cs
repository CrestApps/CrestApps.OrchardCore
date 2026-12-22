using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using CrestApps.Core;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using CrestApps.OrchardCore.WorkOrders.Core.Legacy;
using CrestApps.OrchardCore.WorkOrders.Core.Services;
using CrestApps.OrchardCore.WorkOrders.Models;
using Json.Schema;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Recipes.Models;
using OrchardCore.Recipes.Services;

namespace CrestApps.OrchardCore.WorkOrders.Recipes;

/// <summary>
/// Imports the WorkOrders step: Checklists, SubStatuses, Types, Agreements, each created or updated by ItemId with the same checks as the admin.
/// The ServiceLevels section of older recipes is copied to the shared service level policies; new recipes use the
/// ServiceLevelPolicies step.
/// </summary>
internal sealed class WorkOrdersRecipeStep : NamedRecipeStepHandler
{
    /// <summary>
    /// The step's name.
    /// </summary>
    public const string RecipeName = "WorkOrders";

    private readonly IServiceProvider _services;

    public WorkOrdersRecipeStep(IServiceProvider services)
        : base(RecipeName)
    {
        _services = services;
    }

    protected override async Task HandleAsync(RecipeExecutionContext context)
    {
        await CatalogRecipeSections.ImportAsync(context, "Checklists", _services.GetRequiredService<WorkOrderSettingManager<ChecklistTemplate>>(), "checklist");
        await ImportLegacyServiceLevelsAsync(context);
        await CatalogRecipeSections.ImportAsync(context, "SubStatuses", _services.GetRequiredService<WorkOrderSettingManager<WorkOrderSubStatus>>(), "sub-status");
        await CatalogRecipeSections.ImportAsync(context, "Types", _services.GetRequiredService<WorkOrderSettingManager<WorkOrderType>>(), "work order type");
        await ImportAgreementsAsync(context);
    }

    // Agreements with visits are agreements of the Agreements module; this section, in Work Orders' own form, makes them
    // with their visits as Work Orders terms.
    private async Task ImportAgreementsAsync(RecipeExecutionContext context)
    {
        if (context.Step["Agreements"] is not JsonArray items || _services.GetService<CrestApps.OrchardCore.WorkOrders.Core.Legacy.ServiceAgreementUpgrade>() is not { } upgrade)
        {
            return;
        }

        var manager = _services.GetRequiredService<CrestApps.OrchardCore.Agreements.Services.IAgreementManager>();

        foreach (var node in items.OfType<JsonObject>())
        {
            if (await upgrade.FromRecipeAsync(node) is not { } converted)
            {
                context.Errors.Add("A service agreement in the WorkOrders step has no name.");

                continue;
            }

            var validation = await manager.ValidateAsync(converted.Agreement);

            if (!validation.Succeeded)
            {
                context.Errors.Add($"The service agreement \"{converted.Agreement.Name}\" in the WorkOrders step was refused: {string.Join(" ", validation.Errors.Select(error => error.ErrorMessage))}");

                continue;
            }

            if (converted.IsNew)
            {
                await manager.CreateAsync(converted.Agreement);
            }
            else
            {
                await manager.UpdateAsync(converted.Agreement);
            }
        }
    }

    // Older recipes carried Work Orders' own policies; each one becomes a shared policy with the same id.
    private async Task ImportLegacyServiceLevelsAsync(RecipeExecutionContext context)
    {
        if (context.Step["ServiceLevels"] is not JsonArray policies)
        {
            return;
        }

        var upgrade = _services.GetRequiredService<WorkOrderServiceLevelUpgrade>();

        // One set of schedule names for the whole step, so two policies of one name get a schedule each.
        var scheduleNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var node in policies.OfType<JsonObject>())
        {
            var legacy = node.Deserialize<LegacyServiceLevelPolicy>(JOptions.Default);

            if (legacy is null || string.IsNullOrWhiteSpace(legacy.Name))
            {
                context.Errors.Add($"A service level in the WorkOrders step has no name.");

                continue;
            }

            var (_, errors) = await upgrade.ImportAsync(legacy, scheduleNames);

            if (errors.Count > 0)
            {
                context.Errors.Add($"The service level \"{legacy.Name}\" in the WorkOrders step was refused: {string.Join(" ", errors)}");
            }
        }
    }
}

/// <summary>
/// Exports work order types, checklists and sub-statuses, and service agreements when asked. Service level policies are
/// exported by the ServiceLevelPolicies step.
/// </summary>
public sealed class WorkOrdersDeploymentStep : DeploymentStep
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<WorkOrdersDeploymentStep>("Work");
    private static readonly LocalizationSource _title = LocalizationSource.Create<WorkOrdersDeploymentStep>("Work order settings");

    /// <inheritdoc/>
    public override string Name => WorkOrdersRecipeStep.RecipeName;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Category => _category;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Title => _title;
    /// <summary>
    /// Gets or sets whether the agreements are exported too.
    /// </summary>
    public bool IncludeAgreements { get; set; }
}

internal sealed class WorkOrdersDeploymentSource : DeploymentSourceBase<WorkOrdersDeploymentStep>
{
    private readonly IServiceProvider _services;

    public WorkOrdersDeploymentSource(IServiceProvider services)
    {
        _services = services;
    }

    protected override async Task ProcessAsync(WorkOrdersDeploymentStep step, DeploymentPlanResult result)
    {
        var node = new JsonObject { ["name"] = step.Name };

        node["Checklists"] = CatalogRecipeSections.Export((await _services.GetRequiredService<WorkOrderSettingManager<ChecklistTemplate>>().GetAllAsync()));
        node["SubStatuses"] = CatalogRecipeSections.Export((await _services.GetRequiredService<WorkOrderSettingManager<WorkOrderSubStatus>>().GetAllAsync()));
        node["Types"] = CatalogRecipeSections.Export((await _services.GetRequiredService<WorkOrderSettingManager<WorkOrderType>>().GetAllAsync()));
        if (step.IncludeAgreements)
        {
            node["Agreements"] = await ExportAgreementsAsync();
        }

        result.Steps.Add(node);
    }

    // The agreements with visits, in Work Orders' own form, which the WorkOrders step reads back.
    private async Task<JsonArray> ExportAgreementsAsync()
    {
        var array = new JsonArray();

        if (_services.GetService<CrestApps.OrchardCore.Agreements.Services.IAgreementManager>() is not { } manager)
        {
            return array;
        }

        foreach (var agreement in await manager.GetAllAsync())
        {
            if (!CrestApps.Core.ExtensibleEntityExtensions.TryGet<WorkOrderAgreementTerms>(agreement, out var terms) || terms is null)
            {
                continue;
            }

            array.Add(JsonSerializer.SerializeToNode(new CrestApps.OrchardCore.WorkOrders.Core.Legacy.LegacyServiceAgreement
            {
                ItemId = agreement.ItemId,
                Number = agreement.Number,
                Name = agreement.Name,
                Status = agreement.Status.ToString(),
                CustomerId = terms.CustomerId,
                AccountId = agreement.AccountId,
                Contact = terms.Contact,
                ServiceAddress = terms.ServiceAddress,
                AccessNotes = terms.AccessNotes,
                AssetIds = terms.AssetIds,
                StartDate = agreement.StartDate,
                EndDate = agreement.EndDate,
                TimeZoneId = agreement.TimeZoneId,
                Schedules = terms.Schedules,
                Pricing = terms.Pricing,
                PricePerVisit = terms.PricePerVisit,
                Currency = agreement.Currency,
                ExpiringNoticeDays = agreement.ExpiringNoticeDays,
                ExpiringNotifiedUtc = agreement.ExpiringNotifiedUtc,
                Notes = agreement.Notes,
                CreatedUtc = agreement.CreatedUtc,
            }, JOptions.Default));
        }

        return array;
    }
}

/// <summary>
/// The deployment step's settings form.
/// </summary>
public class WorkOrdersDeploymentStepViewModel
{
    /// <summary>
    /// Gets or sets whether the agreements are exported too.
    /// </summary>
    public bool IncludeAgreements { get; set; }
}

internal sealed class WorkOrdersDeploymentStepDisplayDriver : DisplayDriver<DeploymentStep, WorkOrdersDeploymentStep>
{
    private static readonly LocalizationSource _workOrderSettingsSource = LocalizationSource.Create<WorkOrdersDeploymentStepDisplayDriver>("Work order settings");

    internal readonly IStringLocalizer S;

    public WorkOrdersDeploymentStepDisplayDriver(IStringLocalizer<WorkOrdersDeploymentStepDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override Task<IDisplayResult> DisplayAsync(WorkOrdersDeploymentStep step, BuildDisplayContext context)
        => CombineAsync(
            View("WorkOrdersDeploymentStep_Summary", step).Location("Summary", "Content"),
            View("WorkOrdersDeploymentStep_Thumbnail", step).Location("Thumbnail", "Content"));

    public override IDisplayResult Edit(WorkOrdersDeploymentStep step, BuildEditorContext context)
        => Initialize<WorkOrdersDeploymentStepViewModel>("WorkOrdersDeploymentStep_Fields_Edit", model =>
        {
            model.IncludeAgreements = step.IncludeAgreements;
        }).Location(l => l.Zone("Content", "1").Card(_workOrderSettingsSource, "10"));

    public override async Task<IDisplayResult> UpdateAsync(WorkOrdersDeploymentStep step, UpdateEditorContext context)
    {
        var model = new WorkOrdersDeploymentStepViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);
        step.IncludeAgreements = model.IncludeAgreements;

        return Edit(step, context);
    }
}

/// <summary>
/// Describes the WorkOrders deployment step.
/// </summary>
internal sealed class WorkOrdersDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(WorkOrdersDeploymentStep);

    protected override string DisplayText => "Work order settings";

    protected override string Description => "Exports work order types, checklists, service levels and sub-statuses, and service agreements when asked.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
    {
        yield return ("IncludeAgreements", DeploymentSchemaBuilders.Boolean("When true, exports the agreements too."));
    }
}
