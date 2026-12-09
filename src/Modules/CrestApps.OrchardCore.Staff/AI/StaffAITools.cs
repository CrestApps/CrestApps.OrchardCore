using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Staff.Core.Services;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Staff.AI;

/// <summary>
/// Finds staff as the Staff list does: by name, job title, team, capability, status or id, with paging. Those who may
/// see staff see everyone; a manager whose scope comes from another module (such as a Workforce team manager) sees the
/// people they manage, the members of their teams, else their reports.
/// </summary>
internal sealed class FindStaffTool : StaffManagementAIToolBase
{
    /// <summary>
    /// The tool name.
    /// </summary>
    public const string ToolName = "staffFind";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "text": { "type": "string", "description": "Part of a name, e-mail, job title or employee number; empty for everyone." },
            "staffMemberId": { "type": "string", "description": "One staff member's id, to check that they are among the people the user may see." },
            "teamName": { "type": "string", "description": "A team; its members and those of the teams under it match." },
            "capability": { "type": "string", "description": "A kind of work, such as Technician, Agent or Cashier." },
            "status": { "type": "string", "enum": ["Active", "OnLeave", "Suspended", "Terminated"], "description": "Only people in this status, as the Staff list's status filter." },
            "page": { "type": "integer", "description": "The page to return, from 1. Defaults to 1." },
            "pageSize": { "type": "integer", "description": "How many people a page holds, from 1 to 50. Defaults to 20." }
          },
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => ToolName;

    /// <inheritdoc />
    public override string Description => "Finds the people who work for the business, as the Staff list does: by name, job title, team, capability, status (Active, OnLeave, Suspended, Terminated) or id, with paging. Returns each person's id, job, main team, manager and status. A manager without View staff sees only the people they manage.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async Task<bool> IsAllowedAsync(IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
        => await HasAsync(services, caller, StaffPermissions.ViewStaff) || await ManagesAnybodyAsync(services, caller, cancellationToken);

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var teamReader = services.GetRequiredService<StaffTeamReader>();
        var teams = await teamReader.GetAllAsync(cancellationToken);
        var teamName = ReadString(arguments, "teamName");
        var team = teamName is null ? null : teams.FirstOrDefault(item => string.Equals(item.Name, teamName, StringComparison.OrdinalIgnoreCase));

        if (teamName is not null && team is null)
        {
            return $"Nothing was found: there is no team called {teamName}.";
        }

        StaffStatus? status = null;

        if (ReadString(arguments, "status") is { } statusText)
        {
            if (!Enum.TryParse<StaffStatus>(statusText, ignoreCase: true, out var parsed) || !Enum.IsDefined(parsed))
            {
                return "Nothing was found: status must be Active, OnLeave, Suspended or Terminated.";
            }

            status = parsed;
        }

        var query = new StaffQuery
        {
            Search = ReadString(arguments, "text"),
            TeamId = team?.ItemId,
            Capability = ReadString(arguments, "capability"),
            Status = status,
        };

        if (!await StaffDirectoryViews.ApplyListScopeAsync(services.GetRequiredService<IAuthorizationService>(), services.GetRequiredService<IStaffScopeService>(), caller, query, cancellationToken))
        {
            return NotAllowedMessage;
        }

        var page = Math.Max(ReadInt(arguments, "page") ?? 1, 1);
        var pageSize = Math.Clamp(ReadInt(arguments, "pageSize") ?? DefaultPageSize, 1, MaxPageSize);

        if (ReadString(arguments, "staffMemberId") is { } id)
        {
            // A manager's list is already narrowed to the people they manage: an id outside it matches nobody.
            if (query.Ids is { } scoped && !scoped.Contains(id, StringComparer.Ordinal))
            {
                return Json(new { total = 0, page, pageSize, truncated = false, staff = Array.Empty<object>() });
            }

            query.Ids = [id];
        }

        var (count, people) = await services.GetRequiredService<IStaffMemberManager>().SearchAsync(query, (page - 1) * pageSize, pageSize, cancellationToken);
        var managers = await services.GetRequiredService<IStaffDirectory>().GetNamesAsync(people.Select(person => person.ManagerId), cancellationToken);
        var teamNames = teams.Where(item => item.ItemId is not null).ToDictionary(item => item.ItemId, item => item.Name, StringComparer.Ordinal);

        return Json(new
        {
            total = count,
            page,
            pageSize,
            truncated = count > page * pageSize,
            staff = people.Select(person => new
            {
                id = person.ItemId,
                name = person.DisplayName,
                jobTitle = person.JobTitle,
                employeeNumber = person.EmployeeNumber,
                team = person.PrimaryTeamId is { } teamId ? teamNames.GetValueOrDefault(teamId) : null,
                manager = person.ManagerId is { } manager ? managers.GetValueOrDefault(manager) : null,
                managerId = person.ManagerId,
                status = person.Status.ToString(),
                capabilities = person.Capabilities,
                email = person.Email,
            }),
        });
    }
}

