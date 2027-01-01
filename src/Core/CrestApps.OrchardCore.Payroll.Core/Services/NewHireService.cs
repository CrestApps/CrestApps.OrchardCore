using System.Security.Claims;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Teams.Services;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// The default <see cref="INewHireService"/>: the hires come from Staff, whose history says who left and came back.
/// </summary>
public sealed class NewHireService : INewHireService
{
    private readonly IPayProfileManager _profiles;
    private readonly INewHireReportingRuleManager _rules;
    private readonly IStaffDirectory _staff;
    private readonly IStaffHistoryService _history;
    private readonly ILocalClock _localClock;
    private readonly ITeamManager _teams;
    private readonly PayrollActivities _activities;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="NewHireService"/> class.
    /// </summary>
    /// <param name="profiles">The pay profiles.</param>
    /// <param name="rules">The days each state gives to report a hire.</param>
    /// <param name="staff">The staff directory.</param>
    /// <param name="history">The employment history.</param>
    /// <param name="localClock">The site's clock.</param>
    /// <param name="teamsFeature">Says that work sites are teams, when the Teams feature is on.</param>
    /// <param name="teams">The teams, when that feature is on.</param>
    /// <param name="activities">Tells who marked a report.</param>
    /// <param name="clock">The clock.</param>
    public NewHireService(IPayProfileManager profiles, INewHireReportingRuleManager rules, IStaffDirectory staff, IStaffHistoryService history, ILocalClock localClock, IEnumerable<PayrollTeamsFeature> teamsFeature, IEnumerable<ITeamManager> teams, PayrollActivities activities, IClock clock)
    {
        _profiles = profiles;
        _rules = rules;
        _staff = staff;
        _history = history;
        _localClock = localClock;
        _activities = activities;
        _clock = clock;
        _teams = teamsFeature.Any() ? teams.LastOrDefault() : null;
    }

    /// <inheritdoc />
    public async Task<NewHireList> ListHiredAsync(Employer employer, DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(employer);

        var profiles = (await _profiles.ListByEmployersAsync([employer.ItemId], cancellationToken))
            .Where(profile => profile.WorkerType == PayWorkerType.Employee && !string.IsNullOrEmpty(profile.StaffMemberId))
            .ToList();
        var staff = await _staff.GetAsync(profiles.Select(profile => profile.StaffMemberId), cancellationToken);
        var rules = await _rules.ListAsync(cancellationToken);
        var hires = new List<NewHire>();
        var withoutHireDate = 0;

        foreach (var profile in profiles)
        {
            if (!staff.TryGetValue(profile.StaffMemberId, out var person))
            {
                continue;
            }

            var history = await _history.ListAsync(person.ItemId, 1000, cancellationToken);
            var days = new Dictionary<DateTime, DateOnly>();

            foreach (var changed in history.Select(entry => entry.ChangedUtc).Distinct())
            {
                days[changed] = DateOnly.FromDateTime((await _localClock.ConvertToLocalAsync(new DateTimeOffset(DateTime.SpecifyKind(changed, DateTimeKind.Utc)))).DateTime);
            }

            var found = UnitedStatesNewHires.FindHires(rules, person, history, changed => days[changed]).Where(hire => hire.HiredOn >= from && hire.HiredOn <= to).ToList();

            if (found.Count == 0 && person.HireDate is not null)
            {
                continue;
            }

            var (places, areAccounts) = await PlacesAsync(profile, employer, cancellationToken);

            // The list is the one United States law asks for.
            if (places.Count > 0 && !places.Any(IsUnitedStates))
            {
                continue;
            }

            if (person.HireDate is null)
            {
                withoutHireDate++;
            }

            foreach (var hire in found)
            {
                var state = StateOf(places, areAccounts, profile, hire.HiredOn);

                hires.Add(new NewHire
                {
                    Profile = profile,
                    Name = string.IsNullOrWhiteSpace(profile.LegalName) ? person.DisplayName : profile.LegalName,
                    HiredOn = hire.HiredOn,
                    LeftOn = hire.LeftOn,
                    Jurisdiction = state,
                    DueDate = UnitedStatesNewHires.DueDate(rules, state, hire.HiredOn),
                    Report = (profile.NewHireReports ?? []).FirstOrDefault(report => report.HiredOn == hire.HiredOn && report.RemovedUtc is null),
                });
            }
        }

        return new NewHireList
        {
            Hires = [.. hires.OrderBy(hire => hire.HiredOn).ThenBy(hire => hire.Name, StringComparer.CurrentCultureIgnoreCase)],
            WithoutHireDate = withoutHireDate,
        };
    }

