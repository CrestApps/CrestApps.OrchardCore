using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Taxation.BackgroundTasks;
using CrestApps.OrchardCore.Taxation.Core;
using CrestApps.OrchardCore.Taxation.Core.Canada;
using CrestApps.OrchardCore.Taxation.Core.Models;
using CrestApps.OrchardCore.Taxation.Core.Services;
using CrestApps.OrchardCore.Taxation.Core.UnitedStates;
using CrestApps.OrchardCore.Taxation.Deployments;
using CrestApps.OrchardCore.Taxation.Drivers;
using CrestApps.OrchardCore.Taxation.Migrations;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Recipes;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.BackgroundTasks;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Recipes;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Taxation;

/// <summary>
/// Income Tax: the income tax rules, their pages and the built-in income tax provider.
/// </summary>
[Feature(TaxationConstants.Feature.IncomeTax)]
public sealed class IncomeTaxStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddIncomeTaxCore();

        // The rules live in their own YesSql collection, created with the tenant's store.
        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(TaxationConstants.IncomeTaxCollectionName));
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<IncomeTaxRule>, IncomeTaxRuleHandler>());
        // An observer can use the rule manager, which has this handler: the observers are made when a rule is saved.
        services.TryAddScoped(serviceProvider => new Lazy<IEnumerable<IIncomeTaxRuleObserver>>(serviceProvider.GetServices<IIncomeTaxRuleObserver>));
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<IncomeTaxRule>, IncomeTaxRuleObserversHandler>());
        services.AddDataMigration<IncomeTaxMigrations>()
            .AddIndexProvider<IncomeTaxRuleIndexProvider>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<IncomeTaxReciprocity>, IncomeTaxReciprocityHandler>());
        services.AddDataMigration<IncomeTaxReciprocityMigrations>()
            .AddIndexProvider<IncomeTaxReciprocityIndexProvider>();
        services.AddDisplayDriver<IncomeTaxReciprocity, IncomeTaxReciprocityDisplayDriver>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<IncomeTaxCoverage>, IncomeTaxCoverageHandler>());
        services.AddDataMigration<IncomeTaxCoverageMigrations>()
            .AddIndexProvider<IncomeTaxCoverageIndexProvider>();
        services.AddDisplayDriver<IncomeTaxCoverage, IncomeTaxCoverageDisplayDriver>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<IncomeTaxCertificate>, IncomeTaxCertificateHandler>());
        services.AddDataMigration<IncomeTaxCertificateMigrations>()
            .AddIndexProvider<IncomeTaxCertificateIndexProvider>();
        services.AddDisplayDriver<IncomeTaxCertificate, IncomeTaxCertificateDisplayDriver>();
        services.TryAddScoped<CatalogRecipeSeeder>();
        services.AddDisplayDriver<IncomeTaxRule, IncomeTaxRuleDisplayDriver>();
        services.AddDisplayDriver<IncomeTaxRule, IncomeTaxFlatRateDisplayDriver>();
        services.AddDisplayDriver<IncomeTaxRule, IncomeTaxShareOfTaxDisplayDriver>();
        services.AddDisplayDriver<IncomeTaxRule, IncomeTaxTableDisplayDriver>();
        services.AddDisplayDriver<IncomeTaxRule, IncomeTaxFixedAmountDisplayDriver>();
        services.AddDisplayDriver<IncomeTaxRule, IncomeTaxWithholdingDisplayDriver>();
        services.AddIncomeTaxRuleSource(
            IncomeTaxRuleSources.FlatRate,
            global::OrchardCore.Localization.LocalizationSource.Create<IncomeTaxStartup>("Flat rate"),
            global::OrchardCore.Localization.LocalizationSource.Create<IncomeTaxStartup>("A rate on pay, with an optional yearly wage base, threshold, exemption and maximum, or the payer's own rate: Social Security, Medicare, unemployment insurance, CPP, EI."),
            TaxCalculationMethodNames.Percentage,
            position: 10,
            fields: IncomeTaxRuleSources.FlatRateFields);
        services.AddIncomeTaxRuleSource(
            IncomeTaxRuleSources.ShareOfTax,
            global::OrchardCore.Localization.LocalizationSource.Create<IncomeTaxStartup>("Share of another tax"),
            global::OrchardCore.Localization.LocalizationSource.Create<IncomeTaxStartup>("A multiple of another tax of the same pay, such as the employer's share of a contribution (1.4 times EI, once CPP)."),
            TaxCalculationMethodNames.Percentage,
            position: 20,
            fields: IncomeTaxRuleSources.ShareOfTaxFields);
        services.AddIncomeTaxRuleSource(
            IncomeTaxRuleSources.TaxTable,
            global::OrchardCore.Localization.LocalizationSource.Create<IncomeTaxStartup>("Tax table or brackets"),
            global::OrchardCore.Localization.LocalizationSource.Create<IncomeTaxStartup>("A tax table or progressive brackets, optionally on a year's income with the person's election, such as a state or local income tax."),
            position: 30,
            fields: IncomeTaxRuleSources.TaxTableFields);
        services.AddIncomeTaxRuleSource(
            IncomeTaxRuleSources.FixedAmount,
            global::OrchardCore.Localization.LocalizationSource.Create<IncomeTaxStartup>("Fixed amount"),
            global::OrchardCore.Localization.LocalizationSource.Create<IncomeTaxStartup>("The same amount each pay, such as a local head tax."),
            TaxCalculationMethodNames.FixedAmount,
            position: 40,
            fields: IncomeTaxRuleSources.FixedAmountFields);
        services.AddDisplayDriver<PayrollTaxCoverage, PayrollTaxCoverageDisplayDriver>();
        services.AddScoped<PayrollTaxCoverageReader>();
        services.AddScoped<ShippedIncomeTaxRuleCatalog>();
        services.AddDisplayDriver<ShippedIncomeTaxRules, IncomeTaxUpdatesDisplayDriver>();
        services.AddNavigationProvider<IncomeTaxAdminMenu>();
        services.AddPermissionProvider<IncomeTaxPermissionsProvider>();
    }
}

