using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.ResourcePlanning.Core.Services;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using CrestApps.OrchardCore.ResourcePlanning.Services;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.ResourcePlanning.Core.Capacity;

/// <summary>
/// Gathers each person's capacity input (their profile's contract or shift pattern, else their Staff contract, else the
/// site's default day, then what every <see cref="ICapacityInputSource"/> adds) and their demand, and runs the
/// <see cref="CapacityCalculator"/> in their own time zone.
/// </summary>
public sealed class DefaultCapacityService : ICapacityService
{
    private readonly IStaffDirectory _staff;
    private readonly IStaffTimeZoneResolver _timeZones;
    private readonly CapacityProfileStore _profiles;
    private readonly IEnumerable<ICapacityInputSource> _sources;
    private readonly IEnumerable<ICapacityDemandSource> _demandSources;
    private readonly IWorkItemDirectory _workItems;
    private readonly ISiteService _siteService;

    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultCapacityService"/> class.
    /// </summary>
    public DefaultCapacityService(
        IStaffDirectory staff,
        IStaffTimeZoneResolver timeZones,
        CapacityProfileStore profiles,
        IEnumerable<ICapacityInputSource> sources,
        IEnumerable<ICapacityDemandSource> demandSources,
        IWorkItemDirectory workItems,
        ISiteService siteService)
    {
        _staff = staff;
        _timeZones = timeZones;
        _profiles = profiles;
        _sources = sources;
        _demandSources = demandSources;
        _workItems = workItems;
        _siteService = siteService;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<PersonCapacity>> GetCapacityAsync(IReadOnlyCollection<string> staffMemberIds, DateOnly from, DateOnly to, CapacityOptions options = null, CancellationToken cancellationToken = default)
    {
        options ??= new CapacityOptions();

        var ids = staffMemberIds?.Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).ToList() ?? [];

        if (ids.Count == 0 || to < from)
        {
            return [];
        }

        var staff = await _staff.GetAsync(ids, cancellationToken);
        var profiles = await _profiles.GetByStaffMembersAsync(ids, cancellationToken);
        var settings = await _siteService.GetSettingsAsync<ResourcePlanningSettings>();
        var people = new List<(StaffMember Staff, CapacityPerson Person, int Target)>();

        foreach (var id in ids)
        {
            if (!staff.TryGetValue(id, out var member))
            {
                continue;
            }

            profiles.TryGetValue(id, out var profile);

            var person = new CapacityPerson
            {
                StaffMemberId = id,
                UserId = member.UserId,
                Source = profile?.Source ?? CapacitySourceKind.Automatic,
                HolidayScheduleId = string.IsNullOrEmpty(profile?.HolidayScheduleId) ? settings.HolidayScheduleId : profile.HolidayScheduleId,
                Input = BaseInput(member, profile, settings),
            };

            person.Input.TimeZoneId = await _timeZones.GetTimeZoneIdAsync(member, cancellationToken);
            people.Add((member, person, profile?.UtilizationTargetPercent ?? settings.DefaultUtilizationTargetPercent));
        }

        var context = new CapacityInputContext
        {
            From = from,
            To = to,
            FromUtc = UtcOf(from.AddDays(-2)),
            ToUtc = UtcOf(to.AddDays(2)),
            People = [.. people.Select(entry => entry.Person)],
        };
        var demands = new Dictionary<string, List<CapacityDemand>>(StringComparer.Ordinal);

        foreach (var source in _demandSources)
        {
            foreach (var (staffMemberId, demand) in await source.GetDemandsAsync(context, options, cancellationToken))
            {
                Add(demands, staffMemberId, demand);
            }
        }

        foreach (var (staffMemberId, extra) in options.ExtraDemands ?? new Dictionary<string, IReadOnlyList<CapacityDemand>>())
        {
            foreach (var demand in extra)
            {
                Add(demands, staffMemberId, demand);
            }
        }

        // A total spread over an allocation's whole range needs the working days of that range, so the inputs cover it
        // (at most MaxDays around the view).
        var spanStart = demands.Values.SelectMany(list => list).Select(demand => demand.Start).Append(from).Min();
        var spanEnd = demands.Values.SelectMany(list => list).Select(demand => demand.End).Append(to).Max();

        spanStart = spanStart < from.AddDays(-ResourcePlanningConstants.MaxDays) ? from.AddDays(-ResourcePlanningConstants.MaxDays) : spanStart;
        spanEnd = spanEnd > to.AddDays(ResourcePlanningConstants.MaxDays) ? to.AddDays(ResourcePlanningConstants.MaxDays) : spanEnd;
        context.From = spanStart;
        context.To = spanEnd;
        context.FromUtc = UtcOf(spanStart.AddDays(-2));
        context.ToUtc = UtcOf(spanEnd.AddDays(2));

        foreach (var source in _sources.OrderBy(source => source.Order))
        {
            await source.ContributeAsync(context, cancellationToken);
        }
        var workItems = options.IncludeWorkItems
            ? await _workItems.ListAsync(new WorkItemQuery
            {
                FromUtc = UtcOf(from.AddDays(-2)),
                ToUtc = UtcOf(to.AddDays(2)),
                People = [.. people.Select(entry => new WorkItemPerson(entry.Person.StaffMemberId, entry.Person.UserId))],
            }, options.Viewer, cancellationToken)
            : [];
        var results = new List<PersonCapacity>();

        foreach (var (member, person, target) in people)
        {
            var input = person.Input;

            // A person with no working time at all can't work: a contract of nothing.
            if (!input.HasContract && !input.HasShifts)
            {
                input.ContractMinutesPerDay = 0;
            }

            var own = demands.GetValueOrDefault(person.StaffMemberId) ?? [];
            var assigned = workItems.Where(item => item.StaffMemberIds.Contains(person.StaffMemberId, StringComparer.Ordinal)).ToList();

            foreach (var item in assigned)
            {
                // Work an allocation already books for the person is counted once, through the allocation.
                if (item.EffortMinutes > 0 && !own.Any(demand => demand.WorkItem == item.Item))
                {
                    own.Add(ScheduledWork(item, input.TimeZoneId));
                }
            }

            results.Add(new PersonCapacity
            {
                StaffMemberId = person.StaffMemberId,
                UserId = person.UserId,
                DisplayName = member.DisplayName,
                TimeZoneId = input.TimeZoneId,
                UtilizationTargetPercent = target,
                Result = CapacityCalculator.Calculate(input, from, to, own, options.DemandKinds),
                Demands = own,
                WorkItems = assigned,
            });
        }

        return results;
    }

