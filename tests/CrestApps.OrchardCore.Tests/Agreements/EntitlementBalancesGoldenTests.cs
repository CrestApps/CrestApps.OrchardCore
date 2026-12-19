using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;

namespace CrestApps.OrchardCore.Tests.Agreements;

/// <summary>
/// The entitlement calculator against the golden fixture <c>tests/fixtures/psa/agreements/balances.json</c> (WP06-T00),
/// written and computed independently of this code: each entitlement kind and period, purchases, every rollover mode,
/// carried-amount expiry, consumption order, period edges in several time zones, rounding and the overage split.
/// </summary>
public sealed class EntitlementBalancesGoldenTests
{
    public static TheoryData<string> CaseIds()
    {
        var data = new TheoryData<string>();

        foreach (var item in AgreementFixtures.LoadCases("balances.json"))
        {
            data.Add(item["id"].GetValue<string>());
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(CaseIds))]
    public void Calculate_MatchesTheGoldenCase(string id)
    {
        // Arrange
        var item = AgreementFixtures.LoadCases("balances.json").Single(item => item["id"].GetValue<string>() == id);
        var input = item["input"].AsObject();
        var expected = item["expected"].AsObject();
        var entitlement = ToEntitlement(input["entitlement"].AsObject());
        var usage = input["usage"].AsArray().Select(entry => ToUsage(entry.AsObject(), entitlement.Kind)).ToList();

        // Act
        var result = EntitlementCalculator.Calculate(new EntitlementCalculation
        {
            Entitlement = entitlement,
            RoundingMinutes = input["roundingMinutes"]?.GetValue<int>() ?? 0,
            Start = AgreementFixtures.Date(input["start"]),
            End = AgreementFixtures.Date(input["end"]),
            Through = AgreementFixtures.Date(input["through"]),
            TimeZoneId = item["timeZone"].GetValue<string>(),
            Usage = usage,
        });

        // Assert
        if (expected["error"] is { } error)
        {
            Assert.Equal(error.GetValue<string>(), result.Error);

            return;
        }

        Assert.Null(result.Error);

        var periods = expected["periods"].AsArray();
        Assert.Equal(periods.Count, result.Periods.Count);

        for (var index = 0; index < periods.Count; index++)
        {
            var row = periods[index].AsObject();
            var actual = result.Periods[index];
            var label = $"{id} period {index}";

            Assert.Equal((label, AgreementFixtures.Date(row["start"]).Value), (label, actual.Start));
            Assert.Equal((label, row["allowance"] is null ? null : (decimal?)AgreementFixtures.Decimal(row["allowance"])), (label, actual.Allowance));
            Assert.Equal((label, "carriedIn", AgreementFixtures.Decimal(row["carriedIn"])), (label, "carriedIn", actual.CarriedIn));
            Assert.Equal((label, "used", AgreementFixtures.Decimal(row["used"])), (label, "used", actual.Used));
            Assert.Equal((label, "fromCarried", AgreementFixtures.Decimal(row["fromCarried"])), (label, "fromCarried", actual.FromCarried));
            Assert.Equal((label, "fromAllowance", AgreementFixtures.Decimal(row["fromAllowance"])), (label, "fromAllowance", actual.FromAllowance));
            Assert.Equal((label, "fromPurchases", AgreementFixtures.Decimal(row["fromPurchases"])), (label, "fromPurchases", actual.FromPurchases));
            Assert.Equal((label, "carriedOut", AgreementFixtures.Decimal(row["carriedOut"])), (label, "carriedOut", actual.CarriedOut));
            Assert.Equal((label, "expired", AgreementFixtures.Decimal(row["expired"])), (label, "expired", actual.Expired));
            Assert.Equal((label, "overage", AgreementFixtures.Decimal(row["overage"])), (label, "overage", actual.Overage));
            Assert.Equal(actual.Used, actual.FromCarried + actual.FromAllowance + actual.FromPurchases + actual.Overage);
        }

        if (expected["purchases"] is JsonArray purchases)
        {
            Assert.Equal(
                purchases.Select(purchase => (purchase["id"].GetValue<string>(), AgreementFixtures.Decimal(purchase["amount"]), AgreementFixtures.Decimal(purchase["used"]), AgreementFixtures.Decimal(purchase["left"]), AgreementFixtures.Decimal(purchase["expired"]))),
                result.Purchases.Select(purchase => (purchase.PurchaseId, purchase.Amount, purchase.Used, purchase.Left, purchase.Expired)));
        }

        if (expected["entries"] is JsonArray entries)
        {
            var drawn = result.Periods.SelectMany(period => period.Entries.Select(entry => (Period: period.Start, Entry: entry))).ToList();

            Assert.Equal(
                entries.Select(entry => string.Join('|',
                    entry["id"].GetValue<string>(),
                    entry["period"].GetValue<string>(),
                    N(AgreementFixtures.Decimal(entry["counted"])),
                    N(AgreementFixtures.Decimal(entry["fromCarried"])),
                    N(AgreementFixtures.Decimal(entry["fromAllowance"])),
                    N(AgreementFixtures.Decimal(entry["fromPurchases"])),
                    string.Join(',', entry["purchaseDraws"].AsArray().Select(draw => draw["purchase"].GetValue<string>() + ":" + N(AgreementFixtures.Decimal(draw["amount"])))),
                    N(AgreementFixtures.Decimal(entry["overage"])))),
                drawn.Select(pair => string.Join('|',
                    pair.Entry.Usage.SourceRef,
                    pair.Period.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                    N(pair.Entry.Counted),
                    N(pair.Entry.FromCarried),
                    N(pair.Entry.FromAllowance),
                    N(pair.Entry.FromPurchases),
                    string.Join(',', pair.Entry.PurchaseDraws.Select(draw => draw.PurchaseId + ":" + N(draw.Amount))),
                    N(pair.Entry.Overage))));
        }
    }

