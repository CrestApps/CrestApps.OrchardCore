using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.Staff.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Staff;

/// <summary>
/// Adds the Staff Agent while the Staff and AI features are on. The team tools (<c>listTeamMembers</c> and the
/// <c>team</c> records) join when Teams is on, <c>setStaffPay</c> with Staff Compensation and <c>getStaffOrgChart</c> with the
/// Organization Chart feature.
/// </summary>
[Feature(StaffConstants.Features.Staff)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "staff-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIAgentStartup(IStringLocalizer<AIAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["Staff Agent"];
            agent.Description = S["Works with the people who work for the business: finds staff by name, job title, team, capability or status, shows a staff member's full record, reporting line and the organization chart, adds and updates staff members, sets their pay (hourly rates or salaries, hourly cost and commission), ends their employment or deletes their record, manages the capabilities staff can be given, lists who is in a team on a day, and creates and changes teams. Hand it any job about staff members, employees, managers, reporting lines, the org chart, staff pay, capabilities or teams. Pass the names, staff member ids, email addresses or employee numbers, job titles, managers, teams, statuses, dates, pay amounts and capabilities the user gave."];
            agent.Instructions = """
                You work with the staff members of the business, their pay, their capabilities and their teams.
                - Find a person with staffFind (filter by status or team; page through long lists) and read the record with getStaffMember before you change it. staffReportingLine shows who a person reports to and who reports to them; with no person it is the user's own line. getStaffOrgChart gives the whole reporting tree, or one team's.
                - Use saveStaffMember to add a person or change their details, status, manager, capabilities and team memberships. To end someone's employment use terminateStaffMember, not a status change: it offboards the person in the other modules and cannot be undone.
                - terminateStaffMember needs the staff member's id, or the exact email address or employee number of one person; a name only lists who matches.
                - deleteStaffMember is refused while people still report to the person; terminateStaffMember keeps their history instead.
                - setStaffPay changes pay only with the amounts and dates the user gave. Add a raise with addRates or addSalaries from its first day; rates and salaries replace every row. Pay is private: when the answer gives a password confirmation link, pass it to the user and stop. A person changes their own pay only when the site allows it.
                - Check the capabilities with listStaffCapabilities before you give one to a person or change it with saveStaffCapability.
                - For teams, use listRecords and getRecord (and saveRecord / deleteRecord) with the record kind team; listRecords with no kind lists the kinds. listTeamMembers shows who is in a team on a day.
                """;

            agent.AddTools(
                "staffFind",
                "staffReportingLine",
                "getStaffOrgChart",
                GetStaffMemberTool.TheName,
                SaveStaffMemberTool.TheName,
                "setStaffPay",
                TerminateStaffMemberTool.TheName,
                DeleteStaffMemberTool.TheName,
                ListStaffCapabilitiesTool.TheName,
                SaveStaffCapabilityTool.TheName,
                DeleteStaffCapabilityTool.TheName,
                "listTeamMembers",
                "listRecords",
                "getRecord",
                "saveRecord",
                "deleteRecord");
        });
    }
}
