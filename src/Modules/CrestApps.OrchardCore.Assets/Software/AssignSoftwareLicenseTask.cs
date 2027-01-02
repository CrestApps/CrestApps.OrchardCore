using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Assets.Core.Services;
using Json.Schema;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets.Software;

/// <summary>
/// Installs a software license on an asset, or removes it, within the license's seats.
/// </summary>
public sealed class AssignSoftwareLicenseTask : TaskActivity<AssignSoftwareLicenseTask>
{
    private readonly SoftwareLicenseManager _licenses;
    private readonly IWorkflowExpressionEvaluator _expressionEvaluator;

    /// <summary>
    /// Initializes a new instance of the <see cref="AssignSoftwareLicenseTask"/> class.
    /// </summary>
    /// <param name="licenses">The license manager.</param>
    /// <param name="expressionEvaluator">The expression evaluator.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AssignSoftwareLicenseTask(SoftwareLicenseManager licenses, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<AssignSoftwareLicenseTask> stringLocalizer)
    {
        _licenses = licenses;
        _expressionEvaluator = expressionEvaluator;
        S = stringLocalizer;
    }

    private IStringLocalizer S { get; }

    /// <inheritdoc/>
    public override LocalizedString Category => S["Assets"];

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Assign Software License"];

    /// <summary>
    /// Gets or sets the license's id (Liquid).
    /// </summary>
    public string LicenseId
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>
    /// Gets or sets the asset's id (Liquid).
    /// </summary>
    public string AssetId
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>
    /// Gets or sets whether the license is removed from the asset instead.
    /// </summary>
    public bool Remove
    {
        get => GetProperty<bool>();
        set => SetProperty(value);
    }

    /// <inheritdoc/>
    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"]), new Outcome(S["NotFound"]), new Outcome(S["Refused"])];

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var licenseId = await EvaluateAsync(LicenseId, workflowContext);
        var assetId = await EvaluateAsync(AssetId, workflowContext);

        if (string.IsNullOrEmpty(licenseId) || string.IsNullOrEmpty(assetId) || await _licenses.FindByIdAsync(licenseId) is not { } license)
        {
            return Outcome("NotFound");
        }

        if (Remove)
        {
            license.AssetIds.RemoveAll(id => id == assetId);
        }
        else if (!license.AssetIds.Contains(assetId, StringComparer.Ordinal))
        {
            license.AssetIds.Add(assetId);
        }

        if (!(await _licenses.ValidateAsync(license)).Succeeded)
        {
            return Outcome("Refused");
        }

        await _licenses.UpdateAsync(license);
        workflowContext.LastResult = license.ItemId;

        return Outcome("Done");
    }

    private async Task<string> EvaluateAsync(string expression, WorkflowExecutionContext workflowContext)
        => string.IsNullOrWhiteSpace(expression)
            ? null
            : (await _expressionEvaluator.EvaluateAsync(new WorkflowExpression<string>(expression), workflowContext, null))?.Trim();
}
