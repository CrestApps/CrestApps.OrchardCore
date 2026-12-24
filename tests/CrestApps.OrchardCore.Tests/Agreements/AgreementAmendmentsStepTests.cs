using System.Text.Json.Nodes;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Core.Indexes;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Recipes;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Agreements;

/// <summary>
/// The AgreementAmendments recipe step brings amendments in through their rules: the step's values are applied, and an
/// amendment without its agreement, its reason or its number is refused.
/// </summary>
public sealed class AgreementAmendmentsStepTests
{
    private const string AmendmentId = "4k1d3m2n5p6q7r8s9t0v1w2x3y";

    [Fact]
    public async Task TheStep_BringsAnAmendmentIn_WithItsValues()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync();
        var step = Step("""
            {
              "ItemId": "4k1d3m2n5p6q7r8s9t0v1w2x3y",
              "AgreementId": "agreement-1",
              "AgreementNumber": "AGR-0001",
              "Sequence": 2,
              "EffectiveDate": "2026-12-01",
              "Reason": "Branch added",
              "Changes": ["Notes"]
            }
            """);

        // Act
        var errors = await harness.RunAsync(services => RecipeRoundTrip.RunAsync(new AgreementAmendmentsRecipeStep(services.GetRequiredService<ICatalogManager<AgreementAmendment>>()), step));
        var amendment = await harness.RunAsync(async services => await services.GetRequiredService<ICatalogManager<AgreementAmendment>>().FindByIdAsync(AmendmentId));

        // Assert
        Assert.Empty(errors);
        Assert.Equal(("agreement-1", "AGR-0001", 2, new DateOnly(2026, 12, 1), "Branch added"), (amendment.AgreementId, amendment.AgreementNumber, amendment.Sequence, amendment.EffectiveDate, amendment.Reason));
        Assert.Equal(["Notes"], amendment.Changes);
    }

    // What is kept already follows no rule of a new change: neither its day nor who gave no reason matters.
    [Theory]
    [InlineData("2020-01-31")]
    [InlineData("2027-06-01")]
    public async Task TheStep_BringsAnAmendmentIn_WhateverItsDay_AndWithoutAReasonGiven(string day)
    {
        // Arrange: the text a save without a reason is kept with.
        await using var harness = await CreateHarnessAsync();
        var step = Step($$"""{ "ItemId": "{{AmendmentId}}", "AgreementId": "agreement-1", "Sequence": 1, "EffectiveDate": "{{day}}", "Reason": "Changed without a reason given." }""");

        // Act
        var errors = await harness.RunAsync(services => RecipeRoundTrip.RunAsync(new AgreementAmendmentsRecipeStep(services.GetRequiredService<ICatalogManager<AgreementAmendment>>()), step));
        var amendment = await harness.RunAsync(async services => await services.GetRequiredService<ICatalogManager<AgreementAmendment>>().FindByIdAsync(AmendmentId));

        // Assert
        Assert.Empty(errors);
        Assert.Equal(DateOnly.Parse(day, System.Globalization.CultureInfo.InvariantCulture), amendment.EffectiveDate);
    }

    [Theory]
    [InlineData("""{ "Sequence": 1, "Reason": "Branch added" }""")]
    [InlineData("""{ "AgreementId": "agreement-1", "Sequence": 1 }""")]
    [InlineData("""{ "AgreementId": "agreement-1", "Sequence": 0, "Reason": "Branch added" }""")]
    public async Task TheStep_RefusesAnAmendment_WithoutItsAgreementReasonOrNumber(string entry)
    {
        // Arrange
        await using var harness = await CreateHarnessAsync();

        // Act
        var errors = await harness.RunAsync(services => RecipeRoundTrip.RunAsync(new AgreementAmendmentsRecipeStep(services.GetRequiredService<ICatalogManager<AgreementAmendment>>()), Step(entry)));
        var amendments = await harness.RunAsync(async services => await services.GetRequiredService<ICatalogManager<AgreementAmendment>>().GetAllAsync());

        // Assert
        Assert.NotEmpty(errors);
        Assert.Empty(amendments);
    }

    private static JsonObject Step(string entry)
        => new()
        {
            ["name"] = AgreementAmendmentsRecipeStep.RecipeStepName,
            [AgreementAmendmentsRecipeStep.EntriesName] = new JsonArray(JsonNode.Parse(entry)),
        };

    private static Task<CalendarTestHarness> CreateHarnessAsync()
        => CalendarTestHarness.CreateAsync(
            services =>
            {
                services.AddAgreementsCore();
                services.AddScoped<ICatalogEntryHandler<AgreementAmendment>, AgreementAmendmentHandler>();
                services.AddSingleton(Mock.Of<IClock>(value => value.UtcNow == new DateTime(2026, 12, 1, 15, 0, 0, DateTimeKind.Utc)));
            },
            AgreementsIndexSchema.CreateAsync,
            [new AgreementAmendmentIndexProvider()],
            [AgreementsConstants.CollectionName]);
}
