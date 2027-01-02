using System.Globalization;
using System.Security.Claims;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.Core.Canada;
using CrestApps.OrchardCore.Payroll.Deployments;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Taxation.Core.Canada;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Recipes.Models;

namespace CrestApps.OrchardCore.Tests.Payroll;

/// <summary>
/// Records of employment: the insurable hours and earnings of each pay period from the statements, the last one first,
/// for weekly, two-weekly and semi-monthly pay, vacation pay paid out, and the payroll extract's XML.
/// </summary>
public sealed class CanadaRecordOfEmploymentTests
{
    private static readonly PayCode _regular = Code("REG", PayCodeKinds.Regular);
    private static readonly PayCode _overtime = Code("OT", PayCodeKinds.Overtime);
    private static readonly PayCode _premium = Code("SHIFT", PayCodeKinds.ShiftDifferential);
    private static readonly PayCode _vacation = Code("VAC", PayCodeKinds.PaidTimeOff);
    private static readonly PayCode _salary = Code("SAL", PayCodeKinds.Salary);
    private static readonly PayCode _commission = Code("COM", PayCodeKinds.Commission);
    private static readonly PayCode _tips = Code("TIPS", PayCodeKinds.Tips);
    private static readonly PayCode _pension = Code("RPP", PayCodeKinds.Contribution, PayCodeClass.Deduction, IncomeTaxCategories.IncomeTax);

    private static readonly RecordsOfEmployment _records = new(new PassThroughStringLocalizer<RecordsOfEmployment>());

    [Fact]
    public void WeeklyPay_ListsEveryPeriod_TheLastFirst_AndOneWithNoPay()
    {
        var record = Record(PayFrequency.Weekly, "2026-05-04", "2026-05-28");

        _records.Fill(record,
        [
            Statement("2026-05-03", "2026-05-09", Line(_regular, 800m, 40m)),
            Statement("2026-05-10", "2026-05-16", Line(_regular, 800m, 40m), Line(_overtime, 150m, 5m), Line(_premium, 20m, 10m)),
            Statement("2026-05-24", "2026-05-30", Line(_regular, 640m, 32m), Line(_pension, 40m, null)),
        ], Codes());

        // The week of 17 May had no pay. A premium's hours are the hours of the work it is paid on, so they aren't
        // counted twice, and a pension contribution doesn't lower insurable earnings.
        Assert.Equal(
            [("2026-05-24", "2026-05-30", 32m, 640m), ("2026-05-17", "2026-05-23", 0m, 0m), ("2026-05-10", "2026-05-16", 45m, 970m), ("2026-05-03", "2026-05-09", 40m, 800m)],
            record.Periods.Select(period => (Text(period.Start), Text(period.End), period.Hours, period.Earnings)));
        Assert.Equal((Day("2026-05-30"), 117m, 2410m, 0m), (record.FinalPeriodEnd, record.TotalHours, record.TotalEarnings, record.VacationPay));
        Assert.Empty(record.Notes);

        // The totals count as many of the latest periods as the guide says for the pay period type.
        record.HoursPeriods = 3;
        record.EarningsPeriods = 1;

        Assert.Equal((77m, 640m), (record.TotalHours, record.TotalEarnings));
    }

    [Fact]
    public void TwoWeeklyPay_WithVacationPayPaidOutLater_PutsItInTheFinalPeriod()
    {
        var record = Record(PayFrequency.Biweekly, "2026-01-04", "2026-02-10");

        _records.Fill(record,
        [
            Statement("2026-01-04", "2026-01-17", Line(_regular, 1600m, 80m)),
            Statement("2026-01-18", "2026-01-31", Line(_regular, 1200m, 60m), Line(_vacation, 400m, 20m)),
            Statement("2026-02-01", "2026-02-14", Line(_regular, 1000m, 50m)),
            Statement("2026-02-15", "2026-02-28", Line(_vacation, 520m, null)),
        ], Codes());

        // Vacation taken has hours and is not a separation payment; the 520.00 paid out is one, and has none.
        Assert.Equal([(50m, 1520m), (80m, 1600m), (80m, 1600m)], record.Periods.Select(period => (period.Hours, period.Earnings)));
        Assert.Equal((Day("2026-02-14"), 520m), (record.FinalPeriodEnd, record.VacationPay));
        Assert.Empty(record.Notes);
    }