    /// <inheritdoc />
    public async Task MarkReportedAsync(NewHire hire, DateOnly? reportedOn, string reference, ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(hire);

        var profile = hire.Profile;

        var now = _clock.UtcNow;

        profile.NewHireReports ??= [];

        foreach (var standing in profile.NewHireReports.Where(report => report.HiredOn == hire.HiredOn && report.RemovedUtc is null))
        {
            standing.RemovedUtc = now;
            standing.RemovedBy = user?.Identity?.Name;
        }

        if (reportedOn is { } day)
        {
            hire.Report = new NewHireReport
            {
                HiredOn = hire.HiredOn,
                ReportedOn = day,
                Reference = string.IsNullOrWhiteSpace(reference) ? null : reference.Trim()[..Math.Min(reference.Trim().Length, NewHireReport.LongestReference)],
                ReportedBy = user?.Identity?.Name,
                MarkedUtc = now,
            };
            profile.NewHireReports.Add(hire.Report);
        }
        else
        {
            hire.Report = null;
        }

        await _profiles.UpdateAsync(profile, cancellationToken: cancellationToken);
        await _activities.TellAsync(
            new PayrollActivity
            {
                Kind = reportedOn is null ? PayrollActivityKind.NewHireReportRemoved : PayrollActivityKind.NewHireReported,
                RecordId = profile.ItemId,
                EmployerId = profile.EmployerId,
                StaffMemberId = profile.StaffMemberId,
                Detail = FormattableString.Invariant($"Hired {hire.HiredOn:yyyy-MM-dd}"),
                Reason = hire.Report?.Reference,
            },
            user,
            cancellationToken);
    }

    // Where the person works: the state whose unemployment insurance covers them, else their place of work. When nobody said
    // which state that is, wherever the employer has accounts.
    private async Task<(IReadOnlyList<string> Places, bool AreAccounts)> PlacesAsync(EmployeePayProfile profile, Employer employer, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrEmpty(profile.UnemploymentJurisdiction))
        {
            return ([profile.UnemploymentJurisdiction], false);
        }

        var places = await PayrollWorkSites.JurisdictionsAsync(_teams, null, profile, employer, cancellationToken);

        return places.Any(place => IsState(place) || !IsUnitedStates(place))
            ? ([.. places], false)
            : ([.. places, .. employer.Registrations.Select(registration => registration.Jurisdiction).Where(jurisdiction => !string.IsNullOrEmpty(jurisdiction))], true);
    }

    // An employer with accounts in one state has its people there; with more, the person works in the one they lived in when
    // they were hired, when it is one of them.
    private static string StateOf(IReadOnlyList<string> places, bool areAccounts, EmployeePayProfile profile, DateOnly hiredOn)
    {
        var states = places.Where(IsState).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        if (!areAccounts || states.Count == 1)
        {
            return states.FirstOrDefault();
        }

        var home = $"US-{profile.HomeAddressOn(hiredOn)?.Region}";

        return states.Find(state => state.Equals(home, StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsState(string jurisdiction)
        => IsUnitedStates(jurisdiction) && jurisdiction.Split('-').Length == 2;

    private static bool IsUnitedStates(string jurisdiction)
        => jurisdiction.Equals("US", StringComparison.OrdinalIgnoreCase) || jurisdiction.StartsWith("US-", StringComparison.OrdinalIgnoreCase);
}
