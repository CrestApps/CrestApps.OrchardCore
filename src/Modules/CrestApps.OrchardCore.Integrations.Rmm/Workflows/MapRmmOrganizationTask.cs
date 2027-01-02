using System.Reflection;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Integrations.Rmm.Core.Services;
using CrestApps.OrchardCore.Integrations.Rmm.Models;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Integrations.Rmm.Workflows;

/// <summary>
/// Maps an organization of an RMM tool to an account, or changes its mapping.
/// </summary>
public sealed class MapRmmOrganizationTask : RmmTaskActivity<MapRmmOrganizationTask>
{
    private readonly RmmAccountMappingStore _mappings;
    private readonly ICatalogManager<RmmAccountMapping> _manager;

    /// <summary>
    /// Initializes a new instance of the <see cref="MapRmmOrganizationTask"/> class.
    /// </summary>
    public MapRmmOrganizationTask(RmmAccountMappingStore mappings, ICatalogManager<RmmAccountMapping> manager, RmmConnectionStore connections, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<MapRmmOrganizationTask> stringLocalizer)
        : base(connections, expressionEvaluator, stringLocalizer)
    {
        _mappings = mappings;
        _manager = manager;
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Map RMM Organization"];

    /// <summary>Gets or sets the organization's id in the tool (Liquid).</summary>
    public string Organization
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>Gets or sets the account's id (Liquid).</summary>
    public string Account
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>Gets or sets the desk's id, or empty for the connection's (Liquid).</summary>
    public string Desk
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        if (await FindConnectionAsync(workflowContext) is not { } connection)
        {
            return Outcome("NotFound");
        }

        var organization = await EvaluateAsync(Organization, workflowContext);
        var mapping = await _mappings.FindAsync(connection.ItemId, organization);
        var isNew = mapping is null;

        mapping ??= await _manager.NewAsync();
        mapping.ConnectionId = connection.ItemId;
        mapping.ExternalOrganizationId = organization;
        mapping.AccountId = await EvaluateAsync(Account, workflowContext);
        mapping.DeskId = await EvaluateAsync(Desk, workflowContext);

        var validation = await _manager.ValidateAsync(mapping);

        if (!validation.Succeeded)
        {
            workflowContext.LastResult = string.Join(" ", validation.Errors.Select(error => error.ErrorMessage));

            return Outcome("Refused");
        }

        if (isNew)
        {
            await _manager.CreateAsync(mapping);
        }
        else
        {
            await _manager.UpdateAsync(mapping);
        }

        workflowContext.LastResult = mapping.ItemId;

        return Outcome("Done");
    }
}
