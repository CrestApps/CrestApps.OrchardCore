using System.Globalization;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.TenantHierarchy.Services;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.TenantHierarchy.Workflows;

/// <summary>
/// Makes sure a child tenant exists and is set up. The host, the database, the allowed recipes and the limit come from
/// the policy of the parent tenant, as for a person who adds one.
/// </summary>
public sealed class CreateChildTenantTask : ChildTenantTaskActivity<CreateChildTenantTask>
{
    private readonly ChildTenantManager _manager;

    /// <summary>
    /// Initializes a new instance of the <see cref="CreateChildTenantTask"/> class.
    /// </summary>
    /// <param name="manager">The child tenant manager.</param>
    /// <param name="childTenants">The service that changes child tenants for automations.</param>
    /// <param name="ownerService">The service that reads the records child tenants belong to.</param>
    /// <param name="broker">The tenant hierarchy broker.</param>
    /// <param name="expressionEvaluator">The evaluator of the Liquid fields.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public CreateChildTenantTask(
        ChildTenantManager manager,
        ChildTenantAutomationService childTenants,
        ChildTenantOwnerService ownerService,
        ITenantHierarchyBroker broker,
        IWorkflowExpressionEvaluator expressionEvaluator,
        ILogger<CreateChildTenantTask> logger,
        IStringLocalizer<CreateChildTenantTask> stringLocalizer)
        : base(childTenants, ownerService, broker, expressionEvaluator, logger, stringLocalizer)
    {
        _manager = manager;
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Create Child Tenant"];

    /// <summary>
    /// Gets or sets the display name of the child tenant, a Liquid expression.
    /// </summary>
    public string DisplayName
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>
    /// Gets or sets the slug of the child tenant, the first label of its host, a Liquid expression.
    /// </summary>
    public string Slug
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>
    /// Gets or sets the description of the child tenant, a Liquid expression.
    /// </summary>
    public string Description
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>
    /// Gets or sets the name of the setup recipe, a Liquid expression. It may be empty when the policy allows one recipe.
    /// </summary>
    public string RecipeName
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <inheritdoc/>
    protected override async Task<Dictionary<string, object>> RunAsync(RecordRef owner, WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        ArgumentNullException.ThrowIfNull(workflowContext);
        ArgumentNullException.ThrowIfNull(activityContext);

        var slug = (await EvaluateAsync(Slug, workflowContext))?.ToLowerInvariant();
        var recipeName = await EvaluateAsync(RecipeName, workflowContext);

        if (recipeName is null && await _manager.GetAllowedRecipesAsync() is [var onlyRecipe])
        {
            recipeName = onlyRecipe.Name;
        }

        var result = await ChildTenants.CreateAsync(
            new CreateChildTenantRequest
            {
                DisplayName = await EvaluateAsync(DisplayName, workflowContext),
                Slug = slug,
                Description = await EvaluateAsync(Description, workflowContext),
                RecipeName = recipeName,
                Owner = owner,
                CreationKey = CreateKey(workflowContext, activityContext, slug),
            },
            GetActor(workflowContext));

        var output = Describe(result.Result.Error, result.Result.IsBusy);
        output["Created"] = result.Created;

        if (result.Entry is not null)
        {
            await DescribeAsync(output, result.Entry);
        }

        return output;
    }

    // The same task of the same workflow instance asks for the same child tenant when it is retried. The slug is part of
    // the key, because a loop can run the task once for each of several child tenants. A slug that is too long is refused
    // by the validation, so no key is needed for it.
    private static string CreateKey(WorkflowExecutionContext workflowContext, ActivityContext activityContext, string slug)
    {
        var key = string.Create(CultureInfo.InvariantCulture, $"workflow:{workflowContext.WorkflowId}:{activityContext.ActivityRecord.ActivityId}:{slug}");

        return key.Length <= ChildTenantOwnerLimits.CreationKeyLength ? key : null;
    }
}