/// <summary>
/// Gives a person's reporting line: who they report to, up to the top, and who reports to them. It answers the people
/// the staff profile page shows: anyone for those who may see staff, a manager's own people, and the person themselves.
/// </summary>
internal sealed class ReportingLineTool : StaffManagementAIToolBase
{
    /// <summary>
    /// The tool name.
    /// </summary>
    public const string ToolName = "staffReportingLine";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "staffMemberId": { "type": "string", "description": "The person's staff member id." },
            "employeeNumber": { "type": "string", "description": "The person's employee number, when the id is not known." },
            "name": { "type": "string", "description": "The person's name, when neither the id nor the employee number is known. Leave all three out for the signed-in person." }
          },
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => ToolName;

    /// <inheritdoc />
    public override string Description => "Gives a person's reporting line: their manager, their manager's manager and so on, and the people who report to them, with ids. Leave the person out for the signed-in user's own line. Without View staff, it answers only for the user and the people they manage.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async Task<bool> IsAllowedAsync(IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
        => await HasAsync(services, caller, StaffPermissions.ViewStaff)
            || await HasAsync(services, caller, StaffPermissions.ViewOwnStaffProfile)
            || await ManagesAnybodyAsync(services, caller, cancellationToken);

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var manager = services.GetRequiredService<IStaffMemberManager>();
        var callerId = caller.FindFirstValue(ClaimTypes.NameIdentifier);
        StaffMember person;

        if (ReadString(arguments, "staffMemberId") is null && ReadString(arguments, "employeeNumber") is null && ReadString(arguments, "name") is null)
        {
            person = string.IsNullOrEmpty(callerId) ? null : await manager.FindByUserIdAsync(callerId, cancellationToken);

            if (person is null)
            {
                return "Nothing was found: the user is not a staff member. Name the person whose reporting line you want.";
            }
        }
        else
        {
            var canSeeEveryone = await HasAsync(services, caller, StaffPermissions.ViewStaff);
            var scopeService = services.GetRequiredService<IStaffScopeService>();

            async Task<bool> CanSeeAsync(StaffMember candidate)
                => canSeeEveryone
                    || (!string.IsNullOrEmpty(candidate.UserId) && candidate.UserId == callerId)
                    || await scopeService.CanManageAsync(caller, candidate, cancellationToken);

            var (found, error) = await FindStaffAsync(arguments, services, CanSeeAsync, cancellationToken);

            if (error is not null)
            {
                return error;
            }

            person = found;
        }

        var hierarchy = services.GetRequiredService<IStaffHierarchy>();
        var chain = await hierarchy.GetManagerChainAsync(person.ItemId, cancellationToken);
        var reports = await hierarchy.GetReportsAsync(person.ItemId, includeIndirect: false, cancellationToken);

        return Json(new
        {
            id = person.ItemId,
            name = person.DisplayName,
            jobTitle = person.JobTitle,
            reportsTo = chain.Select(item => new { id = item.ItemId, name = item.DisplayName, jobTitle = item.JobTitle }),
            directReports = reports.Select(item => new { id = item.ItemId, name = item.DisplayName, jobTitle = item.JobTitle }),
        });
    }
}

/// <summary>
/// Returns the organization chart the Staff organization chart page draws: the people who work today, of one team (and
/// the teams under it) or of everyone, each under their manager. It needs <see cref="StaffPermissions.ViewStaff"/>, as
/// the page does.
/// </summary>
internal sealed class GetStaffOrgChartTool : StaffManagementAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "getStaffOrgChart";

    /// <summary>
    /// The most people a result lists.
    /// </summary>
    public const int MaxPeople = 500;

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "teamId": { "type": "string", "description": "Only this team and the teams under it." },
            "teamName": { "type": "string", "description": "Only this team and the teams under it, by name, when the id is not known." }
          },
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Returns the reporting tree of everyone who works today, or of one team and the teams under it, as the organization chart page draws it: each person with their id, job title, main team, depth and manager. A person whose manager is outside the chart is at the top.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override Task<bool> IsAllowedAsync(IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
        => HasAsync(services, caller, StaffPermissions.ViewStaff);

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var teams = await services.GetRequiredService<StaffTeamReader>().GetAllAsync(cancellationToken);
        var teamId = ReadString(arguments, "teamId");
        var teamName = ReadString(arguments, "teamName");

        if (teamId is null && teamName is not null)
        {
            teamId = teams.FirstOrDefault(item => string.Equals(item.Name, teamName, StringComparison.OrdinalIgnoreCase))?.ItemId;

            if (teamId is null)
            {
                return $"Nothing was found: there is no team called {teamName}.";
            }
        }
        else if (teamId is not null && !teams.Any(item => item.ItemId == teamId))
        {
            return $"Nothing was found: there is no team with the id '{teamId}'.";
        }

        var today = await GetTodayAsync(services);
        var chart = await StaffDirectoryViews.BuildOrgChartAsync(services.GetRequiredService<IStaffMemberManager>(), teamId, today, cancellationToken);
        var teamNames = teams.Where(item => item.ItemId is not null).ToDictionary(item => item.ItemId, item => item.Name, StringComparer.Ordinal);
        var children = chart.Entries.Where(entry => entry.ParentId is not null).ToLookup(entry => entry.ParentId, StringComparer.Ordinal);
        var people = new List<object>();
        var stack = new Stack<(StaffOrgChartEntry Entry, int Depth)>(chart.Entries.Where(entry => entry.ParentId is null).Reverse().Select(entry => (entry, 0)));

        // Depth first, each manager before the people who report to them, in name order.
        while (stack.Count > 0 && people.Count < MaxPeople)
        {
            var (entry, depth) = stack.Pop();
            var reports = children[entry.Person.ItemId].ToList();

            people.Add(new
            {
                id = entry.Person.ItemId,
                name = entry.Person.DisplayName,
                jobTitle = entry.Person.JobTitle,
                team = entry.Person.PrimaryTeamId is { } primary ? teamNames.GetValueOrDefault(primary) : null,
                managerId = entry.ParentId,
                depth,
                directReports = reports.Count,
            });

            foreach (var report in Enumerable.Reverse(reports))
            {
                stack.Push((report, depth + 1));
            }
        }

        return Json(new
        {
            team = teamId is null ? null : new { id = teamId, name = teamNames.GetValueOrDefault(teamId) },
            date = Date(today),
            count = chart.Entries.Count,
            truncated = chart.Truncated || people.Count < chart.Entries.Count,
            people,
        });
    }
}