    /// <summary>
    /// Turns scheduled work into demand: its effort spread over the person's working days from its start to its end, or
    /// over every day of that range when none is a working day.
    /// </summary>
    /// <param name="item">The work.</param>
    /// <param name="timeZoneId">The person's time zone.</param>
    /// <returns>The demand, counted as confirmed.</returns>
    public static CapacityDemand ScheduledWork(WorkItemSummary item, string timeZoneId)
    {
        ArgumentNullException.ThrowIfNull(item);

        var start = DateOnly.FromDateTime(CalendarTime.ToLocal(item.StartUtc, timeZoneId));
        var end = DateOnly.FromDateTime(CalendarTime.ToLocal(item.EndUtc > item.StartUtc ? item.EndUtc.AddTicks(-1) : item.StartUtc, timeZoneId));

        return new CapacityDemand
        {
            Id = item.Item.ToString(),
            WorkItem = item.Item,
            Kind = AllocationKind.Hard,
            Start = start,
            End = end < start ? start : end,
            TotalMinutes = item.EffortMinutes,
            SpreadOverAnyDay = true,
        };
    }

    // The working time a person starts with, before the sources add theirs: the profile's contract or shift pattern,
    // else the Staff contract over the site's work days, else the site's default day.
    private static CapacityInput BaseInput(StaffMember member, CapacityProfile profile, ResourcePlanningSettings settings)
    {
        var workDays = profile?.WorkDays is { Count: > 0 } days ? days : settings.DefaultWorkDays ?? [];
        var input = new CapacityInput { WorkDays = [.. workDays] };

        if (profile?.Source == CapacitySourceKind.ShiftPattern)
        {
            input.ShiftPatterns = [.. profile.Shifts ?? []];
        }
        else if (profile?.MinutesPerDay is { } perDay)
        {
            input.ContractMinutesPerDay = perDay;
        }
        else if (profile?.WeeklyMinutes is { } perWeek)
        {
            input.ContractMinutesPerWeek = perWeek;
        }
        else if (member.ContractedHoursPerWeek is { } hours and > 0)
        {
            input.ContractMinutesPerWeek = (int)Math.Round(hours * 60, MidpointRounding.AwayFromZero);
        }
        else
        {
            input.ContractMinutesPerDay = Math.Max(0, settings.DefaultMinutesPerDay);
        }

        return input;
    }

    private static DateTime UtcOf(DateOnly date)
        => date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

    private static void Add(Dictionary<string, List<CapacityDemand>> demands, string staffMemberId, CapacityDemand demand)
    {
        if (!demands.TryGetValue(staffMemberId, out var list))
        {
            demands[staffMemberId] = list = [];
        }

        list.Add(demand);
    }
}
