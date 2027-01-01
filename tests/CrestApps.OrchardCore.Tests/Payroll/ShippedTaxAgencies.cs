using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Taxation;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Payroll;

/// <summary>
/// The tax agencies and holidays of the shipped recipes. Tests take them from here, never from a copy.
/// </summary>
internal static class ShippedTaxAgencies
{
    /// <summary>The name of the United States recipe.</summary>
    public const string UnitedStates = "us";

    /// <summary>The name of the Canadian recipe.</summary>
    public const string Canada = "canada";

    /// <summary>The code of Ontario's employer levy.</summary>
    public const string Ontario = "CA-ON-EHT";

    /// <summary>The code of British Columbia's employer levy.</summary>
    public const string BritishColumbia = "CA-BC-EHT";

    /// <summary>
    /// Reads the agencies of a recipe as the manager lists them, with the holidays they follow.
    /// </summary>
    /// <param name="country">The recipe.</param>
    /// <returns>The agencies.</returns>
    public static List<TaxAgency> List(string country)
    {
        var agencies = Read<TaxAgency>(country, PayrollConstants.TaxAgenciesRecipeStepName, "Agencies");
        var holidays = Holidays();

        foreach (var agency in agencies)
        {
            agency.CalendarHolidays = [.. holidays.Where(holiday => holiday.Calendar == agency.Holidays)];
        }

        return agencies;
    }

    /// <summary>
    /// Reads the legal holidays of the United States recipe.
    /// </summary>
    /// <returns>The holidays.</returns>
    public static List<TaxHoliday> Holidays()
        => Read<TaxHoliday>(UnitedStates, PayrollConstants.TaxHolidaysRecipeStepName, "Holidays");

    /// <summary>
    /// Adds the records of a recipe to a harness, without the checks of each.
    /// </summary>
    /// <param name="harness">The harness.</param>
    /// <param name="country">The recipe.</param>
    /// <returns>A task.</returns>
    public static Task SeedAsync(CalendarTestHarness harness, string country)
        => harness.RunAsync(async services =>
        {
            // A harness without the filings has no agencies.
            if (services.GetService<TaxAgencyStore>() is not { } store)
            {
                return;
            }

            foreach (var agency in List(country))
            {
                await store.CreateAsync(agency);
            }

            if (country == UnitedStates)
            {
                foreach (var holiday in Holidays())
                {
                    await services.GetRequiredService<TaxHolidayStore>().CreateAsync(holiday);
                }
            }
        });

    /// <summary>
    /// Reads the records of a step as a recipe writes them.
    /// </summary>
    /// <param name="country">The recipe.</param>
    /// <param name="step">The step.</param>
    /// <param name="entries">The member with the records.</param>
    /// <returns>The records.</returns>
    public static IReadOnlyList<JsonObject> Data(string country, string step, string entries)
        => [.. CatalogRecipeSeeder.Entries(
            JsonNode.Parse(File.ReadAllText(Path.Combine(ShippedTaxRules.Root(), "src", "Modules", "CrestApps.OrchardCore.Payroll", "Recipes", $"payroll-tax-agencies-{country}.recipe.json"))),
            step,
            entries)];

    private static List<T> Read<T>(string country, string step, string entries)
        => [.. Data(country, step, entries).Select(data => data.Deserialize<T>(CatalogDeploymentSerializer.Options))];
}
