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
        }

        return Task.FromResult<IDisplayResult>(null);
    }
}

/// <summary>
/// Refuses, after the other editors of a profile ran, a change of what the profile does while a workflow runs it as a
/// role the editor may not choose.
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
        if (context.IsNew || !_snapshots.HasChanged(profile, AIServiceIdentityWork.GetProfileWork(profile), AIProfileWorkflowWorkSnapshotDisplayDriver.WorkKind))
        {
            return null;
        }

        var locking = await new AIServiceIdentityWorkflowProfileAccessCheck(_services).GetLockingWorkflowsAsync(profile.ItemId, _httpContextAccessor.HttpContext?.User);

        if (locking.Count > 0)
        {
            context.Updater.ModelState.AddModelError(Prefix, string.Empty, S["Workflows run this profile as a role you may not choose: {0}. You can't change its tools, agents, connections, instructions or deployments until their AI tasks run as a visitor or as a role you may choose.", string.Join(", ", locking)]);
        }

        return null;
    }
}
