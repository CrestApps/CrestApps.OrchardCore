using System.Security.Claims;
using CrestApps.OrchardCore.Records;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Display;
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

/// <summary>
/// Links two records with a kind. Linking them again keeps the one link.
/// </summary>
public sealed class LinkRecordsTask : RecordLinkTaskActivity<LinkRecordsTask>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="LinkRecordsTask"/> class.
    /// </summary>
    /// <param name="links">The record link service.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="expressionEvaluator">The expression evaluator.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public LinkRecordsTask(
        IRecordLinkService links,
        IHttpContextAccessor httpContextAccessor,
        IWorkflowExpressionEvaluator expressionEvaluator,
        IStringLocalizer<LinkRecordsTask> stringLocalizer)
        : base(links, httpContextAccessor, expressionEvaluator, stringLocalizer)
    {
    }

    /// <inheritdoc />
    public override LocalizedString DisplayText => S["Link Records"];

    /// <inheritdoc />
    protected override Task<RecordLinkResult> RunAsync(IRecordLinkService links, RecordRef from, RecordRef to, string kind, ClaimsPrincipal user)
        => links.LinkAsync(from, to, kind, user);
}

/// <summary>
/// Removes the link between two records with a kind, made in either direction.
/// </summary>
public sealed class UnlinkRecordsTask : RecordLinkTaskActivity<UnlinkRecordsTask>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="UnlinkRecordsTask"/> class.
    /// </summary>
    /// <param name="links">The record link service.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="expressionEvaluator">The expression evaluator.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public UnlinkRecordsTask(
        IRecordLinkService links,
        IHttpContextAccessor httpContextAccessor,
        IWorkflowExpressionEvaluator expressionEvaluator,
        IStringLocalizer<UnlinkRecordsTask> stringLocalizer)
        : base(links, httpContextAccessor, expressionEvaluator, stringLocalizer)
    {
    }

    /// <inheritdoc />
    public override LocalizedString DisplayText => S["Unlink Records"];

    /// <inheritdoc />
    protected override Task<RecordLinkResult> RunAsync(IRecordLinkService links, RecordRef from, RecordRef to, string kind, ClaimsPrincipal user)
        => links.UnlinkAsync(from, to, kind, user);
}

/// <summary>
/// The editor of the record link tasks.
/// </summary>
/// <typeparam name="TActivity">The task.</typeparam>
public sealed class RecordLinkTaskDisplayDriver<TActivity> : ActivityDisplayDriver<TActivity, RecordLinkTaskViewModel>
    where TActivity : RecordLinkTaskActivity<TActivity>
{
    private static readonly LocalizationSource _settingsSource = LocalizationSource.Create<RecordLinkTaskDisplayDriver<TActivity>>("Settings");

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="RecordLinkTaskDisplayDriver{TActivity}"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public RecordLinkTaskDisplayDriver(IStringLocalizer<RecordLinkTaskDisplayDriver<TActivity>> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override IDisplayResult Edit(TActivity activity, BuildEditorContext context)
        => Initialize<RecordLinkTaskViewModel>($"{ActivityName}_Fields_Edit", model => EditActivityAsync(activity, model))
            .Location(l => l.Zone("Content", "1").Card(_settingsSource, "10"));

    /// <inheritdoc />
    protected override void EditActivity(TActivity activity, RecordLinkTaskViewModel model)
    {
        model.From = activity.From;
        model.To = activity.To;
        model.Kind = activity.Kind;
    }

    /// <inheritdoc />
    protected override void UpdateActivity(RecordLinkTaskViewModel model, TActivity activity)
    {
        activity.From = model.From?.Trim();
        activity.To = model.To?.Trim();
        activity.Kind = model.Kind?.Trim();
    }
}

/// <summary>
/// The Liquid fields of the record link tasks.
/// </summary>
public class RecordLinkTaskViewModel
{
    /// <summary>
    /// Gets or sets the first record, written Kind:Id.
    /// </summary>
    public string From { get; set; }

    /// <summary>
    /// Gets or sets the second record, written Kind:Id.
    /// </summary>
    public string To { get; set; }

    /// <summary>
    /// Gets or sets the link kind.
    /// </summary>
    public string Kind { get; set; }
}
