using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;

namespace CrestApps.OrchardCore.Tests.Modules.ProfessionalServices.Analytics;

/// <summary>
/// The professional services KPIs against the golden fixture <c>tests/fixtures/psa/analytics/kpis.json</c>, written and computed
/// independently of this code on its fixed data set <c>dec-2026</c>: each case's result is written in the fixture's
/// shape (money as <c>{ amount, currency }</c> with two decimals, percents as strings, counts as numbers) and compared
/// whole. What the KPIs take from the blocks (an agreement's profitability, an entitlement's balance, a project's
/// actual cost, whether a target was met) is worked out here from the fixture's records, as the blocks do it.
/// </summary>
public sealed class ProfessionalServicesKpiGoldenTests
{
    public static TheoryData<string> CaseIds()
    {
        var data = new TheoryData<string>();

        foreach (var item in LoadCases())
        {
            data.Add(item["id"].GetValue<string>());
        }

        return data;
    }

    [Fact]
    public void GoldenFile_Has21Cases()
        => Assert.Equal(21, LoadCases().Count);

    [Theory]
    [MemberData(nameof(CaseIds))]
    public void Kpi_MatchesTheGoldenCase(string id)
    {
        // Arrange
        var fixture = LoadFixture();
        var item = fixture["cases"].AsArray().Single(item => item["id"].GetValue<string>() == id).AsObject();
        var input = item["input"].AsObject();
        var expected = item["expected"];
        var timeZone = TimeZoneInfo.FindSystemTimeZoneById(item["timeZone"].GetValue<string>());

        var set = input["dataSet"] is { } dataSet ? fixture["dataSets"][dataSet.GetValue<string>()].AsObject() : null;

        // Act
        var actual = set is not null
            ? Compute(set, timeZone, input)
            : new JsonObject
            {
                ["utilizationPercent"] = Percent(ProfessionalServicesKpiCalculator.Utilization(
                    input["approvedMinutesByStage"].AsObject()
                        .Where(stage => input["utilizationStages"].AsArray().Any(name => name.GetValue<string>() == stage.Key))
                        .Sum(stage => stage.Value.GetValue<long>()),
                    input["capacityMinutes"].GetValue<long>())),
            };

        // Assert
        Assert.True(
            JsonNode.DeepEquals(expected, actual),
            $"Case {id}.{Environment.NewLine}Expected: {expected.ToJsonString()}{Environment.NewLine}Actual:   {actual.ToJsonString()}");
    }

    [Theory]
    [InlineData(0, null)]
    [InlineData(25, null)]
    [InlineData(50, "2026-12-30")]
    [InlineData(100, "2026-12-15")]
    [InlineData(140, "2026-12-15")]
    public void RunsOut_IsForecastOnlyWithinThePeriod(int usedPercent, string expected)
    {
        // Arrange: 15 days into December, with a carried-over share the percent already counts.
        var balance = new KpiEntitlementBalance("agr", "Support hours", "Hours", new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31), 600, 6 * usedPercent, usedPercent);

        // Act
        var day = ProfessionalServicesKpiCalculator.RunsOut(balance, new DateOnly(2026, 12, 15));

        // Assert: at 25 percent in 15 days it lasts longer than the period, after which it renews.
        Assert.Equal(expected, day?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
    }

    [Fact]
    public void ProjectEconomics_TakesTheProjectsOwnForecast()
    {
        // Arrange: a budget of 9,000 of which 20 percent is earned at a cost of 1,600; the project itself forecasts 9,400.
        var data = new ProfessionalServicesKpiData { Currency = "USD" };
        data.Projects.Add(new KpiProject("p", "acc", "FixedPrice", new DateOnly(2026, 12, 1), 15000, 9000, 20, 0, ActualCost: 1600, Forecast: 9400));

        // Act
        var result = new ProfessionalServicesKpiCalculator(data, TimeZoneInfo.Utc).ProjectEconomics("p", new DateOnly(2026, 12, 31));

        // Assert: not the 8,000 of the budget over the cost index.
        Assert.Equal((1600m, 9400m, 7800m, -400m, 5600m), (result.ActualCost, result.EstimateAtCompletion.Value, result.EstimateToComplete.Value, result.VarianceAtCompletion.Value, result.ForecastMargin.Value));
    }

