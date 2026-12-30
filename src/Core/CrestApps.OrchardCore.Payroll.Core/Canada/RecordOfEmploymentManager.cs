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
/// The default <see cref="IRecordOfEmploymentManager"/>.
/// </summary>
public sealed class RecordOfEmploymentManager : CatalogManager<RecordOfEmployment>, IRecordOfEmploymentManager
{
    private readonly RecordOfEmploymentStore _store;
    private readonly PayStatementStore _statements;
    private readonly IPayProfileManager _profiles;
    private readonly IPayScheduleManager _schedules;
    private readonly IPayCodeManager _codes;
    private readonly RecordsOfEmployment _records;
    private readonly IStaffMemberManager _staff;

    /// <summary>
    /// Initializes a new instance of the <see cref="RecordOfEmploymentManager"/> class.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="statements">The pay statements.</param>
    /// <param name="profiles">The pay profiles.</param>
    /// <param name="schedules">The pay schedules.</param>
    /// <param name="codes">The pay codes.</param>
    /// <param name="records">What works a record out.</param>
    /// <param name="staff">The staff members.</param>
    /// <param name="handlers">The handlers.</param>
    /// <param name="logger">The logger.</param>
    public RecordOfEmploymentManager(
        RecordOfEmploymentStore store,
        PayStatementStore statements,
        IPayProfileManager profiles,
        IPayScheduleManager schedules,
        IPayCodeManager codes,
        RecordsOfEmployment records,
        IStaffMemberManager staff,
        IEnumerable<ICatalogEntryHandler<RecordOfEmployment>> handlers,
        ILogger<CatalogManager<RecordOfEmployment>> logger)
        : base(store, handlers, logger)
    {
        _store = store;
        _statements = statements;
        _profiles = profiles;
        _schedules = schedules;
        _codes = codes;
        _records = records;
        _staff = staff;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<RecordOfEmployment>> ListByEmployersAsync(IReadOnlyCollection<string> employerIds, CancellationToken cancellationToken = default)
    {
        if (employerIds is { Count: 0 })
        {
            return [];
        }

        var ids = employerIds?.ToArray();
        var records = ids is null ? await _store.GetAllAsync(cancellationToken) : await _store.ListAsync(index => index.EmployerId.IsIn(ids), cancellationToken);

        return [.. records.OrderByDescending(record => record.LastDayPaid).ThenByDescending(record => record.CreatedUtc)];
    }

    /// <inheritdoc />
    public async Task SuggestAsync(RecordOfEmployment record, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);

        if (await _profiles.FindByIdAsync(record.ProfileId, cancellationToken) is not { } profile)
        {
            return;
        }

        record.EmployerId = profile.EmployerId;
        record.StaffMemberId = profile.StaffMemberId;

        var person = await _staff.FindByIdAsync(profile.StaffMemberId, cancellationToken);
        var statements = (await StatementsAsync(profile, cancellationToken)).Where(statement => statement.VoidOf is null && statement.VoidedBy is null).OrderBy(statement => statement.PeriodEnd).ToList();
        var others = await _store.ListAsync(index => index.EmployerId == profile.EmployerId, cancellationToken);
        var issued = others.Where(other => other.Status == RecordOfEmploymentStatus.Issued).OrderByDescending(other => other.LastDayPaid).ToList();
        var previous = issued.FirstOrDefault(other => other.ProfileId == profile.ItemId);

        record.Frequency = string.IsNullOrEmpty(profile.PayScheduleId) ? record.Frequency : (await _schedules.FindByIdAsync(profile.PayScheduleId, cancellationToken))?.Frequency ?? record.Frequency;
        record.Occupation ??= person?.JobTitle;

        if (record.FirstDayWorked == default)
        {
            record.FirstDayWorked = previous?.LastDayPaid.AddDays(1) ?? person?.HireDate ?? statements.FirstOrDefault()?.PeriodStart ?? default;
        }

        if (record.LastDayPaid == default)
        {
            record.LastDayPaid = person?.TerminationDate ?? statements.LastOrDefault()?.PeriodEnd ?? default;
        }

        // The guide's numbers are the same for every person paid as often, so the last record's are offered.
        if (issued.FirstOrDefault(other => other.Frequency == record.Frequency) is { } like)
        {
            record.HoursPeriods ??= like.HoursPeriods;
            record.EarningsPeriods ??= like.EarningsPeriods;
        }

        await FillAsync(record, cancellationToken);
    }

    /// <inheritdoc />
    public async Task FillAsync(RecordOfEmployment record, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);

        if (record.LastDayPaid == default || record.FirstDayWorked == default || await _profiles.FindByIdAsync(record.ProfileId, cancellationToken) is not { } profile)
        {
            return;
        }

        var codes = (await _codes.GetAllAsync(cancellationToken)).ToDictionary(code => code.ItemId, StringComparer.Ordinal);

        _records.Fill(record, await StatementsAsync(profile, cancellationToken), codes);
    }

    // Reversals and the statements they void are both kept: together they come to nothing.
    private async Task<IReadOnlyList<PayStatement>> StatementsAsync(EmployeePayProfile profile, CancellationToken cancellationToken)
        => [.. (await _statements.ListAsync(index => index.StaffMemberId == profile.StaffMemberId && index.EmployerId == profile.EmployerId, cancellationToken))
            .Where(statement => statement.Status != PayStatementStatus.Draft && statement.ProfileId == profile.ItemId)];
}
