using Microsoft.Extensions.AI;

namespace CrestApps.OrchardCore.AI.Core.Conversations;

/// <summary>
/// A tool that already ran while a reply was composed, offered again because that reply is asked for a second time. A
/// call with the arguments of an earlier run returns what that run returned, without running. A call with other
/// arguments runs only when the tool reads and changes nothing; otherwise it returns what the earlier runs returned, so
/// nothing is booked, sent or changed twice.
/// </summary>
public sealed class ReplayedAIFunction : DelegatingAIFunction
{
    private readonly IReadOnlyList<AIToolRun> _runs;
    private readonly bool _runsForOtherArguments;

    /// <summary>
    /// Initializes a new instance of the <see cref="ReplayedAIFunction"/> class.
    /// </summary>
    /// <param name="innerFunction">The tool the model sees.</param>
    /// <param name="runs">The times the tool already ran, oldest first.</param>
    /// <param name="runsForOtherArguments">Whether the tool runs when it is called with arguments it did not run with
    /// yet, which is only right for a tool that changes nothing.</param>
    public ReplayedAIFunction(AIFunction innerFunction, IReadOnlyList<AIToolRun> runs, bool runsForOtherArguments)
        : base(innerFunction)
    {
        ArgumentNullException.ThrowIfNull(runs);

        _runs = runs;
        _runsForOtherArguments = runsForOtherArguments;
    }

    /// <inheritdoc/>
    protected override ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var asked = RecordedAIFunction.DescribeArguments(arguments);
        var same = _runs.LastOrDefault(run => string.Equals(run.Arguments, asked, StringComparison.Ordinal));

        if (same is not null)
        {
            return ValueTask.FromResult<object>("This tool already ran with these arguments for the message you are answering, so it was not run again. Answer from what it returned: " + same.Result);
        }

        if (_runsForOtherArguments)
        {
            return base.InvokeCoreAsync(arguments, cancellationToken);
        }

        return ValueTask.FromResult<object>(
            "This tool already ran for the message you are answering, so it was not run again. Answer from what it returned:"
            + string.Concat(_runs.Select(run => $"\nCalled with {run.Arguments}, it returned: {run.Result}")));
    }
}
