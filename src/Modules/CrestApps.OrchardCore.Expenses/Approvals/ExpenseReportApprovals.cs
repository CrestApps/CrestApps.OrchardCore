using System.Globalization;
using System.Security.Claims;
using CrestApps.OrchardCore.Approvals;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.Expenses.Core.Services;
using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.Expenses.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Expenses.Approvals;

/// <summary>
/// The <c>ExpenseReport</c> approval type (plan M14 D rule 1): who sees a request is who sees the report; the report's own
/// person never decides it; a report with an expense outside policy gets a last stage decided by someone with
/// <see cref="ExpensesPermissions.ApproveExpensePolicyExceptions"/>. Approving the last stage approves the report,
/// rejecting any stage rejects it, and withdrawing the request returns the report to a draft; the hooks run in the
/// request's unit of work, so the report moves after it is saved, in its own.
/// </summary>
internal sealed class ExpenseReportApprovalTypeHandler : ApprovalTypeHandlerBase
{
    private readonly ExpenseReportStore _reports;
    private readonly IExpenseAccessService _access;

    internal readonly IStringLocalizer S;

    public ExpenseReportApprovalTypeHandler(ExpenseReportStore reports, IExpenseAccessService access, IStringLocalizer<ExpenseReportApprovalTypeHandler> stringLocalizer)
    {
        _reports = reports;
        _access = access;
        S = stringLocalizer;
    }

    public override async Task RequestingAsync(ApprovalRequestingContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (await _reports.FindByIdAsync(context.Request.SubjectId, cancellationToken) is not { } report)
        {
            context.Refuse(S["The expense report wasn't found."]);

            return;
        }

        if (report.Status != ExpenseReportStatus.Submitted)
        {
            context.Refuse(S["Only a submitted expense report can be approved."]);

            return;
        }

        // The person the report is about is its subject: Approvals keeps them from deciding it.
        if (!string.IsNullOrEmpty(report.UserId) && !context.Request.SubjectUserIds.Contains(report.UserId))
        {
            context.Request.SubjectUserIds.Add(report.UserId);
        }

        if (!report.HasPolicyExceptions)
        {
            return;
        }

        // The policy's own stages first, as a request made before stages had them, then the exception stage.
        if (context.Request.Stages is not { Count: > 0 })
        {
            context.Request.Stages = [.. context.Request.GetStages().Select(stage => stage.Clone())];
        }

        context.Request.Stages.Add(new ApprovalStage
        {
            Title = S["Policy exceptions"],
            RequiredApprovals = 1,
            Approvers =
            [
                new ApproverRule { Kind = ApproverRuleKinds.Permission, Value = ExpensesPermissions.ApproveExpensePolicyExceptions.Name },
            ],
        });
    }

    public override async Task<bool> CanAccessAsync(ApprovalRequest request, ClaimsPrincipal user, CancellationToken cancellationToken = default)
        => request is not null
            && await _reports.FindByIdAsync(request.SubjectId, cancellationToken) is { } report
            && !string.Equals(report.UserId, user?.FindFirstValue(ClaimTypes.NameIdentifier), StringComparison.Ordinal)
            && await _access.CanViewAsync(user, report, cancellationToken);

    public override Task<string> GetSubjectUrlAsync(ApprovalRequest request, CancellationToken cancellationToken = default)
        => Task.FromResult(request is null ? null : $"~/Admin/expenses/report/{request.SubjectId}");

    // A request made without a version, as the workflow Request approval task makes it, is about the submission as it is, so
    // it never replaces the one that waits, which would return the report to a draft.
    public override async Task<string> GetSubjectVersionAsync(ApprovalSubmission submission, CancellationToken cancellationToken = default)
        => await _reports.FindByIdAsync(submission.SubjectId.Trim(), cancellationToken) is { } report
            ? VersionOf(report)
            : null;

    public override Task ApprovedAsync(ApprovalRequest request, CancellationToken cancellationToken = default)
        => DecideLaterAsync(request, approve: true);

    public override Task RejectedAsync(ApprovalRequest request, CancellationToken cancellationToken = default)
        => DecideLaterAsync(request, approve: false);

    // A request is also canceled when a newer submission replaces it, or after its report was decided: the service only
    // withdraws the submission this request was about, while it still waits. A request made before requests of this type had
    // a version is about the submission that waits.
    public override Task CanceledAsync(ApprovalRequest request, CancellationToken cancellationToken = default)
    {
        var submittedUtc = ParseVersion(request.SubjectVersion);

        if (submittedUtc is null && !string.IsNullOrEmpty(request.SubjectVersion))
        {
            return Task.CompletedTask;
        }

        var reportId = request.SubjectId;

        ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IExpenseReportService>().WithdrawAsync(reportId, submittedUtc));

