using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Payroll.AI;

/// <summary>
/// Shows how one person is paid, without their tax number and the accounts their pay goes to.
/// </summary>
internal sealed class GetPayProfileTool : PayRunAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string ToolName = "getPayProfile";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "person": { "type": "string", "description": "The person's full name or employee number." },
            "employer": { "type": "string", "description": "The employer's name, for someone two employers pay." }
          },
          "required": ["person"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => ToolName;

    /// <inheritdoc/>
    public override string Description => "Shows how one person is paid: their employer, pay schedule, worker type and status, what the profile still misses before they can be paid, the regular deductions and earnings on it, how their net pay is split, and where and since when they have tax elections. It never shows a tax number or a bank account. The pay rate is on the staff member's Pay card, and garnishments are on their own page.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (Read(arguments, "person") is not { } text)
        {
            return "Say who: give the person's full name or employee number.";
        }

        var names = services.GetRequiredService<PayrollNames>();
        var matches = PayrollAIRecords.FindPeople(await ListViewedPeopleAsync(arguments, services, user, cancellationToken), text);

        if (matches.Count != 1)
        {
            if (matches.Count == 0)
            {
                return $"Nobody called '{text}' has a pay profile the user may see. Use listPayProfiles to find the person.";
            }

            var choices = new List<string>();

            foreach (var match in matches)
            {
                choices.Add($"{match.Name}, employee number {match.Staff?.EmployeeNumber ?? "none"}, paid by {await names.EmployerAsync(match.Profile.EmployerId)}");
            }

            return $"'{text}' fits more than one pay profile. Ask which one, then give the employee number and the employer: {string.Join("; ", choices)}.";
        }

        var person = matches[0];
        var profile = person.Profile;
        var codes = await services.GetRequiredService<PayrollAIRecords>().ListCodesAsync(cancellationToken);
        var items = await services.GetRequiredService<IPayItemManager>().ListByProfileAsync(profile.ItemId, cancellationToken);

        return JsonSerializer.Serialize(new
        {
            person = person.Name,
            employeeNumber = person.Staff?.EmployeeNumber,
            employer = await names.EmployerAsync(profile.EmployerId),
            schedule = await names.ScheduleAsync(profile.PayScheduleId),
            workerType = profile.WorkerType.ToString(),
            overtime = profile.OvertimeStatus.ToString(),
            status = profile.Status.ToString(),
            missing = (await services.GetRequiredService<IPayProfileService>().GetBlockersAsync(profile, cancellationToken)).Select(blocker => blocker.Message),
            taxElections = profile.Elections.Select(election => new { jurisdiction = election.Jurisdiction, from = Day(election.EffectiveFrom) }),
            netPay = profile.Distribution.Select(row => new { method = PayStatementAnswers.Method(row.Method), split = row.Split.ToString(), amount = row.Amount, percent = row.Percent }),
            items = items.Select(item => new
            {
                payCode = codes.GetValueOrDefault(item.PayCodeId)?.Code,
                name = codes.GetValueOrDefault(item.PayCodeId)?.Name,
                type = codes.GetValueOrDefault(item.PayCodeId)?.Class.ToString(),
                amount = item.Amount,
                percent = item.Percent,
                from = Day(item.StartDate),
                to = item.EndDate is { } end ? Day(end) : null,
                goal = item.Goal,
                paidTowardGoal = item.Goal is null ? (decimal?)null : item.PaidTowardGoal,
            }),
        }, JsonOptions);
    }
}
