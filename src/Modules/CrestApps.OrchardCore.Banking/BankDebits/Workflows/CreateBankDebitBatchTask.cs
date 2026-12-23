using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.Banking.BankDebits.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;

namespace CrestApps.OrchardCore.Banking.BankDebits.Workflows;

/// <summary>
/// Puts the bank debits that wait in a bank file for the next banking day. It does not send the file.
/// </summary>
public sealed class CreateBankDebitBatchTask : TaskActivity<CreateBankDebitBatchTask>
{
    public const string OutputName = "BankDebitBatch";
    public const string DoneOutcome = "Done";
    public const string NothingOutcome = "Nothing";
    public const string FailedOutcome = "Failed";

    private readonly IBankDebitService _debits;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="CreateBankDebitBatchTask"/> class.
    /// </summary>
    /// <param name="debits">The debits.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public CreateBankDebitBatchTask(IBankDebitService debits, IStringLocalizer<CreateBankDebitBatchTask> stringLocalizer)
    {
        _debits = debits;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override LocalizedString DisplayText => S["Create Bank Debit Batch"];

    /// <inheritdoc />
    public override LocalizedString Category => S["Banking"];

    /// <summary>
    /// Gets or sets the ACH originator that collects the money.
    /// </summary>
    public string OriginatorId
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <inheritdoc />
    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"]), new Outcome(S["Nothing"]), new Outcome(S["Failed"])];

    /// <inheritdoc />
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var result = await _debits.CreateFileAsync(new BankDebitFileRequest { OriginatorId = OriginatorId });
        var output = new Dictionary<string, object>
        {
            ["FileId"] = result.FileId,
            ["FileName"] = result.FileName,
            ["Count"] = result.Count,
            ["Total"] = result.Total,
            ["Waiting"] = result.Waiting,
            ["Ended"] = result.Ended,
            ["Problems"] = result.Problems.ToArray(),
        };

        workflowContext.Output[OutputName] = output;
        workflowContext.LastResult = output;

        if (!string.IsNullOrEmpty(result.FileId))
        {
            return Outcome(DoneOutcome);
        }

        return Outcome(result.Waiting + result.Ended + result.Problems.Count == 0 ? NothingOutcome : FailedOutcome);
    }
}
