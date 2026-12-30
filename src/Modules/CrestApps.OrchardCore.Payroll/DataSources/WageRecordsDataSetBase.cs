using System.Runtime.CompilerServices;
using System.Text;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Reports.DataSources;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using OrchardCore.DataSources.Files;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll.DataSources;

/// <summary>
/// The fields the data sets of W-2 wage records share: the employer, the submitter, the person and the boxes, with who
/// may read them.
/// </summary>
/// <typeparam name="TRow">The row.</typeparam>
public abstract class WageRecordsDataSetBase<TRow> : RecordDataSet<TRow>, IPayrollDataSet
{
    private readonly IPayrollFilingManager _filings;
    private readonly IEmployerManager _employers;
    private readonly IPayProfileManager _profiles;
    private readonly IPayProfileService _profileService;
    private readonly IPayrollScopeService _scope;
    private readonly PayrollReportReader _reader;
    private readonly IDataProtectionProvider _dataProtection;

    protected WageRecordsDataSetBase(DataSetDescriptor descriptor, Func<TRow, string> id, Func<TRow, WageRecordRow> record, IPayrollFilingManager filings, IEmployerManager employers, IPayProfileManager profiles, IPayProfileService profileService, IPayrollScopeService scope, PayrollReportReader reader, IDataProtectionProvider dataProtection, IStringLocalizer stringLocalizer)
        : base(descriptor)
    {
        _filings = filings;
        _employers = employers;
        _profiles = profiles;
        _profileService = profileService;
        _scope = scope;
        _reader = reader;
        _dataProtection = dataProtection;

        var S = stringLocalizer;
        var employerGroup = S["Employer"].Value;
        var person = S["Employee"].Value;
        var boxes = S["Boxes"].Value;

        AddField("RecordId", S["Record ID"], DataFieldType.Text, id, person).Identifier();
        AddField("Year", S["Year"], DataFieldType.Integer, row => record(row).Filing.Year, employerGroup);
        AddField("EmployerEin", S["Employer EIN"], DataFieldType.Text, row => record(row).Employer?.TaxId, employerGroup);
        AddField("EmployerName", S["Employer name"], DataFieldType.Text, row => record(row).Employer?.LegalName ?? record(row).Employer?.Name, employerGroup);
        AddField("EmployerAddress", S["Employer address"], DataFieldType.Text, row => record(row).Employer?.Address?.AddressLine1, employerGroup);
        AddField("EmployerCity", S["Employer city"], DataFieldType.Text, row => record(row).Employer?.Address?.City, employerGroup);
        AddField("EmployerState", S["Employer state"], DataFieldType.Text, row => record(row).Employer?.Address?.Region, employerGroup);
        AddField("EmployerZip", S["Employer ZIP"], DataFieldType.Text, row => record(row).Employer?.Address?.PostalCode, employerGroup);
        AddField("SubmitterUserId", S["SSA user ID"], DataFieldType.Text, row => record(row).SubmitterUserId, employerGroup);
        AddField("ContactName", S["Contact name"], DataFieldType.Text, row => record(row).Employer?.ContactName, employerGroup);
        AddField("ContactPhone", S["Contact phone"], DataFieldType.Text, row => record(row).Employer?.ContactPhone, employerGroup);
        AddField("ContactEmail", S["Contact email"], DataFieldType.Text, row => record(row).Employer?.ContactEmail, employerGroup);
        AddField("StaffMemberId", S["Staff member ID"], DataFieldType.Text, row => record(row).Person.StaffMemberId, person);
        AddField(WageRecordsDataSet.ProtectedSsnField, S["Social security number (encrypted for the EFW2 file)"], DataFieldType.Text, row => record(row).Ssn, person);
        AddField("FirstName", S["First name"], DataFieldType.Text, row => PersonNames.Split(record(row).Person.Name).First, person);
        AddField("MiddleName", S["Middle name"], DataFieldType.Text, row => PersonNames.Split(record(row).Person.Name).Middle, person);
        AddField("LastName", S["Last name"], DataFieldType.Text, row => PersonNames.Split(record(row).Person.Name).Last, person);
        AddField("Address", S["Address"], DataFieldType.Text, row => record(row).Profile?.HomeAddress?.AddressLine1, person);
        AddField("City", S["City"], DataFieldType.Text, row => record(row).Profile?.HomeAddress?.City, person);
        AddField("State", S["State"], DataFieldType.Text, row => record(row).Profile?.HomeAddress?.Region, person);
        AddField("Zip", S["ZIP"], DataFieldType.Text, row => record(row).Profile?.HomeAddress?.PostalCode, person);

        foreach (var (box, _, _) in UnitedStatesEfw2.MoneyFields)
        {
            AddField("Box" + box, S["Box {0}", box], DataFieldType.Decimal, row => record(row).Person.Boxes.GetValueOrDefault(box), boxes);
        }

        AddField(WageRecordsDataSet.OtherBoxesField, S["Other boxes"], DataFieldType.Text, row => UnitedStatesEfw2.Unwritten(record(row).Person.Boxes, record(row).Person.Codes), boxes);
    }

    /// <inheritdoc />
    public override async Task<bool> CanReadAsync(DataSourceContext context, CancellationToken cancellationToken = default)
        => !(await _reader.GetScopeAsync(context?.User, PayrollPermissions.ExportPayrollData, cancellationToken)).IsEmpty;

    /// <summary>
    /// Reads the people of each employer's current W-2 filing.
    /// </summary>
    /// <param name="query">The query.</param>
    /// <param name="keep">Which filed statements to read, or <see langword="null"/> for all: a tax id is revealed only for those.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The rows.</returns>
    protected async IAsyncEnumerable<WageRecordRow> RecordsAsync(DataSourceQuery query, Func<PayrollFilingPerson, bool> keep, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        // The rows are the reader's employers' only, so a stored result of this read is that reader's alone.
        ReportRowScope.MarkRestricted(query?.Context);

        var user = query?.Context?.User;
        var scope = await _reader.GetScopeAsync(user, PayrollPermissions.ExportPayrollData, cancellationToken);

        if (scope.IsEmpty)
        {
            yield break;
        }

        var filings = await PayrollFilingRecords.CurrentAsync(_filings, scope.All ? null : [.. scope.EmployerIds], UnitedStatesTaxForms.FormW2, query, cancellationToken);

        foreach (var filing in filings)
        {
            var employer = await _employers.FindByIdAsync(filing.EmployerId, cancellationToken);
            var submitter = employer?.Registrations.FirstOrDefault(registration => string.Equals(registration.Agency, WageRecordsDataSet.SsaAgency, StringComparison.OrdinalIgnoreCase))?.AccountId;
            var mayReveal = user is not null && await _scope.AuthorizeAsync(user, PayrollPermissions.ViewTaxIds, filing.EmployerId);

            foreach (var person in filing.People.Where(person => keep?.Invoke(person) != false))
            {
                var profile = string.IsNullOrEmpty(person.ProfileId) ? null : await _profiles.FindByIdAsync(person.ProfileId, cancellationToken);
                var ssn = mayReveal && profile is not null ? await _profileService.RevealTaxIdAsync(profile, $"W-2 wage records {filing.Year}", cancellationToken) : null;

                yield return new WageRecordRow(filing, person, employer, profile, FileTaxIds.Protect(_dataProtection, ssn), submitter);
            }
        }
    }
}
