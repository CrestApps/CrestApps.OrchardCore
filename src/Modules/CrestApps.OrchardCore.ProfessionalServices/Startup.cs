using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.ProfessionalServices.Drivers;
using CrestApps.OrchardCore.ProfessionalServices.Navigation;
using CrestApps.OrchardCore.ProfessionalServices.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.ProfessionalServices;

/// <summary>
/// The Professional Services feature: Settings > Professional services, its permission, and the Get Started checklist.
/// </summary>
public sealed class Startup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddPermissionProvider<ProfessionalServicesPermissionProvider>();
        services.AddSiteDisplayDriver<ProfessionalServicesSettingsDisplayDriver>();
        services.AddSiteSettingsPermission(ProfessionalServicesConstants.SettingsGroupId, ProfessionalServicesPermissions.ManageProfessionalServicesSettings);
        services.AddNavigationProvider<ProfessionalServicesSettingsAdminMenu>();

        // The admins of the customer accounts are put in the recipe's Portal Administrator role, which its two-factor
        // setting names, unless the tenant's configuration names another role (or none).
        services.PostConfigure<AccountMembersOptions>(options => options.AdministratorRoleName ??= ProfessionalServicesConstants.Roles.PortalAdministrator);

        services.AddScoped<ProfessionalServicesChecklist>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IProfessionalServicesChecklistStep, CompanyProfileChecklistStep>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IProfessionalServicesChecklistStep, EmailChecklistStep>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IProfessionalServicesChecklistStep, BusinessHoursChecklistStep>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IProfessionalServicesChecklistStep, ServiceLevelsChecklistStep>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IProfessionalServicesChecklistStep, StagesAndRatesChecklistStep>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IProfessionalServicesChecklistStep, AccountsChecklistStep>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IProfessionalServicesChecklistStep, StaffChecklistStep>());
    }
}
