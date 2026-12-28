using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using OrchardCore.Jobs;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Agent.Jobs.Access;

/// <summary>
/// Checks what <b>Run now</b> on the Jobs page checks: the permission to manage the jobs, and the one the job asks for
/// besides it, such as the permission to execute workflows for a job that starts them.
/// </summary>
internal sealed class RunJobPolicy : AIToolRecordPolicy<JobDescriptor>
{
    private readonly JobOptions _jobOptions;

    /// <summary>
    /// Initializes a new instance of the <see cref="RunJobPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="jobOptions">The registered jobs.</param>
    public RunJobPolicy(
        IAuthorizationService authorizationService,
        IOptions<JobOptions> jobOptions)
        : base(authorizationService)
    {
        _jobOptions = jobOptions.Value;
    }

    /// <inheritdoc/>
    public override Permission Permission => OrchardCorePermissions.ManageJobs;

    /// <inheritdoc/>
    protected override ValueTask<JobDescriptor> FindAsync(AIToolAccessContext context, CancellationToken cancellationToken)
        => ValueTask.FromResult(context.Arguments.TryGetFirstString("name", out var name)
            ? _jobOptions.Find(name.Trim())
            : null);

    /// <inheritdoc/>
    protected override Task<bool> IsAuthorizedAsync(AIToolAccessContext context, JobDescriptor record)
        => JobToolSupport.CanManageAsync(AuthorizationService, context.User, record);

    /// <inheritdoc/>
    protected override string GetRefusal(AIToolAccessContext context)
        => context.Arguments.TryGetFirstString("name", out var name)
            ? $"Nothing was run: the current user may run no job named '{name}'. Call listJobs to see the technical names."
            : "Nothing was run: give the technical name of the job, from listJobs.";
}
