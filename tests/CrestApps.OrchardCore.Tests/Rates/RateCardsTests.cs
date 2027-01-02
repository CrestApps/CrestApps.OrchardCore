using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Rates;
using CrestApps.OrchardCore.Rates.Deployments;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Rates.Recipes;
using CrestApps.OrchardCore.Rates.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Rates;

/// <summary>
/// Rate cards: their life cycle (Draft, Active, Retired), the rule that active cards of one scope and currency never
/// overlap, the rules of their lines, and the recipe that imports them with lines named by code.
/// </summary>
public sealed class RateCardsTests
{
    private static readonly RecordRef _acme = new("Account", "acme");

    [Fact]
    public async Task Activate_OverlappingSameScopeAndCurrency_Refused()
    {
        // Arrange
        await using var kit = await RatesKit.CreateAsync();
        await kit.AddCardAsync(card =>
        {
            card.Name = "Standard 2026";
            card.DefaultRate = 120m;
            card.EffectiveTo = new DateOnly(2026, 12, 31);
            card.Status = RateCardStatus.Active;
        });
        var overlapping = await kit.AddCardAsync(card =>
        {
            card.Name = "Standard from December";
            card.DefaultRate = 130m;
            card.EffectiveFrom = new DateOnly(2026, 12, 1);
        });
        var otherCurrency = await kit.AddCardAsync(card =>
        {
            card.Name = "Euro rates";
            card.Currency = "EUR";
            card.DefaultRate = 110m;
        });
        var otherScope = await kit.AddCardAsync(card =>
        {
            card.Name = "Acme";
            card.ScopeKind = RatesConstants.ScopeKinds.Party;
            card.Scope = _acme;
            card.DefaultRate = 100m;
        });

        // Act
        var refused = await ActivateAsync(kit, overlapping.ItemId);
        var euro = await ActivateAsync(kit, otherCurrency.ItemId);
        var acme = await ActivateAsync(kit, otherScope.ItemId);
        var stored = await FindAsync(kit, overlapping.ItemId);

        // Assert
        Assert.Contains(refused, error => error.Contains("Standard 2026", StringComparison.Ordinal));
        Assert.Equal(RateCardStatus.Draft, stored.Status);
        Assert.Empty(euro);
        Assert.Empty(acme);
    }

    [Fact]
    public async Task Activate_AfterTheOtherEnds_Activated()
    {
        // Arrange
        await using var kit = await RatesKit.CreateAsync();
        await kit.AddCardAsync(card =>
        {
            card.DefaultRate = 120m;
            card.EffectiveTo = new DateOnly(2026, 12, 31);
            card.Status = RateCardStatus.Active;
        });
        var next = await kit.AddCardAsync(card =>
        {
            card.Name = "Standard 2027";
            card.DefaultRate = 130m;
            card.EffectiveFrom = new DateOnly(2027, 1, 1);
        });

        // Act
        var errors = await ActivateAsync(kit, next.ItemId);

        // Assert
        Assert.Empty(errors);
        Assert.Equal(RateCardStatus.Active, (await FindAsync(kit, next.ItemId)).Status);
    }

