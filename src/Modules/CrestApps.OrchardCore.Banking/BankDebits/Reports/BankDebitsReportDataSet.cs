using System.Linq.Expressions;
using CrestApps.OrchardCore.Banking.BankDebits.Core.Indexes;
using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Reports.Designer.DataSources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Banking.BankDebits.Reports;

/// <summary>
/// The bank debits as rows for reports and pipelines. The account is named by its last digits only.
/// </summary>
public sealed class BankDebitsReportDataSet : IndexedReportDataSet<BankDebit, BankDebitIndex>, IBankDebitsReportDataSet
{
    /// <summary>
    /// The name of the data set.
    /// </summary>
    public const string DataSetName = "BankDebits";

    /// <summary>
    /// Initializes a new instance of the <see cref="BankDebitsReportDataSet"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public BankDebitsReportDataSet(ISession session, IAuthorizationService authorizationService, IStringLocalizer<BankDebitsReportDataSet> stringLocalizer)
        : base(
            new DataSetDescriptor(DataSetName, stringLocalizer["Bank debits"], stringLocalizer["One row per bank debit: payer, amount, status, return code and its dates."]),
            session,
            authorizationService,
            BankDebitsConstants.CollectionName,
            BankDebitsPermissions.ViewBankDebits)
    {
        var S = stringLocalizer;
        var group = S["Bank debit"].Value;
        var dates = S["Dates"].Value;

        AddField("ItemId", S["ID"], DataFieldType.Text, record => record.ItemId, group).Identifier();
        AddField("PayerName", S["Payer"], DataFieldType.Text, record => record.PayerName, group);
        AddField("Amount", S["Amount"], DataFieldType.Decimal, record => record.Amount, group);
        AddField("Currency", S["Currency"], DataFieldType.Text, record => record.Currency, group);
        AddField("Status", S["Status"], DataFieldType.Text, record => record.Status.ToString(), group).Description = S["Created, Batched, Transmitted, Settling, Cleared, Returned or Canceled."].Value;
        AddField("Description", S["Pays"], DataFieldType.Text, record => record.Description, group);
        AddField("SourceKind", S["Source kind"], DataFieldType.Text, record => record.Source.Kind, group);
        AddField("SourceId", S["Source ID"], DataFieldType.Text, record => record.Source.Id, group);
        AddField("AccountLastFour", S["Last digits of the account"], DataFieldType.Text, record => record.AccountLastFour, group);
        AddField("SecCode", S["Entry class"], DataFieldType.Text, record => record.SecCode, group);
        AddField("TimesPresented", S["Times presented"], DataFieldType.Integer, record => record.Presentments.Count(presentment => presentment.TransmittedUtc is not null), group);
        AddField("TraceNumber", S["Trace number"], DataFieldType.Text, record => record.Current?.TraceNumber, group);
        AddField("ReturnCode", S["Return code"], DataFieldType.Text, record => record.ReturnCode, group);
        AddField("NeedsReview", S["Needs a person"], DataFieldType.Boolean, record => record.NeedsReview, group);
        AddField("EffectiveDate", S["Money moves"], DataFieldType.Date, record => record.Current?.EffectiveDate?.ToDateTime(TimeOnly.MinValue), dates);
        AddField("CreatedUtc", S["Asked for"], DataFieldType.DateTime, record => record.CreatedUtc, dates);
        AddField("ClearedUtc", S["Cleared"], DataFieldType.DateTime, record => record.ClearedUtc, dates);
        AddField("EndedUtc", S["Ended without the money"], DataFieldType.DateTime, record => record.EndedUtc, dates);
        CompleteDescription();
    }

    /// <inheritdoc />
    protected override (string Field, Expression<Func<BankDebitIndex, DateTime>> Column)? DateColumn
        => ("CreatedUtc", index => index.CreatedUtc);

    /// <inheritdoc />
    protected override IReadOnlyDictionary<string, Expression<Func<BankDebitIndex, string>>> KeyColumns =>
        new Dictionary<string, Expression<Func<BankDebitIndex, string>>>(StringComparer.Ordinal)
        {
            ["ItemId"] = index => index.ItemId,
            ["SourceId"] = index => index.SourceId,
        };

    /// <inheritdoc />
    protected override void DescribeColumns(ReportIndexConditions<BankDebitIndex> columns)
        => columns.Text("Status", nameof(BankDebitIndex.Status));
}
