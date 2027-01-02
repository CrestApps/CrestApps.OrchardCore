using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Reports.DataSources;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using OrchardCore.DataSources.Files;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Payroll.DataSources;

/// <summary>
/// A state's W-2 file, for the state W-2 wage records data set: the EFW2 records with the state's own RS record. A file
/// holds one state and one tax year, the latest among the rows.
/// </summary>
public sealed class StateW2DataFileFormat : IDataFileFormat
{
    private static readonly LocalizationSource _displayName = LocalizationSource.Create<StateW2DataFileFormat>("State W-2 file (state W-2 wage records)");

    private readonly IDataProtectionProvider _dataProtection;

    /// <summary>
    /// Initializes a new instance of the <see cref="StateW2DataFileFormat"/> class.
    /// </summary>
    /// <param name="dataProtection">The data protection provider, to read the social security numbers.</param>
    public StateW2DataFileFormat(IDataProtectionProvider dataProtection)
    {
        _dataProtection = dataProtection;
    }

    /// <inheritdoc />
    public static string Name => "state-w2";

    /// <inheritdoc />
    public static LocalizationSource DisplayName => _displayName;

    /// <inheritdoc />
    public static string Extension => ".txt";

    /// <inheritdoc />
    public static string ContentType => "text/plain";

    /// <inheritdoc />
    /// <returns>The number of people read; the state may want only those it withheld tax from.</returns>
    public async Task<long> WriteAsync(Stream stream, IReadOnlyList<DataField> fields, IAsyncEnumerable<DataBatch> batches, DataFileOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(fields);
        ArgumentNullException.ThrowIfNull(batches);

        var (rows, year) = await PayrollFilingRecords.LatestYearAsync(batches, cancellationToken);

        if (rows.Count == 0)
        {
            throw PayrollFilingRecords.NoRows();
        }

        var states = rows.Select(row => PayrollFilingRecords.Text(row, StateW2RecordsDataSet.FilingStateField)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        if (states.Count > 1)
        {
            throw new InvalidOperationException($"A state's W-2 file holds one state, and the records have {string.Join(", ", states)}: filter the Filing state.");
        }

        var layouts = FileFormatServices.Get<IPayrollFileLayoutManager>() ?? throw new InvalidOperationException("A state's W-2 file is written in the scope of a site, which has its layout.");
        var layout = PayrollFileLayoutReader.RequireStateW2(await layouts.FindForAsync(PayrollFileLayoutFormat.StateW2, states[0], year, cancellationToken), states[0]);
        var file = $"{layout.Name} W-2";
        if (FileFormatServices.Get<FileTaxIdReader>() is { } taxIds)
        {
            await taxIds.ReadAsync(rows, WageRecordsDataSet.ProtectedSsnField, cancellationToken);
        }

        var people = WageFilePeople.Read(_dataProtection, rows, file);

        // The federal boxes matter only where the federal record goes along. The federal RO record never does: the states
        // that name it call it optional.
        if (layout.Records.Contains("RW"))
        {
            WageFilePeople.CheckBoxes(rows, file);
        }

        var employers = rows
            .GroupBy(row => PayrollFilingRecords.Text(row, "EmployerEin") ?? string.Empty, StringComparer.Ordinal)
            .Select(group => new StateW2Employer(
                WageFilePeople.Employer(group.First(), [.. group.Select(row => people[row])]),
                PayrollFilingRecords.Text(group.First(), "StateAccountId"),
                Json<Dictionary<string, string>>(group.First(), "PrivatePlans") ?? [],
                [.. group.Select(row => new StateW2Person(
                    PayrollFilingRecords.Text(row, "StaffMemberId"),
                    people[row],
                    PayrollFilingRecords.Money(row, "StateWages"),
                    PayrollFilingRecords.Money(row, "StateTax"),
                    Json<List<PayrollFilingTaxAmount>>(row, "StateTaxes"),
                    Json<List<PayrollFilingJurisdictionAmount>>(row, "Localities") ?? []))]))
            .ToList();
        var text = StateW2File.Write(layout, WageFilePeople.Submitter(rows[0]), employers, year);

        if (text.Length == 0)
        {
            throw new InvalidOperationException($"There is no file to make: {layout.Name} takes Forms W-2 only when its income tax was withheld, and none was.");
        }

        await stream.WriteAsync(Encoding.ASCII.GetBytes(text), cancellationToken);

        return rows.Count;
    }

    /// <inheritdoc />
    public IAsyncEnumerable<DataBatch> ReadAsync(Stream stream, DataFileOptions options, CancellationToken cancellationToken = default)
        => throw new NotSupportedException("The state W-2 format is written, never read.");

    private static T Json<T>(Dictionary<string, object> row, string name)
        where T : class
        => PayrollFilingRecords.Text(row, name) is { Length: > 0 } text ? JsonSerializer.Deserialize<T>(text) : null;
}