    private static JsonObject Compute(JsonObject set, TimeZoneInfo timeZone, JsonObject input)
    {
        var period = new KpiPeriod(Date(input["period"]["start"]), Date(input["period"]["end"]));
        var asOf = Date(input["asOf"]);
        var data = ToData(set);

        data.AgreementEconomics.AddRange(Economics(set, period));

        var calculator = new ProfessionalServicesKpiCalculator(data, timeZone);
        var currency = "USD";
        JsonObject Money(decimal value) => MoneyOf(value, currency);

        switch (input["kpi"].GetValue<string>())
        {
            case "UtilizationPercent":
                var utilization = calculator.Utilization(period);

                return new JsonObject
                {
                    ["staff"] = new JsonArray([.. utilization.Staff.Select(row => (JsonNode)new JsonObject
                    {
                        ["staff"] = row.Staff,
                        ["utilizationMinutes"] = row.UtilizationMinutes,
                        ["capacityMinutes"] = row.CapacityMinutes,
                        ["percent"] = Percent(row.Percent),
                    })]),
                    ["total"] = new JsonObject
                    {
                        ["utilizationMinutes"] = utilization.Total.UtilizationMinutes,
                        ["capacityMinutes"] = utilization.Total.CapacityMinutes,
                        ["percent"] = Percent(utilization.Total.Percent),
                    },
                };

            case "SlaAttainment":
                return new JsonObject
                {
                    ["attainment"] = new JsonArray([.. calculator.SlaAttainment(period).Select(row => (JsonNode)new JsonObject
                    {
                        ["metric"] = row.Metric,
                        ["priority"] = row.Priority,
                        ["completed"] = row.Completed,
                        ["met"] = row.Met,
                        ["percent"] = Percent(row.Percent),
                    })]),
                };

            case "ResponseAndResolutionTimes":
                var times = calculator.ResponseAndResolutionTimes(period);
                static JsonObject Distribution(TimeDistribution value) => new()
                {
                    ["count"] = value.Count,
                    ["medianSeconds"] = value.MedianSeconds,
                    ["p90Seconds"] = value.P90Seconds,
                };

                return new JsonObject
                {
                    ["firstResponse"] = Distribution(times.FirstResponse),
                    ["resolution"] = Distribution(times.Resolution),
                };

            case "BacklogAging":
                var backlog = calculator.BacklogAging(asOf);

                return new JsonObject
                {
                    ["openTickets"] = backlog.OpenTickets,
                    ["buckets"] = new JsonArray([.. backlog.Buckets.Select(bucket => (JsonNode)new JsonObject { ["bucket"] = bucket.Bucket, ["count"] = bucket.Count })]),
                };

            case "FirstContactResolution":
                var firstContact = calculator.FirstContactResolution(period);

                return new JsonObject { ["solved"] = firstContact.Denominator, ["firstContactResolved"] = firstContact.Numerator, ["percent"] = Percent(firstContact.Percent) };

            case "Csat":
                var csat = calculator.Csat(period);

                return new JsonObject
                {
                    ["surveysSent"] = csat.SurveysSent,
                    ["responses"] = csat.Responses,
                    ["averageRating"] = Percent(csat.AverageRating),
                    ["responseRatePercent"] = Percent(csat.ResponseRatePercent),
                };

            case "ReopenRate":
                var reopen = calculator.ReopenRate(period);

                return new JsonObject { ["solved"] = reopen.Denominator, ["reopened"] = reopen.Numerator, ["percent"] = Percent(reopen.Percent) };

            case "BillableRealization":
                var realization = calculator.BillableRealization(period, asOf);

                return new JsonObject
                {
                    ["billableMinutes"] = realization.BillableMinutes,
                    ["standardValue"] = Money(realization.StandardValue),
                    ["billedAmount"] = Money(realization.BilledAmount),
                    ["percent"] = Percent(realization.Percent),
                };

            case "EffectiveHourlyRate":
                return new JsonObject
                {
                    ["agreements"] = new JsonArray([.. calculator.AgreementEconomics.Select(row => (JsonNode)new JsonObject
                    {
                        ["agreement"] = row.Agreement,
                        ["revenue"] = Money(row.Revenue),
                        ["minutesWorked"] = row.MinutesWorked,
                        ["effectiveHourlyRate"] = row.EffectiveHourlyRate is { } rate ? Money(rate) : null,
                    })]),
                };

            case "AgreementProfitability":
                return new JsonObject
                {
                    ["agreements"] = new JsonArray([.. calculator.AgreementEconomics.Select(row => (JsonNode)new JsonObject
                    {
                        ["agreement"] = row.Agreement,
                        ["revenue"] = Money(row.Revenue),
                        ["laborCost"] = Money(row.LaborCost),
                        ["expenses"] = Money(row.Expenses),
                        ["parts"] = Money(row.Parts),
                        ["profit"] = Money(row.Profit),
                        ["marginPercent"] = Percent(row.MarginPercent),
                    })]),
                };

            case "EntitlementConsumption":
                var consumption = ProfessionalServicesKpiCalculator.EntitlementConsumption(Balance(set, input["agreement"].GetValue<string>(), period, asOf), asOf);

                return new JsonObject
                {
                    ["agreement"] = consumption.Agreement,
                    ["grantedMinutes"] = (long)consumption.Allowance,
                    ["usedMinutes"] = (long)consumption.Used,
                    ["consumptionPercent"] = Percent(consumption.ConsumptionPercent),
                    ["elapsedDays"] = consumption.ElapsedDays,
                    ["forecastExhaustionDate"] = consumption.ForecastExhaustionDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                };

            case "MrrArrChurn":
                var recurring = calculator.RecurringRevenue(period);

                return new JsonObject
                {
                    ["mrrAtStart"] = Money(recurring.MrrAtStart),
                    ["newMrr"] = Money(recurring.NewMrr),
                    ["churnedMrr"] = Money(recurring.ChurnedMrr),
                    ["mrrAtEnd"] = Money(recurring.MrrAtEnd),
                    ["arr"] = Money(recurring.Arr),
                    ["churnPercent"] = Percent(recurring.ChurnPercent),
                };

            case "ProjectMarginAndEac":
                var project = calculator.ProjectEconomics(input["project"].GetValue<string>(), asOf);
                JsonObject OptionalMoney(decimal? value) => value is { } amount ? Money(amount) : null;

                return new JsonObject
                {
                    ["project"] = project.Project,
                    ["budgetAtCompletion"] = Money(project.BudgetAtCompletion),
                    ["actualCost"] = Money(project.ActualCost),
                    ["earnedValue"] = Money(project.EarnedValue),
                    ["plannedValue"] = Money(project.PlannedValue),
                    ["cpi"] = Percent(project.Cpi),
                    ["spi"] = Percent(project.Spi),
                    ["estimateAtCompletion"] = OptionalMoney(project.EstimateAtCompletion),
                    ["estimateToComplete"] = OptionalMoney(project.EstimateToComplete),
                    ["varianceAtCompletion"] = OptionalMoney(project.VarianceAtCompletion),
                    ["contractValue"] = Money(project.ContractValue),
                    ["forecastMargin"] = OptionalMoney(project.ForecastMargin),
                    ["forecastMarginPercent"] = Percent(project.ForecastMarginPercent),
                    ["billedToDate"] = Money(project.BilledToDate),
                    ["marginToDate"] = Money(project.MarginToDate),
                };

            case "UnbilledWip":
                var wip = calculator.UnbilledWip(asOf);

                return new JsonObject
                {
                    ["total"] = Money(wip.Total),
                    ["items"] = wip.Items,
                    ["buckets"] = new JsonArray([.. wip.Buckets.Select(bucket => (JsonNode)new JsonObject { ["bucket"] = bucket.Bucket, ["count"] = bucket.Count, ["amount"] = Money(bucket.Amount) })]),
                };

            case "DsoAndArAging":
                var dso = calculator.Dso(period, asOf);

                return new JsonObject
                {
                    ["receivables"] = Money(dso.Receivables),
                    ["creditSales"] = Money(dso.CreditSales),
                    ["daysInPeriod"] = dso.DaysInPeriod,
                    ["dso"] = Percent(dso.Dso),
                    ["arAging"] = new JsonArray([.. dso.ArAging.Select(bucket => (JsonNode)new JsonObject { ["bucket"] = bucket.Bucket, ["amount"] = Money(bucket.Amount) })]),
                };

            case "TimeApprovalCompliance":
                var compliance = calculator.TimeApprovalCompliance(period);

                return new JsonObject
                {
                    ["expected"] = compliance.Expected,
                    ["onTime"] = compliance.OnTime,
                    ["late"] = compliance.Late,
                    ["missing"] = compliance.Missing,
                    ["percent"] = Percent(compliance.Percent),
                };

            case "ChangeSuccessRate":
                var changes = calculator.ChangeSuccessRate(period);

                return new JsonObject { ["implemented"] = changes.Denominator, ["withoutBackout"] = changes.Numerator, ["percent"] = Percent(changes.Percent) };

            case "FirstTimeFixRate":
                var fixes = calculator.FirstTimeFixRate(period);

                return new JsonObject { ["completed"] = fixes.Denominator, ["firstTimeFixed"] = fixes.Numerator, ["percent"] = Percent(fixes.Percent) };

            case "AccountHealthScore":
                var weights = input["weights"].AsObject().ToDictionary(weight => weight.Key, weight => weight.Value.GetValue<decimal>(), StringComparer.Ordinal);

                return new JsonObject
                {
                    ["accounts"] = new JsonArray([.. calculator.AccountHealth(weights).Select(row => (JsonNode)new JsonObject { ["account"] = row.Account, ["score"] = Percent(row.Score) })]),
                };

            default:
                throw new InvalidOperationException("No KPI named " + input["kpi"]);
        }
    }