    [Fact]
    public void SemiMonthlyPay_FollowsTheHalvesOfTheMonth_WhereNothingWasPaid()
    {
        var record = Record(PayFrequency.SemiMonthly, "2026-02-16", "2026-04-10");

        _records.Fill(record,
        [
            Statement("2026-02-16", "2026-02-28", Line(_regular, 2000m, 80m)),
            Statement("2026-04-01", "2026-04-15", Line(_regular, 1500m, 60m)),
        ], Codes());

        Assert.Equal([("2026-04-01", "2026-04-15"), ("2026-03-16", "2026-03-31"), ("2026-03-01", "2026-03-15"), ("2026-02-16", "2026-02-28")], record.Periods.Select(period => (Text(period.Start), Text(period.End))));
        Assert.Equal((140m, 3500m), (record.TotalHours, record.TotalEarnings));
    }

    [Fact]
    public void AVoidedStatement_ComesToNothing_AndAYearsLaterPay_StaysInsurableWithNoPremium()
    {
        var record = Record(PayFrequency.Weekly, "2026-05-03", "2026-05-16");
        var voided = Statement("2026-05-10", "2026-05-16", Line(_regular, 900m, 45m));
        var reversal = Statement("2026-05-10", "2026-05-16", Line(_regular, -900m, -45m));

        voided.ItemId = "first";
        voided.VoidedBy = "second";
        reversal.VoidOf = "first";

        // The year's most EI is paid, so the last statement has no premium line.
        var last = Statement("2026-05-10", "2026-05-16", Line(_regular, 850m, 42.5m));

        last.Lines.RemoveAt(last.Lines.Count - 1);

        _records.Fill(record, [Statement("2026-05-03", "2026-05-09", Line(_regular, 800m, 40m)), voided, reversal, last], Codes());

        Assert.Equal([(42.5m, 850m), (40m, 800m)], record.Periods.Select(period => (period.Hours, period.Earnings)));
    }

    [Fact]
    public void MissingPieces_AreSaid()
    {
        var record = Record(PayFrequency.Weekly, "2026-05-03", "2026-05-09");

        _records.Fill(record, [Statement("2026-05-03", "2026-05-09", Line(_regular, 800m, null))], Codes());

        Assert.Contains("no hours", Assert.Single(record.Notes), StringComparison.Ordinal);
        Assert.Contains("reason", Assert.Single(_records.Problems(record)), StringComparison.Ordinal);

        record.ReasonCode = "A00";

        Assert.Empty(_records.Problems(record));

        record.Recall = RecordOfEmploymentRecall.Date;
        record.RecallDate = record.LastDayPaid;

        Assert.Single(_records.Problems(record));

        record.LastDayPaid = Day("2026-06-20");
        _records.Fill(record, [Statement("2026-05-03", "2026-05-09", Line(_regular, 800m, 40m))], Codes());

        Assert.Contains("No final pay statement covers", Assert.Single(record.Notes), StringComparison.Ordinal);
        Assert.Empty(record.Periods);
    }

    [Fact]
    public void TheFile_HasEachBlockOnce_AndIsCheckedOnlyWithASchemaOfItsKind()
    {
        var record = Record(PayFrequency.Biweekly, "2026-01-04", "2026-01-30");

        _records.Fill(record,
        [
            Statement("2026-01-04", "2026-01-17", Line(_regular, 1600m, 80m)),
            Statement("2026-01-18", "2026-01-31", Line(_regular, 1610.5m, 79.5m), Line(_vacation, 520m, null)),
        ], Codes());
        record.ReasonCode = "a00";
        record.AmendsSerialNumber = "W12345678";
        record.Recall = RecordOfEmploymentRecall.Date;
        record.RecallDate = Day("2026-03-02");

        var xml = RoeXml.Write([(record, new RoeXmlParties("123456789 RP0001", "046-454-286", "Lee", "Park", ["1 Main St", "Ottawa ON"], "k1a 0b1", "Ana", "Roy", "1 613 555 0100", null))]);
        var roe = Assert.Single(XDocument.Parse(xml).Root.Elements("ROE"));

        Assert.Equal("W-2.0", roe.Parent.Attribute("FileVersion").Value);
        Assert.Equal(
            ["B2", "B5", "B6", "B8", "B9", "B10", "B11", "B12", "B14", "B15A", "B15B", "B15C", "B16", "B17A", "B20"],
            roe.Elements().Select(element => element.Name.LocalName));
        Assert.Equal(("123456789RP0001", "B", "046454286", "2026-01-31"), (roe.Element("B5").Value, roe.Element("B6").Value, roe.Element("B8").Value, roe.Element("B12").Value));
        Assert.Equal(("160", "3730.50"), (roe.Element("B15A").Value, roe.Element("B15B").Value));
        Assert.Equal([("1", "2130.50"), ("2", "1600.00")], roe.Element("B15C").Elements("PP").Select(period => (period.Attribute("nbr").Value, period.Element("AMT").Value)));
        Assert.Equal(("A00", "613", "5550100"), (roe.Element("B16").Element("CD").Value, roe.Element("B16").Element("AC").Value, roe.Element("B16").Element("TEL").Value));
        Assert.Equal("520.00", roe.Element("B17A").Element("VP").Element("AMT").Value);

        // This is a schema made up for the test, not Service Canada's.
        var schema = Schema("ROEHEADER");

        Assert.Empty(AgencyXmlSchemas.Problems([schema]));
        Assert.Empty(AgencyXmlSchemas.Check(xml, [schema]));
        Assert.NotEmpty(AgencyXmlSchemas.Check(xml, [Schema("Submission")]));
        Assert.NotEmpty(AgencyXmlSchemas.Problems([new AgencyXmlSchemaFile { Name = "broken.xsd", Content = "<xs:schema" }]));
        Assert.NotEmpty(AgencyXmlSchemas.Problems([new AgencyXmlSchemaFile { Name = "main.xsd", Content = Including("missing.xsd") }]));
        Assert.Empty(AgencyXmlSchemas.Problems([new AgencyXmlSchemaFile { Name = "main.xsd", Content = Including("part.xsd") }, new AgencyXmlSchemaFile { Name = "part.xsd", Content = schema.Content }]));
    }

