using System.Xml.Linq;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.Core.Canada;
using CrestApps.OrchardCore.Payroll.Core.TaxForms;
using CrestApps.OrchardCore.Payroll.DataSources;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.DataSources;
using OrchardCore.DataSources.Files;

namespace CrestApps.OrchardCore.Tests.Payroll;

/// <summary>
/// What an amended T4 or RL-1 filing does to each slip: amended, cancelled, original or left as it was filed.
/// </summary>
public sealed class CanadaCorrectionsTests
{
    [Fact]
    public void AFirstFiling_HasOriginalSlipsOnly()
        => Assert.Equal([CanadaSlipTypes.Original], CanadaSlips.List(Filing(Slip("a", "CA-ON", 100)), null).Select(slip => slip.Type));

    [Fact]
    public void AnAmendment_ComparesASlipWithTheOneOfTheSamePersonAndProvince()
    {
        var filed = Filing(Slip("a", "CA-ON", 100), Slip("a", "CA-BC", 200), Slip("b", "CA-ON", 300), Slip("c", "CA-ON", 400));
        var renamed = Slip("b", "CA-ON", 300);

        renamed.Name = "Bo Now";

        var slips = CanadaSlips.List(Filing(Slip("a", "CA-ON", 100), Slip("a", "CA-BC", 250), renamed, Slip("d", "CA-ON", 500)), filed);

        Assert.Equal(
            [("a", "CA-ON", CanadaSlipTypes.Unchanged), ("a", "CA-BC", CanadaSlipTypes.Amended), ("b", "CA-ON", CanadaSlipTypes.Amended), ("d", "CA-ON", CanadaSlipTypes.Original), ("c", "CA-ON", CanadaSlipTypes.Cancelled)],
            slips.Select(slip => (slip.Slip.ProfileId, slip.Slip.Jurisdiction, slip.Type)));

        // A cancelled slip keeps the amounts it was filed with.
        Assert.Equal((400m, 200m), (slips[^1].Slip.Boxes["14"], slips[1].Before.Boxes["14"]));
    }

    [Fact]
    public void ANumberCorrectedBeforeItsLastDigits_AmendsTheSlip()
    {
        var (before, now) = (Slip("a", "CA-ON", 100), Slip("a", "CA-ON", 100));

        (before.TaxIdHint, before.TaxIdHash) = ("544", "one");
        (now.TaxIdHint, now.TaxIdHash) = ("544", "two");

        Assert.Equal(CanadaSlipTypes.Amended, Assert.Single(CanadaSlips.List(Filing(now), Filing(before))).Type);
    }

    [Theory]
    [InlineData(CanadaTaxForms.FormT4, false)]
    [InlineData(CanadaTaxForms.FormRl1, true)]
    public async Task AnAmendedFiling_ListsEachSlipToAmendOrCancel(string form, bool quebec)
    {
        await using var harness = await CanadaPayrollFilingsTests.CreateHarnessAsync(services => services.TryAddEnumerable(ServiceDescriptor.Scoped<IPayrollFilingContributor, CanadaCorrections>()));
        var (_, employer) = await CanadaPayrollFilingsTests.SeedAsync(harness, quebec);
        var filer = CalendarTestHarness.User("filer", PayrollPermissions.ManagePayrollFilings.Name);
        var income = form == CanadaTaxForms.FormT4 ? "14" : "A";

        var amendment = await harness.RunAsync(async services =>
        {
            var service = services.GetRequiredService<IPayrollFilingService>();
            var filing = (await service.PrepareAsync(employer, form, 2026, 0, filer)).Filing;
            var filed = await service.MarkFiledAsync(filing, new DateOnly(2027, 2, 20), "REF", filer, oldValuesConfirmed: true);

            Assert.Empty(filed.Errors);

            // The filed form said 100 more, and had a slip for someone who wasn't an employee.
            filing.People.Single().Boxes[income] += 100;
            filing.People.Add(new PayrollFilingPerson { ProfileId = "gone", StaffMemberId = "gone", Name = "Pat Gone", Jurisdiction = filing.People[0].Jurisdiction, Boxes = { [income] = 70m } });
            await services.GetRequiredService<IPayrollFilingManager>().UpdateAsync(filing);

            var result = await service.AmendAsync(filing, filer);

            Assert.Empty(result.Errors);

            return result.Filing;
        });

        var changed = Assert.Single(amendment.Schedules, schedule => schedule.Name == form + "." + CanadaSlipTypes.Amended);
        var cancelled = Assert.Single(amendment.Schedules, schedule => schedule.Name == form + "." + CanadaSlipTypes.Cancelled);

        // Every box, as filed and as it is now.
        Assert.Contains(changed.Rows, row => row.Amounts.SequenceEqual(["5100.00", "5000.00"]));
        Assert.Contains(changed.Rows, row => row.Amounts[0] == row.Amounts[1]);
        Assert.Equal(["70.00"], Assert.Single(cancelled.Rows).Amounts);
        Assert.Same(changed, PayrollTaxStatementDocument.CorrectionFor(amendment, amendment.People.Single()));
    }