    internal static ProfessionalServicesKpiData ToData(JsonObject set)
    {
        var data = new ProfessionalServicesKpiData { Currency = set["currency"].GetValue<string>() };

        foreach (var staff in Items(set, "staff"))
        {
            data.Staff.Add(new KpiStaff(Text(staff["id"]), Text(staff["workRole"]), staff["capacityMinutes"].GetValue<long>()));
        }

        foreach (var stage in Items(set, "stages"))
        {
            data.Stages.Add(new KpiStage(Text(stage["id"]), stage["billable"].GetValue<bool>(), stage["countsTowardUtilization"].GetValue<bool>()));
        }

        foreach (var rate in set["standardRates"].AsObject())
        {
            data.StandardRates[rate.Key] = Amount(rate.Value).Value;
        }

        foreach (var entry in Items(set, "timeEntries"))
        {
            data.TimeEntries.Add(new KpiTimeEntry(Text(entry["id"]), Text(entry["staff"]), Date(entry["date"]), Text(entry["stage"]), entry["minutes"].GetValue<long>()));
        }

        foreach (var approval in Items(set, "timeApprovals"))
        {
            data.TimeApprovals.Add(new KpiTimeApproval(Text(approval["staff"]), Date(approval["periodStart"]), Date(approval["periodEnd"]), Date(approval["dueDate"]), OptionalDate(approval["submittedDate"])));
        }

        foreach (var ticket in Items(set, "tickets"))
        {
            data.Tickets.Add(new KpiTicket(
                Text(ticket["id"]),
                Text(ticket["account"]),
                Text(ticket["priority"]),
                Utc(ticket["createdUtc"]).Value,
                Utc(ticket["firstSolvedUtc"]),
                ticket["reopenCount"].GetValue<int>(),
                ticket["agentRepliesBeforeFirstSolve"].GetValue<int>(),
                Text(ticket["statusAtAsOf"]),
                ticket["surveySent"].GetValue<bool>(),
                ticket["rating"]?.GetValue<int>(),
                [.. ticket["timers"].AsArray().Select(timer =>
                {
                    var elapsed = timer["elapsedSeconds"].GetValue<long>();
                    var breached = elapsed > timer["targetSeconds"].GetValue<long>();
                    var ended = Utc(timer["completedUtc"]);

                    return new KpiTimer(Text(timer["metric"]), ended is not null && !breached, breached, elapsed, ended);
                })]));
        }

        foreach (var agreement in Items(set, "agreements"))
        {
            var recurring = agreement["recurring"];

            data.Agreements.Add(new KpiAgreement(
                Text(agreement["id"]),
                Text(agreement["account"]),
                Text(agreement["kind"]),
                Date(agreement["start"]),
                OptionalDate(agreement["cancelledOn"]),
                recurring is null ? null : Amount(recurring["amount"]),
                recurring is null ? KpiFrequency.Month : Enum.Parse<KpiFrequency>(Text(recurring["frequency"]))));
        }

        foreach (var invoice in Items(set, "invoices"))
        {
            data.Invoices.Add(new KpiInvoice(
                Text(invoice["id"]),
                Text(invoice["account"]),
                Date(invoice["issueDate"]),
                Date(invoice["dueDate"]),
                [.. invoice["lines"].AsArray().Select(line => new KpiInvoiceLine(Text(line["source"]), Text(line["project"]), Amount(line["amount"]).Value))],
                [.. invoice["payments"].AsArray().Select(payment => new KpiPayment(Date(payment["date"]), Amount(payment["amount"]).Value))]));
        }

        foreach (var item in Items(set, "billableItems"))
        {
            data.BillableItems.Add(new KpiBillableItem(Text(item["id"]), Text(item["source"]), Text(item["account"]), Amount(item["amount"]).Value, Date(item["approvedDate"]), Text(item["invoice"])));
        }

        foreach (var project in Items(set, "projects"))
        {
            data.Projects.Add(new KpiProject(
                Text(project["id"]),
                Text(project["account"]),
                Text(project["billingMethod"]),
                Date(project["start"]),
                Amount(project["contractValue"]).Value,
                Amount(project["budgetCost"]).Value,
                Number(project["percentCompleteAsOf"]),
                Number(project["baselinePlannedPercentAsOf"]),
                ActualCost: ProjectCost(set, Text(project["id"]))));
        }

        foreach (var change in Items(set, "changes"))
        {
            data.Changes.Add(new KpiChange(Text(change["id"]), OptionalDate(change["implementedOn"]), change["backedOut"].GetValue<bool>()));
        }

        foreach (var workOrder in Items(set, "workOrders"))
        {
            data.WorkOrders.Add(new KpiWorkOrder(
                Text(workOrder["id"]),
                OptionalDate(workOrder["completedDate"]),
                [.. workOrder["visits"].AsArray().Select(visit => new KpiVisit(Date(visit["date"]), Text(visit["status"])))]));
        }

        foreach (var account in Items(set, "accountHealthSignals"))
        {
            data.AccountSignals.Add(new KpiAccountSignals(
                Text(account["account"]),
                account["signals"].AsObject().ToDictionary(signal => signal.Key, signal => Number(signal.Value), StringComparer.Ordinal)));
        }

        return data;
    }

