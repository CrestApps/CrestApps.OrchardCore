using System.ComponentModel.DataAnnotations;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Payroll.Models;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// Checks deposits: an employer, a jurisdiction, a period, an amount above zero and the day it was paid.
/// </summary>
public sealed class TaxDepositHandler : CatalogEntryHandlerBase<TaxDeposit>
{
    private readonly IClock _clock;

    // Deposits recorded with a day to come before that was refused, imported again as they are.
    private readonly HashSet<TaxDeposit> _unchangedDays = new(ReferenceEqualityComparer.Instance);

    internal readonly IStringLocalizer S;

    /// <summary>Initializes a new instance of the <see cref="TaxDepositHandler"/> class.</summary>
    /// <param name="clock">The clock.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TaxDepositHandler(IClock clock, IStringLocalizer<TaxDepositHandler> stringLocalizer)
    {
        _clock = clock;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override Task InitializingAsync(InitializingContext<TaxDeposit> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override Task InitializedAsync(InitializedContext<TaxDeposit> context, CancellationToken cancellationToken = default)
    {
        context.Model.CreatedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override Task UpdatingAsync(UpdatingContext<TaxDeposit> context, CancellationToken cancellationToken = default)
    {
        var paidOn = context.Model.PaidOn;

        CatalogDeploymentSerializer.Populate(context.Model, context.Data);

        if (context.Data is not null && context.Model.PaidOn == paidOn)
        {
            _unchangedDays.Add(context.Model);
        }
        else
        {
            _unchangedDays.Remove(context.Model);
        }

        context.Model.ModifiedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override Task ValidatingAsync(ValidatingContext<TaxDeposit> context, CancellationToken cancellationToken = default)
    {
        var deposit = context.Model;

        if (string.IsNullOrEmpty(deposit.EmployerId) || string.IsNullOrEmpty(deposit.Jurisdiction))
        {
            context.Result.Fail(new ValidationResult(S["A deposit is of an employer's taxes to a jurisdiction."], [nameof(TaxDeposit.Jurisdiction)]));
        }

        if (deposit.PeriodStart == default || deposit.PeriodEnd < deposit.PeriodStart)
        {
            context.Result.Fail(new ValidationResult(S["Give the period the deposit pays."], [nameof(TaxDeposit.PeriodStart)]));
        }

        if (deposit.Amount <= 0)
        {
            context.Result.Fail(new ValidationResult(S["The amount is more than zero."], [nameof(TaxDeposit.Amount)]));
        }

        if (deposit.PaidOn == default)
        {
            context.Result.Fail(new ValidationResult(S["Give the day the deposit was made."], [nameof(TaxDeposit.PaidOn)]));
        }

        // Counted before it is made, the taxes would look paid. A day more leaves room for a site whose day is ahead of UTC's.
        if (!_unchangedDays.Contains(deposit) && deposit.PaidOn > DateOnly.FromDateTime(_clock.UtcNow).AddDays(1))
        {
            context.Result.Fail(new ValidationResult(S["'Paid on' is a day to come. Record the deposit once it is made."], [nameof(TaxDeposit.PaidOn)]));
        }

        return Task.CompletedTask;
    }
}
