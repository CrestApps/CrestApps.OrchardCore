using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.DataSources;
using CrestApps.OrchardCore.Payroll.Drivers;
using CrestApps.OrchardCore.Payroll.Migrations;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Taxation.Core.TaxForms;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Data.Migration;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll;

/// <summary>
/// United States Payroll Filings: adds the federal tax forms (Forms 941, 940, 945, W-2 and 1099-NEC) as tax form
/// records from the United States tax forms recipe, the first time the feature is on, the functions only they call, the
/// overtime premium federal law requires on each pay, and the pay profile's United States tax forms card. Form W-4 and the federal rules are Taxation's United States Income Tax.
/// </summary>
[Feature(PayrollConstants.Features.UnitedStates)]
public sealed class UnitedStatesStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddTaxFormFunctions<UnitedStatesTaxFormFunctions>();
        services.AddDataMigration<UnitedStatesTaxFormsMigrations>();
        services.AddDisplayDriver<EmployeePayProfile, PayProfileUnitedStatesDisplayDriver>();
        services.AddDisplayDriver<Employer, EmployerUnitedStatesDisplayDriver>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IPayCalculationStep, QualifiedOvertimePayCalculationStep>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IPayrollFilingContributor, FutaCreditReductionSchedule>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IPayrollFilingContributor, FederalLiabilitySchedule>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IPayrollFilingContributor, FederalCorrections>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ITaxLiabilityContributor, FutaCreditReductionSchedule>());
    }
}

/// <summary>
/// The W-2, state W-2, 1099-NEC and quarterly state wage records data sets, with their files: the SSA's and the states'
/// W-2 files, the CSV file of the IRIS Taxpayer Portal and the states' quarterly wage files, with Data Pipelines Core on.
/// </summary>
[Feature(PayrollConstants.Features.UnitedStates)]
[RequireFeatures(OrchardCoreFeatureIds.DataPipelinesCore)]
public sealed class UnitedStatesDataSourcesStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IPayrollDataSet, WageRecordsDataSet>();
        services.TryAddScoped<FileTaxIdReader>();
        services.AddDataFileFormat<Efw2DataFileFormat>();
        services.AddScoped<IPayrollDataSet, StateWageRecordsDataSet>();
        services.AddScoped<IPayrollDataSet, StateW2RecordsDataSet>();
        services.AddDataFileFormat<StateWageTextFileFormat>();
        services.AddDataFileFormat<StateWageCsvFileFormat>();
        services.AddDataFileFormat<StateW2DataFileFormat>();
        services.AddScoped<IPayrollDataSet, ContractorRecordsDataSet>();
        services.AddDataFileFormat<IrisContractorDataFileFormat>();
    }
}

