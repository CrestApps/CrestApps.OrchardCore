using System.Security.Claims;
using CrestApps.OrchardCore.Records;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Resources.Workflows;

/// <summary>
/// Links two records with a kind. Linking them again keeps the one link.
/// </summary>
public sealed class LinkRecordsTask : RecordLinkTaskActivity<LinkRecordsTask>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="LinkRecordsTask"/> class.
    /// </summary>
    /// <param name="links">The record link service.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="expressionEvaluator">The expression evaluator.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public LinkRecordsTask(
        IRecordLinkService links,
        IHttpContextAccessor httpContextAccessor,
        IWorkflowExpressionEvaluator expressionEvaluator,
        IStringLocalizer<LinkRecordsTask> stringLocalizer)
        : base(links, httpContextAccessor, expressionEvaluator, stringLocalizer)
    {
    }

    /// <inheritdoc />
    public override LocalizedString DisplayText => S["Link Records"];

    /// <inheritdoc />
    protected override Task<RecordLinkResult> RunAsync(IRecordLinkService links, RecordRef from, RecordRef to, string kind, ClaimsPrincipal user)
        => links.LinkAsync(from, to, kind, user);
}
