using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Core.ServiceIdentity;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.AI.Drivers;

/// <summary>
/// Remembers, before the other editors of a profile run, what workflows run when they run the profile.
/// </summary>
public sealed class AIProfileWorkflowWorkSnapshotDisplayDriver : DisplayDriver<AIProfile>
{
    /// <summary>
    /// The kind of work this driver remembers.
    /// </summary>
    public const string WorkKind = "workflow";

    /// <summary>
    /// The kind under which this driver remembers whether the profile was an always-available agent.
    /// </summary>
    public const string AlwaysAvailableKind = "workflow-always-available";

    /// <summary>
    /// The kind under which this driver remembers whether the profile was an agent.
    /// </summary>
    public const string AgentKind = "workflow-agent";

    private readonly AIServiceIdentityWorkSnapshots _snapshots;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIProfileWorkflowWorkSnapshotDisplayDriver"/> class.
    /// </summary>
    /// <param name="snapshots">The work remembered in this request.</param>
    public AIProfileWorkflowWorkSnapshotDisplayDriver(AIServiceIdentityWorkSnapshots snapshots)
    {
        _snapshots = snapshots;
    }

    /// <inheritdoc/>
    public override Task<IDisplayResult> UpdateAsync(AIProfile profile, UpdateEditorContext context)
    {
        if (!context.IsNew)
        {
            _snapshots.Remember(profile, AIServiceIdentityWork.GetProfileWork(profile), WorkKind);
            _snapshots.Remember(profile, AIServiceIdentityWorkflowProfileAccessCheck.IsAlwaysAvailable(profile) ? bool.TrueString : bool.FalseString, AlwaysAvailableKind);
            _snapshots.Remember(profile, AIServiceIdentityWorkflowProfileAccessCheck.IsAgent(profile) ? bool.TrueString : bool.FalseString, AgentKind);
        }

        return Task.FromResult<IDisplayResult>(null);
    }
}

/// <summary>
/// Refuses, after the other editors of a profile ran, a change of what the profile does while work that runs as a role
/// the editor may not choose reaches it: a workflow AI task that runs it or invokes it as an agent, or, for an
/// always-available agent, any workflow or post-session task that runs as such a role. A new profile is checked too,
/// because a new always-available agent is offered to that work at once.
/// </summary>
public sealed class AIProfileWorkflowWorkCheckDisplayDriver : DisplayDriver<AIProfile>
{
    private readonly AIServiceIdentityWorkSnapshots _snapshots;
    private readonly IServiceProvider _services;
    private readonly IHttpContextAccessor _httpContextAccessor;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIProfileWorkflowWorkCheckDisplayDriver"/> class.
    /// </summary>
    /// <param name="snapshots">The work remembered in this request.</param>
    /// <param name="services">The services, for the workflow store.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIProfileWorkflowWorkCheckDisplayDriver(
        AIServiceIdentityWorkSnapshots snapshots,
        IServiceProvider services,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<AIProfileWorkflowWorkCheckDisplayDriver> stringLocalizer)
    {
        _snapshots = snapshots;
        _services = services;
        _httpContextAccessor = httpContextAccessor;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(AIProfile profile, UpdateEditorContext context)
    {
        if (!context.IsNew && !_snapshots.HasChanged(profile, AIServiceIdentityWork.GetProfileWork(profile), AIProfileWorkflowWorkSnapshotDisplayDriver.WorkKind))
        {
            return null;
        }

        var wasAgent = _snapshots.GetRemembered(profile, AIProfileWorkflowWorkSnapshotDisplayDriver.AgentKind) == bool.TrueString;
        var wasAlwaysAvailable = _snapshots.GetRemembered(profile, AIProfileWorkflowWorkSnapshotDisplayDriver.AlwaysAvailableKind) == bool.TrueString;
        var locking = await new AIServiceIdentityWorkflowProfileAccessCheck(_services).GetLockingWorkAsync(
            profile,
            wasAgent || AIServiceIdentityWorkflowProfileAccessCheck.IsAgent(profile),
            wasAlwaysAvailable || AIServiceIdentityWorkflowProfileAccessCheck.IsAlwaysAvailable(profile),
            _httpContextAccessor.HttpContext?.User);

        if (locking.Count > 0)
        {
            context.Updater.ModelState.AddModelError(Prefix, string.Empty, context.IsNew
                ? S["Work that runs as a role you may not choose would use this new profile: {0}. You can't create it as an always-available agent, or under a name that work already calls, until that work runs as a visitor or as a role you may choose.", string.Join(", ", locking)]
                : S["Work that runs as a role you may not choose uses this profile: {0}. You can't change its tools, agents, connections, instructions or deployments until that work runs as a visitor or as a role you may choose.", string.Join(", ", locking)]);
        }

        return null;
    }
}
