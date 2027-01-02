using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using CrestApps.Core;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Payroll.Core.Calculation;
using CrestApps.OrchardCore.Payroll.Core.Indexes;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.SensitiveData;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Taxation.Services;
using CrestApps.OrchardCore.Teams.Services;
using CrestApps.OrchardCore.YesSql.Core.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Modules;
using OrchardCore.Settings;
using YesSql;
using YesSql.Services;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// Checks pay profiles: a staff member, an employer and a schedule that exist, one profile per staff member and
/// employer, elections with a jurisdiction, and a net pay split that adds up.
/// </summary>
public sealed class PayProfileHandler : CatalogEntryHandlerBase<EmployeePayProfile>
{
    private readonly PayProfileStore _store;
    private readonly EmployerStore _employers;
    private readonly IPayScheduleManager _schedules;
    private readonly IStaffDirectory _staff;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="PayProfileHandler"/> class.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="employers">The employers.</param>
    /// <param name="schedules">The pay schedules.</param>
    /// <param name="staff">The staff directory.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public PayProfileHandler(PayProfileStore store, EmployerStore employers, IPayScheduleManager schedules, IStaffDirectory staff, IClock clock, IStringLocalizer<PayProfileHandler> stringLocalizer)
    {
        _store = store;
        _employers = employers;
        _schedules = schedules;
        _staff = staff;
        _clock = clock;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override Task InitializedAsync(InitializedContext<EmployeePayProfile> context, CancellationToken cancellationToken = default)
    {
        context.Model.CreatedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override Task UpdatingAsync(UpdatingContext<EmployeePayProfile> context, CancellationToken cancellationToken = default)
    {
        context.Model.ModifiedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override async Task ValidatingAsync(ValidatingContext<EmployeePayProfile> context, CancellationToken cancellationToken = default)
    {
        var item = context.Model;

        item.LegalName = string.IsNullOrWhiteSpace(item.LegalName) ? null : item.LegalName.Trim();

        if (string.IsNullOrEmpty(item.StaffMemberId) || !(await _staff.GetAsync([item.StaffMemberId], cancellationToken)).ContainsKey(item.StaffMemberId))
        {
            context.Result.Fail(new ValidationResult(S["Choose the staff member paid."], [nameof(EmployeePayProfile.StaffMemberId)]));
        }

        if (string.IsNullOrEmpty(item.EmployerId) || await _employers.FindByIdAsync(item.EmployerId, cancellationToken) is null)
        {
            context.Result.Fail(new ValidationResult(S["Choose the employer, or set up your company under 'Payroll' > 'Management' > 'Company' first."], [nameof(EmployeePayProfile.EmployerId)]));
        }
        else if (await _store.FindAsync(item.StaffMemberId, item.EmployerId, cancellationToken) is { } other && other.ItemId != item.ItemId)
        {
            context.Result.Fail(new ValidationResult(S["The staff member already has a pay profile with this employer."], [nameof(EmployeePayProfile.EmployerId)]));
        }

        if (!string.IsNullOrEmpty(item.PayScheduleId) && await _schedules.FindByIdAsync(item.PayScheduleId, cancellationToken) is null)
        {
            context.Result.Fail(new ValidationResult(S["The pay schedule no longer exists."], [nameof(EmployeePayProfile.PayScheduleId)]));
        }

        item.TippedOccupationCodes = [.. (item.TippedOccupationCodes ?? []).Where(code => !string.IsNullOrWhiteSpace(code)).Select(code => code.Trim()).Distinct(StringComparer.Ordinal)];

        if (item.TippedOccupationCodes.Count > TippedOccupationCodes.Maximum)
        {
            context.Result.Fail(new ValidationResult(S["A person has at most two tipped occupations: choose any two of them, 000 being one when any tips were in an occupation that is not on the list."], [nameof(EmployeePayProfile.TippedOccupationCodes)]));
        }

        if (item.TippedOccupationCodes.Any(code => !TippedOccupationCodes.IsCode(code)))
        {
            context.Result.Fail(new ValidationResult(S["A tipped occupation code has three digits, such as 102."], [nameof(EmployeePayProfile.TippedOccupationCodes)]));
        }

        item.OccupationCode = string.IsNullOrWhiteSpace(item.OccupationCode) ? null : item.OccupationCode.Trim();
        item.WorkAreaCode = string.IsNullOrWhiteSpace(item.WorkAreaCode) ? null : item.WorkAreaCode.Trim();

        if (item.OccupationCode is { } occupation && !OccupationCodes.IsCode(occupation))
        {
            context.Result.Fail(new ValidationResult(S["An occupation code has two digits, a dash and four digits, such as 43-3031."], [nameof(EmployeePayProfile.OccupationCode)]));
        }

        item.UnemploymentJurisdiction = string.IsNullOrWhiteSpace(item.UnemploymentJurisdiction) ? null : item.UnemploymentJurisdiction.Trim().ToUpperInvariant();
        item.ExemptPrograms = [.. (item.ExemptPrograms ?? [])
            .Where(program => !string.IsNullOrWhiteSpace(program))
            .Select(program => program.Trim().ToUpperInvariant())
            .Distinct(StringComparer.Ordinal)];
        item.Residences = [.. (item.Residences ?? []).Where(residence => residence?.Address is not null).OrderBy(residence => residence.FirstDay)];

        if (item.UnemploymentJurisdiction is { } state && state.Split('-').Length != 2)
        {
            context.Result.Fail(new ValidationResult(S["The state of unemployment insurance is a state's code, such as US-NV."], [nameof(EmployeePayProfile.UnemploymentJurisdiction)]));
        }

        foreach (var election in item.Elections)
        {
            election.Jurisdiction = election.Jurisdiction?.Trim().ToUpperInvariant();

            if (string.IsNullOrEmpty(election.Jurisdiction))
            {
                context.Result.Fail(new ValidationResult(S["Each election needs a jurisdiction."], [nameof(EmployeePayProfile.Elections)]));
            }
        }

        foreach (var message in DistributionProblems(item.Distribution))
        {
            context.Result.Fail(new ValidationResult(message, [nameof(EmployeePayProfile.Distribution)]));
        }
    }

    /// <summary>
    /// Finds what is wrong with a net pay split: amounts and percents in range, percents up to 100, a bank account on
    /// each deposit, and exactly one remainder row, last.
    /// </summary>
    /// <param name="rows">The rows.</param>
    /// <returns>The problems.</returns>
    public IEnumerable<string> DistributionProblems(IList<NetPayRow> rows)
    {
        if (rows is null || rows.Count == 0)
        {
            yield break;
        }

        if (rows.Any(row => row.Split == NetPaySplit.Amount && row.Amount is not > 0))
        {
            yield return S["An amount row needs an amount above zero."];
        }

        if (rows.Any(row => row.Split == NetPaySplit.Percent && row.Percent is not (> 0 and <= 100)))
        {
            yield return S["A percent row needs a percent from 0 to 100."];
        }

        if (rows.Where(row => row.Split == NetPaySplit.Percent).Sum(row => row.Percent ?? 0) > 100)
        {
            yield return S["The percents add up to more than 100."];
        }

        if (rows.Any(row => row.Method == NetPayMethod.BankAccount && string.IsNullOrEmpty(row.BankAccountId)))
        {
            yield return S["A deposit needs a bank account."];
        }

        if (rows.Count(row => row.Split == NetPaySplit.Remainder) != 1 || rows[^1].Split != NetPaySplit.Remainder)
        {
            yield return S["The last row takes what is left, and only the last row does."];
        }
    }
}
