using System.Security.Claims;
using CrestApps.OrchardCore.Records;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Resources.Workflows;

/// <summary>
/// Removes the link between two records with a kind, made in either direction.
/// </summary>
public sealed class UnlinkRecordsTask : RecordLinkTaskActivity<UnlinkRecordsTask>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="UnlinkRecordsTask"/> class.
    /// </summary>
    /// <param name="links">The record link service.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="expressionEvaluator">The expression evaluator.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public UnlinkRecordsTask(
        IRecordLinkService links,
        IHttpContextAccessor httpContextAccessor,
        IWorkflowExpressionEvaluator expressionEvaluator,
        IStringLocalizer<UnlinkRecordsTask> stringLocalizer)
        : base(links, httpContextAccessor, expressionEvaluator, stringLocalizer)
    {
    }

    /// <inheritdoc />
    public override LocalizedString DisplayText => S["Unlink Records"];

    /// <inheritdoc />
    protected override Task<RecordLinkResult> RunAsync(IRecordLinkService links, RecordRef from, RecordRef to, string kind, ClaimsPrincipal user)
        => links.UnlinkAsync(from, to, kind, user);
}
