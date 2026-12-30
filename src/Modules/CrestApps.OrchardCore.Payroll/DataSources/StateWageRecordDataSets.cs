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

/// <summary>A state of a person's wage statement.</summary>
public sealed record StateWageRecordRow(WageRecordRow Record, PayrollFilingJurisdictionAmount State);

/// <summary>
/// State W-2 records: one row per person and state of each employer's current wage statements, for the states that take
/// Forms W-2. California and New York don't, and a state without an income tax has no amounts on a statement.
/// </summary>
public sealed class StateWageRecordsDataSet : WageRecordsDataSetBase<StateWageRecordRow>
{
    /// <summary>The field of the state filed, such as US-OH: a state's file holds one.</summary>
    public const string FilingStateField = "FilingState";

    public StateWageRecordsDataSet(IPayrollFilingManager filings, IEmployerManager employers, IPayProfileManager profiles, IPayProfileService profileService, IPayrollScopeService scope, PayrollReportReader reader, IDataProtectionProvider dataProtection, IStringLocalizer<StateWageRecordsDataSet> stringLocalizer)
        : base(new DataSetDescriptor("StateWageRecords", stringLocalizer["State W-2 wage records"], stringLocalizer["One row per person and state of each employer's current Form W-2 filing, for the states that take Forms W-2: the W-2 wage records with the employer's account number, the wages and the taxes of the state. Filter one state and write it with the state W-2 file format."]),
            row => $"{row.Record.Filing.ItemId}:{row.Record.Person.ProfileId}:{row.State.Jurisdiction}",
            row => row.Record,
            filings,
            employers,
            profiles,
            profileService,
            scope,
            reader,
            dataProtection,
            stringLocalizer)
    {
        var S = stringLocalizer;
        var state = S["State"].Value;

        AddField(FilingStateField, S["Filing state"], DataFieldType.Text, row => row.State.Jurisdiction, state);
        AddField("StateAccountId", S["State account number"], DataFieldType.Text, row => row.State.AccountId, state);
        AddField("StateWages", S["State wages"], DataFieldType.Decimal, row => row.State.Wages, state);
        AddField("StateTax", S["State income tax"], DataFieldType.Decimal, row => row.State.Tax, state);
        AddField("StateTaxes", S["Each state tax (JSON)"], DataFieldType.Text, row => row.State.Taxes is null ? null : JsonSerializer.Serialize(row.State.Taxes), state);
        AddField("Localities", S["Local wages and taxes (JSON)"], DataFieldType.Text, row => JsonSerializer.Serialize((row.Record.Person.JurisdictionAmounts ?? []).Where(amount => amount.IsLocal && string.Equals(amount.Region, row.State.Jurisdiction, StringComparison.OrdinalIgnoreCase))), state);
        AddField("PrivatePlans", S["Private plans (JSON)"], DataFieldType.Text, row => JsonSerializer.Serialize(Plans(row.Record)), state);
    }

    protected override async IAsyncEnumerable<StateWageRecordRow> LoadAsync(DataSourceQuery query, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        // The tax ids of the people of other states aren't read when a filter names the state.
        var wanted = DataConditions.Keys(query?.Conditions ?? [], FilingStateField)?.Select(key => key?.ToString()).ToHashSet(StringComparer.OrdinalIgnoreCase);

        IEnumerable<PayrollFilingJurisdictionAmount> States(PayrollFilingPerson person)
            => (person.JurisdictionAmounts ?? []).Where(amount => !amount.IsLocal
                && (wanted is null || wanted.Contains(amount.Jurisdiction))
                && !(StateWageLayouts.All.TryGetValue(amount.Jurisdiction, out var layout) && layout.Status == StateWageFileStatus.NotFiled));

        await foreach (var record in RecordsAsync(query, person => States(person).Any(), cancellationToken))
        {
            foreach (var state in States(record.Person))
            {
                yield return new StateWageRecordRow(record, state);
            }
        }
    }

    // The plans of the employer approved at any time in the year, the latest one of each program.
    private static Dictionary<string, string> Plans(WageRecordRow row)
        => (row.Employer?.PrivatePlans ?? [])
            .Where(plan => !string.IsNullOrEmpty(plan.Program) && plan.EffectiveFrom.Year <= row.Filing.Year && (plan.EffectiveTo is not { } to || to.Year >= row.Filing.Year))
            .GroupBy(plan => plan.Program, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.MaxBy(plan => plan.EffectiveFrom).Approval, StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// A state's W-2 file, for the state W-2 wage records data set: the EFW2 records with the state's own RS record. A file
/// holds one state and one tax year, the latest among the rows.
/// </summary>
public sealed class StateWageDataFileFormat : IDataFileFormat
{
    private static readonly LocalizationSource _displayName = LocalizationSource.Create<StateWageDataFileFormat>("State W-2 file (state W-2 wage records)");

    private readonly IDataProtectionProvider _dataProtection;

    /// <summary>
    /// Initializes a new instance of the <see cref="StateWageDataFileFormat"/> class.
    /// </summary>
    /// <param name="dataProtection">The data protection provider, to read the social security numbers.</param>
    public StateWageDataFileFormat(IDataProtectionProvider dataProtection)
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
            return 0;
        }

        var states = rows.Select(row => PayrollFilingRecords.Text(row, StateWageRecordsDataSet.FilingStateField)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        if (states.Count > 1)
        {
            throw new InvalidOperationException($"A state's W-2 file holds one state, and the records have {string.Join(", ", states)}: filter the Filing state.");
        }

        var layout = StateWageLayouts.Get(states[0]);
        var file = $"{layout.Name} W-2";
        var people = WageFilePeople.Read(_dataProtection, rows, file);

        // The federal boxes matter only where the federal record goes along.
        if (layout.Records.Contains("RW"))
        {
            WageFilePeople.CheckBoxes(rows, file);
        }

        var employers = rows
            .GroupBy(row => PayrollFilingRecords.Text(row, "EmployerEin") ?? string.Empty, StringComparer.Ordinal)
            .Select(group => new StateWageEmployer(
                WageFilePeople.Employer(group.First(), [.. group.Select(row => people[row])]),
                PayrollFilingRecords.Text(group.First(), "StateAccountId"),
                Json<Dictionary<string, string>>(group.First(), "PrivatePlans") ?? [],
                [.. group.Select(row => new StateWagePerson(
                    PayrollFilingRecords.Text(row, "StaffMemberId"),
                    people[row],
                    PayrollFilingRecords.Money(row, "StateWages"),
                    PayrollFilingRecords.Money(row, "StateTax"),
                    Json<List<PayrollFilingTaxAmount>>(row, "StateTaxes"),
                    Json<List<PayrollFilingJurisdictionAmount>>(row, "Localities") ?? []))]))
            .ToList();
        var text = StateWageFile.Write(layout, WageFilePeople.Submitter(rows[0]), employers, year);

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
