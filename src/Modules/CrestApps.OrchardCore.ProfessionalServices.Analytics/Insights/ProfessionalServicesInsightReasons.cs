namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Insights;

/// <summary>
/// The codes of the reasons of insights.
/// </summary>
public static class ProfessionalServicesInsightReasons
{
    /// <summary>More tickets in the latest days than usual.</summary>
    public const string TicketSpike = "TicketSpike";

    /// <summary>An entitlement used faster than its period passes.</summary>
    public const string EntitlementBurn = "EntitlementBurn";

    /// <summary>An agreement ends soon and has no renewal.</summary>
    public const string EndingWithoutRenewal = "EndingWithoutRenewal";

    /// <summary>An agreement cost more than it brought in.</summary>
    public const string NegativeMargin = "NegativeMargin";

    /// <summary>An agreement's margin is under the minimum.</summary>
    public const string LowMargin = "LowMargin";

    /// <summary>The account's tickets missed service level targets.</summary>
    public const string SlaBreaches = "SlaBreaches";

    /// <summary>The account opens more tickets than usual.</summary>
    public const string RisingTickets = "RisingTickets";
}
