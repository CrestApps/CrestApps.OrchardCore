using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Insights;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;

namespace CrestApps.OrchardCore.Tests.Modules.ProfessionalServices.Analytics;

/// <summary>
/// The insight cards' detection against the fixture <c>tests/fixtures/psa/analytics/insights.json</c>: the records hold
/// a spike on one account and its desk, steady and quiet accounts, and one agreement for each at-risk signal (and some
/// that must not be flagged); the fixture lists every card the detection must find, with the figures of each reason.
/// </summary>
public sealed class ProfessionalServicesInsightDetectorTests
{
    private static readonly JsonSerializerOptions _jsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public void Detect_FindsExactlyTheExpectedCards()
    {
        // Arrange
        var fixture = LoadFixture();
        var expected = fixture["expected"].AsArray().Select(item => Key(item)).Order(StringComparer.Ordinal).ToList();

        // Act
        var found = Detect(fixture).Select(insight => $"{insight.Kind}|{insight.SubjectKind}|{insight.SubjectId}").Order(StringComparer.Ordinal).ToList();

        // Assert
        Assert.Equal(expected, found);
    }

    public static TheoryData<string> ExpectedCards()
    {
        var data = new TheoryData<string>();

        foreach (var item in LoadFixture()["expected"].AsArray())
        {
            data.Add(Key(item));
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(ExpectedCards))]
    public void Detect_GivesEachCardItsReasonsAndFigures(string key)
    {
        // Arrange
        var fixture = LoadFixture();
        var expected = fixture["expected"].AsArray().Single(item => Key(item) == key);

        // Act
        var insight = Detect(fixture).Single(insight => $"{insight.Kind}|{insight.SubjectKind}|{insight.SubjectId}" == key);

        // Assert
        Assert.Equal(expected["severity"].GetValue<string>(), insight.Severity.ToString());
        Assert.Equal(ProfessionalServicesInsightStatus.Open, insight.Status);
        Assert.Equal(ProfessionalServicesInsightDetector.Fingerprint(insight), insight.Fingerprint);

        var reasons = expected["reasons"].AsArray();

        Assert.Equal(reasons.Count, insight.Reasons.Count);

        foreach (var (want, reason) in reasons.Zip(insight.Reasons))
        {
            Assert.Equal(want["code"].GetValue<string>(), reason.Code);
            Assert.Equal(want["severity"].GetValue<string>(), reason.Severity.ToString());
            Assert.Equal(want["financial"]?.GetValue<bool>() ?? false, reason.Financial);
            Assert.Equal(want["count"]?.GetValue<int>(), reason.Count);
            Assert.Equal(DecimalOf(want["baseline"]), reason.Baseline);
            Assert.Equal(DecimalOf(want["percent"]), reason.Percent);
            Assert.Equal(DecimalOf(want["amount"]), reason.Amount);
            Assert.Equal(want["days"]?.GetValue<int>(), reason.Days);
            Assert.Equal(want["name"]?.GetValue<string>(), reason.Name);
            Assert.Equal(want["date"] is { } date ? DateOnly.Parse(date.GetValue<string>(), CultureInfo.InvariantCulture) : null, reason.Date);
            Assert.Equal(want["ticketCount"]?.GetValue<int>(), reason.Tickets?.Count);
        }
    }

    [Fact]
    public void Detect_DoesNotFlagNormalVolume()
    {
        // Arrange
        var fixture = LoadFixture();

        // Act
        var volumes = Detect(fixture).Where(insight => insight.Kind == ProfessionalServicesInsightKind.TicketVolume).ToList();

        // Assert: the steady account (30 a week, over the minimum), the quiet one, their desk and the site are not spikes.
        Assert.DoesNotContain(volumes, insight => insight.SubjectId is "acct-steady" or "acct-normal" or "acct-sla" or "desk-b");
        Assert.DoesNotContain(volumes, insight => insight.SubjectKind == ProfessionalServicesInsightSubjects.Site);
    }

    [Fact]
    public void Detect_ComparesNothingBeforeTheRecordsCoverEveryWindow()
    {
        // Arrange: only the latest four weeks of tickets, so the eight weeks of the usual volume aren't there.
        var fixture = LoadFixture();
        var data = ToData(fixture);
        var asOf = AsOf(fixture);
        var from = ProfessionalServicesInsightDetector.DayStartUtc(asOf.AddDays(-27), TimeZone(fixture));

        data.Tickets.RemoveAll(ticket => ticket.CreatedUtc < from);

        // Act
        var insights = new ProfessionalServicesInsightDetector(data, TimeZone(fixture), Settings(fixture)).Detect(asOf);

        // Assert
        Assert.DoesNotContain(insights, insight => insight.Kind == ProfessionalServicesInsightKind.TicketVolume);
        Assert.DoesNotContain(insights, insight => insight.Reasons.Any(reason => reason.Code == ProfessionalServicesInsightReasons.RisingTickets));
    }

