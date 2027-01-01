using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Recipes;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Payroll;

/// <summary>
/// The tax agencies and holidays as records: what the recipes add, what an import changes and what isn't allowed.
/// </summary>
public sealed class TaxAgencyTests
{
    [Fact]
    public async Task TheRecipes_AddEveryRecord_Once_AndLeaveAnEditedOneAlone()
    {
        await using var harness = await PayRunTests.CreateHarnessAsync(services => services.AddPayrollFilingsCore(), withShippedRecords: false);

        var agencies = ShippedTaxAgencies.Data(ShippedTaxAgencies.UnitedStates, PayrollConstants.TaxAgenciesRecipeStepName, TaxAgenciesRecipeStep.EntriesName)
            .Concat(ShippedTaxAgencies.Data(ShippedTaxAgencies.Canada, PayrollConstants.TaxAgenciesRecipeStepName, TaxAgenciesRecipeStep.EntriesName))
            .ToList();
        var holidays = ShippedTaxAgencies.Data(ShippedTaxAgencies.UnitedStates, PayrollConstants.TaxHolidaysRecipeStepName, TaxHolidaysRecipeStep.EntriesName);

        await harness.RunAsync(async services =>
        {
            Assert.Equal(holidays.Count, await CatalogRecipeSeeder.SeedAsync(services.GetRequiredService<ITaxHolidayManager>(), holidays, null));
            Assert.Equal(agencies.Count, await CatalogRecipeSeeder.SeedAsync(services.GetRequiredService<ITaxAgencyManager>(), agencies, null));
        });

        // The site follows a new limit before the package has it.
        await harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<ITaxAgencyManager>();
            var listed = await manager.FindAsync("US", TaxLiabilityGroups.Withholding, TestContext.Current.CancellationToken);

            Assert.Equal((2500m, 100_000m, 13), (listed.WithReturnBelow, listed.NextDayFrom, listed.CalendarHolidays.Count));

            var agency = await manager.FindByIdAsync(listed.ItemId);

            agency.WithReturnBelow = 3000m;
            await manager.UpdateAsync(agency);
        });

        await harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<ITaxAgencyManager>();

            Assert.Equal(0, await CatalogRecipeSeeder.SeedAsync(manager, agencies, null));
            Assert.Equal(3000m, (await manager.FindAsync("US", TaxLiabilityGroups.Withholding, TestContext.Current.CancellationToken)).WithReturnBelow);
        });
    }

    [Fact]
    public async Task AnEmployersRulesOnAListedAgency_NeverReachTheRecord()
    {
        await using var harness = await PayRunTests.CreateHarnessAsync(services => services.AddPayrollFilingsCore());

        await harness.RunAsync(async services =>
        {
            var agency = await services.GetRequiredService<ITaxAgencyManager>().FindAsync("US", TaxLiabilityGroups.Withholding, TestContext.Current.CancellationToken);

            agency.MovesToWorkingDay = false;
            agency.Lookback = null;
        });

        await harness.RunAsync(async services =>
        {
            var agency = await services.GetRequiredService<ITaxAgencyManager>().FindAsync("US", TaxLiabilityGroups.Withholding, TestContext.Current.CancellationToken);

            Assert.True(agency.MovesToWorkingDay);
            Assert.NotNull(agency.Lookback);
        });
    }

    [Theory]
    [InlineData("""{ "Name": "Second", "Jurisdiction": "us" }""", false)]
    [InlineData("""{ "Name": "Second", "Jurisdiction": "US-CO", "Code": "US-CO-X", "TaxCodes": ["US-CO-FAMLI-EE"] }""", false)]
    [InlineData("""{ "Name": "Levy", "Jurisdiction": "CA-NS", "EmployerLevy": true }""", false)]
    [InlineData("""{ "Name": "New", "Jurisdiction": "US-TX", "Schedules": { "Monthly": { "Due": [ { "Day": 15, "WorkingDays": 3 } ] } } }""", false)]
    [InlineData("""{ "Name": "New", "Jurisdiction": "US-TX", "Lookback": { "Bands": [ { "UpTo": 500, "Schedule": "Quarterly" } ] } }""", false)]
    [InlineData("""{ "Name": "New", "Jurisdiction": "US-TX", "Lookback": { "Bands": [ { "UpTo": 500, "Schedule": "Quarterly" }, { "Schedule": "Monthly" } ] } }""", true)]
    public async Task AnAgency_IsChecked(string data, bool valid)
    {
        await using var harness = await PayRunTests.CreateHarnessAsync(services => services.AddPayrollFilingsCore());

        await harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<ITaxAgencyManager>();

            Assert.Equal(valid, (await manager.ValidateAsync(await manager.NewAsync(JsonNode.Parse(data)))).Succeeded);
        }, commit: false);
    }

    [Theory]
    [InlineData("""{ "Name": "Day", "Calendar": "FederalTax", "Month": 2, "Day": 30 }""", false)]
    [InlineData("""{ "Name": "Day", "Calendar": "FederalTax", "Month": 2 }""", false)]
    [InlineData("""{ "Name": "Day", "Calendar": "Banking", "Month": 2, "Day": 3 }""", false)]
    [InlineData("""{ "Name": "Day", "Calendar": "FederalTax", "Month": 2, "Day": 3, "EveryYears": 4 }""", false)]
    [InlineData("""{ "Name": "Day", "Calendar": "FederalTax", "Month": 2, "Weekday": "Monday", "Week": 5 }""", true)]
    public async Task AHoliday_IsChecked(string data, bool valid)
    {
        await using var harness = await PayRunTests.CreateHarnessAsync(services => services.AddPayrollFilingsCore());

        await harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<ITaxHolidayManager>();

            Assert.Equal(valid, (await manager.ValidateAsync(await manager.NewAsync(JsonNode.Parse(data)))).Succeeded);
        }, commit: false);
    }

    [Fact]
    public void AHolidayWithALastYear_EndsWithIt_AndOneOnTheDayItselfStaysThere()
    {
        var holiday = new TaxHoliday { Month = 7, Day = 4, FirstYear = 2026, LastYear = 2026 };

        // The 4th of July 2026 is a Saturday.
        Assert.Equal([new DateOnly(2026, 7, 4)], TaxHolidayDates.List([holiday], 2026));
        Assert.Empty(TaxHolidayDates.List([holiday], 2027));
        holiday.Observance = TaxHolidayObservance.NextWeekday;
        Assert.Equal([new DateOnly(2026, 7, 6)], TaxHolidayDates.List([holiday], 2026));
    }
}