/// <summary>
/// Imports income tax rules with a recipe step.
/// </summary>
[Feature(TaxationConstants.Feature.IncomeTax)]
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class IncomeTaxRecipesStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddRecipeExecutionStep<IncomeTaxRulesRecipeStep>();
        services.AddRecipeExecutionStep<IncomeTaxReciprocityRecipeStep>();
        services.AddRecipeExecutionStep<IncomeTaxCoverageRecipeStep>();
        services.AddRecipeExecutionStep<IncomeTaxCertificateRecipeStep>();
        services.AddScoped<IIncomeTaxRuleRecipeFinder, IncomeTaxRuleRecipeFinder>();
    }
}

/// <summary>
/// Exports income tax rules with a deployment step.
/// </summary>
[Feature(TaxationConstants.Feature.IncomeTax)]
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class IncomeTaxDeploymentStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDeployment<IncomeTaxRulesDeploymentSource, IncomeTaxRulesDeploymentStep, SummaryDeploymentStepDisplayDriver<IncomeTaxRulesDeploymentStep>>();
        services.AddDeployment<IncomeTaxReciprocityDeploymentSource, IncomeTaxReciprocityDeploymentStep, SummaryDeploymentStepDisplayDriver<IncomeTaxReciprocityDeploymentStep>>();
        services.AddDeployment<IncomeTaxCoverageDeploymentSource, IncomeTaxCoverageDeploymentStep, SummaryDeploymentStepDisplayDriver<IncomeTaxCoverageDeploymentStep>>();
        services.AddDeployment<IncomeTaxCertificateDeploymentSource, IncomeTaxCertificateDeploymentStep, SummaryDeploymentStepDisplayDriver<IncomeTaxCertificateDeploymentStep>>();
    }
}

/// <summary>
/// Describes the income tax rules steps to CrestApps Recipes.
/// </summary>
[Feature(TaxationConstants.Feature.IncomeTax)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class IncomeTaxRecipesSchemaStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, IncomeTaxRulesRecipeStepSchema>();
        services.AddScoped<IRecipeStep, IncomeTaxReciprocityRecipeStepSchema>();
        services.AddScoped<IRecipeStep, IncomeTaxCoverageRecipeStepSchema>();
        services.AddDeploymentStepSchema<IncomeTaxCoverageDeploymentStepSchema>();
        services.AddScoped<IRecipeStep, IncomeTaxCertificateRecipeStepSchema>();
        services.AddDeploymentStepSchema<IncomeTaxCertificateDeploymentStepSchema>();
        services.AddDeploymentStepSchema<IncomeTaxReciprocityDeploymentStepSchema>();
        services.AddDeploymentStepSchema<IncomeTaxRulesDeploymentStepSchema>();
    }
}

