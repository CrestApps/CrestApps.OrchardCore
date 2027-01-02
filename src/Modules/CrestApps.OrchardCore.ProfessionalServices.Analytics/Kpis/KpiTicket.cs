namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;

/// <summary>A ticket, with the desk it is on.</summary>
public sealed record KpiTicket(
    string Id,
    string Account,
    string Priority,
    DateTime CreatedUtc,
    DateTime? FirstSolvedUtc,
    int ReopenCount,
    int AgentRepliesBeforeFirstSolve,
    string Status,
    bool SurveySent,
    int? Rating,
    IReadOnlyList<KpiTimer> Timers,
    string Desk = null,
    string DeskName = null)
{
    /// <summary>The status of a ticket that isn't solved or closed.</summary>
    public const string Open = "Open";
}
