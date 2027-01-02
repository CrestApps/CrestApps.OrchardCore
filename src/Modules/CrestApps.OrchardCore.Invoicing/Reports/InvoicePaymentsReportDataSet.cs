using System.Linq.Expressions;
using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Invoicing.Core.Indexes;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Reports.Designer.DataSources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Invoicing.Reports;

/// <summary>
/// One row per payment received on an issued invoice, and per payment refunded or taken back (a negative amount), with
/// the day the ledger recorded it: what was paid by a day, for receivables and DSO of a past period. The rows are the
/// invoice's history entries the ledger mirrors onto it (<c>InvoiceLedgerMirror</c>).
/// </summary>
public sealed class InvoicePaymentsReportDataSet : IndexedReportDataSet<Invoice, InvoiceIndex, ReportChildRow<Invoice, DocumentEvent>>, IInvoicingReportDataSet
{
    /// <summary>
    /// The name of the data set.
    /// </summary>
    public const string DataSetName = "InvoicePayments";

    private readonly IInvoiceAccessService _access;

    /// <summary>
    /// Initializes a new instance of the <see cref="InvoicePaymentsReportDataSet"/> class.
    /// </summary>
    public InvoicePaymentsReportDataSet(ISession session, IAuthorizationService authorizationService, IInvoiceAccessService access, IStringLocalizer<InvoicePaymentsReportDataSet> stringLocalizer)
        : base(
            new DataSetDescriptor(
                DataSetName,
                stringLocalizer["Invoice payments"],
                stringLocalizer["One row per payment received on an invoice, and per payment refunded or taken back as a negative amount, with when it was recorded, in the invoice's currency and in the reporting currency."]),
            session,
            authorizationService,
            InvoicingConstants.CollectionName,
            InvoicingPermissions.ViewAccountInvoices)
    {
        _access = access;

        var S = stringLocalizer;
        var invoice = S["Invoice"].Value;
        var payment = S["Payment"].Value;

        AddField(InvoicingReportFields.InvoiceIdField, S["Invoice ID"], DataFieldType.Text, row => row.Parent.ItemId, invoice)
            .Identifier(CommerceReportDataSets.Reference(CommerceReportDataSets.InvoicingSource.Name, CommerceReportDataSets.InvoicingSource.Invoices));
        AddField("InvoiceNumber", S["Invoice number"], DataFieldType.Text, row => row.Parent.Number, invoice);
        AddField("BillToId", S["Bill-to ID"], DataFieldType.Text, row => InvoicingReportFields.Party(row.Parent).Id, invoice).Identifier();
        AddField(nameof(Invoice.Currency), S["Currency"], DataFieldType.Text, row => row.Parent.Currency, invoice);

        AddField("PaymentId", S["Payment ID"], DataFieldType.Text, row => row.Child.ReferenceId, payment).Identifier();
        AddField("Kind", S["Kind"], DataFieldType.Text, row => row.Child.Kind == DocumentEventKinds.Refunded || row.Child.Amount < 0 ? "Refund" : "Payment", payment).Description = S["Payment, or Refund for money given back or a payment taken back."].Value;
        AddField("RecordedUtc", S["Recorded"], DataFieldType.DateTime, row => row.Child.CreatedUtc, payment);
        AddField("Amount", S["Amount"], DataFieldType.Decimal, row => Signed(row.Child), payment).Description = S["In the invoice's currency; negative for a refund."].Value;
        AddField("AmountInBaseCurrency", S["Amount in reporting currency"], DataFieldType.Decimal, row => InvoicingReportFields.InBaseCurrency(Signed(row.Child), row.Parent), payment).Description = S["At the invoice's rate of the issue day; empty without a rate."].Value;

        CompleteDescription();
    }

    /// <inheritdoc/>
    protected override Task<Func<IQueryIndex<InvoiceIndex>, IQueryIndex<InvoiceIndex>>> RestrictAsync(DataSourceContext context, CancellationToken cancellationToken)
        => InvoicingReportFields.RestrictAsync(_access, context, cancellationToken);

    /// <inheritdoc/>
    protected override IReadOnlyDictionary<string, Expression<Func<InvoiceIndex, string>>> KeyColumns =>
        new Dictionary<string, Expression<Func<InvoiceIndex, string>>>(StringComparer.Ordinal)
        {
            [InvoicingReportFields.InvoiceIdField] = index => index.ItemId,
            ["BillToId"] = index => index.BillToId,
        };

    /// <inheritdoc/>
    protected override IEnumerable<ReportChildRow<Invoice, DocumentEvent>> GetRows(Invoice document)
        => document.Status == InvoiceStatus.Draft
            ? []
            : ReportChildRow<Invoice, DocumentEvent>.For(document, (document.History ?? []).Where(IsPayment));

    // The history entries the ledger mirrors: payments (a payment taken back has a negative amount) and refunds.
    private static bool IsPayment(DocumentEvent entry)
        => entry is not null
            && string.Equals(entry.ReferenceType, InvoicingConstants.TransactionEventReferenceType, StringComparison.Ordinal)
            && (entry.Kind == DocumentEventKinds.Payment || entry.Kind == DocumentEventKinds.Refunded)
            && entry.Amount is { } amount && amount != 0;

    private static decimal Signed(DocumentEvent entry)
        => entry.Kind == DocumentEventKinds.Refunded ? -Math.Abs(entry.Amount ?? 0) : entry.Amount ?? 0;
}
