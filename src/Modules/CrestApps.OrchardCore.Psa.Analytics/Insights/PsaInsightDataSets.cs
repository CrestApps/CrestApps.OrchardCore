using CrestApps.OrchardCore.Psa.Analytics.Kpis;

namespace CrestApps.OrchardCore.Psa.Analytics.Insights;

/// <summary>
/// The data sets <see cref="PsaInsightDetector"/> works the reasons of an insight out from, so a card is left as it is
/// when one of them couldn't be read.
/// </summary>
internal static class PsaInsightDataSets
{
    private static readonly (string Source, string DataSet) _agreements = ("Agreements", "AgreementRegister");
    private static readonly (string Source, string DataSet) _tickets = ("Tickets", "Tickets");

    /// <summary>
    /// Gets whether a data set of one of the insight's reasons couldn't be read.
    /// </summary>
    /// <param name="insight">The insight.</param>
    /// <param name="issues">What the read of the records couldn't count.</param>
    /// <returns><see langword="true"/> when the reasons can't be told from the records that were read.</returns>
    public static bool AnyUnreadable(PsaInsight insight, IReadOnlyList<KpiDataIssue> issues)
        => issues.Any(issue => issue.Kind == KpiDataIssueKind.Unreadable
            && insight.Reasons.Any(reason => DataSetsOf(reason.Code).Contains((issue.Source, issue.DataSet))));

    private static (string Source, string DataSet)[] DataSetsOf(string reasonCode)
        => reasonCode switch
        {
            PsaInsightReasons.TicketSpike => [_tickets],
            PsaInsightReasons.EntitlementBurn => [_agreements, ("Agreements", "AgreementBalances")],
            PsaInsightReasons.EndingWithoutRenewal => [_agreements],
            PsaInsightReasons.NegativeMargin or PsaInsightReasons.LowMargin =>
            [
                _agreements,
                ("Invoicing", "Invoices"),
                ("Invoicing", "InvoiceLines"),
                ("Invoicing", "BillingReviewItems"),
                ("TimeApproval", "TimeEntries"),
                ("Expenses", "ExpenseItems"),
            ],
            PsaInsightReasons.SlaBreaches => [_agreements, _tickets, ("Tickets", "TicketServiceLevelAttainment")],
            PsaInsightReasons.RisingTickets => [_agreements, _tickets],
            _ => [],
        };
}
