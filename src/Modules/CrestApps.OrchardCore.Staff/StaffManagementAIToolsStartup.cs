using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.Staff.AI;
using CrestApps.OrchardCore.Staff.AI.Access;
using CrestApps.OrchardCore.Users.Core.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Staff;

/// <summary>
/// Registers the staff record and capability AI tools whenever the Staff and AI features are on, beside the older
/// <c>staffFind</c> and <c>staffReportingLine</c>. Each checks the permission or the staff scope of the matching staff
/// page; the deletes and <c>terminateStaffMember</c> ask for approval.
/// </summary>
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class StaffManagementAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="StaffManagementAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public StaffManagementAIToolsStartup(IStringLocalizer<StaffManagementAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddScoped<StaffCapabilityToolScope>();

        services.AddCoreAITool<GetStaffMemberTool>(GetStaffMemberTool.TheName)
            .WithTitle(S["Get staff member"])
            .WithDescription(S["Returns one staff member's full record: employment details, manager, team memberships with dates and roles, capabilities, linked user, employment history and, when you may see it, date of birth."])
            .WithCategory(S["Staff"])
            .AsRead()
            .RequirePolicy<ViewStaffRecordPolicy>()
            .Selectable();

        services.AddCoreAITool<GetStaffPayTool>(GetStaffPayTool.TheName)
            .WithTitle(S["Get staff pay"])
            .WithDescription(S["Returns what one staff member is paid: hourly rates, salaries, the cost of an hour and the commission rate. You confirm your password on the site first."])
            .WithCategory(S["Staff"])
            .AsRead()
            .RequirePolicy<ConfirmPasswordPolicy<ViewStaffPayPolicy>>()
            .Selectable();

        services.AddCoreAITool<SaveStaffMemberTool>(SaveStaffMemberTool.TheName)
            .WithTitle(S["Save staff member"])
            .WithDescription(S["Creates a staff member or updates one: job title, employment type, status ('Active', 'OnLeave' or 'Suspended'), dates, manager, time zone, locations, contracted hours, capabilities and team memberships; can link a user account once. Ending someone's employment is terminateStaffMember."])
            .WithCategory(S["Staff"])
            .AsWrite()
            .RequirePolicy<ManageStaffMemberPolicy>()
            .Selectable();

        services.AddCoreAITool<TerminateStaffMemberTool>(TerminateStaffMemberTool.TheName)
            .WithTitle(S["Terminate staff member"])
            .WithDescription(S["Ends a staff member's employment, now or after a last working day still to come. Terminating offboards the person in the other modules (shifts, dispatch visits, contact center, phone extension), as the staff editor's 'Terminated' status does, and cannot be undone. It needs the staff member's ID, or the exact e-mail address or employee number of one person; a name only lists who matches."])
            .WithCategory(S["Staff"])
            .AsDestructive()
            .RequirePolicy<ManageStaffMemberPolicy>()
            .Selectable();

        services.AddCoreAITool<DeleteStaffMemberTool>(DeleteStaffMemberTool.TheName)
            .WithTitle(S["Delete staff member"])
            .WithDescription(S["Deletes a staff record. It is refused while people still report to them; end their employment with terminateStaffMember instead to keep their history."])
            .WithCategory(S["Staff"])
            .AsDestructive()
            .RequirePermission(StaffPermissions.ManageStaff)
            .Selectable();

        services.AddCoreAITool<ListStaffCapabilitiesTool>(ListStaffCapabilitiesTool.TheName)
            .WithTitle(S["List staff capabilities"])
            .WithDescription(S["Lists the kinds of work staff can be given (such as technician, agent, cashier), built-in and custom, with whether each is enabled."])
            .WithCategory(S["Staff"])
            .AsRead()
            .RequirePermission(StaffPermissions.ViewStaff)
            .Selectable();

        services.AddCoreAITool<SaveStaffCapabilityTool>(SaveStaffCapabilityTool.TheName)
            .WithTitle(S["Save staff capability"])
            .WithDescription(S["Creates a custom capability or changes the display name, description, position and enabled flag of any capability."])
            .WithCategory(S["Staff"])
            .AsWrite()
            .RequirePermission(StaffPermissions.ManageStaff)
            .Selectable();

        services.AddCoreAITool<DeleteStaffCapabilityTool>(DeleteStaffCapabilityTool.TheName)
            .WithTitle(S["Delete staff capability"])
            .WithDescription(S["Deletes a custom capability, or resets a built-in one to its defaults. Staff who had a deleted capability keep it until they are next saved."])
            .WithCategory(S["Staff"])
            .AsDestructive()
            .RequirePermission(StaffPermissions.ManageStaff)
            .Selectable();
    }
}
