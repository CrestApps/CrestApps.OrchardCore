using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll.AI;

/// <summary>
/// Opens a pay run with what the new pay run page asks for: the employer, the pay schedule or the people, and the period.
/// </summary>
internal sealed class CreatePayRunTool : PayRunAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string ToolName = "createPayRun";

    private static readonly PayRunType[] _types = [PayRunType.Regular, PayRunType.Supplemental, PayRunType.OffCycle, PayRunType.Final, PayRunType.Correction, PayRunType.Contractor];

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "employer": { "type": "string", "description": "The employer's name. Leave out when the user prepares the pay of one employer." },
            "type": { "type": "string", "enum": ["Regular", "Supplemental", "OffCycle", "Final", "Correction", "Contractor"], "description": "Regular pays the time and salaries of a period, and is the default. Supplemental (bonuses and commissions), OffCycle and Contractor pay only the inputs added to them." },
            "schedule": { "type": "string", "description": "The pay schedule's name: everyone on it is paid. Leave out when there is one." },
            "people": { "type": "array", "items": { "type": "string" }, "minItems": 1, "description": "Only these people, by full name or employee number, such as for final pay." },
            "periodStart": { "type": "string", "format": "date", "description": "The first day of the period, as yyyy-MM-dd." },
            "periodEnd": { "type": "string", "format": "date", "description": "The last day of the period, as yyyy-MM-dd." },
            "payDate": { "type": "string", "format": "date", "description": "As yyyy-MM-dd. Leave out for the schedule's pay date." },
            "title": { "type": "string", "description": "Leave out for a title made from the period and the schedule." }
          },
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => ToolName;

    /// <inheritdoc/>
    public override string Description => "Opens a draft pay run for a pay schedule or for some people. Give the day a period starts or ends, and the schedule fills in the rest of the period and the pay date; without any day it is the period of today, so give one for a period that is over. Nothing is calculated or paid: calculatePayRun does the first, and nobody is paid before someone else approves the run.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var records = services.GetRequiredService<PayrollAIRecords>();
        var type = PayRunType.Regular;

        if (Read(arguments, "type") is { } typeText && (!Enum.TryParse(typeText, ignoreCase: true, out type) || !_types.Contains(type)))
        {
            return $"No pay run was opened: there is no type '{typeText}'. Use one of: {string.Join(", ", _types)}.";
        }

        if (!TryReadDay(arguments, "periodStart", out var periodStart) || !TryReadDay(arguments, "periodEnd", out var periodEnd) || !TryReadDay(arguments, "payDate", out var payDate))
        {
            return "No pay run was opened: give the days as yyyy-MM-dd.";
        }

        var employers = await records.ListEmployersAsync(user, PayrollPermissions.PreparePayRuns, cancellationToken);
        var employer = Read(arguments, "employer") is { } employerText
            ? PayrollAIRecords.FindEmployer(employers, employerText)
            : employers.Count == 1 ? employers[0] : null;

        if (employer is null)
        {
            return $"No pay run was opened: say which employer. The user prepares the pay of: {string.Join(", ", employers.Select(item => item.Name))}.";
        }

        var run = await services.GetRequiredService<IPayRunManager>().NewAsync(cancellationToken: cancellationToken);

        run.EmployerId = employer.ItemId;
        run.Type = type;
        run.Title = PayRunTitles.Trim(Read(arguments, "title"));

        var (people, peopleError) = await ReadPeopleAsync(arguments, employer.ItemId, records, cancellationToken);

        if (peopleError is not null)
        {
            return $"No pay run was opened. {peopleError}";
        }

        run.StaffMemberIds = [.. people.Select(person => person.Profile.StaffMemberId).Distinct(StringComparer.Ordinal)];

        var (schedule, scheduleError) = await ReadScheduleAsync(arguments, people, records, cancellationToken);

        if (scheduleError is not null)
        {
            return $"No pay run was opened. {scheduleError}";
        }

        run.PayScheduleId = schedule?.ItemId;

        if (schedule is not null)
        {
            var today = DateOnly.FromDateTime((await services.GetRequiredService<ILocalClock>().GetLocalNowAsync()).DateTime);

            (periodStart, periodEnd, payDate) = PayRunDates.Complete(schedule, today, periodStart, periodEnd, payDate);
        }

        if (periodStart is null || periodEnd is null || payDate is null)
        {
            return "No pay run was opened: give the first and last day of the period and the pay date, because the people have no pay schedule in common.";
        }

        run.PeriodStart = periodStart.Value;
        run.PeriodEnd = periodEnd.Value;
        run.PayDate = payDate.Value;

        if (await FindSameRunAsync(run, services, cancellationToken) is { } existing)
        {
            return $"No pay run was opened: pay run {existing.Number} already pays {(schedule is null ? "them" : schedule.Name)} for {Day(existing.PeriodStart)} to {Day(existing.PeriodEnd)}, and it is {Describe(existing.Status).ToLowerInvariant()}. Go on with that one.";
        }

        var result = await services.GetRequiredService<IPayRunService>().OpenAsync(run, user, cancellationToken);

        return result.Succeeded
            ? JsonSerializer.Serialize(new { result = "Opened as a draft.", run = Describe(run, employer.Name, schedule?.Name) }, JsonOptions)
            : $"No pay run was opened: {string.Join(" ", result.Errors)}";
    }

    private static async Task<(IReadOnlyList<PayrollAIPerson> People, string Error)> ReadPeopleAsync(AIFunctionArguments arguments, string employerId, PayrollAIRecords records, CancellationToken cancellationToken)
    {
        if (!arguments.TryGetValue("people", out var value) || value is null or JsonElement { ValueKind: JsonValueKind.Null })
        {
            return ([], null);
        }

        var list = JsonSerializer.SerializeToElement(value, JsonOptions);

        if (list.ValueKind != JsonValueKind.Array || list.EnumerateArray().Any(item => item.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(item.GetString())))
        {
            return ([], "Give the people as a list of full names or employee numbers.");
        }

        var paid = await records.ListPeopleAsync([employerId], cancellationToken);
        var people = new List<PayrollAIPerson>();

        foreach (var item in list.EnumerateArray())
        {
            var (person, error) = PickPerson(item.GetString().Trim(), paid);

            if (error is not null)
            {
                return ([], error);
            }

            people.Add(person);
        }

        return (people, null);
    }

    // The schedule named, the one the people share, or the only one there is.
    private static async Task<(PaySchedule Schedule, string Error)> ReadScheduleAsync(AIFunctionArguments arguments, IReadOnlyList<PayrollAIPerson> people, PayrollAIRecords records, CancellationToken cancellationToken)
    {
        var schedules = await records.ListSchedulesAsync(cancellationToken);

        if (Read(arguments, "schedule") is { } text)
        {
            return PayrollAIRecords.FindSchedule(schedules, text) is { } named
                ? (named, null)
                : (null, $"There is no pay schedule called '{text}'. There are: {string.Join(", ", schedules.Select(schedule => schedule.Name))}.");
        }

        if (people.Count > 0)
        {
            var shared = people.Select(person => person.Profile.PayScheduleId).Distinct(StringComparer.Ordinal).ToList();

            return (shared.Count == 1 ? schedules.FirstOrDefault(schedule => schedule.ItemId == shared[0]) : null, null);
        }

        return schedules.Count switch
        {
            1 => (schedules[0], null),
            0 => (null, "There is no pay schedule yet. Add one on the pay schedules page, or say which people to pay."),
            _ => (null, $"Say which pay schedule: {string.Join(", ", schedules.Select(schedule => schedule.Name))}."),
        };
    }

    // A second regular run of a period would pay everyone's time and salary again.
    private static async Task<PayRun> FindSameRunAsync(PayRun run, IServiceProvider services, CancellationToken cancellationToken)
    {
        if (run.Type != PayRunType.Regular || run.StaffMemberIds.Count > 0)
        {
            return null;
        }

        var runs = await services.GetRequiredService<IPayRunManager>().ListByEmployersAsync([run.EmployerId], cancellationToken);

        return runs.FirstOrDefault(other => other.Type == PayRunType.Regular && other.Status != PayRunStatus.Canceled && other.StaffMemberIds.Count == 0
            && other.PayScheduleId == run.PayScheduleId && other.PeriodStart <= run.PeriodEnd && other.PeriodEnd >= run.PeriodStart);
    }
}
