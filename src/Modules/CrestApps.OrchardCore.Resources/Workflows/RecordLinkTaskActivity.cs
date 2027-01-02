using System.Security.Claims;
using CrestApps.OrchardCore.Records;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Resources.Workflows;

/// <summary>
/// Links or unlinks two records as the person the workflow runs for, who must be able to view both. Its fields are
/// Liquid expressions; a record is written <c>Kind:Id</c>.
/// </summary>
/// <typeparam name="TActivity">The task.</typeparam>
public abstract class RecordLinkTaskActivity<TActivity> : TaskActivity<TActivity>
    where TActivity : ITask
{
    private readonly IRecordLinkService _links;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IWorkflowExpressionEvaluator _expressionEvaluator;

    /// <summary>
    /// Initializes a new instance of the <see cref="RecordLinkTaskActivity{TActivity}"/> class.
    /// </summary>
    /// <param name="links">The record link service.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor, for the person the workflow runs for.</param>
    /// <param name="expressionEvaluator">The expression evaluator.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    protected RecordLinkTaskActivity(
        IRecordLinkService links,
        IHttpContextAccessor httpContextAccessor,
        IWorkflowExpressionEvaluator expressionEvaluator,
        IStringLocalizer stringLocalizer)
    {
        _links = links;
        _httpContextAccessor = httpContextAccessor;
        _expressionEvaluator = expressionEvaluator;
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the string localizer.
    /// </summary>
    protected IStringLocalizer S { get; }

    /// <inheritdoc />
    public override LocalizedString Category => S["Records"];

    /// <summary>
    /// Gets or sets the first record, written Kind:Id (Liquid).
    /// </summary>
    public string From
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>
    /// Gets or sets the second record, written Kind:Id (Liquid).
    /// </summary>
    public string To
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>
    /// Gets or sets how the first record relates to the second, a registered link kind (Liquid).
    /// </summary>
    public string Kind
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <inheritdoc />
    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"]), new Outcome(S["Failed"])];

    /// <inheritdoc />
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var from = RecordRef.TryParse(await EvaluateAsync(From, workflowContext), out var first) ? first : default;
        var to = RecordRef.TryParse(await EvaluateAsync(To, workflowContext), out var second) ? second : default;
        var result = await RunAsync(_links, from, to, await EvaluateAsync(Kind, workflowContext), _httpContextAccessor.HttpContext?.User);

        if (!result.Succeeded)
        {
            workflowContext.LastResult = string.Join(" ", result.Errors);

            return Outcome("Failed");
        }

        workflowContext.LastResult = result.Link?.ItemId;

        return Outcome("Done");
    }

    /// <summary>
    /// Links or unlinks the records.
    /// </summary>
    /// <param name="links">The record link service.</param>
    /// <param name="from">The first record.</param>
    /// <param name="to">The second record.</param>
    /// <param name="kind">The link kind.</param>
    /// <param name="user">The person the workflow runs for.</param>
    /// <returns>The result.</returns>
    protected abstract Task<RecordLinkResult> RunAsync(IRecordLinkService links, RecordRef from, RecordRef to, string kind, ClaimsPrincipal user);

    private async Task<string> EvaluateAsync(string expression, WorkflowExecutionContext workflowContext)
    {
        if (string.IsNullOrWhiteSpace(expression))
        {
            return null;
        }

        var value = (await _expressionEvaluator.EvaluateAsync(new WorkflowExpression<string>(expression), workflowContext, null))?.Trim();

        return string.IsNullOrEmpty(value) ? null : value;
    }
}
