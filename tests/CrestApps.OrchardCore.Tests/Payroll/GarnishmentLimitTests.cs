using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Tests.Taxation;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Payroll;

/// <summary>
/// The limits of garnishment orders as records: what the recipe adds, a limit that changes, and no limit on record.
/// </summary>
public sealed class GarnishmentLimitTests
{
    // The defaults the code had for each kind before the recipe took them over.
    public static TheoryData<GarnishmentType, bool, bool, int, double?, double?> EarlierDefaults()
        => new()
        {
            { GarnishmentType.Support, true, false, 10, 50, null },
            { GarnishmentType.Support, true, true, 10, 55, null },
            { GarnishmentType.Support, false, false, 10, 60, null },
            { GarnishmentType.Support, false, true, 10, 65, null },
            { GarnishmentType.FederalTaxLevy, false, false, 20, null, null },
            { GarnishmentType.StateTaxLevy, false, false, 30, 25, 217.5 },
            { GarnishmentType.Bankruptcy, false, false, 40, null, null },
            { GarnishmentType.StudentLoan, false, false, 50, 15, 217.5 },
            { GarnishmentType.Creditor, false, false, 60, 25, 217.5 },
            { GarnishmentType.Other, false, false, 70, 25, 217.5 },
        };

    [Theory]
    [MemberData(nameof(EarlierDefaults))]
    public void AnOrder_StartsWithTheLimitsItHadBefore(GarnishmentType type, bool otherDependents, bool arrears, int priority, double? percent, double? left)
    {
        var order = new GarnishmentOrder { Type = type, OtherDependents = otherDependents, ArrearsOver12Weeks = arrears, StartDate = new DateOnly(2026, 12, 1) };

        GarnishmentOrderHandler.Defaults(order, ShippedGarnishmentLimits.For(order));

        Assert.Equal((priority, (decimal?)percent, (decimal?)left), (order.Priority, order.LimitPercent, order.ProtectedWeeklyAmount));
    }

    [Fact]
    public void EveryLimit_NamesARegisteredOfficialSource()
    {
        var register = JsonNode.Parse(File.ReadAllText(Path.Combine(ShippedTaxRules.Root(), "tests", "fixtures", "tax", "sources.json")));
        var sources = register["sources"].AsArray().Select(source => source["id"].GetValue<string>()).ToHashSet(StringComparer.Ordinal);

        Assert.All(ShippedGarnishmentLimits.List(), limit => Assert.Contains(limit.Source, sources));
        Assert.Equal(Enum.GetValues<GarnishmentType>(), ShippedGarnishmentLimits.List().Select(limit => limit.Type));
    }

    [Fact]
    public async Task ANewMinimumWage_ChangesOnlyTheOrdersThatStartAfterIt_AndTheRecipeLeavesItAlone()
    {
        await using var harness = await PayRunTests.CreateHarnessAsync(services => services.AddGarnishmentsCore(), withShippedRecords: false);

        await harness.RunAsync(async services => Assert.Equal(7, await CatalogRecipeSeeder.SeedAsync(services.GetRequiredService<IGarnishmentLimitManager>(), ShippedGarnishmentLimits.Data(), null)));

        // A second limit without a last day on the first is refused.
        static JsonObject Raised()
            => JsonNode.Parse("""{ "Type": "Creditor", "FirstDay": "2027-07-01", "Priority": 60, "LimitPercent": 25, "ProtectedWeeklyAmount": 300 }""").AsObject();

        await harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IGarnishmentLimitManager>();

            Assert.False((await manager.ValidateAsync(await manager.NewAsync(Raised()))).Succeeded);

            var first = (await manager.ListAsync(TestContext.Current.CancellationToken)).Single(limit => limit.Type == GarnishmentType.Creditor);

            first.LastDay = new DateOnly(2027, 6, 30);
            await manager.UpdateAsync(first);
        });

        await harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IGarnishmentLimitManager>();
            var raised = await manager.NewAsync(Raised());

            Assert.True((await manager.ValidateAsync(raised)).Succeeded);
            await manager.CreateAsync(raised);
        });

        await harness.RunAsync(async services =>
        {
            var limits = services.GetRequiredService<IGarnishmentLimitManager>();
            var orders = services.GetRequiredService<IGarnishmentOrderManager>();

            async Task<decimal?> LeftAsync(string start)
                => (await orders.NewAsync(JsonNode.Parse($$"""{ "Type": "Creditor", "StartDate": "{{start}}" }"""))).ProtectedWeeklyAmount;

            Assert.Equal(217.50m, await LeftAsync("2027-06-30"));
            Assert.Equal(300m, await LeftAsync("2027-07-01"));
            Assert.Equal(0, await CatalogRecipeSeeder.SeedAsync(limits, ShippedGarnishmentLimits.Data(), null));
        });
    }

    [Fact]
    public async Task WithNoLimitOnRecord_AnOrderIsRefused_AndASupportOrderWithoutOneStopsThePay()
    {
        await using var harness = await PayRunTests.CreateHarnessAsync(services => services.AddGarnishmentsCore(), withShippedRecords: false);

        await harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IGarnishmentOrderManager>();

            foreach (var (limit, refused) in new[] { ((decimal?)null, true), (20m, false) })
            {
                var result = await manager.ValidateAsync(new GarnishmentOrder { Type = GarnishmentType.Creditor, Amount = 100, LimitPercent = limit, StartDate = new DateOnly(2027, 1, 1) });

                Assert.Equal(refused, result.Errors.Any(error => error.ErrorMessage.Contains("No limit of this kind", StringComparison.Ordinal)));
            }
        });

        var order = new GarnishmentOrder { ItemId = "order", Type = GarnishmentType.Support, PayCodeId = "garn", Amount = 800, StartDate = new DateOnly(2027, 1, 1) };

        var stopped = await CalculateAsync(order, []);

        Assert.Equal("GarnishmentLimit", Assert.Single(stopped.Blockers).Code);
        Assert.DoesNotContain(stopped.Lines, line => line.GarnishmentOrderId is not null);

        // With the shipped limits it takes the lowest percent, 50% of 1,000.00, as it did before.
        Assert.Equal(500m, (await CalculateAsync(order, null)).Lines.Single(line => line.GarnishmentOrderId is not null).Amount);
    }

    private static async Task<PayCalculationContext> CalculateAsync(GarnishmentOrder order, List<GarnishmentLimit> limits)
    {
        var context = new PayCalculationContext
        {
            Employer = new Employer { Currency = "USD" },
            Schedule = new PaySchedule { Frequency = PayFrequency.Biweekly },
            PayDate = new DateOnly(2027, 1, 15),
            Codes = new Dictionary<string, PayCode> { ["garn"] = new() { ItemId = "garn", Code = "GARN", Name = "Garnishment", Class = PayCodeClass.Deduction } },
            Garnishments = [order],
        };

        context.Lines.Add(new PayStatementLine { Type = PayLineType.Earning, PayCodeId = "reg", Amount = 1000 });
        await new GarnishmentsPayCalculationStep(ShippedGarnishmentLimits.Manager(limits), new PassThroughStringLocalizer<GarnishmentsPayCalculationStep>()).ExecuteAsync(context, TestContext.Current.CancellationToken);

        return context;
    }
}
