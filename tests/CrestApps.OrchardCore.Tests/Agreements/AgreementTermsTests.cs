using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using CrestApps.Core;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tickets.Agreements;
using CrestApps.OrchardCore.Tickets.Models;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Agreements;

/// <summary>
/// An agreement's terms have one source and keep their history: a renewal repeats what still runs, its hours and
/// entitlements never disagree, a changed allowance leaves the closed periods as they were and an amendment behind, and
/// lines imported without ids get the same ids each time.
/// </summary>
public sealed class AgreementTermsTests
{
    private static readonly JsonSerializerOptions _json = new() { Converters = { new JsonStringEnumConverter() } };

    [Theory]
    [InlineData("2026-01-01", "2026-12-31", "2027-12-31")]
    [InlineData("2023-03-01", "2024-02-29", "2025-02-28")]
    [InlineData("2026-10-15", "2026-11-14", "2026-12-14")]
    [InlineData("2026-11-01", "2026-11-10", "2026-11-20")]
    public async Task ARenewal_RunsAsManyMonths_WhenTheAgreementRanWholeMonths(string start, string end, string expectedEnd)
    {
        // Arrange
        await using var kit = await AgreementsTests.Kit.CreateAsync();
        var agreement = await kit.CreateAsync(item =>
        {
            item.Name = "Managed services";
            item.Status = AgreementStatus.Active;
            item.StartDate = DateOnly.ParseExact(start, "yyyy-MM-dd");
            item.EndDate = DateOnly.ParseExact(end, "yyyy-MM-dd");
        });

        // Act
        var renewed = await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementRenewalService>().RenewAsync(agreement.ItemId));