/// <summary>
/// United States Income Tax: Form W-4 as the federal election and its withholding method, and backup withholding on
/// contractors. The federal rules come as dated recipes.
/// </summary>
[Feature(TaxationConstants.Feature.IncomeTaxUnitedStates)]
public sealed class UnitedStatesIncomeTaxStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddIncomeTaxWithholdingMethod<UnitedStatesFormW4WithholdingMethod>();
        services.AddIncomeTaxRuleSource(
            UnitedStatesIncomeTax.FormW4Method,
            global::OrchardCore.Localization.LocalizationSource.Create<UnitedStatesIncomeTaxStartup>("Federal income tax (Form W-4)"),
            global::OrchardCore.Localization.LocalizationSource.Create<UnitedStatesIncomeTaxStartup>("The IRS percentage method of Publication 15-T, by the filing status and amounts of each person's Form W-4."),
            UnitedStatesIncomeTax.FormW4Method,
            position: 50,
            fields: [.. IncomeTaxRuleSources.WithholdingFields, nameof(IncomeTaxRule.CreditedTaxCodes)]);

        // A state's withholding certificate (MI-W4, M-4, VA-4...) and the annualized method of its withholding guide.
        services.AddIncomeTaxWithholdingMethod<UnitedStatesStateCertificateWithholdingMethod>();
        services.AddIncomeTaxRuleSource(
            UnitedStatesIncomeTax.StateCertificateMethod,
            global::OrchardCore.Localization.LocalizationSource.Create<UnitedStatesIncomeTaxStartup>("State income tax (withholding certificate)"),
            global::OrchardCore.Localization.LocalizationSource.Create<UnitedStatesIncomeTaxStartup>("A state's annualized method, by the exemptions, head of household and extra withholding of each person's state certificate: a no-tax threshold, standard and head of household deductions, exemption amounts, the employee's Social Security and Medicare up to a limit, and the year's brackets (Michigan, Massachusetts, Virginia...)."),
            UnitedStatesIncomeTax.StateCertificateMethod,
            position: 55,
            fields: [.. IncomeTaxRuleSources.WithholdingFields, nameof(IncomeTaxRule.DeductedTaxCodes)]);

        // The states whose guide is a formula with its own steps: every amount of the year is data on the rule.
        services.AddUnitedStatesStateIncomeTax();
        services.AddDataMigration<UnitedStatesReciprocityMigrations>();
        services.AddDataMigration<UnitedStatesCoverageMigrations>();
        services.AddDataMigration<UnitedStatesCertificateMigrations>();
        services.AddShippedTaxRecords<IncomeTaxCertificate, IIncomeTaxCertificateManager>(new ShippedTaxRecordsOptions<IncomeTaxCertificate>
        {
            Id = "withholding-certificates-us",
            Name = LocalizationSource.Create<UnitedStatesIncomeTaxStartup>("Withholding certificates (United States)"),
            Permission = TaxationPermissions.ManageIncomeTaxRules,
            ModuleId = typeof(UnitedStatesIncomeTaxStartup).Assembly.GetName().Name,
            RecipeFileNames = ["payroll-tax-certificates-us.recipe.json"],
            StepName = TaxationConstants.IncomeTaxCertificateRecipeStepName,
            EntriesName = IncomeTaxCertificateRecipeStep.EntriesName,
            NameOf = (_, certificate) => certificate.Name,
        });
        services.AddShippedTaxRecords<IncomeTaxCoverage, IIncomeTaxCoverageManager>(new ShippedTaxRecordsOptions<IncomeTaxCoverage>
        {
            Id = "expected-taxes-us",
            Name = LocalizationSource.Create<UnitedStatesIncomeTaxStartup>("Expected taxes (United States)"),
            Permission = TaxationPermissions.ManageIncomeTaxRules,
            ModuleId = typeof(UnitedStatesIncomeTaxStartup).Assembly.GetName().Name,
            RecipeFileNames = ["payroll-tax-expected-us.recipe.json"],
            StepName = TaxationConstants.IncomeTaxCoverageRecipeStepName,
            EntriesName = IncomeTaxCoverageRecipeStep.EntriesName,
            NameOf = (_, tax) => tax.TaxCode,
        });
        services.AddShippedTaxRecords<IncomeTaxReciprocity, IIncomeTaxReciprocityManager>(new ShippedTaxRecordsOptions<IncomeTaxReciprocity>
        {
            Id = "reciprocity-agreements-us",
            Name = LocalizationSource.Create<UnitedStatesIncomeTaxStartup>("Reciprocity agreements (United States)"),
            Permission = TaxationPermissions.ManageIncomeTaxRules,
            ModuleId = typeof(UnitedStatesIncomeTaxStartup).Assembly.GetName().Name,
            RecipeFileNames = [UnitedStatesReciprocityMigrations.RecipeFileName],
            StepName = TaxationConstants.IncomeTaxReciprocityRecipeStepName,
            EntriesName = IncomeTaxReciprocityRecipeStep.EntriesName,
            NameOf = (_, agreement) => $"{agreement.Work}, {agreement.Home}",
        });
        services.AddDataMigration<QualifiedOvertimeMigrations>();
        services.AddIncomeTaxRuleSource(
            UnitedStatesIncomeTax.StateFormulaMethod,
            global::OrchardCore.Localization.LocalizationSource.Create<UnitedStatesIncomeTaxStartup>("State income tax (state formula)"),
            global::OrchardCore.Localization.LocalizationSource.Create<UnitedStatesIncomeTaxStartup>("The steps of a state's withholding formula, by each person's certificate in that state: deductions, allowances, brackets, credits and rounding, each by filing status. The shipped state rules use it."),
            UnitedStatesIncomeTax.StateFormulaMethod,
            position: 56,
            fields: [.. IncomeTaxRuleSources.WithholdingFields, nameof(IncomeTaxRule.DeductedTaxCodes)]);
        services.AddIncomeTaxCountry(UnitedStatesIncomeTax.Jurisdiction);
        services.AddIncomeTaxCategory(IncomeTaxCategories.ContractorWithholding, global::OrchardCore.Localization.LocalizationSource.Create<UnitedStatesIncomeTaxStartup>("Backup withholding (contractors)"));
    }
}