    [Fact]
    public void ALongEmployment_ListsAsManyPeriodsAsTheRecordHolds_AndTotalsThoseOfTheGuide()
    {
        // Weekly pay for 60 weeks: 53 periods are listed, all of them for hours and the last 27 for earnings.
        var first = Day("2025-01-05");
        var record = Record(PayFrequency.Weekly, "2025-01-05", Text(first.AddDays((60 * 7) - 1)));

        _records.Fill(record, [.. Enumerable.Range(0, 60).Select(week => Statement(Text(first.AddDays(week * 7)), Text(first.AddDays((week * 7) + 6)), Line(_regular, 800m, 40m)))], Codes());

        Assert.Equal(53, record.Periods.Count);
        Assert.Equal((53 * 40m, 27 * 800m), (record.TotalHours, record.TotalEarnings));

        // Pay of the weeks before them is in none of them.
        Assert.All(record.Periods, period => Assert.Equal((40m, 800m), (period.Hours, period.Earnings)));
    }

    [Theory]
    [InlineData(PayFrequency.Weekly, 53, 27)]
    [InlineData(PayFrequency.Biweekly, 27, 14)]
    [InlineData(PayFrequency.SemiMonthly, 25, 13)]
    [InlineData(PayFrequency.Monthly, 13, 7)]
    public void TheNumberOfPeriods_IsTheGuides(PayFrequency frequency, int hours, int earnings)
        => Assert.Equal((hours, earnings), (RecordOfEmployment.MostPeriods(frequency), RecordOfEmployment.MostEarningsPeriods(frequency)));

    [Fact]
    public void PayAfterAReturnToWork_IsForAnotherRecord_AndTheRecordSaysSo()
    {
        var record = Record(PayFrequency.Weekly, "2026-05-03", "2026-05-09");

        _records.Fill(record,
        [
            Statement("2026-05-03", "2026-05-09", Line(_regular, 800m, 40m)),
            Statement("2026-05-10", "2026-05-16", Line(_vacation, 300m, null)),
            Statement("2026-07-05", "2026-07-11", Line(_regular, 900m, 45m)),
        ], Codes());

        Assert.Equal((40m, 1100m, 300m), (record.TotalHours, record.TotalEarnings, record.VacationPay));
        Assert.Single(record.Notes);
    }

    [Fact]
    public void TimeOffPaidOutLater_IsVacationPayWithNoHours_AndNoReturnToWork()
    {
        var record = Record(PayFrequency.Weekly, "2026-05-03", "2026-05-09");
        var payout = Line(_vacation, 520m, 26m);

        payout.Sources.Add(new PayInputReference(PayrollConstants.TimeOffPayoutSourceKind, "entry"));

        // A week later the balance is paid out, with the hours it was for.
        _records.Fill(record, [Statement("2026-05-03", "2026-05-09", Line(_regular, 800m, 40m)), Statement("2026-05-10", "2026-05-16", payout)], Codes());

        Assert.Equal((40m, 1320m, 520m), (record.TotalHours, record.TotalEarnings, record.VacationPay));
        Assert.Empty(record.Notes);
    }

