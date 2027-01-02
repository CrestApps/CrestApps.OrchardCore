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
/// Work roles: a code is unique whatever its case, a role something uses is never deleted, and a role exported to a
/// recipe imports with the same id and values, matched again by id or code on the next run.
/// </summary>
public sealed class WorkRolesTests
{
    [Fact]
    public async Task WorkRole_CodeUnique()
    {
        // Arrange
        await using var kit = await RatesKit.CreateAsync();
        await kit.AddRoleAsync("TECH", "Technician");

        // Act
        var errors = await kit.Harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IWorkRoleManager>();
            var role = await manager.NewAsync();

            role.Code = " tech ";
            role.Name = "Another technician";

            return (await manager.ValidateAsync(role)).Errors.ToList();
        }, commit: false);

        // Assert
        var error = Assert.Single(errors);

        Assert.Contains(nameof(WorkRole.Code), error.MemberNames);
    }

    [Fact]
    public async Task Delete_InUse_Refused()
    {
        // Arrange
        var usage = new FakeRateUsage();

        await using var kit = await RatesKit.CreateAsync(services => services.AddSingleton<IRateUsage>(usage));
        var role = await kit.AddRoleAsync("TECH", "Technician");

        usage.Uses[new RecordRef(RatesConstants.RecordKinds.WorkRole, role.ItemId)] = ["2 rate cards"];

        // Act
        var uses = await kit.Harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IWorkRoleManager>();

            return await manager.TryDeleteAsync(await manager.FindByIdAsync(role.ItemId));
        });
        var stored = await kit.Harness.RunAsync(services => services.GetRequiredService<IWorkRoleManager>().FindByIdAsync(role.ItemId).AsTask());

        // Assert
        Assert.Equal(["2 rate cards"], uses);
        Assert.NotNull(stored);
    }

    [Fact]
    public async Task Delete_NotInUse_Deleted()
    {
        // Arrange
        await using var kit = await RatesKit.CreateAsync(services => services.AddSingleton<IRateUsage>(new FakeRateUsage()));
        var role = await kit.AddRoleAsync("TECH", "Technician");

        // Act
        var uses = await kit.Harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IWorkRoleManager>();

            return await manager.TryDeleteAsync(await manager.FindByIdAsync(role.ItemId));
        });
        var stored = await kit.Harness.RunAsync(services => services.GetRequiredService<IWorkRoleManager>().FindByIdAsync(role.ItemId).AsTask());

        // Assert
        Assert.Empty(uses);
        Assert.Null(stored);
    }

    [Fact]
    public async Task WorkRoles_ExportThenImport_GiveIdenticalRoles_WithoutDuplicatesOnASecondRun()
    {
        // Arrange
        await using var source = await RatesKit.CreateAsync();
        await using var target = await RatesKit.CreateAsync();
        var tech = await source.AddRoleAsync("TECH", "Technician");
        var pm = await source.AddRoleAsync("PM", "Project Manager");

        // Act
        var exported = await source.Harness.RunAsync(services => RecipeRoundTrip.ExportAsync(
            new WorkRolesDeploymentSource(services.GetRequiredService<IWorkRoleManager>()),
            new WorkRolesDeploymentStep()));
        var first = await target.Harness.RunAsync(services => RecipeRoundTrip.RunAsync(new WorkRolesRecipeStep(services.GetRequiredService<IWorkRoleManager>()), exported));
        var second = await target.Harness.RunAsync(services => RecipeRoundTrip.RunAsync(new WorkRolesRecipeStep(services.GetRequiredService<IWorkRoleManager>()), exported));
        var roles = await target.Harness.RunAsync(async services => (await services.GetRequiredService<IWorkRoleManager>().GetAllAsync()).OrderBy(role => role.Code).ToList());

        // Assert
        Assert.Equal(RatesConstants.RecipeSteps.WorkRoles, exported["name"].GetValue<string>());
        Assert.Empty(first);
        Assert.Empty(second);
        Assert.Collection(
            roles,
            role => Assert.Equal((pm.ItemId, "PM", "Project Manager", true), (role.ItemId, role.Code, role.Name, role.Active)),
            role => Assert.Equal((tech.ItemId, "TECH", "Technician", true), (role.ItemId, role.Code, role.Name, role.Active)));
    }

    [Fact]
    public async Task WorkRoles_RecipeWithoutId_MatchesTheRoleByCode()
    {
        // Arrange
        await using var kit = await RatesKit.CreateAsync();
        var tech = await kit.AddRoleAsync("TECH", "Technician");
        var recipe = new JsonObject
        {
            ["name"] = RatesConstants.RecipeSteps.WorkRoles,
            [WorkRolesRecipeStep.EntriesName] = new JsonArray(new JsonObject
            {
                ["Code"] = "tech",
                ["Name"] = "Field Technician",
            }),
        };

        // Act
        var errors = await kit.Harness.RunAsync(services => RecipeRoundTrip.RunAsync(new WorkRolesRecipeStep(services.GetRequiredService<IWorkRoleManager>()), recipe));
        var roles = await kit.Harness.RunAsync(async services => (await services.GetRequiredService<IWorkRoleManager>().GetAllAsync()).ToList());

        // Assert
        Assert.Empty(errors);

        var role = Assert.Single(roles);

        Assert.Equal((tech.ItemId, "TECH", "Field Technician"), (role.ItemId, role.Code, role.Name));
    }

    internal sealed class FakeRateUsage : IRateUsage
    {
        public Dictionary<RecordRef, IReadOnlyList<string>> Uses { get; } = [];

        public Task<IReadOnlyList<string>> GetUsagesAsync(RecordRef record, CancellationToken cancellationToken = default)
            => Task.FromResult(Uses.TryGetValue(record, out var uses) ? uses : []);
    }
}
