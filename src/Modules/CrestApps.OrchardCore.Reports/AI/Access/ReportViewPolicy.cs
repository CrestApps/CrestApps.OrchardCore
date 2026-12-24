using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Reports.Designer.Models;
using CrestApps.OrchardCore.Reports.Designer.Services;
using Microsoft.AspNetCore.Authorization;

namespace CrestApps.OrchardCore.Reports.AI.Access;

/// <summary>
/// Checks the permission to change the report view a call names, also to read it, because its query comes with it.
/// Listing the views needs the permission to build reports, as the Report Views page does.
/// </summary>
internal sealed class ReportViewPolicy : ReportBuilderRecordPolicy<ReportView>
{
    private readonly ReportDesignService _designService;

    /// <summary>
    /// Initializes a new instance of the <see cref="ReportViewPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="designService">The report views.</param>
    public ReportViewPolicy(
        IAuthorizationService authorizationService,
        ReportDesignService designService)
        : base(authorizationService)
    {
        _designService = designService;
    }

    /// <inheritdoc/>
    protected override Task<ReportView> LoadAsync(string id)
    {
        return _designService.FindViewAsync(id);
    }

    /// <inheritdoc/>
    protected override string GetRefusal(AIToolAccessContext context)
    {
        return ReadId(context) is { } id
            ? $"The current user may not read or change the query of a report view with the ID '{id}'. Use listReportViews without an ID to find the right one."
            : "The current user may not build reports or report views.";
    }
}