    // The profitability of each agreement of the data set, by the Agreements block's calculator.
    private static IEnumerable<AgreementEconomics> Economics(JsonObject set, KpiPeriod period)
        => Items(set, "agreements").Select(agreement =>
        {
            var id = Text(agreement["id"]);
            var currency = Text(set["currency"]);
            var result = AgreementProfitabilityCalculator.Calculate(new AgreementProfitabilityInput
            {
                Currency = currency,
                PeriodStart = period.Start,
                PeriodEnd = period.End,
                Revenue = [.. Items(set, "invoices").SelectMany(invoice => invoice["lines"].AsArray()
                    .Where(line => Text(line["agreement"]) == id)
                    .Select(line => new ProfitabilityRevenue(Text(line["source"]).Split(':')[0], Date(invoice["issueDate"]), Amount(line["amount"]).Value, currency, true)))],
                Time = [.. Items(set, "timeEntries").Where(entry => Text(entry["chargedTo"]) == id).Select(entry => new ProfitabilityTime(Date(entry["date"]), entry["minutes"].GetValue<long>(), CostRate(set, entry), currency))],
                Expenses = [.. Items(set, "expenses").Where(expense => Text(expense["agreement"]) == id).Select(expense => new ProfitabilityExpense(Date(expense["date"]), Amount(expense["amount"]).Value, currency))],
                Parts = [.. Items(set, "parts").Where(part => Text(part["agreement"]) == id).Select(part => new ProfitabilityPart(Date(part["date"]), 1, Amount(part["cost"]).Value, currency))],
            });

            Assert.Null(result.Error);

            return new AgreementEconomics(id, result.Revenue, (long)result.Minutes, result.EffectiveHourlyRate, result.TimeCost, result.ExpenseCost, result.PartsCost, result.GrossProfit, result.MarginPercent);
        });

