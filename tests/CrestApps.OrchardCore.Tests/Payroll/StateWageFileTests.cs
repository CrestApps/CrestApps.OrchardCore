using System.Text.Json;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates.WageFiles;
using CrestApps.OrchardCore.Payroll.DataSources;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Modules.Reports.Designer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.DataSources;

namespace CrestApps.OrchardCore.Tests.Payroll;

/// <summary>
/// The states' quarterly unemployment wage files: every field is where the state's own document puts it, and what a file
/// needs or can't hold is refused.
/// </summary>
public sealed class StateWageFileTests
{
    public static TheoryData<string> Layouts => [.. ShippedPayrollRules.FileLayouts().Where(layout => layout.Format == PayrollFileLayoutFormat.StateWages).Select(layout => layout.File)];

    [Theory]
    [MemberData(nameof(Layouts))]
    public void EveryField_IsWhereTheStatesDocumentPutsIt(string id)
    {
        var layout = ShippedPayrollRules.StateWages(id);
        var csv = layout.Kind == StateWageFileLayout.Csv;

        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root(), "tests", "fixtures", "tax", layout.State, "wage-file.json")));

        var source = fixture.RootElement.GetProperty("sources").EnumerateArray().Single(item => item.GetProperty("url").GetString() == ShippedPayrollRules.Layout(PayrollFileLayoutFormat.StateWages, id, 2027).SourceUrl).GetProperty("id").GetString();
        var codes = layout.Records.Select(record => record.Code).ToList();
        var format = fixture.RootElement.GetProperty("formats").EnumerateArray().First(item => item.GetProperty("source").GetString() == source
            && item.GetProperty("kind").GetString() == layout.Kind
            && item.TryGetProperty("records", out var records)
            && records.EnumerateArray().Select(record => record.GetProperty("code").GetString()).SequenceEqual(codes));

        foreach (var (record, expected) in layout.Records.Zip(format.GetProperty("records").EnumerateArray()))
        {
            var fields = expected.GetProperty(csv ? "columns" : "fields").EnumerateArray().ToDictionary(item => item.GetProperty(csv ? "column" : "start").GetInt32());

            Assert.All(record.Fields, field =>
            {
                Assert.True(fields.TryGetValue(field.Start, out var item), $"{id} {record.Code} has no field at {field.Start}.");

                if (!csv)
                {
                    Assert.Equal(item.GetProperty("length").GetInt32(), field.Length);
                    Assert.InRange(field.Start + field.Length - 1, 1, record.Length);
                }

                if (field.Value is { } value && !csv)
                {
                    Assert.Equal(field.Length, value.Length);
                }
            });

            // What the document requires is filled, by a value or by what the field holds.
            Assert.All(fields.Where(pair => pair.Value.TryGetProperty("value", out var constant) && constant.ValueKind == JsonValueKind.String && constant.GetString().Length > 0 && !csv), pair => Assert.Contains(record.Fields, field => field.Start == pair.Key));

            if (!csv)
            {
                Assert.Equal(expected.GetProperty("length").GetInt32(), record.Length);
            }
        }
    }

    [Fact]
    public void California_ReportsAllWagesAndTheWagePlanCode()
    {
        var lines = Write("US-CA", Employer("US-CA", "123-4567-8", Lee(), Sam()));

        Assert.Equal(["E", "S", "S", "T"], lines.Select(line => line[..1]));
        Assert.All(lines, line => Assert.Equal(275, line.Length));
        Assert.Equal("CONTOSO, INC.", At(lines[0], 24, 50).TrimEnd());
        Assert.Equal(("-1234", "95814"), (At(lines[0], 149, 5), At(lines[0], 154, 5)));

        // O'Neill is ONEILL and an accent goes; wages above the wage base are reported in full, and no excess.
        Assert.Equal(("123456789", "ONEILL", "RENE", "M"), (At(lines[1], 2, 9), At(lines[1], 11, 20).TrimEnd(), At(lines[1], 31, 12).TrimEnd(), At(lines[1], 43, 1)));
        Assert.Equal(("06", "00000001250050"), (At(lines[1], 44, 2), At(lines[1], 64, 14)));
        Assert.Equal(("12345678", "000", "S", "062027"), (At(lines[1], 147, 8), At(lines[1], 155, 3), At(lines[1], 211, 1), At(lines[1], 215, 6)));
        Assert.Equal(("0000002", "00000001450050", "0000002", "0000001"), (At(lines[3], 2, 7), At(lines[3], 27, 14), At(lines[3], 227, 7), At(lines[3], 241, 7)));
    }

    [Fact]
    public void Texas_ReportsTheTaxableWages_WithTheRateAndTheTotalsOfTheFile()
    {
        var employer = Employer("US-TX", "012345678", Lee(), Sam());

        employer.Rate = 2.7m;
        employer.Naics = "541511";
        employer.County = "201";

        var lines = Write("US-TX", employer);

        Assert.Equal(["A", "B", "E", "S", "S", "T", "F"], lines.Select(line => line[..1]));
        Assert.All(lines, line => Assert.Equal(275, line.Length));
        Assert.Equal("07152027", At(lines[0], 243, 8));
        Assert.Equal(("48", "012345678", "541511", "06", "1"), (At(lines[2], 171, 2), At(lines[2], 173, 9), At(lines[2], 182, 6), At(lines[2], 188, 2), At(lines[2], 190, 1)));
        Assert.Equal(("00000001250050", "00000000900000", "1", "1", "0"), (At(lines[3], 64, 14), At(lines[3], 92, 14), At(lines[3], 212, 1), At(lines[3], 213, 1), At(lines[3], 214, 1)));

        // 11,000.00 taxable at 2.7%.
        Assert.Equal((".02700", "0000000029700", "201", "0000000"), (At(lines[5], 82, 6), At(lines[5], 88, 13), At(lines[5], 248, 3), At(lines[5], 251, 7)));
        Assert.Equal(("0000000002", "0000000001", "000000001450050", "000000001100000"), (At(lines[6], 2, 10), At(lines[6], 12, 10), At(lines[6], 41, 15), At(lines[6], 71, 15)));
    }

    [Fact]
    public void Florida_ReportsTheExcessOfTheEmployer_AndTheWagesOfOtherStatesInTheYear()
    {
        var lee = Lee();

        lee.OtherStatesOfYear = ["US-GA"];
        lee.OtherWagesOfYear = 4000;
        lee.OtherTaxableWagesOfYear = 3500;

        var employer = Employer("US-FL", "1234567", lee, Sam());

        employer.Rate = 2.7m;

        var lines = Write("US-FL", employer);

        Assert.Equal(["00", "01", "02", "02", "03", "99"], lines.Select(line => line[..2]));
        Assert.Equal([18, 304, 104, 104, 23, 10], lines.Select(line => line.Length));
        Assert.Equal(("CONTOSO INC", "958141234", "2027", "02"), (At(lines[1], 19, 57).TrimEnd().ToUpperInvariant(), At(lines[1], 122, 9), At(lines[1], 131, 4), At(lines[1], 135, 2)));
        Assert.Equal(("000000001450050", "00000350050", "000000001100000", "00000029700", "00000029700"), (At(lines[1], 137, 15), At(lines[1], 152, 11), At(lines[1], 163, 15), At(lines[1], 178, 11), At(lines[1], 207, 11)));
        Assert.Equal(("00000400000", "00000350000", "GA"), (At(lines[2], 70, 11), At(lines[2], 81, 11), At(lines[2], 92, 2)));
        Assert.Equal(("00000000000", "FL"), (At(lines[3], 70, 11), At(lines[3], 92, 2)));
        Assert.Equal("20270715", At(lines[5], 3, 8));
    }

    [Fact]
    public void Michigan_LeavesWagesOfOtherStatesBlank_WhenThereAreNone()
    {
        var lee = Lee();

        lee.OtherStates = ["US-WI"];
        lee.OtherWages = 1500;

        var lines = Write("US-MI", Employer("US-MI", "1000238", lee, Sam()));

        Assert.Equal(["E", "S", "S"], lines.Select(line => line[..1]));
        Assert.Equal(("26", "00", "202706"), (At(lines[1], 44, 2), At(lines[1], 46, 2), At(lines[1], 215, 6)));
        Assert.Equal(("00000150000", "WI"), (At(lines[1], 233, 11), At(lines[1], 244, 2)));
        Assert.Equal((new string(' ', 11), "  "), (At(lines[2], 233, 11), At(lines[2], 244, 2)));

        lee.OtherStates = ["US-OH", "US-WI"];
        Assert.Contains("more than one other state", Refused("US-MI", Employer("US-MI", "1000238", lee)), StringComparison.Ordinal);
    }

    [Fact]
    public void NewYorkAndWashington_AreLinesOfTheirOwnColumns()
    {
        var lee = Lee();

        lee.FederalWages = 12000;
        lee.IncomeTaxWithheld = 500.25m;
        lee.CityTaxes = new Dictionary<string, decimal> { ["US-NY-NYC"] = 210 };
        lee.Hours = 410.25m;
        lee.BirthDate = new DateOnly(1990, 1, 5);
        lee.CareExempt = true;

        Assert.Equal(["123456789,O'Neill,Rene,M,12500.50,12000.00,500.25,210.00,0.00,R"], Write("US-NY", Employer("US-NY", "1234567", lee)));
        Assert.Equal(["123456789,O'Neill,Rene,Marie,,411,12500.50,"], Write("US-WA", Employer("US-WA", null, lee)));
        Assert.Equal(["SSN,LastName,FirstName,MiddleInitial,Hours,Wages,WACaresExempt(Y/N),DOB (MMDDYYYY)", "123456789,O'Neill,Rene,M,411,12500.50,Y,01051990"], Write("US-WA-PFML", Employer("US-WA", null, lee)));

        lee.Suffix = "Jr";
        Assert.Equal(["123456789,O'Neill,Rene,Marie,Jr,411,12500.50,"], Write("US-WA", Employer("US-WA", null, lee)));

        lee.Hours = null;
        Assert.Contains("no hours", Refused("US-WA", Employer("US-WA", null, lee)), StringComparison.Ordinal);
    }

    [Fact]
    public void AFile_NamesEverythingThatIsMissing_AndLeavesOutAPersonWithNothing()
    {
        var nobody = new StateWagePerson { Reference = "staff3", Ssn = "111223333", FirstName = "Kim", LastName = "Roe" };
        var lee = Lee();

        Assert.Equal(4, Write("US-CA", Employer("US-CA", "12345678", lee, Sam(), nobody)).Count);

        lee.Ssn = null;
        lee.WagePlanCode = null;

        var message = Refused("US-CA", Employer("US-CA", "123", lee));

        Assert.Contains("the social security number of staff1 needs 9 digits", message, StringComparison.Ordinal);
        Assert.Contains("the account number of the employer Contoso, Inc.", message, StringComparison.Ordinal);
        Assert.Contains("state disability insurance", message, StringComparison.Ordinal);

        // The file has no place for a negative amount: it belongs on a correction of the earlier quarter.
        lee = Lee();
        lee.Wages = -5;
        Assert.Contains("staff1 has an amount below zero", Refused("US-CA", Employer("US-CA", "12345678", lee)), StringComparison.Ordinal);
        Assert.Contains("one employer", Refused("US-FL", Employer("US-FL", "1234567", Lee()), Employer("US-FL", "1234567", Sam())), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheFormat_FindsTheLayoutOfTheYear_AndReadsTheCityTaxes()
    {
        var protection = new EphemeralDataProtectionProvider();
        var row = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["File"] = "US-NY",
            ["Year"] = 2027,
            ["Quarter"] = 2,
            ["EmployerId"] = "contoso",
            ["EmployerName"] = "Contoso",
            ["StaffMemberId"] = "staff1",
            [WageRecordsDataSet.ProtectedSsnField] = FileTaxIds.Protect(protection, "123-45-6789"),
            ["FirstName"] = "Lee",
            ["LastName"] = "Park",
            ["Wages"] = 9000m,
            ["FederalWages"] = 8800m,
            ["IncomeTaxWithheld"] = 410.5m,
            ["CityTaxes"] = """{"US-NY-NYC":300.25,"US-NY-YON":12}""",
        };

        async Task<string> WriteAsync(StateWageFileFormat format)
        {
            var fields = row.Keys.Select(name => new DataField(name, name, DataFieldType.Text)).ToList();

            async IAsyncEnumerable<DataBatch> Batches()
            {
                await Task.Yield();

                yield return new DataBatch(fields, [row.Values.ToArray()]);
            }

            await using var stream = new MemoryStream();

            await ShippedPayrollRules.WithFileLayoutsAsync(() => format.WriteAsync(stream, fields, Batches(), null, TestContext.Current.CancellationToken));

            return System.Text.Encoding.ASCII.GetString(stream.ToArray());
        }

        var file = await WriteAsync(new StateWageCsvFileFormat(protection));

        Assert.Contains("410.50", file, StringComparison.Ordinal);
        Assert.Contains("300.25", file, StringComparison.Ordinal);
        Assert.Contains("12.00", file, StringComparison.Ordinal);

        Assert.Contains("use the format 'State wage file (CSV)'", (await Assert.ThrowsAsync<InvalidOperationException>(() => WriteAsync(new StateWageTextFileFormat(protection)))).Message, StringComparison.Ordinal);

        row["File"] = "US-NV";
        Assert.Contains("no wage file for US-NV in 2027", (await Assert.ThrowsAsync<InvalidOperationException>(() => WriteAsync(new StateWageCsvFileFormat(protection)))).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Sums_TakeTheQuartersWages_TheYearsOtherStates_AndThePayPeriodsOfThe12th()
    {
        var statements = new[]
        {
            Statement("a", new(2027, 2, 5), new(2027, 1, 18), new(2027, 1, 31), Line("US-GA", "US-GA-SUI", 3000, 3000)),
            Statement("b", new(2027, 4, 2), new(2027, 3, 15), new(2027, 3, 28), Line("US-CA", "US-CA-SUI", 5000, 5000), Line("US-CA", "US-CA-SDI", 5000, 5000), Line("US-CA", "US-CA-SIT", 5000, 4000, 210, IncomeTaxCategories.IncomeTax, PayLinePayer.Employee)),
            Statement("c", new(2027, 5, 14), new(2027, 5, 3), new(2027, 5, 16), Line("US-CA", "US-CA-SUI", 5000, 2000), Line("US-CA", "US-CA-SDI", 5000, 5000)),
            Statement("d", new(2027, 7, 2), new(2027, 6, 7), new(2027, 6, 20), Line("US-CA", "US-CA-SUI", 5000, 0)),
        };

        var person = StateWageSums.Of(ShippedPayrollRules.StateWages("US-CA"), statements, new Dictionary<string, PayCode>(), new Employer(), new EmployeePayProfile(), 2027, 2);

        // Paid in the quarter: b and c. The pay period with June 12 was paid in July and still counts for June.
        Assert.Equal((10000m, 7000m, "S"), (person.Wages, person.TaxableWages, person.WagePlanCode));
        Assert.Equal((false, true, true), (person.Month1, person.Month2, person.Month3));
        Assert.Equal((5000m, 210m), (person.IncomeTaxWages, person.IncomeTaxWithheld));
        Assert.Equal((0m, 3000m), (person.OtherWages, person.OtherWagesOfYear));
        Assert.Equal(["US-GA"], person.OtherStatesOfYear);

        // Nothing of Texas in the quarter.
        Assert.Null(StateWageSums.Of(ShippedPayrollRules.StateWages("US-TX"), statements, new Dictionary<string, PayCode>(), new Employer(), new EmployeePayProfile(), 2027, 2));
    }

    [Fact]
    public void ThePeopleOfAMonth_AreThoseTheStateInsured_AndASalaryHasItsHours()
    {
        // Moved from Oregon to Washington in May: April isn't Washington's.
        var april = Statement("a", new(2027, 4, 16), new(2027, 4, 5), new(2027, 4, 18), Line("US-OR", "US-OR-SUI", 5000, 5000));
        var may = Statement("b", new(2027, 5, 14), new(2027, 5, 3), new(2027, 5, 16), Line("US-WA", "US-WA-SUI", 5000, 5000), Line("US-WA", "US-WA-PFML-EE", 5000, 5000));

        may.SalariedHours = 80;

        // Leave paid out has no hours for the state.
        may.Lines.Add(new PayStatementLine { Type = PayLineType.Earning, Hours = 40, Amount = 1000, Sources = [new PayInputReference(PayrollConstants.TimeOffPayoutSourceKind, "1")] });

        foreach (var file in new[] { "US-WA", "US-WA-PFML" })
        {
            var person = StateWageSums.Of(ShippedPayrollRules.StateWages(file), [april, may], new Dictionary<string, PayCode>(), new Employer(), new EmployeePayProfile(), 2027, 2);

            Assert.Equal((false, true, false), (person.Month1, person.Month2, person.Month3));
            Assert.Equal(80m, person.Hours);
        }
    }

    [Fact]
    public async Task ACorrection_IsInTheQuarterOfThePayItCorrects_AndItsWagesCountOnce()
    {
        // Paid 5,000 in March with unemployment tax and no disability insurance, which a pay of April 16 records: 5,000 of
        // wages for the first quarter, not 10,000, and April's own 5,000 for the second.
        await using var harness = await PayRunTests.CreateHarnessAsync(services => services.AddPayrollFilingsCore().AddPayrollFileLayoutsCore());
        var setup = await PayRunTests.SetUpAsync(harness);
        var march = new DateOnly(2027, 3, 19);

        await harness.RunAsync(async services =>
        {
            var store = services.GetRequiredService<PayStatementStore>();
            var correction = Line("US-CA", "US-CA-SDI", 5000, 5000, 65);

            correction.CorrectsStatementId = "statement00000000000000001";
            correction.CorrectsPayDate = march;

            foreach (var statement in new[]
            {
                Statement("statement00000000000000001", march, new(2027, 3, 1), new(2027, 3, 14), Line("US-CA", "US-CA-SUI", 5000, 5000)),
                Statement("statement00000000000000002", new(2027, 4, 16), new(2027, 3, 29), new(2027, 4, 11), Line("US-CA", "US-CA-SUI", 5000, 2000), Line("US-CA", "US-CA-SDI", 5000, 5000, 65), correction),
            })
            {
                statement.EmployerId = setup.EmployerId;
                statement.StaffMemberId = setup.StaffMemberId;
                statement.Status = PayStatementStatus.Paid;
                await store.CreateAsync(statement);
            }
        });

        Assert.Equal((5000m, 5000m, "S"), await ReadAsync(1));
        Assert.Equal((5000m, 2000m, "S"), await ReadAsync(2));

        Task<(decimal Wages, decimal Taxable, string Plan)> ReadAsync(int quarter)
            => harness.RunAsync(async services =>
            {
                var reader = new PayrollReportReader(services.GetRequiredService<IPayrollScopeService>(), services.GetRequiredService<PayStatementStore>(), services.GetRequiredService<PayRunStore>(), services.GetRequiredService<EmployerStore>(), new HttpContextAccessor());
                var table = await ReportDesignerTestServices.ReadAsync(new PayrollDataSource([ActivatorUtilities.CreateInstance<StateWageRecordsDataSet>(services, reader, Mock.Of<IStaffMemberManager>())]), new DataSourceQuery
                {
                    DataSet = StateWageRecordsDataSet.DataSetName,
                    Fields = new HashSet<string>(StringComparer.Ordinal),
                    MaxRows = 100,
                    Parameters = new Dictionary<string, object> { [StateWageRecordsDataSet.FileParameter] = "US-CA", [StateWageRecordsDataSet.YearParameter] = "2027", [StateWageRecordsDataSet.QuarterParameter] = quarter.ToString(System.Globalization.CultureInfo.InvariantCulture) },
                    Context = new DataSourceContext { User = CalendarTestHarness.User("exporter", PayrollPermissions.ExportPayrollData.Name) },
                }, TestContext.Current.CancellationToken);
                var row = Assert.Single(table.Rows);
                var values = table.Fields.Select((field, index) => (field.Name, Value: row[index])).ToDictionary(pair => pair.Name, pair => pair.Value, StringComparer.Ordinal);

                return (Convert.ToDecimal(values["Wages"], System.Globalization.CultureInfo.InvariantCulture), Convert.ToDecimal(values["TaxableWages"], System.Globalization.CultureInfo.InvariantCulture), (string)values["WagePlanCode"]);
            }, commit: false);
    }

    [Theory]
    [InlineData(true, true, false, false, "S")]
    [InlineData(false, true, false, false, "J")]
    [InlineData(true, false, true, false, "R")]
    [InlineData(true, false, false, true, "U")]
    [InlineData(true, false, false, false, null)]
    [InlineData(false, false, false, true, "L")]
    [InlineData(false, false, false, false, "P")]
    public void CaliforniasWagePlanCode_FollowsTheTaxesOfThePay(bool unemployment, bool disability, bool exempt, bool voluntaryPlan, string expected)
    {
        var lines = new List<PayStatementLine> { Line("US-CA", "US-CA-SIT", 1000, 1000, 20, IncomeTaxCategories.IncomeTax, PayLinePayer.Employee) };

        if (unemployment)
        {
            lines.Add(Line("US-CA", "US-CA-SUI", 1000, 1000));
        }

        if (disability)
        {
            lines.Add(Line("US-CA", "US-CA-SDI", 1000, 1000));
        }

        var employer = new Employer { PrivatePlans = voluntaryPlan ? [new EmployerPrivatePlan { Program = "US-CA-SDI", EffectiveFrom = new DateOnly(2026, 1, 1) }] : [] };
        var profile = new EmployeePayProfile { ExemptPrograms = exempt ? ["US-CA-SDI"] : [] };

        Assert.Equal(expected, StateWageSums.Of(ShippedPayrollRules.StateWages("US-CA"), [Statement("a", new(2027, 5, 14), new(2027, 5, 1), new(2027, 5, 14), [.. lines])], new Dictionary<string, PayCode>(), employer, profile, 2027, 2).WagePlanCode);
    }

    private static PayStatement Statement(string id, DateOnly payDate, DateOnly start, DateOnly end, params PayStatementLine[] lines)
        => new() { ItemId = id, StaffMemberId = "staff1", ProfileId = "profile1", PayDate = payDate, PeriodStart = start, PeriodEnd = end, Gross = 5000, Lines = [.. lines] };

    private static PayStatementLine Line(string jurisdiction, string code, decimal subject, decimal taxable, decimal amount = 0, string category = IncomeTaxCategories.Unemployment, PayLinePayer payer = PayLinePayer.Employer)
        => new() { Type = PayLineType.Tax, Jurisdiction = jurisdiction, TaxCode = code, TaxCategory = category, SubjectWages = subject, TaxableWages = taxable, Amount = amount, Payer = payer };

    private static StateWagePerson Lee()
        => new() { Reference = "staff1", Ssn = "123-45-6789", FirstName = "René", MiddleName = "Marie", LastName = "O’Neill", Wages = 12500.50m, TaxableWages = 9000, WagePlanCode = "S", Month1 = true, Month2 = true };

    private static StateWagePerson Sam()
        => new() { Reference = "staff2", Ssn = "987654321", FirstName = "Sam", LastName = "Rivera", Wages = 2000, TaxableWages = 2000, WagePlanCode = "S", Month1 = true, Month3 = true };

    private static StateWageEmployer Employer(string state, string account, params StateWagePerson[] people)
        => new() { Name = "Contoso, Inc.", Ein = "12-3456789", Account = account, Street = "1 Main St", City = "Sacramento", State = state[3..5], Zip = "95814-1234", ContactName = "Pat Lee", ContactPhone = "(555) 555-0100", ContactEmail = "pat@contoso.test", People = people };

    private static List<string> Write(string layout, params StateWageEmployer[] employers)
        => [.. StateWageFileWriter.Write(ShippedPayrollRules.StateWages(layout), new StateWageReport(2027, 2, new DateOnly(2027, 7, 15), employers)).Text.Split("\r\n", StringSplitOptions.RemoveEmptyEntries)];

    private static string Refused(string layout, params StateWageEmployer[] employers)
        => Assert.Throws<InvalidOperationException>(() => Write(layout, employers)).Message;

    private static string At(string line, int start, int length)
        => line.Substring(start - 1, length);

    private static string Root()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Directory.Build.props")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new DirectoryNotFoundException("The repository's root wasn't found.");
    }
}
