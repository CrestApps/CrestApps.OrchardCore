using System.Security.Claims;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using Microsoft.Extensions.Options;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Payroll.AI;

/// <summary>
/// Finds the records the payroll tools are asked for by what a person calls them: an employer, a schedule and a pay code by
/// name, a pay run by number, and a person by name or employee number. The access rule of a tool and the tool itself look
/// with this, so what was checked is what is used.
/// </summary>
internal sealed class PayrollAIRecords
{
    private readonly EmployerStore _employers;
    private readonly PayRunStore _runs;
    private readonly PayStatementStore _statements;
    private readonly IPayProfileManager _profiles;
    private readonly IPayScheduleManager _schedules;
    private readonly IPayCodeManager _codes;
    private readonly IStaffDirectory _staff;
    private readonly IPayrollScopeService _scope;
    private readonly PayrollEmployerOptions _employerOptions;

    /// <summary>
    /// Initializes a new instance of the <see cref="PayrollAIRecords"/> class.
    /// </summary>
    /// <param name="employers">The employers.</param>
    /// <param name="runs">The pay runs.</param>
    /// <param name="statements">The pay statements.</param>
    /// <param name="profiles">The pay profiles.</param>
    /// <param name="schedules">The pay schedules.</param>
    /// <param name="codes">The pay codes.</param>
    /// <param name="staff">The staff directory.</param>
    /// <param name="scope">Answers which employers a user may act on.</param>
    /// <param name="employerOptions">Whether the site pays people of more than one employer.</param>
    public PayrollAIRecords(
        EmployerStore employers,
        PayRunStore runs,
        PayStatementStore statements,
        IPayProfileManager profiles,
        IPayScheduleManager schedules,
        IPayCodeManager codes,
        IStaffDirectory staff,
        IPayrollScopeService scope,
        IOptions<PayrollEmployerOptions> employerOptions)
    {
        _employers = employers;
        _runs = runs;
        _statements = statements;
        _profiles = profiles;
        _schedules = schedules;
        _codes = codes;
        _staff = staff;
        _scope = scope;
        _employerOptions = employerOptions.Value;
    }