    // The balance of an agreement's entitlement of hours: the billable minutes charged to it up to a day.
    private static KpiEntitlementBalance Balance(JsonObject set, string agreementId, KpiPeriod period, DateOnly asOf)
    {
        var agreement = Items(set, "agreements").Single(candidate => Text(candidate["id"]) == agreementId);
        var allowance = agreement["entitlement"]["minutesPerMonth"].GetValue<long>();
        var billable = Items(set, "stages").Where(stage => stage["billable"].GetValue<bool>()).Select(stage => Text(stage["id"])).ToHashSet(StringComparer.Ordinal);
        var used = Items(set, "timeEntries")
            .Where(entry => Text(entry["chargedTo"]) == agreementId && billable.Contains(Text(entry["stage"])) && Date(entry["date"]) >= period.Start && Date(entry["date"]) <= asOf)
            .Sum(entry => entry["minutes"].GetValue<long>());

        return new KpiEntitlementBalance(agreementId, "Hours", "Hours", period.Start, period.End, allowance, used, ProfessionalServicesKpiCalculator.Percent(used, allowance));
    }

    // The actual cost of a project: its time at cost and its expenses.
    private static decimal ProjectCost(JsonObject set, string projectId)
        => Items(set, "timeEntries").Where(entry => Text(entry["project"]) == projectId).Sum(entry => entry["minutes"].GetValue<long>() / 60m * CostRate(set, entry))
            + Items(set, "expenses").Where(expense => Text(expense["project"]) == projectId).Sum(expense => Amount(expense["amount"]).Value);

