using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Payroll.Services;

/// <summary>
/// The names payroll pages show, read once per request: staff members, employers, pay schedules, tax forms and pay runs.
/// </summary>
public sealed class PayrollNames
{
    private readonly IStaffDirectory _staff;
    private readonly EmployerStore _employers;
    private readonly IPayScheduleManager _schedules;
    private readonly ITaxFormManager _forms;
    private Dictionary<string, string> _employerNames;
    private Dictionary<string, string> _formNames;
    private Dictionary<string, string> _scheduleNames;
    private readonly Dictionary<string, string> _staffNames = new(StringComparer.Ordinal);

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="PayrollNames"/> class.
    /// </summary>
    /// <param name="staff">The staff directory.</param>
    /// <param name="employers">The employers.</param>
    /// <param name="schedules">The pay schedules.</param>
    /// <param name="forms">The tax forms.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public PayrollNames(IStaffDirectory staff, EmployerStore employers, IPayScheduleManager schedules, ITaxFormManager forms, IStringLocalizer<PayrollNames> stringLocalizer)
    {
        _staff = staff;
        _employers = employers;
        _schedules = schedules;
        _forms = forms;
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the name of a pay run: its title, or "Pay run" and its number for a run added before runs had titles.
    /// </summary>
    /// <param name="run">The run.</param>
    /// <returns>The name.</returns>
    public string Run(PayRun run)
        => PayRunTitles.Name(run, S);

    /// <summary>
    /// Gets a staff member's name.
    /// </summary>
    /// <param name="staffMemberId">The staff member.</param>
    /// <returns>The name, or the id when unknown.</returns>
    public async Task<string> StaffAsync(string staffMemberId)
    {
        if (string.IsNullOrEmpty(staffMemberId))
        {
            return null;
        }

        if (!_staffNames.TryGetValue(staffMemberId, out var name))
        {
            name = (await _staff.GetNamesAsync([staffMemberId])).GetValueOrDefault(staffMemberId) ?? staffMemberId;
            _staffNames[staffMemberId] = name;
        }

        return name;
    }

    /// <summary>
    /// Gets an employer's name.
    /// </summary>
    /// <param name="employerId">The employer.</param>
    /// <returns>The name, or the id when unknown.</returns>
    public async Task<string> EmployerAsync(string employerId)
    {
        _employerNames ??= (await _employers.ListAsync()).ToDictionary(employer => employer.ItemId, employer => employer.Name, StringComparer.Ordinal);

        return employerId is null ? null : _employerNames.GetValueOrDefault(employerId, employerId);
    }

    /// <summary>
    /// Gets a tax form's title.
    /// </summary>
    /// <param name="form">The form's short name, which filings keep.</param>
    /// <returns>The title, or the short name when the form is unknown.</returns>
    public async Task<string> FormAsync(string form)
    {
        _formNames ??= (await _forms.ListBySourceAsync(PayrollConstants.TaxFormSource))
            .Where(candidate => !string.IsNullOrEmpty(candidate.Name) && !string.IsNullOrEmpty(candidate.DisplayName))
            .GroupBy(candidate => candidate.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First().DisplayName, StringComparer.OrdinalIgnoreCase);

        return form is null ? null : _formNames.GetValueOrDefault(form, form);
    }

    /// <summary>
    /// Gets a pay schedule's name.
    /// </summary>
    /// <param name="scheduleId">The pay schedule.</param>
    /// <returns>The name, or the id when unknown.</returns>
    public async Task<string> ScheduleAsync(string scheduleId)
    {
        _scheduleNames ??= (await _schedules.GetAllAsync()).ToDictionary(schedule => schedule.ItemId, schedule => schedule.Name, StringComparer.Ordinal);

        return scheduleId is null ? null : _scheduleNames.GetValueOrDefault(scheduleId, scheduleId);
    }
}

/// <summary>
/// What an editor changed in a pay profile's protected parts, for the observers once the profile is saved.
/// </summary>
public sealed class PayProfileEditTracker
{
    /// <summary>
    /// Gets what changed.
    /// </summary>
    public List<PayProfileChangeKind> Changes { get; } = [];
}
