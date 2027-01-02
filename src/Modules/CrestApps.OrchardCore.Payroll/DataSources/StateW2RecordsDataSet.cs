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
/// State W-2 records: one row per person and state of each employer's current wage statements, for the states that take
/// Forms W-2. California and New York don't, and a state without an income tax has no amounts on a statement.
/// </summary>
public sealed class StateW2RecordsDataSet : WageRecordsDataSetBase<StateW2RecordRow>
{
    /// <summary>The field of the state filed, such as US-OH: a state's file holds one.</summary>
    public const string FilingStateField = "FilingState";

    private readonly IPayrollFileLayoutManager _layouts;

    public StateW2RecordsDataSet(IPayrollFilingManager filings, IEmployerManager employers, IPayProfileManager profiles, IPayrollScopeService scope, PayrollReportReader reader, IPayrollFileLayoutManager layouts, IDataProtectionProvider dataProtection, IStringLocalizer<StateW2RecordsDataSet> stringLocalizer)
        : base(new DataSetDescriptor("StateW2Records", stringLocalizer["State W-2 wage records"], stringLocalizer["One row per person and state of each employer's current Form W-2 filing, for the states that take Forms W-2: the W-2 wage records with the employer's account number, the wages and the taxes of the state. Filter one state and write it with the state W-2 file format."]),
            row => $"{row.Record.Filing.ItemId}:{row.Record.Person.ProfileId}:{row.State.Jurisdiction}",
            row => row.Record,
            filings,
            employers,
            profiles,
            scope,
            reader,
            dataProtection,
            stringLocalizer)
    {
        _layouts = layouts;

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

    protected override async IAsyncEnumerable<StateW2RecordRow> LoadAsync(DataSourceQuery query, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        // The tax ids of the people of other states aren't read when a filter names the state.
        var wanted = DataConditions.Keys(query?.Conditions ?? [], FilingStateField)?.Select(key => key?.ToString()).ToHashSet(StringComparer.OrdinalIgnoreCase);

        // The states that take no Forms W-2, with the years they don't.
        var notFiled = (await _layouts.ListAsync(cancellationToken))
            .Where(layout => layout.Format == PayrollFileLayoutFormat.StateW2 && PayrollFileLayoutReader.StateW2(layout).Status == StateW2FileStatus.NotFiled)
            .ToList();

        IEnumerable<PayrollFilingJurisdictionAmount> States(PayrollFilingPerson person, int? year)
            => (person.JurisdictionAmounts ?? []).Where(amount => !amount.IsLocal
                && (wanted is null || wanted.Contains(amount.Jurisdiction))
                && !notFiled.Any(layout => string.Equals(layout.File, amount.Jurisdiction, StringComparison.OrdinalIgnoreCase) && (year is { } filed ? layout.AppliesTo(filed) : layout.FirstYear is null && layout.LastYear is null)));

        await foreach (var record in RecordsAsync(query, person => States(person, null).Any(), cancellationToken))
        {
            foreach (var state in States(record.Person, record.Filing.Year))
            {
                yield return new StateW2RecordRow(record, state);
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