    [Fact]
    public async Task TheT4File_SaysWhetherItsSlipsAreAmendedOrCancelled_LeavesOutTheUnchanged_AndNeverMixesInOriginals()
    {
        var protection = new EphemeralDataProtectionProvider();
        var format = new T4XmlDataFileFormat(protection);

        var xml = XDocument.Parse(await WriteAsync(CanadaSlipTypes.Amended, CanadaSlipTypes.Unchanged, CanadaSlipTypes.Cancelled));

        Assert.Equal(["A", "C"], xml.Descendants("T4Slip").Select(slip => slip.Element("rpt_tcd")!.Value));
        Assert.Equal(("A", "2"), (xml.Descendants("T4Summary").Single().Element("rpt_tcd")!.Value, xml.Descendants("T4Summary").Single().Element("slp_cnt")!.Value));
        Assert.Equal("O", XDocument.Parse(await WriteAsync(CanadaSlipTypes.Original)).Descendants("T4Summary").Single().Element("rpt_tcd")!.Value);

        await Assert.ThrowsAsync<InvalidOperationException>(() => WriteAsync(CanadaSlipTypes.Amended, CanadaSlipTypes.Original));
        await Assert.ThrowsAsync<InvalidOperationException>(() => WriteAsync(CanadaSlipTypes.Unchanged));

        async Task<string> WriteAsync(params string[] types)
        {
            var rows = types.Select((type, index) => new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["SlipType"] = type,
                ["Year"] = 2026,
                ["BusinessNumber"] = "123456789RP0001",
                ["EmployerName"] = "Contoso Canada",
                ["ContactName"] = "Pat Lee",
                ["ContactPhone"] = "867 555 0100",
                ["ContactEmail"] = "pat@example.com",
                ["DentalBenefitsCode"] = 1,
                ["StaffMemberId"] = "s" + index,
                [T4SlipsDataSet.ProtectedSinField] = FileTaxIds.Protect(protection, "130 692 544"),
                ["LastName"] = "Kim",
                ["ProvinceOfEmployment"] = "NU",
                ["Box14"] = 1200m,
            }).ToList();
            var fields = rows[0].Keys.Select(name => new DataField(name, name, DataFieldType.Text)).ToList();

            using var stream = new MemoryStream();

            await format.WriteAsync(stream, fields, Batches(fields, rows), new DataFileOptions(), TestContext.Current.CancellationToken);

            return System.Text.Encoding.UTF8.GetString(stream.ToArray()).TrimStart('\uFEFF');
        }
    }

    private static async IAsyncEnumerable<DataBatch> Batches(IReadOnlyList<DataField> fields, List<Dictionary<string, object>> rows)
    {
        await Task.Yield();

        yield return new DataBatch(fields, [.. rows.Select(row => fields.Select(field => row[field.Name]).ToArray())]);
    }

    private static PayrollFiling Filing(params PayrollFilingPerson[] slips)
        => new() { Form = CanadaTaxForms.FormT4, Year = 2026, People = [.. slips] };

    private static PayrollFilingPerson Slip(string id, string jurisdiction, decimal income)
        => new() { ProfileId = id, StaffMemberId = id, Name = id, Jurisdiction = jurisdiction, Boxes = { ["14"] = income } };
}
