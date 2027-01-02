using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates.WageFiles;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Staff;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Taxation.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using OrchardCore.DataSources.Files;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll.DataSources;

/// <summary>
/// Writes the rows of the state wage records data set as the state's own quarterly wage file. A file holds one state and
/// one quarter; what is missing is refused with every problem named.
/// </summary>
public abstract class StateWageFileFormat
{
    private readonly IDataProtectionProvider _dataProtection;
    private readonly bool _csv;

    private protected StateWageFileFormat(IDataProtectionProvider dataProtection, bool csv)
    {
        _dataProtection = dataProtection;
        _csv = csv;
    }

    /// <summary>
    /// Writes a file.
    /// </summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="fields">The fields.</param>
    /// <param name="batches">The rows.</param>
    /// <param name="options">The options, which the agency's layout leaves no room for.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The number of people written.</returns>
    public async Task<long> WriteAsync(Stream stream, IReadOnlyList<DataField> fields, IAsyncEnumerable<DataBatch> batches, DataFileOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(batches);

        var read = new List<Dictionary<string, object>>();

        await foreach (var batch in batches.WithCancellation(cancellationToken))
        {
            foreach (var row in batch.Rows)
            {
                var values = new Dictionary<string, object>(StringComparer.Ordinal);

                for (var i = 0; i < batch.Fields.Count && i < row.Length; i++)
                {
                    values[batch.Fields[i].Name] = row[i];
                }

                read.Add(values);
            }
        }

        if (read.Count == 0)
        {
            throw PayrollFilingRecords.NoRows();
        }

        var rows = read.ConvertAll(values => new Row(values));
        var files = rows.Select(row => (File: row.Text("File"), Year: (int)(row.Number("Year") ?? 0), Quarter: (int)(row.Number("Quarter") ?? 0))).Distinct().ToList();

        if (files.Count > 1)
        {
            throw new InvalidOperationException($"A wage file holds one state and one quarter, and the rows have {string.Join(", ", files.Select(file => $"{file.File} {file.Year} Q{file.Quarter}"))}: set the parameters {StateWageRecordsDataSet.FileParameter}, {StateWageRecordsDataSet.YearParameter} and {StateWageRecordsDataSet.QuarterParameter} of the data set.");
        }

        var (name, year, quarter) = files[0];
        var layouts = FileFormatServices.Get<IPayrollFileLayoutManager>() ?? throw new InvalidOperationException("A wage file is written in the scope of a site, which has its layout.");
        var record = await layouts.FindForAsync(PayrollFileLayoutFormat.StateWages, name, year, cancellationToken) ?? throw new InvalidOperationException($"There is no wage file for {name} in {year}.");
        var layout = PayrollFileLayoutReader.StateWages(record);

        if ((layout.Kind == StateWageFileLayout.Csv) != _csv)
        {
            throw new InvalidOperationException($"The wage file of {name} is {(_csv ? "a fixed-width text file: use the format 'State wage file (text)'" : "a CSV file: use the format 'State wage file (CSV)'")}.");
        }

        if (FileFormatServices.Get<FileTaxIdReader>() is { } taxIds)
        {
            await taxIds.ReadAsync(read, WageRecordsDataSet.ProtectedSsnField, cancellationToken);
        }

        var localClock = FileFormatServices.Get<ILocalClock>() ?? throw new InvalidOperationException("A wage file is written in the scope of a site, whose day it carries.");
        var created = DateOnly.FromDateTime((await localClock.GetLocalNowAsync()).DateTime);
        var employers = rows.GroupBy(row => row.Text("EmployerId") ?? string.Empty, StringComparer.Ordinal).Select(group => ToEmployer(group.First(), [.. group.Select(ToPerson)])).ToList();
        var (text, people) = StateWageFileWriter.Write(layout, new StateWageReport(year, quarter, created, employers));

        await stream.WriteAsync(Encoding.ASCII.GetBytes(text), cancellationToken);

        return people;
    }

