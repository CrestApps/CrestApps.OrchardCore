using CrestApps.OrchardCore.Approvals;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Localization;
using OrchardCore.Modules;
using System.Security.Claims;

namespace CrestApps.OrchardCore.Invoicing.Estimates;

/// <summary>
/// The <c>Estimate</c> approval type: an estimate whose margin or discount crosses a threshold waits for an
/// approver chosen by an Approvals policy. Approving it lets it be sent; rejecting it, or withdrawing the request, sends
/// it back to a draft.
/// </summary>
internal sealed class EstimateApprovalTypeHandler : ApprovalTypeHandlerBase
{
    private readonly IEstimateManager _estimates;

    internal readonly IStringLocalizer S;

    public EstimateApprovalTypeHandler(IEstimateManager estimates, IStringLocalizer<EstimateApprovalTypeHandler> stringLocalizer)
    {
        _estimates = estimates;
        S = stringLocalizer;
    }

    public override async Task RequestingAsync(ApprovalRequestingContext context, CancellationToken cancellationToken = default)
    {
        if (await _estimates.FindByIdAsync(context.Request.SubjectId, cancellationToken) is not { Status: EstimateStatus.PendingApproval } estimate)
        {
            context.Refuse(S["The estimate is not waiting for approval."]);

            return;
        }

        context.Request.Title ??= S["Estimate for {0}: margin or discount", estimate.BillTo?.Contact?.Name ?? estimate.Reference ?? estimate.ItemId].Value;
        context.Request.SubjectUrl ??= EstimateApprovals.SubjectUrl(estimate.ItemId);
    }

    public override async Task DecidingAsync(ApprovalDecidingContext context, CancellationToken cancellationToken = default)
    {
        if (await _estimates.FindByIdAsync(context.Request.SubjectId, cancellationToken) is not { Status: EstimateStatus.PendingApproval } estimate ||
            !string.Equals(estimate.MarginApproval?.OfferHash, context.Request.SubjectVersion, StringComparison.Ordinal))
        {
            context.Refuse(S["The estimate is no longer waiting for this approval."]);
        }
    }

    public override Task ApprovedAsync(ApprovalRequest request, CancellationToken cancellationToken = default)
        => EstimateApprovals.DecideLaterAsync(request, approve: true);

    public override Task RejectedAsync(ApprovalRequest request, CancellationToken cancellationToken = default)
        => EstimateApprovals.DecideLaterAsync(request, approve: false);

    // A request is also canceled when a newer offer replaces it, or after its estimate was decided or canceled: the command
    // only takes back the approval of the offer this request was about, while it still waits.
    public override Task CanceledAsync(ApprovalRequest request, CancellationToken cancellationToken = default)
        => EstimateApprovals.WithdrawLaterAsync(request);

    // A request made without a version, as the workflow Request approval task makes it, is about the offer that waits, so it
    // never replaces its request, which would return the estimate to a draft.
    public override async Task<string> GetSubjectVersionAsync(ApprovalSubmission submission, CancellationToken cancellationToken = default)
        => (await _estimates.FindByIdAsync(submission.SubjectId.Trim(), cancellationToken))?.MarginApproval?.OfferHash;
}

/// <summary>
/// Asks Approvals for a decision when an estimate is submitted for approval, and withdraws the request when the estimate
/// is decided some other way, such as by a workflow, or canceled while it waits. Its own page refuses to decide it while the request waits.
/// </summary>
internal sealed class EstimateApprovalRequestObserver : IEstimateObserver
{
    private readonly IApprovalService _approvals;
    private readonly IApprovalRequestManager _requests;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ILogger _logger;

    public EstimateApprovalRequestObserver(
        IApprovalService approvals,
        IApprovalRequestManager requests,
        IHttpContextAccessor httpContextAccessor,
        ILogger<EstimateApprovalRequestObserver> logger)
    {
        _approvals = approvals;
        _requests = requests;
        _httpContextAccessor = httpContextAccessor;
        _logger = logger;
    }

