using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Recipes;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Taxation;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.Payroll;

/// <summary>
/// The limits of garnishment orders of the shipped recipe. Tests take them from here, never from a copy.
/// </summary>
internal static class ShippedGarnishmentLimits
{
    /// <summary>
    /// Reads the records as the recipe writes them.
    /// </summary>
    /// <returns>The records.</returns>
    public static IReadOnlyList<JsonObject> Data()
        => [.. CatalogRecipeSeeder.Entries(
            JsonNode.Parse(File.ReadAllText(Path.Combine(ShippedTaxRules.Root(), "src", "Modules", "CrestApps.OrchardCore.Payroll", "Recipes", "payroll-garnishment-limits-us.recipe.json"))),
            PayrollConstants.GarnishmentLimitsRecipeStepName,
            GarnishmentLimitsRecipeStep.EntriesName)];

    /// <summary>
    /// Reads the limits.
    /// </summary>
    /// <returns>The limits.</returns>
    public static List<GarnishmentLimit> List()
        => [.. Data().Select(data => data.Deserialize<GarnishmentLimit>(CatalogDeploymentSerializer.Options))];

    /// <summary>
    /// Finds the limit of an order.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <returns>The limit.</returns>
    public static GarnishmentLimit For(GarnishmentOrder order)
        => GarnishmentLimitManager.Find(List(), order);

    /// <summary>
    /// Gets a manager of some limits, or of the shipped ones.
    /// </summary>
    /// <param name="limits">The limits, or <see langword="null"/>.</param>
    /// <returns>The manager.</returns>
    public static IGarnishmentLimitManager Manager(List<GarnishmentLimit> limits = null)
    {
        var manager = new Mock<IGarnishmentLimitManager>();

        manager.Setup(service => service.FindForAsync(It.IsAny<GarnishmentOrder>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((GarnishmentOrder order, CancellationToken _) => GarnishmentLimitManager.Find(limits ?? List(), order));

        return manager.Object;
    }

    /// <summary>
    /// Adds the limits to a harness that has garnishments.
    /// </summary>
    /// <param name="harness">The harness.</param>
    /// <returns>A task.</returns>
    public static Task SeedAsync(CalendarTestHarness harness)
        => harness.RunAsync(async services =>
        {
            if (services.GetService<GarnishmentLimitStore>() is not { } store)
            {
                return;
            }

            foreach (var limit in List())
            {
                await store.CreateAsync(limit);
            }
        });
}
