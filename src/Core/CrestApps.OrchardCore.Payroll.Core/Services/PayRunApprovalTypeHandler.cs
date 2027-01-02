using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using CrestApps.Core;
using CrestApps.Core.Data.YesSql.Indexes;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.Numbering;
using CrestApps.OrchardCore.Payroll.Core.Calculation;
using CrestApps.OrchardCore.Payroll.Core.Indexes;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.SourceAccess;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.YesSql.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Settings;
using YesSql;
using YesSql.Indexes;
using YesSql.Services;
using YesSql.Sql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// The Pay run approval type: the approvers of the run's employer decide every stage too, a decision about a run that
/// changed since approval was asked is refused, and the outcome moves the run on.
/// </summary>
public sealed class PayRunApprovalTypeHandler : ApprovalTypeHandlerBase
{
    private readonly IServiceProvider _services;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="PayRunApprovalTypeHandler"/> class.
    /// </summary>
    /// <param name="services">The services, to reach the pay runs when a request or a decision comes.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public PayRunApprovalTypeHandler(IServiceProvider services, IStringLocalizer<PayRunApprovalTypeHandler> stringLocalizer)
    {
        _services = services;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    /// <remarks>
    /// A request of Payroll's own pay run policy takes its separation of duties from
    /// <see cref="PayrollSettings.AllowPreparerToApprove"/> as the settings are when the run is submitted, however the
    /// setting was written: on its page, by a recipe or a deployment, or by code.
    /// </remarks>
    public override async Task RequestingAsync(ApprovalRequestingContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        // The policy names who approves for every employer; the approvers of this employer only may decide too.
        if (!string.IsNullOrEmpty(context.Request.AccessScope))
        {
            context.AddApprover(new ApproverRule
            {
                Kind = ApproverRuleKinds.Permission,
                Value = PayrollPermissionTemplates.For(PayrollPermissions.ApprovePayRuns, context.Request.AccessScope).Name,
            });
        }

        if (string.Equals(context.Submission?.Policy, PayrollConstants.PayRunApprovalPolicy, StringComparison.Ordinal))
        {
            var allow = _services.GetService<ISiteService>() is { } site
                && (await site.GetSettingsAsync<PayrollSettings>())?.AllowPreparerToApprove == true;

            context.Request.AllowRequesterToApprove = allow;
            context.Request.AllowSubjectToDecide = allow;
        }
    }

    /// <inheritdoc />
    /// <remarks>A pay run policy can be limited to one employer.</remarks>
    public override async Task<IReadOnlyList<ApprovalScope>> GetScopesAsync(CancellationToken cancellationToken = default)
        => [.. (await _services.GetRequiredService<IEmployerManager>().GetAllAsync(cancellationToken))
            .OrderBy(employer => employer.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(employer => new ApprovalScope(employer.ItemId, employer.Name))];

    /// <inheritdoc />
    public override async Task DecidingAsync(ApprovalDecidingContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Kind == ApprovalDecisionKind.Approve
            && await _services.GetRequiredService<PayRunStore>().FindByIdAsync(context.Request.SubjectId, cancellationToken) is { } run
            && !string.Equals(run.Version, context.Request.SubjectVersion, StringComparison.Ordinal))
        {
            context.Refuse(S["The pay run changed after approval was asked. Submit it again."]);
        }
    }

    /// <inheritdoc />
    public override Task ApprovedAsync(ApprovalRequest request, CancellationToken cancellationToken = default)
        => ClosedAsync(request, cancellationToken);

    /// <inheritdoc />
    public override Task RejectedAsync(ApprovalRequest request, CancellationToken cancellationToken = default)
        => ClosedAsync(request, cancellationToken);

    /// <inheritdoc />
    public override Task CanceledAsync(ApprovalRequest request, CancellationToken cancellationToken = default)
        => ClosedAsync(request, cancellationToken);

    private Task ClosedAsync(ApprovalRequest request, CancellationToken cancellationToken)
        => _services.GetRequiredService<DefaultPayRunService>().ApprovalClosedAsync(request, cancellationToken);
}
