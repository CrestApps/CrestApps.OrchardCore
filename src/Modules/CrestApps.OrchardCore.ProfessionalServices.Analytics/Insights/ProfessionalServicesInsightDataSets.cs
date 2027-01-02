using CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Services;

namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Insights;

/// <summary>
/// The data sets <see cref="ProfessionalServicesInsightDetector"/> works the reasons of an insight out from, so a card is left as it is
/// when one of them couldn't be read.
/// </summary>
internal static class ProfessionalServicesInsightDataSets
{
    private static readonly (string Source, string DataSet) _agreements = ("Agreements", "AgreementRegister");
    private static readonly (string Source, string DataSet) _tickets = ("Tickets", "Tickets");

    /// <summary>
    /// Gets whether a data set of one of the insight's reasons couldn't be read, or the profitability of an agreement
    /// couldn't be worked out.
    /// </summary>
    /// <param name="insight">The insight.</param>
    /// <param name="issues">What the read of the records couldn't count.</param>
    /// <returns><see langword="true"/> when the reasons can't be told from the records that were read.</returns>
    public static bool AnyUnreadable(ProfessionalServicesInsight insight, IReadOnlyList<KpiDataIssue> issues)
        => issues.Any(issue => issue.Kind is KpiDataIssueKind.Unreadable or KpiDataIssueKind.NoProfitability
            && insight.Reasons.Any(reason => DataSetsOf(reason.Code).Contains((issue.Source, issue.DataSet))));

    private static (string Source, string DataSet)[] DataSetsOf(string reasonCode)
        => reasonCode switch
        {
            ProfessionalServicesInsightReasons.TicketSpike => [_tickets],
            ProfessionalServicesInsightReasons.EntitlementBurn => [_agreements, ("Agreements", "AgreementBalances")],
            ProfessionalServicesInsightReasons.EndingWithoutRenewal => [_agreements],
            ProfessionalServicesInsightReasons.NegativeMargin or ProfessionalServicesInsightReasons.LowMargin => [_agreements, ("Agreements", ProfessionalServicesKpiDataLoader.AgreementProfitabilityName)],
            ProfessionalServicesInsightReasons.SlaBreaches => [_agreements, _tickets, ("ServiceLevels", "ServiceLevelTimers")],
            ProfessionalServicesInsightReasons.RisingTickets => [_agreements, _tickets],
            _ => [],
        };
}
