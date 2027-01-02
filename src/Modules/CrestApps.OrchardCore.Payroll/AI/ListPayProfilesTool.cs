using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Payroll.AI;

/// <summary>
/// Lists who the employers a person may view pay, and what keeps each of them from being paid.
/// </summary>
internal sealed class ListPayProfilesTool : PayRunAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string ToolName = "listPayProfiles";

    // Each row asks every feature what the profile still misses.
    private const int ProfilesPerPage = 25;

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "employer": { "type": "string", "description": "An employer's name. Leave out for every employer the user may view." },
            "search": { "type": "string", "description": "A part of the person's name or employee number." },
            "status": { "type": "string", "enum": ["Active", "OnLeave", "Terminated"] },
            "page": { "type": "integer", "minimum": 1 }
          },
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => ToolName;

    /// <inheritdoc/>
    public override string Description => "Lists the people paid through payroll, by name: their employee number, employer, pay schedule, whether they are an employee or a contractor, their status, and what their pay profile still misses before they can be paid. A staff member who is not listed has no pay profile.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        PayProfileStatus? status = null;

        if (Read(arguments, "status") is { } statusText)
        {
            if (!Enum.TryParse<PayProfileStatus>(statusText, ignoreCase: true, out var parsed) || !Enum.IsDefined(parsed))
            {
                return $"There is no status '{statusText}'. Use one of: {string.Join(", ", Enum.GetNames<PayProfileStatus>())}.";
            }

            status = parsed;
        }

        var people = await ListViewedPeopleAsync(arguments, services, user, cancellationToken);
        var search = Read(arguments, "search");
        var matches = people
            .Where(person => status is null || person.Profile.Status == status)
            .Where(person => search is null
                || person.Name.Contains(search, StringComparison.OrdinalIgnoreCase)
                || person.Staff?.EmployeeNumber?.Contains(search, StringComparison.OrdinalIgnoreCase) == true)
            .ToList();
        var page = ReadPage(arguments);
        var names = services.GetRequiredService<PayrollNames>();
        var profiles = services.GetRequiredService<IPayProfileService>();
        var rows = new List<object>();

        foreach (var person in matches.Skip((page - 1) * ProfilesPerPage).Take(ProfilesPerPage))
        {
            rows.Add(new
            {
                person = person.Name,
                employeeNumber = person.Staff?.EmployeeNumber,
                employer = await names.EmployerAsync(person.Profile.EmployerId),
                schedule = await names.ScheduleAsync(person.Profile.PayScheduleId),
                workerType = person.Profile.WorkerType.ToString(),
                status = person.Profile.Status.ToString(),
                missing = (await profiles.GetBlockersAsync(person.Profile, cancellationToken)).Select(blocker => blocker.Message),
            });
        }

        return JsonSerializer.Serialize(new { total = matches.Count, page, pageSize = ProfilesPerPage, people = rows }, JsonOptions);
    }
}