/// <summary>
/// Canada Income Tax: the TD1 and TP-1015.3 claims, the CRA's federal, provincial and territorial formulas, Revenu
/// Québec's formulas, and the contributions (CPP, QPP, EI, QPIP) as rules. The yearly figures come as dated recipes.
/// </summary>
[Feature(TaxationConstants.Feature.IncomeTaxCanada)]
public sealed class CanadaIncomeTaxStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCanadaIncomeTax();
        services.AddDataMigration<CanadaCoverageMigrations>();
        services.AddDataMigration<CanadaCertificateMigrations>();
        services.AddShippedTaxRecords<IncomeTaxCertificate, IIncomeTaxCertificateManager>(new ShippedTaxRecordsOptions<IncomeTaxCertificate>
        {
            Id = "withholding-certificates-canada",
            Name = LocalizationSource.Create<CanadaIncomeTaxStartup>("Withholding certificates (Canada)"),
            Permission = TaxationPermissions.ManageIncomeTaxRules,
            ModuleId = typeof(CanadaIncomeTaxStartup).Assembly.GetName().Name,
            RecipeFileNames = ["payroll-tax-certificates-canada.recipe.json"],
            StepName = TaxationConstants.IncomeTaxCertificateRecipeStepName,
            EntriesName = IncomeTaxCertificateRecipeStep.EntriesName,
            NameOf = (_, certificate) => certificate.Name,
        });
        services.AddShippedTaxRecords<IncomeTaxCoverage, IIncomeTaxCoverageManager>(new ShippedTaxRecordsOptions<IncomeTaxCoverage>
        {
            Id = "expected-taxes-canada",
            Name = LocalizationSource.Create<CanadaIncomeTaxStartup>("Expected taxes (Canada)"),
            Permission = TaxationPermissions.ManageIncomeTaxRules,
            ModuleId = typeof(CanadaIncomeTaxStartup).Assembly.GetName().Name,
            RecipeFileNames = ["payroll-tax-expected-canada.recipe.json"],
            StepName = TaxationConstants.IncomeTaxCoverageRecipeStepName,
            EntriesName = IncomeTaxCoverageRecipeStep.EntriesName,
            NameOf = (_, tax) => tax.TaxCode,
        });
    }
}

