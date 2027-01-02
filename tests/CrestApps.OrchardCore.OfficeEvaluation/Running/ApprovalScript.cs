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

    private readonly List<int> _used = [];

    /// <summary>
    /// Answers a question.
    /// </summary>
    /// <param name="tool">The name of the tool.</param>
    /// <param name="arguments">The arguments the person is shown.</param>
    /// <returns>Whether the call is allowed.</returns>
    public bool Allows(string tool, JsonObject arguments)
    {
        for (var i = 0; i < _left.Length; i++)
        {
            if (_left[i] > 0 && approvals[i].Tool == tool && (approvals[i].Arguments is null || StateCondition.FindMismatch(approvals[i].Arguments, arguments ?? []) is null))
            {
                _left[i]--;
                _used.Add(i);

                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Takes note that what was allowed so far is done, so none of it is allowed again.
    /// </summary>
    public void Keep()
        => _used.Clear();

    /// <summary>
    /// Takes note that what was allowed since <see cref="Keep"/> changed nothing, so it may be tried again.
    /// </summary>
    public void GiveBack()
    {
        foreach (var i in _used)
        {
            _left[i]++;
        }

        _used.Clear();
    }
}
