using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.ProfessionalServices.Drivers;
using CrestApps.OrchardCore.ProfessionalServices.Navigation;
using CrestApps.OrchardCore.ProfessionalServices.Recipes;
using CrestApps.OrchardCore.ProfessionalServices.Services;
using CrestApps.OrchardCore.Recipes.Core;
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

/// <summary>
/// Describes the professional services settings to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class RecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddScoped<ISiteSettingsSchemaDefinition, ProfessionalServicesSettingsSchema>();
}

/// <summary>
/// The agreements step of the Get Started checklist, when Agreements is enabled.
/// </summary>
[RequireFeatures(AgreementsConstants.Features.Agreements)]
public sealed class AgreementsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IProfessionalServicesChecklistStep, AgreementsChecklistStep>());
    }
}

/// <summary>
/// The default approval period of Settings > Professional services, for people without a pay schedule, when Time Approval is enabled.
/// </summary>
[RequireFeatures(CrestApps.OrchardCore.TimeTracker.TimeTrackerConstants.Features.Approvals)]
public sealed class TimeApprovalStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddEnumerable(ServiceDescriptor.Scoped<CrestApps.OrchardCore.TimeTracker.Services.ITimeApprovalPeriodProvider, ProfessionalServicesTimeApprovalPeriodProvider>());
    }
}

/// <summary>
/// The Billing card of Settings > Professional services, the default invoice grouping of billing review, when Invoicing Billing is enabled.
/// </summary>
[RequireFeatures(CrestApps.OrchardCore.Invoicing.InvoicingConstants.Features.Billing)]
public sealed class BillingStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddSiteDisplayDriver<ProfessionalServicesBillingSettingsDisplayDriver>();
    }
}