/// <summary>
/// Adds Commerce &gt; Taxation &gt; Income Tax Rules, with the rest of Taxation's setup.
/// </summary>
internal sealed class IncomeTaxAdminMenu : AdminNavigationProvider
{
    internal readonly Microsoft.Extensions.Localization.IStringLocalizer S;

    public IncomeTaxAdminMenu(Microsoft.Extensions.Localization.IStringLocalizer<IncomeTaxAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        builder.AddTaxation(S, taxation => taxation
            .Add(S["Income tax rules"], S["Income tax rules"].PrefixPosition(), rules => rules
                .Id("taxationIncomeTaxRules")
                .Action("Index", "IncomeTaxRules", "CrestApps.OrchardCore.Taxation")
                .Permission(global::CrestApps.OrchardCore.Taxation.Core.TaxationPermissions.ManageIncomeTaxRules)
                .LocalNav())
            .Add(S["Payroll tax coverage"], S["Payroll tax coverage"].PrefixPosition(), coverage => coverage
                .Id("taxationPayrollTaxCoverage")
                .Action("Index", "PayrollTaxCoverage", "CrestApps.OrchardCore.Taxation")
                .Permission(global::CrestApps.OrchardCore.Taxation.Core.TaxationPermissions.ManageIncomeTaxRules)
                .LocalNav())
            .Add(S["Payroll tax updates"], S["Payroll tax updates"].PrefixPosition(), updates => updates
                .Id("taxationPayrollTaxUpdates")
                .Action("Index", "IncomeTaxUpdates", "CrestApps.OrchardCore.Taxation")
                .Permission(global::CrestApps.OrchardCore.Taxation.Core.TaxationPermissions.ManageIncomeTaxRules)
                .LocalNav())
            .Add(S["Reciprocity agreements"], S["Reciprocity agreements"].PrefixPosition(), agreements => agreements
                .Id("taxationReciprocityAgreements")
                .Action("Index", "ReciprocityAgreements", "CrestApps.OrchardCore.Taxation")
                .Permission(global::CrestApps.OrchardCore.Taxation.Core.TaxationPermissions.ManageIncomeTaxRules)
                .LocalNav())
            .Add(S["Expected taxes"], S["Expected taxes"].PrefixPosition(), expected => expected
                .Id("taxationExpectedTaxes")
                .Action("Index", "ExpectedTaxes", "CrestApps.OrchardCore.Taxation")
                .Permission(global::CrestApps.OrchardCore.Taxation.Core.TaxationPermissions.ManageIncomeTaxRules)
                .LocalNav())
            .Add(S["Withholding certificates"], S["Withholding certificates"].PrefixPosition(), certificates => certificates
                .Id("taxationWithholdingCertificates")
                .Action("Index", "WithholdingCertificates", "CrestApps.OrchardCore.Taxation")
                .Permission(global::CrestApps.OrchardCore.Taxation.Core.TaxationPermissions.ManageIncomeTaxRules)
                .LocalNav()));

        return ValueTask.CompletedTask;
    }
}

/// <summary>
/// The permissions to manage income tax rules and to mark them verified.
/// </summary>
internal sealed class IncomeTaxPermissionsProvider : IPermissionProvider
{
    private readonly IEnumerable<Permission> _allPermissions =
    [
        global::CrestApps.OrchardCore.Taxation.Core.TaxationPermissions.ManageIncomeTaxRules,
        global::CrestApps.OrchardCore.Taxation.Core.TaxationPermissions.VerifyIncomeTaxRules,
    ];

    public Task<IEnumerable<Permission>> GetPermissionsAsync()
        => Task.FromResult(_allPermissions);

    public IEnumerable<PermissionStereotype> GetDefaultStereotypes() =>
    [
        new PermissionStereotype
        {
            Name = global::OrchardCore.OrchardCoreConstants.Roles.Administrator,
            Permissions = _allPermissions,
        },
    ];
}