    /// <summary>
    /// Lists the employers a user may act on with a permission.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="permission">The permission.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The employers, by name.</returns>
    public async Task<IReadOnlyList<Employer>> ListEmployersAsync(ClaimsPrincipal user, Permission permission, CancellationToken cancellationToken)
    {
        var scope = await _scope.GetScopeAsync(user, permission, cancellationToken);

        return scope.IsEmpty
            ? []
            : [.. (await _employers.ListAsync(cancellationToken)).Where(employer => scope.Allows(employer.ItemId)).OrderBy(employer => employer.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>
    /// Gets the name of the admin menu item where an employer is set up.
    /// </summary>
    public string EmployersMenuItem
        => _employerOptions.MultipleEmployers ? "Employers" : "Company";

    /// <summary>
    /// Whether the site has an employer at all.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when one is set up.</returns>
    public async Task<bool> HasEmployersAsync(CancellationToken cancellationToken)
        => (await _employers.ListAsync(cancellationToken)).Count > 0;

    /// <summary>
    /// Finds an employer among others by name, legal name or id.
    /// </summary>
    /// <param name="employers">The employers to look in.</param>
    /// <param name="text">What the caller calls it.</param>
    /// <returns>The employer, or <see langword="null"/>.</returns>
    public static Employer FindEmployer(IEnumerable<Employer> employers, string text)
        => employers.FirstOrDefault(employer => employer.ItemId == text || Is(employer.Name, text) || Is(employer.LegalName, text));

    /// <summary>
    /// Finds the pay runs with a number. More than one employer can have a run with the same number.
    /// </summary>
    /// <param name="number">The number.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The runs.</returns>
    public Task<IReadOnlyList<PayRun>> ListRunsAsync(string number, CancellationToken cancellationToken)
    {
        var text = number.TrimStart('#');

        return _runs.ListAsync(index => index.Number == text, cancellationToken);
    }

    /// <summary>
    /// Finds the pay statements with a number. More than one employer can have a statement with the same number.
    /// </summary>
    /// <param name="number">The number.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The statements.</returns>
    public Task<IReadOnlyList<PayStatement>> ListStatementsAsync(string number, CancellationToken cancellationToken)
    {
        var text = number.TrimStart('#');

        return _statements.ListAsync(index => index.Number == text, cancellationToken);
    }

    /// <summary>
    /// Lists the pay profiles of some employers with the people they are of.
    /// </summary>
    /// <param name="employerIds">The employers.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The profiles, by the person's name.</returns>
    public async Task<IReadOnlyList<PayrollAIPerson>> ListPeopleAsync(IReadOnlyCollection<string> employerIds, CancellationToken cancellationToken)
    {
        if (employerIds.Count == 0)
        {
            return [];
        }

        var profiles = await _profiles.ListByEmployersAsync(employerIds, cancellationToken);
        var staff = await _staff.GetAsync(profiles.Select(profile => profile.StaffMemberId).Distinct(StringComparer.Ordinal), cancellationToken);

        return [.. profiles.Select(profile => new PayrollAIPerson(profile, staff.GetValueOrDefault(profile.StaffMemberId))).OrderBy(person => person.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>
    /// Finds people by full name, employee number or id.
    /// </summary>
    /// <param name="people">The people to look in.</param>
    /// <param name="text">What the caller calls the person.</param>
    /// <returns>Everyone it can mean.</returns>
    public static IReadOnlyList<PayrollAIPerson> FindPeople(IEnumerable<PayrollAIPerson> people, string text)
        => [.. people.Where(person => person.Profile.StaffMemberId == text || person.Profile.ItemId == text
            || Is(person.Staff?.EmployeeNumber, text) || Is(person.Name, text) || Is(person.Profile.LegalName, text))];

    /// <summary>
    /// Lists the pay schedules in use.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The schedules.</returns>
    public async Task<IReadOnlyList<PaySchedule>> ListSchedulesAsync(CancellationToken cancellationToken)
        => [.. (await _schedules.GetAllAsync(cancellationToken)).Where(schedule => schedule.Enabled)];

    /// <summary>
    /// Finds a pay schedule by name or id.
    /// </summary>
    /// <param name="schedules">The schedules to look in.</param>
    /// <param name="text">What the caller calls it.</param>
    /// <returns>The schedule, or <see langword="null"/>.</returns>
    public static PaySchedule FindSchedule(IEnumerable<PaySchedule> schedules, string text)
        => schedules.FirstOrDefault(schedule => schedule.ItemId == text || Is(schedule.Name, text));

    /// <summary>
    /// Lists every pay code, by id.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The pay codes.</returns>
    public async Task<IReadOnlyDictionary<string, PayCode>> ListCodesAsync(CancellationToken cancellationToken)
        => (await _codes.GetAllAsync(cancellationToken)).ToDictionary(code => code.ItemId, StringComparer.Ordinal);

    /// <summary>
    /// Finds a pay code in use by its code, name or id.
    /// </summary>
    /// <param name="codes">The codes to look in.</param>
    /// <param name="text">What the caller calls it.</param>
    /// <returns>The pay code, or <see langword="null"/>.</returns>
    public static PayCode FindCode(IEnumerable<PayCode> codes, string text)
    {
        var used = codes.Where(code => code.Enabled).ToList();

        return used.Find(code => Is(code.Code, text)) ?? used.Find(code => code.ItemId == text || Is(code.Name, text));
    }

    /// <summary>
    /// Gets what people are called, by the id of their staff member.
    /// </summary>
    /// <param name="staffMemberIds">The ids.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The staff members.</returns>
    public Task<IReadOnlyDictionary<string, StaffMember>> GetStaffAsync(IEnumerable<string> staffMemberIds, CancellationToken cancellationToken)
        => _staff.GetAsync(staffMemberIds.Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal), cancellationToken);

    private static bool Is(string name, string text)
        => !string.IsNullOrEmpty(name) && string.Equals(name.Trim(), text, StringComparison.OrdinalIgnoreCase);
}
