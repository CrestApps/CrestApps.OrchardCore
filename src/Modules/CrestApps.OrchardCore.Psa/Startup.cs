using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Psa.Drivers;
using CrestApps.OrchardCore.Psa.Navigation;
using CrestApps.OrchardCore.Psa.Recipes;
using CrestApps.OrchardCore.Psa.Services;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Psa;

/// <summary>
/// The PSA feature: Settings > PSA, its permission, and the Get Started checklist.
/// </summary>
public sealed class Startup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddPermissionProvider<PsaPermissionProvider>();
        services.AddSiteDisplayDriver<PsaSettingsDisplayDriver>();
        services.AddSiteSettingsPermission(PsaConstants.SettingsGroupId, PsaPermissions.ManagePsaSettings);
        services.AddNavigationProvider<PsaSettingsAdminMenu>();

        // The admins of the customer accounts are put in the recipe's Portal Administrator role, which its two-factor
        // setting names, unless the tenant's configuration names another role (or none).
        services.PostConfigure<AccountMembersOptions>(options => options.AdministratorRoleName ??= PsaConstants.Roles.PortalAdministrator);

        services.AddScoped<PsaChecklist>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IPsaChecklistStep, CompanyProfileChecklistStep>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IPsaChecklistStep, EmailChecklistStep>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IPsaChecklistStep, BusinessHoursChecklistStep>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IPsaChecklistStep, ServiceLevelsChecklistStep>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IPsaChecklistStep, StagesAndRatesChecklistStep>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IPsaChecklistStep, AccountsChecklistStep>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IPsaChecklistStep, StaffChecklistStep>());
    }
}

/// <summary>
/// Describes the PSA settings to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class RecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddScoped<ISiteSettingsSchemaDefinition, PsaSettingsSchema>();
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
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IPsaChecklistStep, AgreementsChecklistStep>());
    }
}

/// <summary>
/// The default approval period of Settings > PSA, for people without a pay schedule, when Time Approval is enabled.
/// </summary>
[RequireFeatures(CrestApps.OrchardCore.TimeTracker.TimeTrackerConstants.Features.Approvals)]
public sealed class TimeApprovalStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddEnumerable(ServiceDescriptor.Scoped<CrestApps.OrchardCore.TimeTracker.Services.ITimeApprovalPeriodProvider, PsaTimeApprovalPeriodProvider>());
    }
}

/// <summary>
/// The Billing card of Settings > PSA, the default invoice grouping of billing review, when Invoicing Billing is enabled.
/// </summary>
[RequireFeatures(CrestApps.OrchardCore.Invoicing.InvoicingConstants.Features.Billing)]
public sealed class BillingStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddSiteDisplayDriver<PsaBillingSettingsDisplayDriver>();
    }
}
