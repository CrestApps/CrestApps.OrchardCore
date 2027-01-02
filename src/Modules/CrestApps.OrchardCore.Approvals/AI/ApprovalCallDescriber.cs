using CrestApps.OrchardCore.AI.Calls;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Approvals.AI;

/// <summary>
/// Says what a decision on an approval request approves or rejects, before a person allows it.
/// </summary>
internal sealed class ApprovalCallDescriber : IAIToolCallDescriber
{
    private readonly IApprovalRequestManager _requests;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ApprovalCallDescriber"/> class.
    /// </summary>
    /// <param name="requests">The approval requests.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ApprovalCallDescriber(
        IApprovalRequestManager requests,
        IStringLocalizer<ApprovalCallDescriber> stringLocalizer)
    {
        _requests = requests;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async ValueTask<string> DescribeAsync(string toolName, AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var id = ApprovalsAIToolBase.ReadString(arguments, "requestId");
        var decision = ApprovalsAIToolBase.ReadString(arguments, "decision")?.ToLowerInvariant();

        if (id is null || decision is not ("approve" or "reject"))
        {
            return null;
        }

        // The access rule let the caller see this request.
        if (await _requests.FindByIdAsync(id, cancellationToken) is not { } request)
        {
            return S["This will be refused: no approval request has the id '{0}'.", id];
        }

        if (request.Status != ApprovalStatus.Pending)
        {
            return S["This will be refused: the request '{0}' was decided or canceled already.", request.Title];
        }

        var what = request.Amount is { } amount && !string.IsNullOrEmpty(request.Currency)
            ? S["'{0}' for {1}, asked by {2}", request.Title, AIToolCallText.Money(amount, request.Currency), request.RequesterName]
            : S["'{0}', asked by {1}", request.Title, request.RequesterName];

        return decision == "approve"
            ? S["Approve {0}, in your name. This can't be undone.", what]
            : S["Reject {0}, in your name. The requester is told. This can't be undone.", what];
    }
}