    [Fact]
    public void AnEmployerPaysInCanada_ByItsPackItsAccountsOrWhereItWorks()
    {
        Assert.True(CanadaEmployers.PaysInCanada(new Employer { CountryPack = "CA" }));
        Assert.True(CanadaEmployers.PaysInCanada(new Employer { Registrations = [new EmployerTaxRegistration { Jurisdiction = "US" }, new EmployerTaxRegistration { Jurisdiction = "CA-QC" }] }));
        Assert.True(CanadaEmployers.PaysInCanada(new Employer { WorkJurisdictions = ["CA-ON"] }));
        Assert.False(CanadaEmployers.PaysInCanada(new Employer { CountryPack = "US", Registrations = [new EmployerTaxRegistration { Jurisdiction = "US-CA" }], WorkJurisdictions = ["US-CA"] }));
        Assert.False(CanadaEmployers.PaysInCanada(null));
    }

    [Fact]
    public void ASalaryAfterTheLastDayPaid_IsAReturnToWork()
    {
        var record = Record(PayFrequency.Weekly, "2026-05-03", "2026-05-09");

        _records.Fill(record, [Statement("2026-05-03", "2026-05-09", Line(_regular, 800m, 40m)), Statement("2026-07-05", "2026-07-11", Line(_salary, 1500m, null))], Codes());

        Assert.Equal(800m, record.TotalEarnings);
        Assert.Single(record.Notes);
    }

    [Fact]
    public void TipsAfterTheLastDayPaid_AreAReturnToWork_AndACommissionIsAskedAbout()
    {
        var worked = Statement("2026-05-03", "2026-05-09", Line(_regular, 800m, 40m));
        var tips = Record(PayFrequency.Weekly, "2026-05-03", "2026-05-09");
        var commission = Record(PayFrequency.Weekly, "2026-05-03", "2026-05-09");
        var hours = Record(PayFrequency.Weekly, "2026-05-03", "2026-05-09");

        _records.Fill(tips, [worked, Statement("2026-07-05", "2026-07-11", Line(_tips, 200m, null))], Codes());
        _records.Fill(commission, [worked, Statement("2026-07-05", "2026-07-11", Line(_commission, 200m, null))], Codes());
        _records.Fill(hours, [worked, Statement("2026-07-05", "2026-07-11", Line(_commission, 200m, 30m))], Codes());

        Assert.Equal((800m, 1000m, 800m), (tips.TotalEarnings, commission.TotalEarnings, hours.TotalEarnings));
        Assert.StartsWith("The person worked again", Assert.Single(tips.Notes));
        Assert.StartsWith("Commission paid", Assert.Single(commission.Notes));
        Assert.StartsWith("The person worked again", Assert.Single(hours.Notes));
    }

    [Fact]
    public void ASchemaThatRedefinesAGroup_OrHasTheSameNameInTwoNamespaces_IsNotAGroupWithinItself()
    {
        static AgencyXmlSchemaFile File(string name, string space, string content)
            => new() { Name = name, Content = $"<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" xmlns:a=\"urn:a\" xmlns:b=\"urn:b\" targetNamespace=\"{space}\">{content}</xs:schema>" };

        const string group = "<xs:group name=\"g\"><xs:sequence><xs:element name=\"e\" type=\"xs:string\" /></xs:sequence></xs:group>";
        const string type = "<xs:complexType name=\"t\"><xs:group ref=\"a:g\" /></xs:complexType>";

        Assert.Null(AgencyXmlSchemaLimits.Problem(
        [
            File("base.xsd", "urn:a", group),
            File("main.xsd", "urn:a", "<xs:redefine schemaLocation=\"base.xsd\"><xs:group name=\"g\"><xs:sequence><xs:group ref=\"a:g\" /><xs:element name=\"f\" type=\"xs:string\" /></xs:sequence></xs:group></xs:redefine>" + type),
        ]));
        Assert.Null(AgencyXmlSchemaLimits.Problem(
        [
            File("b.xsd", "urn:b", group),
            File("a.xsd", "urn:a", "<xs:group name=\"g\"><xs:sequence><xs:group ref=\"b:g\" /></xs:sequence></xs:group>" + type),
        ]));
    }

