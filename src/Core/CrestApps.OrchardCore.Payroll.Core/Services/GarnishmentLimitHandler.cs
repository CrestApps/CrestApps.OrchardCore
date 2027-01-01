using System.ComponentModel.DataAnnotations;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Payroll.Models;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// Stamps the limits of garnishment orders and checks them: one of a kind on any day, percents of 0 to 100.
/// </summary>
public sealed class GarnishmentLimitHandler : CatalogEntryHandlerBase<GarnishmentLimit>
{
    private readonly GarnishmentLimitStore _store;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="GarnishmentLimitHandler"/> class.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public GarnishmentLimitHandler(GarnishmentLimitStore store, IClock clock, IStringLocalizer<GarnishmentLimitHandler> stringLocalizer)
    {
        _store = store;
        _clock = clock;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override Task InitializingAsync(InitializingContext<GarnishmentLimit> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override Task InitializedAsync(InitializedContext<GarnishmentLimit> context, CancellationToken cancellationToken = default)
    {
        context.Model.CreatedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override Task UpdatingAsync(UpdatingContext<GarnishmentLimit> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);
        context.Model.ModifiedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override async Task ValidatingAsync(ValidatingContext<GarnishmentLimit> context, CancellationToken cancellationToken = default)
    {
        var limit = context.Model;

        if (new[] { limit.LimitPercent, limit.LimitPercentWithDependents, limit.ArrearsPoints }.Any(percent => percent is < 0 or > 100)
            || limit.PercentFor(otherDependents: false, arrearsOver12Weeks: true) > 100)
        {
            context.Result.Fail(new ValidationResult(S["A percent is from 0 to 100."], [nameof(GarnishmentLimit.LimitPercent)]));
        }

        if (limit.Type == GarnishmentType.Support && limit.LimitPercent is null)
        {
            context.Result.Fail(new ValidationResult(S["Enter the most support orders may take."], [nameof(GarnishmentLimit.LimitPercent)]));
        }

        if (limit.ProtectedWeeklyAmount is < 0)
        {
            context.Result.Fail(new ValidationResult(S["An amount is zero or more."], [nameof(GarnishmentLimit.ProtectedWeeklyAmount)]));
        }

        if (limit.Priority < 1)
        {
            context.Result.Fail(new ValidationResult(S["Enter the order of withholding, 1 or more."], [nameof(GarnishmentLimit.Priority)]));
        }

        if (limit.LastDay < limit.FirstDay)
        {
            context.Result.Fail(new ValidationResult(S["The last day is before the first day."], [nameof(GarnishmentLimit.LastDay)]));
        }
        else if ((await _store.GetAllAsync(cancellationToken)).Any(other => other.ItemId != limit.ItemId
            && other.Type == limit.Type
            && (other.LastDay is null || limit.FirstDay is null || other.LastDay >= limit.FirstDay)
            && (limit.LastDay is null || other.FirstDay is null || limit.LastDay >= other.FirstDay)))
        {
            context.Result.Fail(new ValidationResult(S["Another limit of this kind is in effect on some of these days. Give it a last day first."], [nameof(GarnishmentLimit.FirstDay)]));
        }
    }
}
