using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using CrestApps.OrchardCore.Resources.Recipes;
using Json.Schema;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Localization;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Resources.Deployments;

/// <summary>
/// Exports every record link of the site.
/// </summary>
public sealed class RecordLinksDeploymentStep : DeploymentStep
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<RecordLinksDeploymentStep>("Content");
    private static readonly LocalizationSource _title = LocalizationSource.Create<RecordLinksDeploymentStep>("Record links");

    /// <inheritdoc />
    public override string Name => RecordLinkConstants.RecipeStepName;

    /// <inheritdoc />
    [JsonIgnore]
    public override LocalizationSource Category => _category;

    /// <inheritdoc />
    [JsonIgnore]
    public override LocalizationSource Title => _title;
}

/// <summary>
/// Writes every record link to a deployment plan, a page at a time. A plan run by a person needs
/// <see cref="RecordLinkPermissions.ManageRecordLinks"/>, since a link names records of every module.
/// </summary>
internal sealed class RecordLinksDeploymentSource : DeploymentSourceBase<RecordLinksDeploymentStep>
{
    private const int PageSize = 500;

    private readonly IRecordLinkStore _store;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;

    public RecordLinksDeploymentSource(
        IRecordLinkStore store,
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        INotifier notifier,
        IHtmlLocalizer<RecordLinksDeploymentSource> htmlLocalizer)
    {
        _store = store;
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        _notifier = notifier;
        H = htmlLocalizer;
    }

    protected override async Task ProcessAsync(RecordLinksDeploymentStep step, DeploymentPlanResult result)
    {
        var user = _httpContextAccessor.HttpContext?.User;

        if (user?.Identity?.IsAuthenticated == true && !await _authorizationService.AuthorizeAsync(user, RecordLinkPermissions.ManageRecordLinks))
        {
            await _notifier.WarningAsync(H["The record links were left out of the plan: you may not manage them."]);

            return;
        }

        var links = new JsonArray();

        for (var skip = 0; ; skip += PageSize)
        {
            var page = await _store.ListPageAsync(skip, PageSize);

            foreach (var link in page)
            {
                links.Add(ToNode(link));
            }

            if (page.Count < PageSize)
            {
                break;
            }
        }

        result.Steps.Add(new JsonObject
        {
            ["name"] = step.Name,
            [RecordLinksRecipeStep.LinksProperty] = links,
        });
    }

    internal static JsonObject ToNode(RecordLink link)
        => new()
        {
            ["itemId"] = link.ItemId,
            ["from"] = link.From.ToString(),
            ["to"] = link.To.ToString(),
            ["kind"] = link.Kind,
            ["createdById"] = link.CreatedById,
            ["createdUtc"] = JsonSerializer.SerializeToNode(DateTime.SpecifyKind(link.CreatedUtc, DateTimeKind.Utc), RecordLinksRecipeStep.JsonOptions),
        };
}

/// <summary>
/// Shows the record links step in the list of available steps and in a plan.
/// </summary>
internal sealed class RecordLinksDeploymentStepDisplayDriver : DisplayDriver<DeploymentStep, RecordLinksDeploymentStep>
{
    public override Task<IDisplayResult> DisplayAsync(RecordLinksDeploymentStep step, BuildDisplayContext context)
    {
        return CombineAsync(
            View("RecordLinksDeploymentStep_Summary", step).Location("Summary", "Content"),
            View("RecordLinksDeploymentStep_Thumbnail", step).Location("Thumbnail", "Content"));
    }
}

/// <summary>
/// Describes the record links deployment step to CrestApps Recipes.
/// </summary>
internal sealed class RecordLinksDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(RecordLinksDeploymentStep);

    protected override string DisplayText => "Record links";

    protected override string Description => "Exports every link between records of any modules, such as a ticket and the asset it is about.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