    [Fact]
    public void ElementsThatMayStandInForAnother_CountInEachPlaceItIsUsed()
    {
        // 50 places for an element that 100 others can replace.
        var others = string.Concat(Enumerable.Range(0, 100).Select(index => $"<xs:element name=\"s{index}\" type=\"xs:string\" substitutionGroup=\"head\" />"));
        var places = string.Concat(Enumerable.Repeat("<xs:element ref=\"head\" minOccurs=\"0\" />", 50));

        Assert.NotNull(AgencyXmlSchemaLimits.Problem([new AgencyXmlSchemaFile { Name = "main.xsd", Content = $"<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\"><xs:element name=\"head\" type=\"xs:string\" />{others}<xs:complexType name=\"t\"><xs:sequence>{places}</xs:sequence></xs:complexType></xs:schema>" }]));
    }

    [Fact]
    public void ASmallSchemaThatDescribesAHugeOne_IsRefusedBeforeItIsUsed()
    {
        // Each group is ten of the one before: ten thousand elements in a few lines.
        var groups = string.Concat(Enumerable.Range(1, 4).Select(level => $"<xs:group name=\"g{level}\"><xs:sequence>{string.Concat(Enumerable.Repeat(level == 1 ? "<xs:element name=\"e\" type=\"xs:string\" minOccurs=\"0\" />" : $"<xs:group ref=\"g{level - 1}\" />", 10))}</xs:sequence></xs:group>"));
        var huge = $"<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\">{groups}<xs:element name=\"ROEHEADER\"><xs:complexType><xs:group ref=\"g4\" /></xs:complexType></xs:element></xs:schema>";
        var itself = "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\"><xs:group name=\"g\"><xs:sequence><xs:group ref=\"g\" /></xs:sequence></xs:group><xs:complexType name=\"t\"><xs:group ref=\"g\" /></xs:complexType></xs:schema>";

