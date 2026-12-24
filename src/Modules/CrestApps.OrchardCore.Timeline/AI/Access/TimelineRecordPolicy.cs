using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.Timeline.Models;
using CrestApps.OrchardCore.Timeline.Services;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Admin;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Timeline.AI.Access;

/// <summary>
/// Checks what the timeline card checks on the record a call names. The module of each kind of record says who reads its
/// internal entries and who adds notes, so no permission answers it for every record.
/// </summary>
internal sealed class TimelineRecordPolicy : AIToolPermissionPolicy
{
    private readonly ITimelineAccessService _access;

    /// <summary>
    /// Initializes a new instance of the <see cref="TimelineRecordPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="access">The service that tells who may read and write a record's timeline.</param>
    public TimelineRecordPolicy(
        IAuthorizationService authorizationService,
        ITimelineAccessService access)
        : base(authorizationService)
    {
        _access = access;
    }

    /// <summary>
    /// Gets the permission to use the admin, where the timelines are. It decides who may pick the tool; each call is
    /// checked on its record.
    /// </summary>
    public override Permission Permission => AdminPermissions.AccessAdminPanel;

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var lookup = await TimelineAIToolBase.FindRecordAsync(context.Arguments, context.Services, context.User, cancellationToken);

        // Without a record the tool only asks for one, or names the records of the search the user may choose from.
        if (!lookup.IsFound)
        {
            return AIToolAccessDecision.Allow();
        }

        if (context.ToolName == AddTimelineNoteTool.TheName)
        {
            return await _access.CanAddAsync(context.User, lookup.Record, TimelineConstants.Kinds.Note, TimelineVisibility.Internal, cancellationToken)
                ? AIToolAccessDecision.Allow()
                : AIToolAccessDecision.Refuse("The current user has no such record that they may add a note to. A ticket takes notes through addTicketReply with internal set to true.");
        }

        // The tool returns internal entries too. The right to read those is the staff's right to the whole timeline: many
        // kinds of records have no public entries at all.
        return await _access.CanViewAsync(context.User, lookup.Record, TimelineVisibility.Internal, cancellationToken)
            ? AIToolAccessDecision.Allow()
            : AIToolAccessDecision.Refuse("The current user has no such record whose timeline they may read.");
    }
}
