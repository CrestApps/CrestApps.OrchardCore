using System.Security.Claims;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Approvals.Core.Services;

/// <summary>
/// The default <see cref="IApprovalPolicySimulator"/>: chooses the policy as <see cref="IApprovalService.RequestAsync"/>
/// does and asks each stage's rules who they name for a request that is never stored. The type's handler doesn't run,
/// since it may change its record; who a rule names by the request (the subject's manager) is named from what the
/// submission says.
/// </summary>
public sealed class ApprovalPolicySimulator : IApprovalPolicySimulator
{
    private readonly IApprovalPolicyResolver _resolver;
    private readonly IApproverDirectory _directory;
    private readonly IApprovalDelegationService _delegations;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ApprovalPolicySimulator"/> class.
    /// </summary>
    /// <param name="resolver">Chooses the policy.</param>
    /// <param name="directory">Who the approver rules name.</param>
    /// <param name="delegations">The delegations that hold today, or <see langword="null"/> for none.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ApprovalPolicySimulator(IApprovalPolicyResolver resolver, IApproverDirectory directory, IApprovalDelegationService delegations, IStringLocalizer<ApprovalPolicySimulator> stringLocalizer)
    {
        _resolver = resolver;
        _directory = directory;
        _delegations = delegations;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public async Task<ApprovalSimulation> SimulateAsync(ApprovalSubmission submission, ClaimsPrincipal requester, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(submission);

        var simulation = new ApprovalSimulation();

        if (string.IsNullOrWhiteSpace(submission.SubjectKind))
        {
            simulation.Errors.Add(S["Choose what would be approved."]);

            return simulation;
        }

        var policy = await _resolver.ResolveAsync(submission, cancellationToken);

        if (policy is null)
        {
            simulation.Errors.Add(string.IsNullOrWhiteSpace(submission.Policy)
                ? S["No enabled approval policy serves {0} with this amount, currency and scope.", submission.SubjectKind.Trim()]
                : S["The approval policy {0} doesn't exist.", submission.Policy.Trim()]);

            return simulation;
        }

        if (!policy.Serves(submission.SubjectKind.Trim()))
        {
            simulation.Errors.Add(S["The approval policy {0} doesn't serve {1}.", policy.Title ?? policy.Name, submission.SubjectKind.Trim()]);

            return simulation;
        }

        simulation.Policy = policy;

        var requesterId = requester?.Identity?.IsAuthenticated == true ? requester.FindFirstValue(ClaimTypes.NameIdentifier) : null;

        // The request as it would be made, kept in memory only.
        var request = new ApprovalRequest
        {
            SubjectKind = submission.SubjectKind.Trim(),
            SubjectId = submission.SubjectId?.Trim(),
            AccessScope = string.IsNullOrWhiteSpace(submission.AccessScope) ? null : submission.AccessScope.Trim(),
            SubjectUserIds = [.. (submission.SubjectUserIds ?? []).Where(entry => !string.IsNullOrEmpty(entry)).Distinct(StringComparer.Ordinal)],
            SubjectStaffMemberId = string.IsNullOrWhiteSpace(submission.SubjectStaffMemberId) ? null : submission.SubjectStaffMemberId.Trim(),
            Amount = submission.Amount,
            Currency = submission.Currency,
            PolicyId = policy.ItemId,
            RequesterUserId = requesterId,
            Stages = [.. policy.GetStages()],
            AllowRequesterToApprove = policy.AllowRequesterToApprove,
            AllowSubjectToDecide = policy.AllowSubjectToDecide,
            Status = ApprovalStatus.Pending,
        };

        foreach (var stage in request.Stages)
        {
            var simulated = new ApprovalSimulationStage
            {
                Title = stage.Title,
                RequiredApprovals = Math.Max(1, stage.RequiredApprovals),
                DependsOnRequest = stage.Approvers.Any(_directory.DependsOnRequest),
            };
            var approvers = new HashSet<string>(StringComparer.Ordinal);

            foreach (var rule in stage.Approvers)
            {
                approvers.UnionWith(await _directory.GetUserIdsAsync(rule, request, cancellationToken));
            }

            approvers.RemoveWhere(userId => !May(request, userId));
            simulated.Approvers.AddRange(approvers.Order(StringComparer.Ordinal).Select(userId => new ApprovalSimulationApprover { UserId = userId }));

            if (_delegations is not null)
            {
                foreach (var approver in approvers.Order(StringComparer.Ordinal))
                {
                    foreach (var delegation in await _delegations.ListForDelegatorAsync(approver, request.SubjectKind, cancellationToken))
                    {
                        if (May(request, delegation.DelegateUserId) && simulated.Approvers.All(entry => entry.UserId != delegation.DelegateUserId))
                        {
                            simulated.Approvers.Add(new ApprovalSimulationApprover { UserId = delegation.DelegateUserId, OnBehalfOfUserId = approver });
                        }
                    }
                }
            }

            simulation.Stages.Add(simulated);
        }

        return simulation;
    }

    private static bool May(ApprovalRequest request, string userId)
        => !string.IsNullOrEmpty(userId)
            && (request.AllowRequesterToApprove || userId != request.RequesterUserId)
            && (request.AllowSubjectToDecide || !request.SubjectUserIds.Contains(userId, StringComparer.Ordinal));
}
