using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Payroll.Core.TaxForms;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.DataSources;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Tests.Taxation;
using Microsoft.AspNetCore.DataProtection;
using OrchardCore.DataSources;

namespace CrestApps.OrchardCore.Tests.Payroll;

/// <summary>
/// The states' W-2 files, against the positions read from each state's specifications in
/// tests/fixtures/tax/w2-states.json.
/// </summary>
public sealed class StateW2FileTests
{
    private const string Wages = "00004000000";
    private const string Tax = "00000123456";

    private static readonly JsonArray _facts = JsonNode.Parse(File.ReadAllText(Path.Combine(ShippedTaxRules.Root(), "tests", "fixtures", "tax", "w2-states.json")))!["states"]!.AsArray();

    // Each state with an account number as an employer types it, and what stands at positions of the RS record.
    private static readonly Dictionary<string, (string Account, (int Start, string Text)[] Fields)> _states = new(StringComparer.Ordinal)
    {
        ["US-AL"] = ("123456", [(3, "01"), (248, "0000123456"), (258, "123456789"), (274, "01"), (298, "0000500000"), (338, "00000000000"), (393, "2026")]),
        ["US-AR"] = ("12345678-WHW", [(3, "05"), (203, "0000000000000000000000"), (248, "123456789           "), (274, "05"), (338, "123456789 "), (413, "12345678WHW ")]),
        ["US-CT"] = ("1234567-000", [(3, "09"), (248, "1234567000          "), (274, "09")]),
        ["US-DC"] = ("300000012345", [(3, "11"), (248, "300000012345        "), (274, "11")]),
        ["US-GA"] = ("1234567-ab", [(3, "13"), (248, "                    "), (274, "13"), (298, "12/31/2026"), (331, "1234567AB"), (340, "CONTOSO INC "), (397, "123456789"), (406, "     00000000000")]),
        ["US-HI"] = ("WH-123-456-7890-01", [(3, "15"), (248, "WH123456789001      "), (274, "15")]),
        ["US-IA"] = ("123456789", [(3, "19"), (248, "00000000000123456789"), (274, "19"), (308, " "), (309, "0000000000000000000000"), (331, "       ")]),
        ["US-IL"] = ("1234-5678", [(3, "17"), (248, "12345678            "), (274, "17")]),
        ["US-IN"] = ("0123456789-001", [(3, "18"), (248, "                    "), (274, "18"), (306, "49 "), (309, "00003900000"), (320, "00000007800"), (331, "0123456789001")]),
        ["US-KS"] = ("036-1234567F-01", [(3, "20"), (248, "0361234567F01       "), (274, "20"), (308, " "), (309, "0000000000000000000000"), (338, "00000000000"), (349, "   ")]),
        ["US-KY"] = ("123456", [(3, "21"), (195, "00"), (248, "00000000000000123456"), (274, "21"), (298, "0000000000"), (309, "00000000000000000000000000000"), (338, "   ")]),
        ["US-ME"] = ("12345678-901", [(3, "23"), (248, "12345678901         "), (274, "23"), (298, "0000000000"), (308, "   ")]),
        ["US-MN"] = ("1234567", [(3, "27"), (248, "1234567             "), (274, "27")]),
        ["US-MO"] = ("12345678", [(3, "29"), (248, "12345678            "), (274, "29")]),
        ["US-MS"] = ("1234-5678", [(3, "28"), (248, "12345678            "), (274, "28")]),
        ["US-MT"] = ("1234567-003-WTH", [(3, "30"), (197, "122026"), (203, "0000000000000000000000"), (248, "1234567003WTH       "), (274, "30"), (298, "          "), (309, "0000000000000000000000")]),
        ["US-NC"] = ("600123456", [(3, "37"), (95, "2 OAK ST "), (248, "600123456           "), (298, " ")]),
        ["US-ND"] = ("12345", [(3, "38"), (248, "12345               "), (274, "38")]),
        ["US-NE"] = ("21-000123456", [(3, "31"), (248, "00000000000000123456"), (274, "31"), (298, "    ")]),
        ["US-NJ"] = ("123-456-789/000", [(3, "34P    "), (248, "123456789000        "), (274, "  "), (299, " "), (300, "              "), (314, "09200"), (338, "P"), (339, "TDI-77"), (353, "17000"), (358, "00000"), (363, "PD000100000"), (374, "   ")]),
        ["US-NM"] = ("03-123456-00-1", [(3, "35"), (248, "03123456001         "), (274, "35")]),
        ["US-OH"] = ("52-123456", [(3, "39"), (248, "52123456            "), (274, "39"), (298, "0004500000"), (308, "E"), (309, "00003900000"), (320, "00000007800"), (331, "   0203"), (338, "   ")]),
        ["US-OR"] = ("1234567-8", [(3, "41"), (227, "0000000000000000"), (248, "12345678            "), (274, "41"), (298, "          "), (348, "00004000000"), (359, "00000004000"), (370, "   ")]),
        ["US-PA"] = ("12-345678", [(3, "42"), (49, "PARK "), (248, "12345678"), (256, "            "), (338, "         ")]),
        ["US-RI"] = ("123456789", [(3, "44"), (248, "123456789           "), (274, "44")]),
        ["US-SC"] = ("25123456-7", [(3, "45"), (195, "  "), (203, "0000000000000000000000"), (225, "  "), (248, "251234567           "), (274, "45"), (298, "          ")]),
        ["US-VA"] = ("30-123456789F-001", [(3, "51"), (248, "30123456789F001     "), (274, "51")]),
        ["US-VT"] = ("WHT-12345678", [(3, "50"), (248, "WHT12345678         "), (274, "50"), (309, "0000000000000000000000"), (338, "00000004400")]),
        ["US-WI"] = ("036-1234567890-12", [(3, "55"), (248, "036123456789012     "), (274, "55"), (298, "    ")]),
    };