    private static decimal CostRate(JsonObject set, JsonObject entry)
        => Amount(Items(set, "staff").Single(staff => Text(staff["id"]) == Text(entry["staff"]))["costRate"]).Value;

    private static IEnumerable<JsonObject> Items(JsonObject set, string name)
        => set[name]?.AsArray().Select(item => item.AsObject()) ?? [];

    private static string Text(JsonNode node)
        => node?.GetValue<string>();

    private static DateOnly Date(JsonNode node)
        => DateOnly.ParseExact(node.GetValue<string>(), "yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static DateOnly? OptionalDate(JsonNode node)
        => node is null ? null : Date(node);

    private static DateTime? Utc(JsonNode node)
        => node is null ? null : DateTime.Parse(node.GetValue<string>(), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);

    private static decimal? Amount(JsonNode money)
        => money is null ? null : Number(money["amount"]);

    private static decimal Number(JsonNode node)
        => node.GetValueKind() == JsonValueKind.String
            ? decimal.Parse(node.GetValue<string>(), NumberStyles.Number, CultureInfo.InvariantCulture)
            : node.GetValue<decimal>();

    private static JsonObject MoneyOf(decimal value, string currency)
        => new() { ["amount"] = Fixed(value), ["currency"] = currency };

    private static JsonValue Percent(decimal? value)
        => value is { } number ? JsonValue.Create(Fixed(number)) : null;

    private static string Fixed(decimal value)
        => Math.Round(value, 2, MidpointRounding.AwayFromZero).ToString("0.00", CultureInfo.InvariantCulture);

    private static List<JsonObject> LoadCases()
        => [.. LoadFixture()["cases"].AsArray().Select(item => item.AsObject())];

    internal static JsonObject LoadFixture()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var path = Path.Combine(directory.FullName, "tests", "fixtures", "psa", "analytics", "kpis.json");

            if (File.Exists(path))
            {
                return JsonNode.Parse(File.ReadAllText(path)).AsObject();
            }
        }

        throw new FileNotFoundException("tests/fixtures/psa/analytics/kpis.json was not found above the test output folder.");
    }
}
