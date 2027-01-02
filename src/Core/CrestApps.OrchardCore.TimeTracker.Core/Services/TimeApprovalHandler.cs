using System.ComponentModel.DataAnnotations;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.TimeTracker.Models;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.TimeTracker.Core.Services;

/// <summary>
/// Applies the JSON a recipe or deployment plan gives, stamps when a time approval is made and changed, and refuses one
/// without a person or a period.
/// </summary>
public sealed class TimeApprovalHandler : CatalogEntryHandlerBase<TimeApproval>
{
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="TimeApprovalHandler"/> class.
    /// </summary>
    /// <param name="clock">The clock.</param>
    public TimeApprovalHandler(IClock clock)
    {
        _clock = clock;
    }

    /// <inheritdoc/>
    public override Task InitializingAsync(InitializingContext<TimeApproval> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override Task InitializedAsync(InitializedContext<TimeApproval> context, CancellationToken cancellationToken = default)
    {
        context.Model.CreatedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override Task UpdatingAsync(UpdatingContext<TimeApproval> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);
        context.Model.ModifiedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override Task ValidatingAsync(ValidatingContext<TimeApproval> context, CancellationToken cancellationToken = default)
    {
        var approval = context.Model;

        if (string.IsNullOrEmpty(approval.UserId))
        {
            context.Result.Fail(new ValidationResult("A time approval needs its person.", [nameof(TimeApproval.UserId)]));
        }

        if (approval.PeriodEnd < approval.PeriodStart || approval.PeriodEndUtc <= approval.PeriodStartUtc)
        {
            context.Result.Fail(new ValidationResult("A time approval's period must end after it starts.", [nameof(TimeApproval.PeriodEnd)]));
        }

        return Task.CompletedTask;
    }
}
