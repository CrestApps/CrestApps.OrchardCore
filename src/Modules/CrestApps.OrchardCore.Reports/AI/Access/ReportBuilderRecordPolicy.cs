using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.Reports.Designer;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Reports.AI.Access;

/// <summary>
/// The base of the policies that check the permission to change a record of the Report Builder, as its designer does. The
/// people who build reports hold it on their own records. A call that names no record, such as one that saves a new one,
/// needs the permission to build reports.
/// </summary>
/// <typeparam name="TRecord">The type of the record.</typeparam>
internal abstract class ReportBuilderRecordPolicy<TRecord> : AIToolRecordPolicy<TRecord>
    where TRecord : class
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ReportBuilderRecordPolicy{TRecord}"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    protected ReportBuilderRecordPolicy(IAuthorizationService authorizationService)
        : base(authorizationService)
    {
    }

    /// <inheritdoc/>
    public sealed override Permission Permission => ReportDesignerPermissions.ManageAllReportDesigns;

    /// <summary>
    /// Determines whether a user may pick the tool: they may build reports.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns><see langword="true"/> when the user may pick the tool.</returns>
    public sealed override Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        return AuthorizationService.AuthorizeAsync(user, ReportDesignerPermissions.ManageOwnReportDesigns);
    }

    /// <summary>
    /// Loads a record.
    /// </summary>
    /// <param name="id">The ID the call names.</param>
    /// <returns>The record, or <see langword="null"/> when there is none.</returns>
    protected abstract Task<TRecord> LoadAsync(string id);

    /// <inheritdoc/>
    protected sealed override async ValueTask<TRecord> FindAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        return ReadId(context) is { } id && !WasChanged(context, id)
            ? await LoadAsync(id)
            : null;
    }

    /// <summary>
    /// Determines whether the call may run without a record: the caller may build reports and the call names none, or the
    /// call names a record that was changed earlier in the same message.
    /// </summary>
    /// <remarks>
    /// The second case is a deliberate exception to the rule that a named record is never let through unchecked. The
    /// catalogs are refreshed when the scope ends, so a record saved earlier in the message can't be read yet. Only a change
    /// that was allowed puts an ID on that list, and every tool with this policy answers that the record was changed before
    /// it loads anything. A refusal would tell the model that the record it just saved does not exist.
    /// </remarks>
    /// <param name="context">The call.</param>
    /// <returns><see langword="true"/> when the call may run without a record.</returns>
    protected sealed override async Task<bool> CanRunWithoutRecordAsync(AIToolAccessContext context)
    {
        return ReadId(context) is { } id
            ? WasChanged(context, id)
            : await CanOfferAsync(context.User);
    }

    /// <summary>
    /// Reads the ID of the record the call names.
    /// </summary>
    /// <param name="context">The call.</param>
    /// <returns>The ID, or <see langword="null"/> when the call names none.</returns>
    protected static string ReadId(AIToolAccessContext context)
    {
        return ReportsAIToolBase.ReadString(context.Arguments, "id");
    }

    private static bool WasChanged(AIToolAccessContext context, string id)
    {
        return ReportToolScopeChanges.Get(context.Services).WasChanged(id);
    }
}