    [Fact]
    public void Detect_ZeroTurnsTheEndingAndServiceLevelSignalsOff()
    {
        // Arrange
        var fixture = LoadFixture();
        var settings = Settings(fixture);

        settings.EndingWithinDays = 0;
        settings.SlaBreachMinimum = 0;

        // Act
        var insights = new ProfessionalServicesInsightDetector(ToData(fixture), TimeZone(fixture), settings).Detect(AsOf(fixture));

        // Assert
        Assert.DoesNotContain(insights, insight => insight.Reasons.Any(reason => reason.Code is ProfessionalServicesInsightReasons.EndingWithoutRenewal or ProfessionalServicesInsightReasons.SlaBreaches));
        Assert.Contains(insights, insight => insight.SubjectId == "agr-loss");
    }

    [Fact]
    public void Detect_FlagsAnAgreementAgainWhenItsSignalChanges()
    {
        // Arrange: the agreement ending in 20 days is medium; a week before its end it is high, so its fingerprint changes.
        var fixture = LoadFixture();
        var detector = new ProfessionalServicesInsightDetector(ToData(fixture), TimeZone(fixture), Settings(fixture));

        // Act
        var now = detector.Detect(AsOf(fixture)).Single(insight => insight.SubjectId == "agr-ending");
        var later = detector.Detect(new DateOnly(2027, 1, 13)).Single(insight => insight.SubjectId == "agr-ending");

        // Assert
        Assert.Equal(ProfessionalServicesInsightSeverity.Medium, now.Severity);
        Assert.Equal(ProfessionalServicesInsightSeverity.High, later.Severity);
        Assert.NotEqual(now.Fingerprint, later.Fingerprint);
    }

    [Fact]
    public void Settings_AreBroughtIntoTheirRanges()
    {
        // Arrange
        var settings = new ProfessionalServicesInsightSettings
        {
            VolumeWindowDays = 0,
            VolumeBaselineWindows = 100,
            VolumeMinimumTickets = -4,
            VolumeStandardDeviations = 50,
            BurnMinimumUsedPercent = 150,
            MarginDays = 1,
            SlaBreachMinimum = -1,
        };

        // Act
        var normalized = settings.Normalized();

        // Assert
        Assert.Equal(1, normalized.VolumeWindowDays);
        Assert.Equal(26, normalized.VolumeBaselineWindows);
        Assert.Equal(1, normalized.VolumeMinimumTickets);
        Assert.Equal(10, normalized.VolumeStandardDeviations);
        Assert.Equal(100, normalized.BurnMinimumUsedPercent);
        Assert.Equal(7, normalized.MarginDays);
        Assert.Equal(0, normalized.SlaBreachMinimum);
    }

    [Fact]
    public void ExplanationAnswer_IsReadOrRefused()
    {
        // Act
        var read = ProfessionalServicesInsightExplanationKind.Read("""{"explanation": "Tickets tripled.", "nextStep": "Call the account."}""", "unreadable");
        var refused = ProfessionalServicesInsightExplanationKind.Read("""{"nextStep": "Call the account."}""", "unreadable");

        // Assert
        Assert.Null(read.Error);
        Assert.Equal("Tickets tripled.", read.Result["explanation"].GetValue<string>());
        Assert.Equal("Call the account.", read.Result["nextStep"].GetValue<string>());
        Assert.Equal("unreadable", refused.Error);
    }

    internal static IReadOnlyList<ProfessionalServicesInsight> Detect(JsonObject fixture)
        => new ProfessionalServicesInsightDetector(ToData(fixture), TimeZone(fixture), Settings(fixture)).Detect(AsOf(fixture));

    internal static DateOnly AsOf(JsonObject fixture)
        => Date(fixture["asOf"]);

    internal static TimeZoneInfo TimeZone(JsonObject fixture)
        => TimeZoneInfo.FindSystemTimeZoneById(fixture["timeZone"].GetValue<string>());

    internal static ProfessionalServicesInsightSettings Settings(JsonObject fixture)
        => fixture["settings"].Deserialize<ProfessionalServicesInsightSettings>(_jsonOptions);