    // The taxes a state's file asks for by themselves.
    private static readonly Dictionary<string, (string Code, decimal Wages, decimal Tax)[]> _taxes = new(StringComparer.Ordinal)
    {
        ["US-NJ"] = [("US-NJ-FLI", 40000, 92), ("US-NJ-SIT", 40000, 1234.56m), ("US-NJ-SUI-EE", 40000, 153), ("US-NJ-WF-EE", 40000, 17)],
        ["US-OR"] = [("US-OR-SIT", 40000, 1234.56m), ("US-OR-STT", 40000, 40)],
        ["US-VT"] = [("US-VT-CCC-EE", 40000, 44), ("US-VT-SIT", 40000, 1234.56m)],
    };

    public static TheoryData<string> Written => [.. _states.Keys];

    [Fact]
    public void EveryStateRead_HasALayout_OrAReason()
    {
        foreach (var fact in _facts)
        {
            var record = ShippedPayrollRules.Layout(PayrollFileLayoutFormat.StateW2, (string)fact!["jurisdiction"], 2026);
            var layout = PayrollFileLayoutReader.StateW2(record);

            // A state that doesn't take Forms W-2 is skipped, with why.
            Assert.Equal((bool?)fact["takesW2"] == false, layout.Status == StateW2FileStatus.NotFiled);
            Assert.Equal(layout.Status == StateW2FileStatus.Supported, _states.ContainsKey(layout.Jurisdiction));
            Assert.Equal(layout.Status == StateW2FileStatus.Supported, string.IsNullOrEmpty(layout.Reason));

            // A file is written only from positions that were read.
            if (layout.Status == StateW2FileStatus.Supported)
            {
                Assert.True((bool)fact["efw2Accepted"], layout.Jurisdiction);
                Assert.Equal("ssa", (string)fact["rs"]!["basis"]);
                Assert.StartsWith("https://", record.SourceUrl, StringComparison.Ordinal);
            }
        }

        Assert.Equal(_facts.Count, ShippedPayrollRules.FileLayouts().Count(layout => layout.Format == PayrollFileLayoutFormat.StateW2));
        Assert.Contains("DE 9C", Assert.Throws<InvalidOperationException>(() => ShippedPayrollRules.StateW2("US-CA")).Message, StringComparison.Ordinal);
        Assert.Contains("Form MW508", Assert.Throws<InvalidOperationException>(() => ShippedPayrollRules.StateW2("US-MD")).Message, StringComparison.Ordinal);
        Assert.Contains("couldn't be read", Assert.Throws<InvalidOperationException>(() => ShippedPayrollRules.StateW2("US-CO")).Message, StringComparison.Ordinal);
        Assert.Contains("no W-2 file for US-TX", Assert.Throws<InvalidOperationException>(() => ShippedPayrollRules.StateW2("US-TX")).Message, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Written))]
    public void AStatesRecord_HasItsFields_AtTheStatesPositions(string state)
    {
        var (_, fields) = _states[state];
        var records = Records(state, Write(state));
        var record = Assert.Single(records, record => record.StartsWith("RS", StringComparison.Ordinal));

        Assert.All(records, one => Assert.Equal(512, one.Length));

        // The Social Security Administration's fields.
        Assert.Equal(("123456788", "LEE            ", "ANN            ", "PARK                "), (At(record, 10, 9), At(record, 19, 15), At(record, 34, 15), At(record, 49, 20)));
        Assert.Equal((Wages, Tax), (At(record, 276, 11), At(record, 287, 11)));

        foreach (var (start, text) in fields)
        {
            Assert.True(text == At(record, start, text.Length), $"{state} {start}: '{At(record, start, text.Length)}' instead of '{text}'");
        }

        // What the state's own table says of a field.
        foreach (var field in Fact(state)["rs"]!["stateFields"] as JsonArray ?? [])
        {
            var (start, end, name, note) = ((int)field!["start"], (int)field["end"], (string)field["name"], (string)field["text"] ?? string.Empty);
            var value = At(record, start, end - start + 1);
            var isBlank = name is "Blank" or "Blanks"
                || (note.StartsWith("Blank", StringComparison.Ordinal) && (bool)field["required"])
                || note.StartsWith("Spaces", StringComparison.Ordinal)
                || note.StartsWith("Hard spaces", StringComparison.Ordinal);

            if (isBlank)
            {
                Assert.True(string.IsNullOrWhiteSpace(value), $"{state} {start}-{end} {name}: '{value}' should be blank");
            }
            else if (note == "Zeros")
            {
                Assert.True(value.All(character => character == '0'), $"{state} {start}-{end} {name}: '{value}' should be zeros");
            }
            else if ((string)field["value"] is { } constant)
            {
                Assert.Equal(constant, value.TrimEnd());
            }
        }
    }

    [Theory]
    [MemberData(nameof(Written))]
    public void AStatesFile_HasTheRecordsItWants(string state)
    {
        var facts = Fact(state)["records"];
        var written = Records(state, Write(state)).Select(record => record[..2]).ToList();

        // The state's required records are there; what it only reads or doesn't take decides the rest.
        foreach (var required in facts?["required"] as JsonArray ?? [])
        {
            Assert.Contains((string)required, written);
        }

        foreach (var unwanted in new[] { "notAccepted", "notUsed" }.SelectMany(name => facts?[name] as JsonArray ?? []))
        {
            Assert.DoesNotContain((string)unwanted, written);
        }

        if (state is "US-AL" or "US-CT" or "US-PA")
        {
            Assert.Equal((facts["read"] ?? facts["required"]).AsArray().Select(record => (string)record), written);
        }
    }

    [Fact]
    public void TheStatesOwnTotals_AddItsPeople()
    {
        string Record(string state, string identifier)
            => Records(state, Write(state, people: 2)).Single(record => record.StartsWith(identifier, StringComparison.Ordinal));

        // Two people: 80,000.00 of wages and 2,469.12 of tax.
        const string Count = "0000002";
        const string AllWages = "000000008000000";
        const string AllTax = "000000000246912";

        Assert.Equal("RV" + Count + AllWages + AllTax + "000000000000000000 ", Record("US-IA", "RV")[..58]);
        Assert.Equal("RV" + Count + AllWages + AllTax + " ", Record("US-NE", "RV")[..40]);
        Assert.Equal("RV" + Count + AllWages + AllTax + AllWages + "000000000008000" + " ", Record("US-OR", "RV")[..70]);
        Assert.Equal("RV202612345678912345678CONTOSO INC ", Record("US-MO", "RV")[..35]);
        Assert.Equal("000002" + "000000246912" + " ", At(Record("US-MO", "RV"), 81, 19));
        Assert.Equal("RV42202612345678123456789" + Count + AllWages + AllTax + " ", Record("US-PA", "RV")[..63]);
        Assert.Equal("RT" + Count + AllWages + AllTax + " ", Record("US-CT", "RT")[..40]);
        Assert.Equal("RF" + "00" + Count + "0" + AllWages + "0" + AllTax + " ", Record("US-CT", "RF")[..44]);
    }

    [Fact]
    public void AMissingFact_IsRefused_AndSaysWhat()
    {
        string Refusal(string state, Func<StateW2Employer, StateW2Employer> change)
            => Assert.Throws<InvalidOperationException>(() => StateW2File.Write(ShippedPayrollRules.StateW2(state), Submitter(), [change(Employer(state, 1))], 2026)).Message;

        StateW2Employer Person(StateW2Employer employer, Func<StateW2Person, StateW2Person> change)
            => employer with { People = [.. employer.People.Select(change)] };

        Assert.Contains("no account number with Ohio", Refusal("US-OH", employer => employer with { AccountId = null }), StringComparison.Ordinal);
        Assert.Contains("eight digits that begin with 51 to 55", Refusal("US-OH", employer => employer with { AccountId = "12345678" }), StringComparison.Ordinal);
        Assert.Contains("2 localities", Refusal("US-OH", employer => Person(employer, person => person with { Localities = [.. person.Localities, new PayrollFilingJurisdictionAmount { Jurisdiction = "US-OH-SCHOOLDISTRICT", LocalCode = "0204", Name = "SCHOOLDISTRICT 0204" }] })), StringComparison.Ordinal);
        Assert.Contains("no locality code", Refusal("US-IN", employer => Person(employer, person => person with { Localities = [new PayrollFilingJurisdictionAmount { Jurisdiction = "US-IN-COUNTY", Tax = 5 }] })), StringComparison.Ordinal);
        Assert.Contains("prepare the filing again", Refusal("US-OR", employer => Person(employer, person => person with { Taxes = null })), StringComparison.Ordinal);
        Assert.Contains("needs a social security number", Refusal("US-IL", employer => Person(employer, person => person with { Person = person.Person with { Ssn = "912-34-5678" } })), StringComparison.Ordinal);
        Assert.Contains("below zero", Refusal("US-IL", employer => Person(employer, person => person with { Tax = -1 })), StringComparison.Ordinal);
        Assert.Contains("employer identification number", Refusal("US-IL", employer => employer with { Employer = employer.Employer with { Ein = "12" } }), StringComparison.Ordinal);

        // A field of five digits never loses its first ones.
        Assert.Contains("take 5 digits", Refusal("US-NJ", employer => Person(employer, person => person with { Taxes = [new PayrollFilingTaxAmount { TaxCode = "US-NJ-FLI", Wages = 40000, Tax = 1000 }] })), StringComparison.Ordinal);
    }

    [Fact]
    public void VirginiaAndIowa_TakeOnlyWithheldTax()
    {
        var employer = Employer("US-VA", 2);

        employer = employer with { People = [employer.People[0], employer.People[1] with { Tax = 0 }] };

        Assert.Single(Records("US-VA", StateW2File.Write(ShippedPayrollRules.StateW2("US-VA"), Submitter(), [employer], 2026)), record => record.StartsWith("RS", StringComparison.Ordinal));

        employer = employer with { AccountId = "123456789" };

        // An employer that withheld from one person files everyone; one that withheld nothing files nothing.
        Assert.Equal(2, Records("US-IA", StateW2File.Write(ShippedPayrollRules.StateW2("US-IA"), Submitter(), [employer], 2026)).Count(record => record.StartsWith("RS", StringComparison.Ordinal)));
        Assert.Equal(string.Empty, StateW2File.Write(ShippedPayrollRules.StateW2("US-IA"), Submitter(), [employer with { People = [employer.People[1]] }], 2026));
    }

    [Fact]
    public async Task TheFormat_WritesOneState_FromTheDataSetsFields()
    {
        var protection = new EphemeralDataProtectionProvider();
        var format = new StateW2DataFileFormat(protection);

        Dictionary<string, object> Record(string state, string other = null)
            => new(StringComparer.Ordinal)
            {
                ["Year"] = 2026,
                ["EmployerEin"] = "12-3456789",
                ["EmployerName"] = "Contoso Inc",
                ["StaffMemberId"] = "lee",
                [WageRecordsDataSet.ProtectedSsnField] = FileTaxIds.Protect(protection, "123-45-6788"),
                ["FirstName"] = "Lee",
                ["LastName"] = "Park",
                ["Box1"] = 45000m,
                [WageRecordsDataSet.OtherBoxesField] = other,
                [StateW2RecordsDataSet.FilingStateField] = state,
                ["StateAccountId"] = "52-123456",
                ["StateWages"] = 40000m,
                ["StateTax"] = 1234.56m,
                ["StateTaxes"] = null,
                ["Localities"] = JsonSerializer.Serialize(new[] { new PayrollFilingJurisdictionAmount { Jurisdiction = "US-OH-SCHOOLDISTRICT", LocalCode = "0203", Wages = 39000, Tax = 78 } }),
                ["PrivatePlans"] = "{}",
            };

        async Task<string> WriteAsync(params Dictionary<string, object>[] rows)
        {
            var fields = rows[0].Keys.Select(name => new DataField(name, name, DataFieldType.Text)).ToList();

            async IAsyncEnumerable<DataBatch> Batches()
            {
                await Task.Yield();

                yield return new DataBatch(fields, [.. rows.Select(row => row.Values.ToArray())]);
            }

            await using var stream = new MemoryStream();

            await ShippedPayrollRules.WithFileLayoutsAsync(() => format.WriteAsync(stream, fields, Batches(), null, TestContext.Current.CancellationToken));

            return Encoding.ASCII.GetString(stream.ToArray());
        }

        var record = Records("US-OH", await WriteAsync(Record("US-OH"))).Single(record => record.StartsWith("RS", StringComparison.Ordinal));

        Assert.Equal("E0000390000000000007800   0203", At(record, 308, 30));

        Assert.Contains("holds one state", (await Assert.ThrowsAsync<InvalidOperationException>(() => WriteAsync(Record("US-OH"), Record("US-IL")))).Message, StringComparison.Ordinal);

        // A code the federal record can't hold stops a file that has the federal record, and only that one.
        Assert.Contains("11 900.00", (await Assert.ThrowsAsync<InvalidOperationException>(() => WriteAsync(Record("US-OH", "11 900.00")))).Message, StringComparison.Ordinal);

        // Qualified overtime is on the federal file's own record, which a state's file leaves out.
        var overtime = Record("US-OH");

        overtime["Box12TT"] = 300m;
        Assert.DoesNotContain(Records("US-OH", await WriteAsync(overtime)), record => record.StartsWith("RO", StringComparison.Ordinal));

        var alabama = Record("US-AL", "11 900.00");

        alabama["StateAccountId"] = "123456";
        Assert.Equal(512, (await WriteAsync(alabama)).Length);
    }

    [Fact]
    public void AStatement_KeepsEachPlace_AndEachStateTax()
    {
        PayStatementLine Line(string code, string jurisdiction, string category, decimal wages, decimal amount, string place = null)
            => new() { Type = PayLineType.Tax, Payer = PayLinePayer.Employee, TaxCode = code, TaxCategory = category, Jurisdiction = jurisdiction, SubjectWages = wages, TaxableWages = wages, Amount = amount, LocalCode = place };

        var amounts = PayrollFilingSums.JurisdictionAmounts(
            [
                new PayStatement { ItemId = "1", Lines = [Line("US-OH-SIT", "US-OH", IncomeTaxCategories.IncomeTax, 1000, 20), Line("US-OH-SDIT", "US-OH-SCHOOLDISTRICT", IncomeTaxCategories.IncomeTax, 980, 5, "0203"), Line("US-OH-X", "US-OH", IncomeTaxCategories.SocialInsurance, 1000, 3)] },
                new PayStatement { ItemId = "2", Lines = [Line("US-OH-SIT", "US-OH", IncomeTaxCategories.IncomeTax, 1000, 20), Line("US-OH-SDIT", "US-OH-SCHOOLDISTRICT", IncomeTaxCategories.IncomeTax, 990, 6, "0204")] },
            ],
            employer: null);

        Assert.Equal(["US-OH  2000 40", "US-OH-SCHOOLDISTRICT SCHOOLDISTRICT 0203 980 5", "US-OH-SCHOOLDISTRICT SCHOOLDISTRICT 0204 990 6"], amounts.Select(amount => $"{amount.Jurisdiction} {amount.Name} {amount.Wages} {amount.Tax}"));

        // The income tax alone is box 17; every tax of the state is kept beside it.
        Assert.Equal(["US-OH-SIT 2000 40", "US-OH-X 1000 3"], amounts[0].Taxes.Select(tax => $"{tax.TaxCode} {tax.Wages} {tax.Tax}"));
    }

    [Fact]
    public void AStatementOfThreeStates_HasASecondPage_WithTheThirdAlone()
    {
        PayrollFilingJurisdictionAmount State(string state)
            => new() { Jurisdiction = state, AccountId = "1", Wages = 1000, Tax = 10 };

        int Pages(params PayrollFilingJurisdictionAmount[] amounts)
        {
            var person = new PayrollFilingPerson { StaffMemberId = "lee", Name = "Lee Park", Address = ["2 Oak St"], TaxIdHint = "6788", JurisdictionAmounts = [.. amounts] };
            var texts = new PayrollTaxStatementTexts { Title = "W-2", Boxes = [new PayrollTaxStatementBox("1 Wages", 3000)] };
            var pdf = Encoding.Latin1.GetString(PayrollTaxStatementDocument.Write(new PayrollFiling { Form = "US-W2", Year = 2026 }, person, new Employer { Name = "Contoso" }, ["1 Main St"], texts));

            return System.Text.RegularExpressions.Regex.Count(pdf, @"/Type\s*/Page\b(?!s)");
        }

        Assert.Equal(1, Pages(State("US-OH"), State("US-IN")));
        Assert.Equal(2, Pages(State("US-OH"), State("US-IN"), State("US-KY")));
    }

    private static JsonNode Fact(string state)
        => _facts.Single(fact => (string)fact!["jurisdiction"] == state);

    private static string At(string record, int start, int length)
        => record.Substring(start - 1, length);

    private static List<string> Records(string state, string file)
    {
        var end = ShippedPayrollRules.StateW2(state).LineEnd;

        // Kentucky wants no line end after the last record, and Alabama none at all.
        Assert.Equal(state is not ("US-KY" or "US-AL"), file.EndsWith("\r\n", StringComparison.Ordinal));

        return end.Length > 0 ? [.. file.Split(end, StringSplitOptions.RemoveEmptyEntries)] : [.. file.Chunk(512).Select(record => new string(record))];
    }

    private static string Write(string state, int people = 1)
        => StateW2File.Write(ShippedPayrollRules.StateW2(state), Submitter(), [Employer(state, people)], 2026);

    private static Efw2Submitter Submitter()
        => new("12-3456789", "ABCD1234", "Contoso Inc", new Efw2Address(null, "1 Main St", "Dayton", "OH", "45402", null), "Ann Lee", "555-0100", "ann@contoso.com");

    private static StateW2Employer Employer(string state, int people)
    {
        var boxes = new Dictionary<string, decimal>(StringComparer.Ordinal) { ["1"] = 45000, ["2"] = 5000, ["12D"] = 1000 };
        var local = state switch
        {
            "US-OH" => new PayrollFilingJurisdictionAmount { Jurisdiction = "US-OH-SCHOOLDISTRICT", LocalCode = "0203", Wages = 39000, Tax = 78 },
            "US-IN" => new PayrollFilingJurisdictionAmount { Jurisdiction = "US-IN-COUNTY", LocalCode = "49", Wages = 39000, Tax = 78 },

            // A local tax the state's file has no field for is left out of it.
            _ => new PayrollFilingJurisdictionAmount { Jurisdiction = state + "-CITY", Wages = 39000, Tax = 78 },
        };
        var persons = Enumerable.Range(0, people).Select(index => new StateW2Person(
            "lee" + index,
            new Efw2Person("123-45-6788", "Lee", "Ann", "Park", new Efw2Address(null, "2 Oak St", "Dayton", "OH", "45402", null), boxes),
            40000,
            1234.56m,
            _taxes.TryGetValue(state, out var taxes) ? [.. taxes.Select(tax => new PayrollFilingTaxAmount { TaxCode = tax.Code, Wages = tax.Wages, Tax = tax.Tax })] : [],
            [local])).ToList();

        return new StateW2Employer(
            new Efw2Employer("12-3456789", "Contoso Inc", new Efw2Address(null, "1 Main St", "Dayton", "OH", "45402", null), [.. persons.Select(person => person.Person)]),
            _states[state].Account,
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["US-NJ-TDI"] = "TDI-77" },
            persons);
    }
}