        // Assert
        Assert.True(renewed.Succeeded, string.Join(" ", renewed.Errors));
        Assert.Equal(agreement.EndDate.Value.AddDays(1), renewed.Created.StartDate);
        Assert.Equal(DateOnly.ParseExact(expectedEnd, "yyyy-MM-dd"), renewed.Created.EndDate);
    }

    [Fact]
    public async Task ARenewal_LeavesOutTheLinesThatEnded()
    {
        // Arrange (a year to 30 November 2026: one line runs on, one was dropped in June, one starts with the renewal)
        await using var kit = await AgreementsTests.Kit.CreateAsync();
        var agreement = await kit.CreateAsync(item =>
        {
            item.Name = "Managed services";
            item.Status = AgreementStatus.Active;
            item.StartDate = new DateOnly(2025, 12, 1);
            item.EndDate = new DateOnly(2026, 11, 30);
            item.Additions =
            [
                new AgreementAddition { Id = "ws", Description = "Workstations", UnitPrice = 75m, Start = new DateOnly(2026, 2, 1) },
                new AgreementAddition { Id = "old", Description = "Old firewall", UnitPrice = 20m, End = new DateOnly(2026, 6, 30) },
                new AgreementAddition { Id = "next", Description = "Backup", UnitPrice = 30m, Start = new DateOnly(2027, 2, 1) },
            ];
        });

        // Act
        var renewed = await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementRenewalService>().RenewAsync(agreement.ItemId));

        // Assert
        Assert.Equal(["Workstations", "Backup"], renewed.Created.Additions.Select(addition => addition.Description));
        Assert.Equal([null, new DateOnly(2027, 2, 1)], renewed.Created.Additions.Select(addition => addition.Start));
    }

    [Fact]
    public async Task ChangedHours_ChangeTheEntitlementCopiedFromThem()
    {
        // Arrange (10 hours, copied to an entitlement by the upgrade)
        await using var kit = await AgreementsTests.Kit.CreateAsync();
        var agreement = await CreateMigratedAsync(kit);

        // Act: a tool applies 20 hours, then a recipe 30.
        var afterTool = await kit.Harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IAgreementManager>();
            var stored = await manager.FindByIdAsync(agreement.ItemId);
            AgreementEditorRules.ApplyHours(stored, AgreementHoursKind.Block, 20, 15);
            await manager.UpdateAsync(stored);

            return await services.GetRequiredService<IAgreementBalanceService>().GetBalanceAsync(stored);
        });
        var afterRecipe = await kit.Harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IAgreementManager>();
            var stored = await manager.FindByIdAsync(agreement.ItemId);
            await manager.UpdateAsync(stored, JsonNode.Parse("""{ "Hours": { "Kind": "Block", "Hours": 30, "RoundingMinutes": 15 } }""").AsObject());

            return await services.GetRequiredService<IAgreementBalanceService>().GetBalanceAsync(stored);
        });
        var entitlement = Assert.Single((await FindAsync(kit, agreement.ItemId)).Entitlements);

        // Assert
        Assert.Equal((1200d, 1800d), (afterTool.CoveredMinutes, afterRecipe.CoveredMinutes));
        Assert.Equal(("hours", 1800m), (entitlement.Id, entitlement.Amount));
    }

    [Fact]
    public async Task RemovingTheLastEntitlement_DoesNotBringTheEarlierHoursBack()
    {
        // Arrange
        await using var kit = await AgreementsTests.Kit.CreateAsync();
        var agreement = await CreateMigratedAsync(kit);

        // Act
        await kit.Harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IAgreementManager>();
            var stored = await manager.FindByIdAsync(agreement.ItemId);
            stored.Entitlements = [];
            await manager.UpdateAsync(stored);
        });
        var (balance, hours) = await kit.Harness.RunAsync(async services =>
        {
            var stored = await services.GetRequiredService<IAgreementManager>().FindByIdAsync(agreement.ItemId);

            return (await services.GetRequiredService<IAgreementBalanceService>().GetBalanceAsync(stored), stored.Hours);
        }, commit: false);

        // Assert
        Assert.Null(balance);
        Assert.Equal((AgreementHoursKind.None, 15), (hours.Kind, hours.RoundingMinutes));
    }

    [Fact]
    public async Task ChangingAnAllowance_LeavesTheClosedPeriodsAsTheyWere_AndAnAmendment()
    {
        // Arrange (10 hours a month since September, 12 used in October; now 16 November)
        await using var kit = await AgreementsTests.Kit.CreateAsync();
        var agreement = await kit.CreateAsync(item =>
        {
            item.Name = "Support";
            item.Status = AgreementStatus.Active;
            item.StartDate = new DateOnly(2026, 9, 1);
            item.Entitlements = [new AgreementEntitlement { Id = "h", Kind = EntitlementKind.Hours, Amount = 600, Period = EntitlementPeriod.Month, OverageRate = 150m }];
        });
        kit.Usage.Add((agreement.ItemId, new DateTime(2026, 10, 10, 15, 0, 0, DateTimeKind.Utc), 720));
        var before = await PeriodAsync(kit, agreement.ItemId, new DateOnly(2026, 10, 15));

        // Act: the editor saves 20 hours a month.
        await kit.Harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IAgreementManager>();
            var stored = await manager.FindByIdAsync(agreement.ItemId);
            stored.Entitlements[0].Amount = 1200;
            await manager.UpdateAsync(stored);
        });
        var october = await PeriodAsync(kit, agreement.ItemId, new DateOnly(2026, 10, 15));
        var november = await PeriodAsync(kit, agreement.ItemId, new DateOnly(2026, 11, 16));
        var amendments = await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementAmendmentService>().ListAsync(agreement.ItemId), commit: false);

        // Assert
        Assert.Equal((600m, 120m), (before.Allowance, before.Overage));
        Assert.Equal((600m, 120m), (october.Allowance, october.Overage));
        Assert.Equal(1200m, november.Allowance);
        Assert.Equal(["Entitlements: Hours: Amount: 10 hours → 20 hours"], Assert.Single(amendments).Changes);
    }

    [Fact]
    public async Task ChangingAMigratedEntitlement_DoesNotTellOfTheHoursItWasCopiedFrom()
    {
        // Arrange (10 hours, copied to an entitlement by the upgrade)
        await using var kit = await AgreementsTests.Kit.CreateAsync();
        var agreement = await CreateMigratedAsync(kit);

        // Act
        await kit.Harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IAgreementManager>();
            var stored = await manager.FindByIdAsync(agreement.ItemId);
            stored.Entitlements[0].Amount = 1200;
            await manager.UpdateAsync(stored);
        });
        var amendments = await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementAmendmentService>().ListAsync(agreement.ItemId), commit: false);

        // Assert
        Assert.Equal(["Entitlements: Hours: Amount: 10 hours → 20 hours"], Assert.Single(amendments).Changes);
    }

    [Fact]
    public async Task ADayAnEntitlementCountsFrom_IsClearedInTheEditor_AndKeptByAnImport()
    {
        // Arrange
        await using var kit = await AgreementsTests.Kit.CreateAsync();
        var agreement = await kit.CreateAsync(item =>
        {
            item.Name = "Managed services";
            item.StartDate = new DateOnly(2026, 1, 1);
            item.Entitlements = [new AgreementEntitlement { Id = "h", Kind = EntitlementKind.Hours, Amount = 600, Period = EntitlementPeriod.Month, From = new DateOnly(2026, 3, 1) }];
        });

        // Act
        await kit.Harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IAgreementManager>();
            await manager.UpdateAsync(await manager.FindByIdAsync(agreement.ItemId), JsonNode.Parse("""{ "Entitlements": [ { "Id": "h", "Kind": "Hours", "Amount": 720, "Period": "Month" } ] }""").AsObject());
        });
        var imported = (await FindAsync(kit, agreement.ItemId)).Entitlements[0];
        await kit.Harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IAgreementManager>();
            var edited = await manager.FindByIdAsync(agreement.ItemId);
            edited.Entitlements[0].From = null;
            await manager.UpdateAsync(edited);
        });

        // Assert
        Assert.Equal((720m, new DateOnly(2026, 3, 1)), (imported.Amount, imported.From));
        Assert.Null((await FindAsync(kit, agreement.ItemId)).Entitlements[0].From);
    }

    [Fact]
    public async Task ImportingAnOlderExport_ChangesTheTerms_NotWhatHappenedSince()
    {
        // Arrange: exported when it was new; then November closed, it was renewed, and it ended.
        await using var kit = await AgreementsTests.Kit.CreateAsync();
        var agreement = await kit.CreateAsync(item =>
        {
            item.Name = "Managed services";
            item.Status = AgreementStatus.Active;
            item.StartDate = new DateOnly(2026, 11, 1);
            item.EndDate = new DateOnly(2026, 11, 30);
            item.Entitlements = [new AgreementEntitlement { Id = "h", Kind = EntitlementKind.Hours, Amount = 600, Period = EntitlementPeriod.Month }];
        });
        var export = JsonSerializer.SerializeToNode(await FindAsync(kit, agreement.ItemId), _json).AsObject();
        export[nameof(Agreement.Notes)] = "From the export";
        await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementRenewalService>().RenewAsync(agreement.ItemId));
        kit.Now = new DateTime(2026, 12, 4, 12, 0, 0, DateTimeKind.Utc);
        await kit.RunLifecycleAsync();
        var before = await FindAsync(kit, agreement.ItemId);

        // Act
        await kit.Harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IAgreementManager>();
            await manager.UpdateAsync(await manager.FindByIdAsync(agreement.ItemId), export);
        });
        var after = await FindAsync(kit, agreement.ItemId);

        // Assert
        Assert.Equal("From the export", after.Notes);
        Assert.Equal(AgreementStatus.Renewed, before.Status);
        Assert.Equal((before.Status, before.RenewedById, before.PeriodsSettled), (after.Status, after.RenewedById, after.PeriodsSettled));
        Assert.Equal(before.ClosedPeriods.Select(period => period.Id), after.ClosedPeriods.Select(period => period.Id));
        Assert.Single(after.ClosedPeriods);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AFormOpenedBeforeSomeoneElsesChange_IsRefusedByTheAgreementsRules(bool outdated)
    {
        // Arrange
        await using var kit = await AgreementsTests.Kit.CreateAsync();
        var agreement = await kit.CreateAsync(item => item.Name = "Managed services");
        var opened = AgreementChanges.VersionOf(await FindAsync(kit, agreement.ItemId));

        if (outdated)
        {
            await kit.Harness.RunAsync(async services =>
            {
                var manager = services.GetRequiredService<IAgreementManager>();
                var edited = await manager.FindByIdAsync(agreement.ItemId);
                edited.Notes = "Changed by someone else";
                await manager.UpdateAsync(edited);
            });
        }

        // Act
        var validation = await kit.Harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IAgreementManager>();
            var edited = await manager.FindByIdAsync(agreement.ItemId);
            services.GetRequiredService<AgreementStore>().ExpectVersion(agreement.ItemId, opened);
            edited.Name = "Renamed";

            return await manager.ValidateAsync(edited);
        }, commit: false);

        // Assert
        Assert.Equal(!outdated, validation.Succeeded);
        Assert.Equal(outdated ? 1 : 0, validation.Errors.Count(error => error.ErrorMessage.StartsWith("Someone else changed the agreement", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OnceTheRulesAreVerified_AnAgreementCoversWhatTheySay_AndNothingWithoutThem(bool verified)
    {
        // Arrange: ticket terms that only name a service level, which read as every desk and type; no rules.
        var state = new AgreementEntitlementsStepTests.InMemoryShapeState();

        if (verified)
        {
            await state.SaveCoverageReportAsync(new AgreementCoverageReport { CompletedUtc = AgreementsTests.Noon });
        }

        await using var kit = await AgreementsTests.Kit.CreateAsync(services => services
            .AddSingleton<IAgreementShapeState>(state)
            .AddScoped<IAgreementCoverageFallback, TicketCoverageFallback>());
        var agreement = await kit.CreateAsync(item =>
        {
            item.Name = "Managed services";
            item.AccountId = "contoso";
            item.Status = AgreementStatus.Active;
            item.StartDate = new DateOnly(2026, 1, 1);
            item.Put(new TicketAgreementTerms { ServiceLevelPolicyId = "gold" });
        });

        // Act
        var decision = await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementCoverageService>().ResolveAsync(new CoverageRequest
        {
            AccountId = "contoso",
            WorkDate = new DateOnly(2026, 11, 16),
            Subject = new RecordRef("Ticket", "t1"),
            SubjectValues = { ["Desk"] = "support", ["TicketType"] = "Ticket" },
        }), commit: false);

        // Assert
        Assert.Equal(verified, await state.CoverageVerifiedAsync());
        Assert.Equal(verified ? null : agreement.ItemId, decision.AgreementId);
    }

    [Theory]
    [InlineData("", 1)]
    [InlineData(", \"CoverageRules\": []", 0)]
    public async Task AnImportOfAnExportMadeBeforeRules_CoversWhatItsTermsSaid(string rules, int expected)
    {
        // Arrange: the rules are verified here, so the terms alone would cover nothing.
        var state = new AgreementEntitlementsStepTests.InMemoryShapeState();
        await state.SaveCoverageReportAsync(new AgreementCoverageReport { CompletedUtc = AgreementsTests.Noon });
        await using var kit = await AgreementsTests.Kit.CreateAsync(services => services
            .AddSingleton<IAgreementShapeState>(state)
            .AddScoped<IAgreementCoverageFallback, TicketCoverageFallback>());

        // Act
        var imported = await kit.Harness.RunAsync(async services => await services.GetRequiredService<IAgreementManager>().NewAsync(JsonNode.Parse($$"""
            { "Name": "Managed services", "Properties": { "TicketAgreementTerms": { "DeskIds": [ "support" ] } }{{rules}} }
            """).AsObject()), commit: false);

        // Assert
        Assert.Equal(expected, imported.CoverageRules.Count);
    }

    [Fact]
    public async Task ImportedLinesWithoutIds_GetTheSameIdsEachTime()
    {
        // Arrange
        const string recipe = """
            {
              "Name": "Managed services",
              "Additions": [ { "Description": "Workstations", "UnitPrice": 75 }, { "Description": "Servers", "UnitPrice": 150 } ],
              "Entitlements": [ { "Kind": "Hours", "Amount": 600, "Period": "Month" }, { "Name": "Onsite", "Kind": "Hours", "Amount": 120, "Period": "Month" } ]
            }
            """;
        await using var kit = await AgreementsTests.Kit.CreateAsync();
        var agreement = await kit.CreateAsync(item => CrestApps.OrchardCore.Core.Deployments.CatalogDeploymentSerializer.Populate(item, JsonNode.Parse(recipe).AsObject()));

        // Act: the same recipe runs again.
        await kit.Harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IAgreementManager>();
            await manager.UpdateAsync(await manager.FindByIdAsync(agreement.ItemId), JsonNode.Parse(recipe).AsObject());
        });
        var stored = await FindAsync(kit, agreement.ItemId);

        // Assert
        Assert.All(stored.Additions, addition => Assert.False(string.IsNullOrEmpty(addition.Id)));
        Assert.Equal(agreement.Additions.Select(addition => addition.Id), stored.Additions.Select(addition => addition.Id));
        Assert.Equal(agreement.Entitlements.Select(entitlement => entitlement.Id), stored.Entitlements.Select(entitlement => entitlement.Id));
    }

    [Fact]
    public async Task ALineAddedInPlaceOfOneThatSaysTheSame_IsANewLine()
    {
        // Arrange
        await using var kit = await AgreementsTests.Kit.CreateAsync();
        var agreement = await kit.CreateAsync(item =>
        {
            item.Name = "Managed services";
            item.Status = AgreementStatus.Active;
            item.Additions = [new AgreementAddition { Description = "Workstations", UnitPrice = 75m }];
        });

        // Act: removed, and added again at another price, checked and saved as the editor does.
        await kit.Harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IAgreementManager>();
            var stored = await manager.FindByIdAsync(agreement.ItemId);
            stored.Additions = [new AgreementAddition { Description = "Workstations", UnitPrice = 80m }];
            await manager.ValidateAsync(stored);
            await manager.UpdateAsync(stored);
        });
        var line = Assert.Single((await FindAsync(kit, agreement.ItemId)).Additions);

        // Assert
        Assert.False(string.IsNullOrEmpty(line.Id));
        Assert.NotEqual(agreement.Additions[0].Id, line.Id);
    }

    [Fact]
    public void ALine_StopsBillingWhenItsAgreementIsCanceled()
    {
        // Arrange (canceled on 10 November; the agreed end stays 31 December)
        var agreement = new Agreement
        {
            StartDate = new DateOnly(2026, 1, 1),
            EndDate = new DateOnly(2026, 12, 31),
            Status = AgreementStatus.Canceled,
            CanceledUtc = new DateTime(2026, 11, 10, 15, 0, 0, DateTimeKind.Utc),
            Currency = "USD",
        };
        var line = new AgreementAddition { Id = "ws", Quantity = 1, UnitPrice = 300m, ProRata = AdditionProRata.Daily };

        // Act
        var november = AgreementAdditionCalculator.Charge(agreement, line, new DateOnly(2026, 11, 1), 1);
        var december = AgreementAdditionCalculator.Charge(agreement, line, new DateOnly(2026, 12, 1), 1);

        // Assert
        Assert.Equal(100m, november.Amount);
        Assert.Null(december);
    }

    private static Task<Agreement> CreateMigratedAsync(AgreementsTests.Kit kit)
        => kit.CreateAsync(item =>
        {
            item.Name = "Gold support";
            item.Status = AgreementStatus.Active;
            item.StartDate = new DateOnly(2026, 1, 1);
            item.Hours = new AgreementHours { Kind = AgreementHoursKind.Block, Hours = 10, RoundingMinutes = 15 };
            item.Entitlements = [AgreementEntitlementMapping.FromHours(item.Hours)];
        });

    private static Task<Agreement> FindAsync(AgreementsTests.Kit kit, string id)
        => kit.Harness.RunAsync(async services => await services.GetRequiredService<IAgreementManager>().FindByIdAsync(id), commit: false);

    private static Task<EntitlementPeriodBalance> PeriodAsync(AgreementsTests.Kit kit, string id, DateOnly day)
        => kit.Harness.RunAsync(async services =>
        {
            var agreement = await services.GetRequiredService<IAgreementManager>().FindByIdAsync(id);

            return (await services.GetRequiredService<IAgreementBalanceService>().GetEntitlementBalancesAsync(agreement, day))[0].Current;
        }, commit: false);
}