    /// <summary>
    /// Refuses to read: an agency's file is written, never read.
    /// </summary>
    /// <param name="stream">The stream.</param>
    /// <param name="options">The options.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Nothing.</returns>
    public IAsyncEnumerable<DataBatch> ReadAsync(Stream stream, DataFileOptions options, CancellationToken cancellationToken = default)
        => throw new NotSupportedException("A state wage file is written, never read.");

    private static StateWageEmployer ToEmployer(Row row, IReadOnlyList<StateWagePerson> people)
        => new()
        {
            Name = row.Text("EmployerName"),
            Ein = row.Text("EmployerEin"),
            Account = row.Text("EmployerAccount"),
            Street = row.Text("EmployerAddress"),
            City = row.Text("EmployerCity"),
            State = row.Text("EmployerState"),
            Zip = row.Text("EmployerZip"),
            ContactName = row.Text("ContactName"),
            ContactPhone = row.Text("ContactPhone"),
            ContactEmail = row.Text("ContactEmail"),
            Rate = row.Number("TaxRate"),
            Naics = row.Text("IndustryCode"),
            County = row.Text("CountyCode"),
            OutsideCounty = (int)(row.Number("OutsideCounty") ?? 0),
            People = people,
        };

    private StateWagePerson ToPerson(Row row)
        => new()
        {
            Reference = row.Text("StaffMemberId"),
            Ssn = FileTaxIds.Unprotect(_dataProtection, row.Text(WageRecordsDataSet.ProtectedSsnField)),
            FirstName = row.Text("FirstName"),
            MiddleName = row.Text("MiddleName"),
            LastName = row.Text("LastName"),
            Suffix = row.Text("Suffix"),
            BirthDate = DateOnly.TryParseExact(FileTaxIds.Unprotect(_dataProtection, row.Text(StateWageRecordsDataSet.BirthDateField)), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var birth) ? birth : null,
            Hours = row.Number("Hours"),
            Month1 = row.Flag("Month1"),
            Month2 = row.Flag("Month2"),
            Month3 = row.Flag("Month3"),
            WagePlanCode = row.Text("WagePlanCode") is { Length: > 0 } plan ? plan : null,
            CareExempt = row.Flag("CareExempt"),
            Wages = row.Number("Wages") ?? 0,
            TaxableWages = row.Number("TaxableWages") ?? 0,
            IncomeTaxWages = row.Number("IncomeTaxWages") ?? 0,
            IncomeTaxWithheld = row.Number("IncomeTaxWithheld") ?? 0,
            CityTaxes = row.Text("CityTaxes") is { Length: > 0 } cities ? new Dictionary<string, decimal>(JsonSerializer.Deserialize<Dictionary<string, decimal>>(cities), StringComparer.OrdinalIgnoreCase) : [],
            FederalWages = row.Number("FederalWages") ?? 0,
            OtherStates = row.List("OtherStates"),
            OtherWages = row.Number("OtherWages") ?? 0,
            OtherStatesOfYear = row.List("OtherStatesOfYear"),
            OtherWagesOfYear = row.Number("OtherWagesOfYear") ?? 0,
            OtherTaxableWagesOfYear = row.Number("OtherTaxableWagesOfYear") ?? 0,
        };

    private sealed class Row(Dictionary<string, object> values)
    {
        public string Text(string name)
            => values.TryGetValue(name, out var value) ? Convert.ToString(value, CultureInfo.InvariantCulture) : null;

        public decimal? Number(string name)
            => values.TryGetValue(name, out var value) && value is not null and not "" ? Convert.ToDecimal(value, CultureInfo.InvariantCulture) : null;

        public bool Flag(string name)
            => values.TryGetValue(name, out var value) && value is not null and not "" && Convert.ToBoolean(value, CultureInfo.InvariantCulture);

        public string[] List(string name)
            => (Text(name) ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }
}