        Assert.NotNull(AgencyXmlSchemaLimits.Problem([new AgencyXmlSchemaFile { Name = "huge.xsd", Content = huge }]));
        Assert.NotEmpty(AgencyXmlSchemas.Problems([new AgencyXmlSchemaFile { Name = "huge.xsd", Content = huge }]));
        Assert.NotNull(AgencyXmlSchemaLimits.Problem([new AgencyXmlSchemaFile { Name = "itself.xsd", Content = itself }]));
        Assert.NotNull(AgencyXmlSchemaLimits.Problem([.. Enumerable.Range(0, AgencyXmlSchemaLimits.Files + 1).Select(_ => Schema("ROEHEADER"))]));
        Assert.Null(AgencyXmlSchemaLimits.Problem([Schema("ROEHEADER")]));
    }

    [Fact]
    public void ACharacterXmlCantHold_IsLeftOutOfAText()
    {
        Assert.Equal("Left early \U0001F600", XmlText.Clean("Left\u0001 early \U0001F600\uD83D"));
        Assert.Null(XmlText.Clean(null));
    }

    [Fact]
    public async Task TheExportStep_WritesTheRecordsOfTheEmployersAUserMayExport_AndTheRecipeStepReadsThemBack()
    {
        await using var harness = await CanadaPayrollFilingsTests.CreateHarnessAsync(services => services.AddRecordsOfEmploymentCore().TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<RecordOfEmployment>, RecordOfEmploymentHandler>()));
        var (_, employer) = await CanadaPayrollFilingsTests.SeedAsync(harness, quebec: false);

        var id = await harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IRecordOfEmploymentManager>();
            var profile = Assert.Single(await services.GetRequiredService<IPayProfileManager>().GetAllAsync());
            var record = await manager.NewAsync();

            record.ProfileId = profile.ItemId;
            await manager.SuggestAsync(record);
            record.ReasonCode = "A00";
            Assert.True((await manager.ValidateAsync(record)).Succeeded);
            await manager.CreateAsync(record);

            return record.ItemId;
        });

        var other = CalendarTestHarness.User("other", PayrollPermissionTemplates.For(PayrollPermissions.ExportPayrollData, "fabrikam").Name);
        var exporter = CalendarTestHarness.User("exporter", PayrollPermissionTemplates.For(PayrollPermissions.ExportPayrollData, employer.ItemId).Name);

        Assert.Null(await ExportAsync(other));

        var step = await ExportAsync(exporter);
        var exported = Assert.Single(step["Records"]!.AsArray())!.AsObject();

        Assert.Equal((id, "A00"), (exported["ItemId"]!.GetValue<string>(), exported["ReasonCode"]!.GetValue<string>()));
        Assert.NotEmpty(exported["Periods"]!.AsArray());

        // A draft takes what the recipe says; an issued record is kept as it was sent.
        exported["ReasonCode"] = "E00";
        Assert.Equal("E00", (await ImportAsync()).ReasonCode);

        await harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IRecordOfEmploymentManager>();
            var record = await manager.FindByIdAsync(id);

            record.Status = RecordOfEmploymentStatus.Issued;
            await manager.UpdateAsync(record);
        });

        exported["ReasonCode"] = "M00";

        var kept = await ImportAsync();

        Assert.Equal((RecordOfEmploymentStatus.Issued, "E00"), (kept.Status, kept.ReasonCode));

        async Task<JsonObject> ExportAsync(ClaimsPrincipal user)
            => await harness.RunAsync(async services =>
            {
                var accessor = new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = user } };
                var source = ActivatorUtilities.CreateInstance<RecordsOfEmploymentDeploymentSource>(services, accessor, Moq.Mock.Of<INotifier>(), new PassThroughHtmlLocalizer<RecordsOfEmploymentDeploymentSource>());
                var result = new DeploymentPlanResult(null, new RecipeDescriptor());

                await source.ProcessDeploymentStepAsync(new RecordsOfEmploymentDeploymentStep(), result);

                return result.Steps.OfType<JsonObject>().SingleOrDefault();
            }, commit: false);

        async Task<RecordOfEmployment> ImportAsync()
        {
            await harness.RunAsync(async services =>
            {
                var context = new RecipeExecutionContext { Name = PayrollConstants.RecordsOfEmploymentRecipeStepName, Step = step.DeepClone().AsObject() };

                await ActivatorUtilities.CreateInstance<RecordsOfEmploymentRecipeStep>(services).ExecuteAsync(context);
                Assert.Empty(context.Errors);
            });

            return await harness.RunAsync(async services => await services.GetRequiredService<IRecordOfEmploymentManager>().FindByIdAsync(id), commit: false);
        }
    }

    private static AgencyXmlSchemaFile Schema(string root)
        => new()
        {
            Name = "test.xsd",
            Content = $"""
                <?xml version="1.0" encoding="utf-8"?>
                <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema">
                  <xs:element name="{root}"><xs:complexType><xs:sequence><xs:any processContents="skip" maxOccurs="unbounded" /></xs:sequence><xs:anyAttribute processContents="skip" /></xs:complexType></xs:element>
                </xs:schema>
                """,
        };

    private static string Including(string name)
        => $"""<xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema"><xs:include schemaLocation="{name}" /></xs:schema>""";

    private static RecordOfEmployment Record(PayFrequency frequency, string first, string last)
        => new() { Frequency = frequency, FirstDayWorked = Day(first), LastDayPaid = Day(last) };

    // A statement with an EI premium, the last line, so its pay is insurable.
    private static PayStatement Statement(string start, string end, params PayStatementLine[] lines)
        => new()
        {
            PeriodStart = Day(start),
            PeriodEnd = Day(end),
            PayDate = Day(end).AddDays(5),
            Lines = [.. lines, new PayStatementLine { Type = PayLineType.Tax, TaxCode = CanadaIncomeTax.TaxCodes.EmploymentInsurance, TaxCategory = CanadaIncomeTax.Categories.InsurableEarnings, Payer = PayLinePayer.Employee, Jurisdiction = "CA", Amount = 1m }],
        };

    private static PayStatementLine Line(PayCode code, decimal amount, decimal? hours)
        => new() { Type = code.Class == PayCodeClass.Deduction ? PayLineType.Deduction : PayLineType.Earning, PayCodeId = code.ItemId, Amount = amount, Hours = hours };

    private static PayCode Code(string code, string kind, PayCodeClass payClass = PayCodeClass.Earning, string exemptFrom = null)
    {
        var result = new PayCode { ItemId = code, Code = code, Class = payClass, Kind = kind };

        if (exemptFrom is not null)
        {
            var settings = PayrollPayCodeSettingsExtensions.DefaultsFor(result);

            settings.TaxTreatment[exemptFrom] = PayCodeTaxTreatment.Exempt;
            result.Put(settings);
        }

        return result;
    }

    private static Dictionary<string, PayCode> Codes()
        => new[] { _regular, _overtime, _premium, _vacation, _salary, _commission, _tips, _pension }.ToDictionary(code => code.ItemId, StringComparer.Ordinal);

    private static DateOnly Day(string text)
        => DateOnly.Parse(text, CultureInfo.InvariantCulture);

    private static string Text(DateOnly day)
        => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