    [Fact]
    public void GoldenFile_Has48Cases()
        => Assert.Equal(48, AgreementFixtures.LoadCases("balances.json").Count);

    private static string N(decimal value)
        => value.ToString("0.############", System.Globalization.CultureInfo.InvariantCulture);

    private static AgreementEntitlement ToEntitlement(JsonObject node)
    {
        var rollover = node["rollover"];

        return new AgreementEntitlement
        {
            Id = "ent",
            Kind = Enum.Parse<EntitlementKind>(node["kind"].GetValue<string>()),
            Amount = node["amount"] is { } amount ? AgreementFixtures.Decimal(amount) : 0,
            Period = Enum.Parse<EntitlementPeriod>(node["period"].GetValue<string>()),
            Rollover = rollover is null
                ? new EntitlementRollover()
                : new EntitlementRollover
                {
                    Mode = Enum.Parse<RolloverMode>(rollover["mode"].GetValue<string>()),
                    CapPercent = rollover["capPercent"]?.GetValue<int>(),
                    ExpiresAfterPeriods = rollover["expiresAfterPeriods"]?.GetValue<int>(),
                },
            Purchases = [.. (node["purchases"]?.AsArray() ?? []).Select(purchase => new EntitlementPurchase
            {
                Id = purchase["id"].GetValue<string>(),
                Amount = AgreementFixtures.Decimal(purchase["amount"]),
                From = AgreementFixtures.Date(purchase["from"]).Value,
                To = AgreementFixtures.Date(purchase["to"]).Value,
            })],
        };
    }

    private static EntitlementUsage ToUsage(JsonObject node, EntitlementKind kind)
    {
        var usage = new AgreementUsage { SourceRef = node["id"]?.GetValue<string>() };

        if (node["minutes"] is { } minutes)
        {
            usage.Minutes = minutes.GetValue<double>();
        }
        else if (node["amount"] is { } amount)
        {
            usage.Unit = AgreementUsageUnit.Money;
            usage.Quantity = AgreementFixtures.Decimal(amount);
        }
        else
        {
            usage.Unit = AgreementUsageUnit.Incidents;
            usage.Quantity = AgreementFixtures.Decimal(node["incidents"]);
        }

        if (node["start"] is { } start)
        {
            usage.StartUtc = AgreementFixtures.Instant(start).Value;

            return new EntitlementUsage(usage);
        }

        return new EntitlementUsage(usage, AgreementFixtures.Date(node["date"]));
    }
}
