using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.AchOrigination.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Workflows;

/// <summary>
/// Applies the bank's returns: from the text of a file the workflow holds, or, without one, from the files waiting where
/// the originators' files are sent. Writes what it did to the workflow output <c>AchReturns</c>.
/// </summary>
public sealed class ApplyAchReturnsTask : TaskActivity<ApplyAchReturnsTask>
{
    /// <summary>
    /// The workflow output that receives the counts and the problems.
    /// </summary>
    public const string OutputName = "AchReturns";

    /// <summary>
    /// The outcome when every return and notice was settled.
    /// </summary>
    public const string DoneOutcome = "Done";

    /// <summary>
    /// The outcome when a return or a notice waits for a person.
    /// </summary>
    public const string NeedsReviewOutcome = "NeedsReview";

    /// <summary>
    /// The outcome when a file held nothing the site could read.
    /// </summary>
    public const string FailedOutcome = "Failed";

    private readonly IAchReturnService _returns;
    private readonly IWorkflowExpressionEvaluator _expressionEvaluator;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ApplyAchReturnsTask"/> class.
    /// </summary>
    /// <param name="returns">Applies returns and notices of change.</param>
    /// <param name="expressionEvaluator">Reads the expressions of the task.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ApplyAchReturnsTask(IAchReturnService returns, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<ApplyAchReturnsTask> stringLocalizer)
    {
        _returns = returns;
        _expressionEvaluator = expressionEvaluator;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override LocalizedString DisplayText => S["Apply ACH Returns"];

    /// <inheritdoc />
    public override LocalizedString Category => S["Banking"];

    /// <summary>
    /// Gets or sets the Liquid template that gives the text of the bank's file; empty to read the files that wait where
    /// the originators' files are sent.
    /// </summary>
    public WorkflowExpression<string> FileText
    {
        get => GetProperty(() => new WorkflowExpression<string>());
        set => SetProperty(value);
    }

    /// <summary>
    /// Gets or sets a value indicating whether notices of change correct the bank accounts, those that already wait
    /// included.
    /// </summary>
    public bool ApplyNotices
    {
        get => GetProperty<bool>();
        set => SetProperty(value);
    }

    /// <inheritdoc />
    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"]), new Outcome(S["NeedsReview"]), new Outcome(S["Failed"])];

    /// <inheritdoc />
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        AchReturnImportResult result;

        if (string.IsNullOrWhiteSpace(FileText?.Expression))
        {
            result = await _returns.ReceiveAsync(ApplyNotices);
        }
        else
        {
            result = await _returns.ImportAsync(new AchReturnImportRequest
            {
                Content = await _expressionEvaluator.EvaluateAsync(FileText, workflowContext, null),
                ApplyNotices = ApplyNotices,
            });
        }

        if (ApplyNotices)
        {
            result.Corrected += await _returns.ApplyPendingNoticesAsync();
        }

        var output = new Dictionary<string, object>
        {
            ["Returned"] = result.Returned,
            ["Corrected"] = result.Corrected,
            ["Pending"] = result.Pending,
            ["NeedsReview"] = result.NeedsReview,
            ["Unmatched"] = result.Unmatched,
            ["AlreadyImported"] = result.AlreadyImported,
            ["Problems"] = result.Problems.ToArray(),
            ["MoreProblems"] = result.MoreProblems,
        };

        workflowContext.Output[OutputName] = output;
        workflowContext.LastResult = output;

        if (result.Items.Count == 0 && result.AlreadyImported == 0 && result.Problems.Count > 0)
        {
            return Outcome(FailedOutcome);
        }

        return Outcome(result.NeedsReview > 0 || result.Unmatched > 0 || result.Problems.Count > 0 ? NeedsReviewOutcome : DoneOutcome);
    }
}
