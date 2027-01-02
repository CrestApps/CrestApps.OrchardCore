using System.Text.Json.Nodes;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.ExchangeRates.Models;
using CrestApps.OrchardCore.ExchangeRates.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Invoicing;

/// <summary>
/// The records a recipe step makes through their managers keep what the recipe gives. Late-fee policies, usage meters and
/// exchange rates used to come out empty, so a recipe could not create them and its changes were lost.
/// </summary>
public sealed class CatalogRecipeImportTests
{
    [Fact]
    public Task ALateFeePolicy_IsMadeAndChangedFromItsJson()
        => CheckAsync<LateFeePolicy, ILateFeePolicyManager>(
            new JsonObject { ["Name"] = "Standard", ["Kind"] = "Percent", ["Percent"] = 1.5m, ["GraceDays"] = 10 },
            new JsonObject { ["GraceDays"] = 15 },
            policy => $"{policy.Name} {policy.Kind} {policy.GraceDays}",
            "Standard Percent 10",
            "Standard Percent 15");

    [Fact]
    public Task AUsageMeter_IsMadeAndChangedFromItsJson()
        => CheckAsync<UsageMeter, IUsageMeterManager>(
            new JsonObject { ["Name"] = "API calls", ["Code"] = "api-calls" },
            new JsonObject { ["Name"] = "Calls" },
            meter => $"{meter.Name} {meter.Code}",
            "API calls api-calls",
            "Calls api-calls");

    [Fact]
    public Task AnExchangeRate_IsMadeAndChangedFromItsJson()
        => CheckAsync<ExchangeRate, IExchangeRateManager>(
            new JsonObject { ["Currency"] = "EUR", ["BaseCurrency"] = "USD", ["Rate"] = 1.1m, ["Date"] = "2026-11-01" },
            new JsonObject { ["Rate"] = 1.2m },
            rate => $"{rate.Currency} {rate.BaseCurrency} {rate.Rate}",
            "EUR USD 1.1",
            "EUR USD 1.2");

    private static async Task CheckAsync<T, TManager>(JsonObject data, JsonObject change, Func<T, string> describe, string made, string changed)
        where T : CatalogItem, new()
        where TManager : ICatalogManager<T>
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();

        // Act
        var (entry, errors) = await harness.InScopeAsync(async services =>
        {
            var manager = services.GetRequiredService<TManager>();
            var created = await manager.NewAsync(data, TestContext.Current.CancellationToken);
            var validation = await manager.ValidateAsync(created, TestContext.Current.CancellationToken);

            await manager.CreateAsync(created, TestContext.Current.CancellationToken);

            return (created, string.Join(" ", validation.Errors.Select(error => error.ErrorMessage)));
        });
        var updated = await harness.InScopeAsync(async services =>
        {
            var manager = services.GetRequiredService<TManager>();
            var stored = await manager.FindByIdAsync(entry.ItemId, TestContext.Current.CancellationToken);

            await manager.UpdateAsync(stored, change, TestContext.Current.CancellationToken);

            return stored;
        });

        // Assert
        Assert.Equal(string.Empty, errors);
        Assert.Equal(made, describe(entry));
        Assert.Equal(changed, describe(updated));
    }
}
