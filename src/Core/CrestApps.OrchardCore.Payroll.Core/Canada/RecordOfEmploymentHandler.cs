using System.ComponentModel.DataAnnotations;
using CrestApps.Core.Data.YesSql.Indexes;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.YesSql.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;
using YesSql;
using YesSql.Indexes;
using YesSql.Services;
using YesSql.Sql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Payroll.Core.Canada;

/// <summary>
/// Stamps records of employment and checks them. An import never changes an issued record.
/// </summary>
public sealed class RecordOfEmploymentHandler : CatalogEntryHandlerBase<RecordOfEmployment>
{
    private readonly IClock _clock;
    private readonly IPayProfileManager _profiles;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="RecordOfEmploymentHandler"/> class.
    /// </summary>
    /// <param name="clock">The clock.</param>
    /// <param name="profiles">The pay profiles.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public RecordOfEmploymentHandler(IClock clock, IPayProfileManager profiles, IStringLocalizer<RecordOfEmploymentHandler> stringLocalizer)
    {
        _clock = clock;
        _profiles = profiles;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override Task InitializingAsync(InitializingContext<RecordOfEmployment> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override Task InitializedAsync(InitializedContext<RecordOfEmployment> context, CancellationToken cancellationToken = default)
    {
        context.Model.CreatedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override Task UpdatingAsync(UpdatingContext<RecordOfEmployment> context, CancellationToken cancellationToken = default)
    {
        // An issued record is kept as it was sent; a correction is a record of its own.
        if (context.Data is not null && context.Model.Status == RecordOfEmploymentStatus.Issued)
        {
            return Task.CompletedTask;
        }

        CatalogDeploymentSerializer.Populate(context.Model, context.Data);
        context.Model.ModifiedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override async Task ValidatingAsync(ValidatingContext<RecordOfEmployment> context, CancellationToken cancellationToken = default)
    {
        var record = context.Model;

        if (string.IsNullOrEmpty(record.ProfileId) || await _profiles.FindByIdAsync(record.ProfileId, cancellationToken) is not { } profile)
        {
            context.Result.Fail(new ValidationResult(S["Choose the person the record is about."], [nameof(RecordOfEmployment.ProfileId)]));

            return;
        }

        record.EmployerId = profile.EmployerId;
        record.StaffMemberId = profile.StaffMemberId;

        if (RoeXml.PeriodTypeOf(record.Frequency) is null)
        {
            context.Result.Fail(new ValidationResult(S["A record of employment is for weekly, two-weekly, four-weekly, semi-monthly or monthly pay."], [nameof(RecordOfEmployment.Frequency)]));
        }

        if (record.LastDayPaid != default && record.LastDayPaid < record.FirstDayWorked)
        {
            context.Result.Fail(new ValidationResult(S["The last day paid comes on or after the first day worked."], [nameof(RecordOfEmployment.LastDayPaid)]));
        }

        if (record.HoursPeriods is < 1 || record.EarningsPeriods is < 1)
        {
            context.Result.Fail(new ValidationResult(S["The number of pay periods counted is one or more, or empty for the number in Service Canada's guide."], [nameof(RecordOfEmployment.HoursPeriods)]));
        }

        if (record.VacationPay < 0 || record.OtherMoney < 0 || record.Periods.Any(period => period.Hours < 0 || period.Earnings < 0))
        {
            context.Result.Fail(new ValidationResult(S["Hours and amounts can't be below zero."], [nameof(RecordOfEmployment.Periods)]));
        }
    }
}