    public async Task ApprovalRequestedAsync(Estimate estimate, CancellationToken cancellationToken = default)
    {
        var result = await _approvals.RequestAsync(new ApprovalSubmission
        {
            SubjectKind = InvoicingConstants.ApprovalTypes.Estimate,
            SubjectId = estimate.ItemId,
            SubjectUrl = EstimateApprovals.SubjectUrl(estimate.ItemId),
            SubjectVersion = estimate.MarginApproval?.OfferHash,
            Amount = estimate.Totals?.Total,
            Currency = estimate.Currency,
        }, _httpContextAccessor.HttpContext?.User ?? new ClaimsPrincipal(), cancellationToken);

        if (!result.Succeeded)
        {
            _logger.LogWarning("No approval request was made for the estimate '{EstimateId}': {Errors}. Someone with the Approve estimate margins permission can decide it on its page.", estimate.ItemId, string.Join(" ", result.Errors));
        }
    }

    public Task ApprovalDecidedAsync(Estimate estimate, CancellationToken cancellationToken = default)
        => WithdrawAsync(estimate, "The estimate was decided outside Approvals.", cancellationToken);

    public Task CanceledAsync(Estimate estimate, CancellationToken cancellationToken = default)
        => WithdrawAsync(estimate, "The estimate was canceled.", cancellationToken);

    private async Task WithdrawAsync(Estimate estimate, string reason, CancellationToken cancellationToken)
    {
        if (await _requests.FindPendingAsync(InvoicingConstants.ApprovalTypes.Estimate, estimate.ItemId, cancellationToken: cancellationToken) is { } pending)
        {
            await _approvals.CancelAsync(pending, reason, cancellationToken);
        }
    }
}

internal static class EstimateApprovals
{
    public static string SubjectUrl(string estimateId)
        => $"~/Admin/estimates/Detail/{estimateId}";

    // The decision's hooks run in its unit of work: the estimate is moved on after it is saved, in its own.
    public static Task DecideLaterAsync(ApprovalRequest request, bool approve)
    {
        var estimateId = request.SubjectId;
        var decision = request.Decisions.Count > 0 ? request.Decisions[^1] : null;
        var decidedBy = decision?.UserName;
        var note = decision?.Note;

        ShellScope.AddDeferredTask(scope => scope.ServiceProvider
            .GetRequiredService<IEstimateCommandService>()
            .DecideApprovalAsync(estimateId, approve, decidedBy, note));

        return Task.CompletedTask;
    }

    public static Task WithdrawLaterAsync(ApprovalRequest request)
    {
        var estimateId = request.SubjectId;
        var offerHash = request.SubjectVersion;
        var reason = request.CancelReason;

        ShellScope.AddDeferredTask(scope => scope.ServiceProvider
            .GetRequiredService<IEstimateCommandService>()
            .WithdrawApprovalAsync(estimateId, offerHash, reason));

        return Task.CompletedTask;
    }
}

/// <summary>
/// Registers the <c>Estimate</c> approval type when Approvals is on.
/// </summary>
[Feature(InvoicingConstants.Features.Estimates)]
[RequireFeatures(ApprovalsConstants.Features.Approvals)]
public sealed class EstimateApprovalsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddApprovalType<EstimateApprovalTypeHandler>(InvoicingConstants.ApprovalTypes.Estimate, type =>
        {
            type.DisplayName = LocalizationSource.Create<EstimateApprovalTypeHandler>("Estimate");
            type.Description = LocalizationSource.Create<EstimateApprovalTypeHandler>("An estimate whose margin is below, or whose discount is above, the thresholds under 'Settings' > 'Commerce' > 'Invoicing', before it is sent.");
            type.Conditions = ApprovalConditions.Amount;
            // The type moves money, so an e-mailed decision link asks the approver to sign in: a forwarded e-mail is not enough.
            type.RequireSignedInDecision = true;
        });

        services.AddScoped<IEstimateObserver, EstimateApprovalRequestObserver>();
    }
}
