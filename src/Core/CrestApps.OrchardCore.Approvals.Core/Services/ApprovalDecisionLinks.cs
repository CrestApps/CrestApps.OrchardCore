using System.Globalization;
using System.Security.Claims;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Approvals.Core.Services;

/// <summary>
/// What a decision link says: which request, for whom, which decision, at which stage, and its own id.
/// </summary>
/// <param name="RequestId">The request.</param>
/// <param name="UserId">The approver the link was made for.</param>
/// <param name="Kind">The decision.</param>
/// <param name="Stage">The stage it was made at.</param>
/// <param name="LinkId">The link's id; each link decides once.</param>
public sealed record ApprovalDecisionLink(string RequestId, string UserId, ApprovalDecisionKind Kind, int Stage, string LinkId);

/// <summary>
/// Signed, single-use links that decide a request from an e-mail: one per approver and decision, made with the tenant's
/// data protection keys for this purpose only, working for the hours the Approvals settings say. The link opens a page
/// that asks to confirm; the decision is the approval service's, with every rule it keeps, and the link is spent once
/// it decided. An approval type may require the approver to be signed in as well.
/// </summary>
public sealed class ApprovalDecisionLinks
{
    /// <summary>
    /// The data protection purpose of decision links.
    /// </summary>
    public const string Purpose = "CrestApps.Approvals.DecisionLink";

    private readonly SignedTokenService _tokens;
    private readonly IApprovalService _approvals;
    private readonly IApprovalRequestManager _requests;
    private readonly IApprovalCommitter _committer;
    private readonly IApprovalTypeCatalog _types;
    private readonly IServiceProvider _services;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ApprovalDecisionLinks"/> class.
    /// </summary>
    public ApprovalDecisionLinks(
        SignedTokenService tokens,
        IApprovalService approvals,
        IApprovalRequestManager requests,
        IApprovalCommitter committer,
        IApprovalTypeCatalog types,
        IServiceProvider services,
        IStringLocalizer<ApprovalDecisionLinks> stringLocalizer)
    {
        _tokens = tokens;
        _approvals = approvals;
        _requests = requests;
        _committer = committer;
        _types = types;
        _services = services;
        S = stringLocalizer;
    }

    /// <summary>
    /// Returns a decision link's token for an approver, at the request's current stage.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="userId">The approver.</param>
    /// <param name="kind">The decision the link makes.</param>
    /// <returns>The token.</returns>
    public async Task<string> CreateTokenAsync(ApprovalRequest request, string userId, ApprovalDecisionKind kind)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrEmpty(userId);

        var value = string.Join('|', request.ItemId, userId, ((int)kind).ToString(CultureInfo.InvariantCulture), request.CurrentStage.ToString(CultureInfo.InvariantCulture), Guid.NewGuid().ToString("N"));

        return _tokens.Protect(Purpose, value, TimeSpan.FromHours(await GetLinkHoursAsync()));
    }

    /// <summary>
    /// Reads a token, or returns <see langword="null"/> when it is altered, expired or not a decision link.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <returns>The link.</returns>
    public ApprovalDecisionLink Read(string token)
    {
        if (_tokens.Unprotect(Purpose, token) is not { } value || value.Split('|') is not { Length: 5 } parts)
        {
            return null;
        }

        return int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var kind)
            && Enum.IsDefined((ApprovalDecisionKind)kind)
            && int.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out var stage)
            ? new ApprovalDecisionLink(parts[0], parts[1], (ApprovalDecisionKind)kind, stage, parts[4])
            : null;
    }

    /// <summary>
    /// Returns whether a link's approval type requires the approver to be signed in to decide.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    public bool RequiresSignIn(ApprovalRequest request)
        => request is not null && _types.Find(request.SubjectKind)?.RequireSignedInDecision == true;

    /// <summary>
    /// Finds a link's request and checks the link can still decide it.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The link and its request, or why it can't decide.</returns>
    public async Task<(ApprovalDecisionLink Link, ApprovalRequest Request, string Error)> OpenAsync(string token, CancellationToken cancellationToken = default)
    {
        if (Read(token) is not { } link)
        {
            return (null, null, S["The link has expired or is not valid. Open the request to decide it."]);
        }

        if (await _requests.FindByIdAsync(link.RequestId, cancellationToken) is not { } request)
        {
            return (link, null, S["The request no longer exists."]);
        }

        if (request.UsedDecisionLinks.Contains(link.LinkId, StringComparer.Ordinal))
        {
            return (link, request, S["The link was already used."]);
        }

        if (request.Status != ApprovalStatus.Pending)
        {
            return (link, request, S["The request is already {0}.", request.Status.ToString()]);
        }

        if (request.CurrentStage != link.Stage)
        {
            return (link, request, S["The request moved to another stage since the link was sent. Open it to decide."]);
        }

        return (link, request, null);
    }

    /// <summary>
    /// Decides a request from a link, as the approver the link was made for, and spends the link.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <param name="approver">The approver the link names, signed in or loaded for the link.</param>
    /// <param name="note">The note; a rejection needs one.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The request, or why it wasn't decided.</returns>
    public async Task<ApprovalResult> DecideAsync(string token, ClaimsPrincipal approver, string note, CancellationToken cancellationToken = default)
    {
        var (link, request, error) = await OpenAsync(token, cancellationToken);

        if (error is not null)
        {
            return new ApprovalResult { Request = request, Errors = [error] };
        }

        var approverId = approver?.Identity?.IsAuthenticated == true ? approver.FindFirstValue(ClaimTypes.NameIdentifier) : null;

        if (!string.Equals(approverId, link.UserId, StringComparison.Ordinal))
        {
            return new ApprovalResult { Request = request, Errors = [S["The link was sent to someone else. Sign in as yourself and open the request."]] };
        }

        var result = await _approvals.DecideAsync(request, approver, link.Kind, note, cancellationToken);

        if (!result.Succeeded)
        {
            return result;
        }

        // The decision is committed; the link is spent on the request as it is now. A second click can't decide again
        // anyway (the request's saves are concurrency-checked and an approver decides a stage once), so a conflict here,
        // from another approver saving the request in between, only leaves the link unmarked: never an error for a
        // decision that was made.
        if (await _requests.FindCommittedAsync(request, cancellationToken) is { } current)
        {
            current.UsedDecisionLinks.Add(link.LinkId);
            await _requests.UpdateAsync(current, cancellationToken: cancellationToken);

            try
            {
                await _committer.CommitAsync(cancellationToken);
            }
            catch (global::YesSql.ConcurrencyException)
            {
            }
        }

        return result;
    }

    private async Task<int> GetLinkHoursAsync()
    {
        if (_services.GetService<ISiteService>() is not { } siteService)
        {
            return ApprovalsSettings.DefaultDecisionLinkHours;
        }

        var hours = (await siteService.GetSettingsAsync<ApprovalsSettings>()).DecisionLinkHours;

        return hours is >= 1 and <= 720 ? hours : ApprovalsSettings.DefaultDecisionLinkHours;
    }
}