    [Fact]
    public async Task Activate_Retired_Refused()
    {
        // Arrange
        await using var kit = await RatesKit.CreateAsync();
        var card = await kit.AddCardAsync(card =>
        {
            card.DefaultRate = 120m;
            card.Status = RateCardStatus.Active;
        });
        var retired = await kit.Harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IRateCardManager>();

            return await manager.RetireAsync(await manager.FindByIdAsync(card.ItemId));
        });

        // Act
        var errors = await ActivateAsync(kit, card.ItemId);

        // Assert
        Assert.Empty(retired);
        Assert.Single(errors);
        Assert.Equal(RateCardStatus.Retired, (await FindAsync(kit, card.ItemId)).Status);
    }

    [Fact]
    public async Task Line_UnknownStage_Refused()
    {
        // Arrange
        await using var kit = await RatesKit.CreateAsync();
        var role = await kit.AddRoleAsync("TECH", "Technician");

        kit.AddStage("stage-remote", "Remote support");

        // Act
        var errors = await ValidateAsync(kit, card => card.Lines =
        [
            new RateLine { WorkRoleId = role.ItemId, TimeStageId = "stage-remote", Kind = RateLineKind.Fixed, Value = 150m },
            new RateLine { WorkRoleId = role.ItemId, TimeStageId = "stage-gone", Kind = RateLineKind.Fixed, Value = 160m },
        ]);

        // Assert
        var error = Assert.Single(errors);

        Assert.Contains("stage-gone", error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Line_MultiplierWithoutStage_Refused()
    {
        // Arrange
        await using var kit = await RatesKit.CreateAsync();
        var role = await kit.AddRoleAsync("TECH", "Technician");

        // Act
        var errors = await ValidateAsync(kit, card => card.Lines =
        [
            new RateLine { WorkRoleId = role.ItemId, Kind = RateLineKind.Multiplier, Value = 1.5m },
        ]);

        // Assert
        Assert.Single(errors);
    }

    [Fact]
    public async Task Line_SameRoleAndStageTwice_Refused()
    {
        // Arrange
        await using var kit = await RatesKit.CreateAsync();
        var role = await kit.AddRoleAsync("TECH", "Technician");

        // Act
        var errors = await ValidateAsync(kit, card => card.Lines =
        [
            new RateLine { WorkRoleId = role.ItemId, Kind = RateLineKind.Fixed, Value = 150m },
            new RateLine { WorkRoleId = role.ItemId, Kind = RateLineKind.Fixed, Value = 160m },
        ]);

        // Assert
        Assert.Single(errors);
    }

    [Fact]
    public async Task Delete_UsedWorkRole_RefusedByTheCard()
    {
        // Arrange
        await using var kit = await RatesKit.CreateAsync();
        var role = await kit.AddRoleAsync("TECH", "Technician");

        await kit.AddCardAsync(card =>
        {
            card.Name = "Standard";
            card.Lines = [new RateLine { WorkRoleId = role.ItemId, Kind = RateLineKind.Fixed, Value = 150m }];
        });

        // Act
        var uses = await kit.Harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IWorkRoleManager>();

            return await manager.TryDeleteAsync(await manager.FindByIdAsync(role.ItemId));
        });

        // Assert
        Assert.Contains(uses, use => use.Contains("Standard", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Copy_ActiveCard_IsADraftWithTheSameLines()
    {
        // Arrange
        await using var kit = await RatesKit.CreateAsync();
        var role = await kit.AddRoleAsync("TECH", "Technician");
        var card = await kit.AddCardAsync(card =>
        {
            card.Name = "Standard";
            card.Status = RateCardStatus.Active;
            card.Lines = [new RateLine { WorkRoleId = role.ItemId, Kind = RateLineKind.Fixed, Value = 150m }];
        });

        // Act
        var copy = await kit.Harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IRateCardManager>();

            return await manager.CopyAsync(await manager.FindByIdAsync(card.ItemId), "Standard 2027");
        });

        // Assert
        var stored = await FindAsync(kit, copy.ItemId);

        Assert.NotEqual(card.ItemId, stored.ItemId);
        Assert.Equal(RateCardStatus.Draft, stored.Status);
        Assert.Equal("Standard 2027", stored.Name);
        Assert.Equal(150m, Assert.Single(stored.Lines).Value);
    }

    [Fact]
    public async Task RateCards_RecipeWithCodes_ImportsLinesByIdAndRunsTwiceWithoutDuplicates()
    {
        // Arrange
        await using var kit = await RatesKit.CreateAsync();
        var role = await kit.AddRoleAsync("TECH", "Technician");

        kit.AddStage("stage-after-hours", "After hours");

        var recipe = new JsonObject
        {
            ["name"] = RatesConstants.RecipeSteps.RateCards,
            [RateCardsRecipeStep.EntriesName] = new JsonArray(new JsonObject
            {
                ["Name"] = "Standard",
                ["Currency"] = "usd",
                ["ScopeKind"] = "Default",
                ["EffectiveFrom"] = "2026-01-01",
                ["DefaultRate"] = 120,
                ["Status"] = "Active",
                ["Lines"] = new JsonArray(
                    new JsonObject { [RateCardsRecipeStep.WorkRoleCode] = "tech", ["Kind"] = "Fixed", ["Value"] = 150 },
                    new JsonObject { [RateCardsRecipeStep.TimeStageCode] = "After hours", ["Kind"] = "Multiplier", ["Value"] = 1.5 }),
            }),
        };

        // Act
        var first = await kit.Harness.RunAsync(services => RecipeRoundTrip.RunAsync(NewStep(services), recipe.DeepClone().AsObject()));
        var second = await kit.Harness.RunAsync(services => RecipeRoundTrip.RunAsync(NewStep(services), recipe.DeepClone().AsObject()));
        var cards = await kit.Harness.RunAsync(async services => (await services.GetRequiredService<IRateCardManager>().GetAllAsync()).ToList());

        // Assert
        Assert.Empty(first);
        Assert.Empty(second);

        var card = Assert.Single(cards);

        Assert.Equal("USD", card.Currency);
        Assert.Equal(RateCardStatus.Active, card.Status);
        Assert.Equal(120m, card.DefaultRate);
        Assert.Contains(card.Lines, line => line.WorkRoleId == role.ItemId && line.TimeStageId is null && line.Value == 150m);
        Assert.Contains(card.Lines, line => line.WorkRoleId is null && line.TimeStageId == "stage-after-hours" && line.Kind == RateLineKind.Multiplier);
    }

    [Fact]
    public async Task RateCards_ExportThenImport_GiveIdenticalCards()
    {
        // Arrange
        await using var source = await RatesKit.CreateAsync();
        await using var target = await RatesKit.CreateAsync();
        var card = await source.AddCardAsync(card =>
        {
            card.Name = "Acme";
            card.ScopeKind = RatesConstants.ScopeKinds.Party;
            card.Scope = _acme;
            card.DefaultRate = 99.5m;
            card.EffectiveTo = new DateOnly(2026, 12, 31);
        });

        // Act
        var exported = await source.Harness.RunAsync(services => RecipeRoundTrip.ExportAsync(
            new RateCardsDeploymentSource(services.GetRequiredService<IRateCardManager>()),
            new RateCardsDeploymentStep()));
        var errors = await target.Harness.RunAsync(services => RecipeRoundTrip.RunAsync(NewStep(services), exported));
        var imported = await FindAsync(target, card.ItemId);

        // Assert
        Assert.Empty(errors);
        Assert.Equal(
            (card.Name, card.ScopeKind, card.Scope, card.Currency, card.EffectiveFrom, card.EffectiveTo, card.DefaultRate, card.Status),
            (imported.Name, imported.ScopeKind, imported.Scope, imported.Currency, imported.EffectiveFrom, imported.EffectiveTo, imported.DefaultRate, imported.Status));
    }

    private static RateCardsRecipeStep NewStep(IServiceProvider services)
        => new(
            services.GetRequiredService<IRateCardManager>(),
            services.GetRequiredService<IWorkRoleManager>(),
            services.GetRequiredService<CrestApps.OrchardCore.TimeTracker.Services.ITimeStageManager>());

    private static Task<IReadOnlyList<string>> ActivateAsync(RatesKit kit, string id)
        => kit.Harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IRateCardManager>();

            return await manager.ActivateAsync(await manager.FindByIdAsync(id));
        });

    private static Task<RateCard> FindAsync(RatesKit kit, string id)
        => kit.Harness.RunAsync(services => services.GetRequiredService<IRateCardManager>().FindByIdAsync(id).AsTask());

    private static Task<List<string>> ValidateAsync(RatesKit kit, Action<RateCard> configure)
        => kit.Harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IRateCardManager>();
            var card = await manager.NewAsync();

            card.Name = "Card";
            card.Currency = "USD";
            configure(card);

            return (await manager.ValidateAsync(card)).Errors.Select(error => error.ErrorMessage).ToList();
        }, commit: false);
}