    /// <summary>
    /// The fixture's records as the KPI loader reads them: each batch of tickets becomes that many tickets, created at 15:00
    /// UTC on its day, the first of them over a service level target when the batch says so.
    /// </summary>
    internal static ProfessionalServicesKpiData ToData(JsonObject fixture)
    {
        var data = new ProfessionalServicesKpiData { Currency = fixture["currency"].GetValue<string>() };
        var ticket = 0;

        foreach (var staff in fixture["staff"].AsArray())
        {
            data.Staff.Add(new KpiStaff(staff["id"].GetValue<string>(), null, 0));
        }

        foreach (var batch in fixture["ticketBatches"].AsArray())
        {
            var created = Date(batch["day"]).ToDateTime(new TimeOnly(15, 0), DateTimeKind.Utc);
            var breached = batch["breached"].GetValue<int>();

            for (var index = 0; index < batch["count"].GetValue<int>(); index++)
            {
                ticket++;
                data.Tickets.Add(new KpiTicket(
                    "t" + ticket.ToString(CultureInfo.InvariantCulture),
                    batch["account"].GetValue<string>(),
                    "Normal",
                    created,
                    null,
                    0,
                    0,
                    KpiTicket.Open,
                    false,
                    null,
                    [new KpiTimer("Resolution", Met: false, Breached: index < breached, ElapsedSeconds: null, EndedUtc: null)],
                    batch["desk"].GetValue<string>(),
                    batch["deskName"].GetValue<string>()));
            }
        }

        foreach (var agreement in fixture["agreements"].AsArray())
        {
            data.Agreements.Add(new KpiAgreement(
                agreement["id"].GetValue<string>(),
                agreement["account"].GetValue<string>(),
                "Support",
                Date(agreement["start"]),
                agreement["cancelledOn"] is { } cancelled ? Date(cancelled) : null,
                null,
                KpiFrequency.Month,
                Number: agreement["number"].GetValue<string>(),
                Name: agreement["name"].GetValue<string>(),
                End: agreement["end"] is { } end ? Date(end) : null,
                Status: agreement["status"]?.GetValue<string>(),
                RenewalOf: agreement["renewalOf"]?.GetValue<string>()));
        }

        foreach (var balance in fixture["entitlementBalances"].AsArray())
        {
            data.EntitlementBalances.Add(new KpiEntitlementBalance(
                balance["agreement"].GetValue<string>(),
                balance["name"].GetValue<string>(),
                balance["kind"].GetValue<string>(),
                Date(balance["periodStart"]),
                Date(balance["periodEnd"]),
                DecimalOf(balance["allowance"]),
                DecimalOf(balance["used"]),
                DecimalOf(balance["usedPercent"])));
        }

        foreach (var invoice in fixture["invoices"].AsArray())
        {
            var issued = Date(invoice["issueDate"]);

            data.Invoices.Add(new KpiInvoice(
                invoice["id"].GetValue<string>(),
                invoice["account"].GetValue<string>(),
                issued,
                issued.AddDays(30),
                [.. invoice["lines"].AsArray().Select(line => new KpiInvoiceLine("Agreement:" + line["agreement"].GetValue<string>(), null, DecimalOf(line["amount"]).Value))],
                []));
        }

        foreach (var entry in fixture["timeEntries"].AsArray())
        {
            data.TimeEntries.Add(new KpiTimeEntry(
                entry["id"].GetValue<string>(),
                entry["staff"].GetValue<string>(),
                Date(entry["date"]),
                null,
                entry["minutes"].GetValue<long>()));
        }

        data.AgreementEconomics.AddRange(Economics(fixture));

        return data;
    }

    // The profitability of each agreement over the days its margin is measured, by the Agreements block's calculator.
    private static IEnumerable<AgreementEconomics> Economics(JsonObject fixture)
    {
        var period = ProfessionalServicesInsightDetector.MarginPeriod(Settings(fixture), AsOf(fixture));
        var currency = fixture["currency"].GetValue<string>();
        var costRates = fixture["staff"].AsArray().ToDictionary(staff => staff["id"].GetValue<string>(), staff => DecimalOf(staff["costRate"]).Value, StringComparer.Ordinal);

        foreach (var agreement in fixture["agreements"].AsArray())
        {
            var id = agreement["id"].GetValue<string>();
            var result = AgreementProfitabilityCalculator.Calculate(new AgreementProfitabilityInput
            {
                Currency = currency,
                PeriodStart = period.Start,
                PeriodEnd = period.End,
                Revenue = [.. fixture["invoices"].AsArray().SelectMany(invoice => invoice["lines"].AsArray()
                    .Where(line => line["agreement"].GetValue<string>() == id)
                    .Select(line => new ProfitabilityRevenue("Addition", Date(invoice["issueDate"]), DecimalOf(line["amount"]).Value, currency, true)))],
                Time = [.. fixture["timeEntries"].AsArray()
                    .Where(entry => entry["agreement"].GetValue<string>() == id)
                    .Select(entry => new ProfitabilityTime(Date(entry["date"]), entry["minutes"].GetValue<long>(), costRates[entry["staff"].GetValue<string>()], currency))],
            });

            yield return new AgreementEconomics(id, result.Revenue, (long)result.Minutes, result.EffectiveHourlyRate, result.TimeCost, result.ExpenseCost, result.PartsCost, result.GrossProfit, result.MarginPercent);
        }
    }

    internal static JsonObject LoadFixture()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var path = Path.Combine(directory.FullName, "tests", "fixtures", "psa", "analytics", "insights.json");

            if (File.Exists(path))
            {
                return JsonNode.Parse(File.ReadAllText(path)).AsObject();
            }
        }

        throw new FileNotFoundException("tests/fixtures/psa/analytics/insights.json was not found above the test output folder.");
    }

    private static string Key(JsonNode item)
        => $"{item["kind"].GetValue<string>()}|{item["subjectKind"].GetValue<string>()}|{item["subjectId"].GetValue<string>()}";

    private static DateOnly Date(JsonNode value)
        => DateOnly.Parse(value.GetValue<string>(), CultureInfo.InvariantCulture);

    private static decimal? DecimalOf(JsonNode value)
        => value is null ? null : decimal.Parse(value.GetValue<string>(), CultureInfo.InvariantCulture);
}