        return Task.CompletedTask;
    }

    /// <summary>
    /// The version of a report a request is about: when it was submitted, to the second, as the report is stored.
    /// </summary>
    internal static string VersionOf(ExpenseReport report)
        => report.SubmittedUtc is { } submitted ? (submitted.Ticks - (submitted.Ticks % TimeSpan.TicksPerSecond)).ToString(CultureInfo.InvariantCulture) : null;

    /// <summary>
    /// Reads back what <see cref="VersionOf"/> wrote, or <see langword="null"/> when it is something else.
    /// </summary>
    internal static DateTime? ParseVersion(string version)
        => long.TryParse(version, NumberStyles.None, CultureInfo.InvariantCulture, out var ticks) && ticks <= DateTime.MaxValue.Ticks
            ? new DateTime(ticks, DateTimeKind.Utc)
            : null;

    private static Task DecideLaterAsync(ApprovalRequest request, bool approve)
    {
        var reportId = request.SubjectId;
        var decision = request.Decisions.Count > 0 ? request.Decisions[^1] : null;
        var decidedBy = decision?.UserName;
        var note = decision?.Note;

        ShellScope.AddDeferredTask(async scope =>
        {
            var service = scope.ServiceProvider.GetRequiredService<IExpenseReportService>();

            if (approve)
            {
                await service.ApproveAsync(reportId, decidedBy);
            }
            else
            {
                await service.RejectAsync(reportId, decidedBy, note);
            }
        });

        return Task.CompletedTask;
    }
}

/// <summary>
/// Asks Approvals for a decision when a report is submitted, and withdraws a request still pending when the report is
/// decided on its own page. Without a matching policy, someone with <see cref="ExpensesPermissions.ApproveExpenses"/>
/// decides it on the report's page.
/// </summary>
internal sealed class ExpenseReportApprovalRequestObserver : IExpenseObserver
{
    private readonly IApprovalService _approvals;
    private readonly IApprovalRequestManager _requests;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ILogger _logger;

    public ExpenseReportApprovalRequestObserver(IApprovalService approvals, IApprovalRequestManager requests, IHttpContextAccessor httpContextAccessor, ILogger<ExpenseReportApprovalRequestObserver> logger)
    {
        _approvals = approvals;
        _requests = requests;
        _httpContextAccessor = httpContextAccessor;
        _logger = logger;
    }

    public async Task OnSubmittedAsync(ExpenseReport report, CancellationToken cancellationToken = default)
    {
        var result = await _approvals.RequestAsync(new ApprovalSubmission
        {
            SubjectKind = ExpensesConstants.ApprovalTypes.ExpenseReport,
            SubjectId = report.ItemId,
            SubjectUrl = $"~/Admin/expenses/report/{report.ItemId}",
            SubjectUserIds = string.IsNullOrEmpty(report.UserId) ? [] : [report.UserId],
            SubjectStaffMemberId = report.StaffMemberId,
            Title = $"{report.Number} {report.Title} ({report.UserName})",
            Amount = report.Total,
            Currency = report.Currency,
            SubjectVersion = ExpenseReportApprovalTypeHandler.VersionOf(report),
        }, _httpContextAccessor.HttpContext?.User ?? new ClaimsPrincipal(), cancellationToken);

        if (!result.Succeeded && _logger.IsEnabled(LogLevel.Information))
        {
            _logger.LogInformation("No approval request was made for the expense report {ReportId}: {Errors}. Someone with the Approve expenses permission can decide it on the report's page.", report.ItemId, string.Join(" ", result.Errors));
        }
    }

    public Task OnApprovedAsync(ExpenseReport report, CancellationToken cancellationToken = default)
        => WithdrawAsync(report, cancellationToken);

    public Task OnRejectedAsync(ExpenseReport report, CancellationToken cancellationToken = default)
        => WithdrawAsync(report, cancellationToken);

    // A report decided on its own page no longer waits in anyone's approvals.
    private async Task WithdrawAsync(ExpenseReport report, CancellationToken cancellationToken)
    {
        if (await _requests.FindPendingAsync(ExpensesConstants.ApprovalTypes.ExpenseReport, report.ItemId, cancellationToken: cancellationToken) is { } pending)
        {
            await _approvals.CancelAsync(pending, "Decided on the expense report's page.", cancellationToken);
        }
    }
}

/// <summary>
/// Registers the <c>ExpenseReport</c> approval type when Approvals is on.
/// </summary>
[RequireFeatures(ApprovalsConstants.Features.Approvals)]
public sealed class ApprovalsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddApprovalType<ExpenseReportApprovalTypeHandler>(ExpensesConstants.ApprovalTypes.ExpenseReport, type =>
        {
            type.DisplayName = LocalizationSource.Create<ExpenseReportApprovalTypeHandler>("Expense report");
            type.Description = LocalizationSource.Create<ExpenseReportApprovalTypeHandler>("A person's expense report, approved before it is reimbursed and billed. A report with an expense outside policy needs one more approval, by someone who may approve policy exceptions.");
            type.Conditions = ApprovalConditions.Amount;
            // The type moves money, so an e-mailed decision link asks the approver to sign in: a forwarded e-mail is not enough.
            type.RequireSignedInDecision = true;
        });
        services.AddExpenseObserver<ExpenseReportApprovalRequestObserver>();
    }
}
