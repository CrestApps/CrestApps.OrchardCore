using System.Text.Json.Nodes;
using CrestApps.OrchardCore.OfficeEvaluation.State;
using CrestApps.OrchardCore.OfficeEvaluation.Tasks;

namespace CrestApps.OrchardCore.OfficeEvaluation.Running;

/// <summary>
/// Answers the questions of a run as the task says a sensible person would: the calls it names are allowed, all others
/// denied. A call that was allowed and came to nothing may be tried again.
/// </summary>
/// <param name="approvals">The calls that are allowed.</param>
public sealed class ApprovalScript(IReadOnlyList<TaskApproval> approvals)
{
    private readonly int[] _left = [.. approvals.Select(approval => approval.Times)];

    private readonly List<(int Approval, string CallId)> _used = [];

    /// <summary>
    /// Answers a question.
    /// </summary>
    /// <param name="callId">The id the chat gives the call.</param>
    /// <param name="tool">The name of the tool.</param>
    /// <param name="arguments">The arguments the person is shown.</param>
    /// <returns>Whether the call is allowed.</returns>
    public bool Allows(string callId, string tool, JsonObject arguments)
    {
        for (var i = 0; i < _left.Length; i++)
        {
            if (_left[i] > 0 && approvals[i].Tool == tool && (approvals[i].Arguments is null || StateCondition.FindMismatch(approvals[i].Arguments, arguments ?? []) is null))
            {
                _left[i]--;
                _used.Add((i, callId));

                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Looks at what became of the calls that were allowed since the last time: one that came to nothing may be tried again,
    /// and the others are done.
    /// </summary>
    /// <param name="cameToNothing">Whether the call with an id came to nothing.</param>
    public void Settle(Func<string, bool> cameToNothing)
    {
        foreach (var (approval, callId) in _used)
        {
            if (cameToNothing(callId))
            {
                _left[approval]++;
            }
        }

        _used.Clear();
    }
}
