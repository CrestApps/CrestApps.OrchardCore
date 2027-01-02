using CrestApps.OrchardCore.OutboundRules.Models;

namespace CrestApps.OrchardCore.OutboundRules.Core.Models;

/// <summary>
/// What the outbound rules say about the contacts of one campaign, as if every rule enforced. A campaign has one: a new
/// check replaces the one before.
/// </summary>
public sealed class OutboundPreview
{
    /// <summary>
    /// The most contacts kept by name. The counts include every contact.
    /// </summary>
    public const int MaximumFindings = 500;

    /// <summary>
    /// Gets or sets the id of the stored document.
    /// </summary>
    public long Id { get; set; }

    /// <summary>
    /// Gets or sets the id.
    /// </summary>
    public string ItemId { get; set; }

    /// <summary>
    /// Gets or sets the kind of campaign.
    /// </summary>
    public string SourceKey { get; set; }

    /// <summary>
    /// Gets or sets the id of the campaign.
    /// </summary>
    public string SubjectId { get; set; }

    /// <summary>
    /// Gets or sets how far the check is.
    /// </summary>
    public OutboundPreviewState State { get; set; }

    /// <summary>
    /// Gets or sets why the check couldn't be made, in words for a person, or nothing.
    /// </summary>
    public string Problem { get; set; }

    /// <summary>
    /// Gets or sets when it was asked for (UTC).
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when it ended (UTC).
    /// </summary>
    public DateTime? EndedUtc { get; set; }

    /// <summary>
    /// Gets or sets where the check goes on.
    /// </summary>
    public string Cursor { get; set; }

    /// <summary>
    /// Gets or sets how many contacts were checked.
    /// </summary>
    public int Checked { get; set; }

    /// <summary>
    /// Gets or sets how many can be reached at the moment of the check.
    /// </summary>
    public int Allowed { get; set; }

    /// <summary>
    /// Gets or sets how many can be reached later.
    /// </summary>
    public int Later { get; set; }

    /// <summary>
    /// Gets or sets how many are refused, however long the campaign waits.
    /// </summary>
    public int Refused { get; set; }

    /// <summary>
    /// Gets or sets what keeps contacts back.
    /// </summary>
    public List<OutboundPreviewReason> Reasons { get; set; } = [];

    /// <summary>
    /// Gets or sets when contacts can first be reached, by hour.
    /// </summary>
    public List<OutboundPreviewHour> Hours { get; set; } = [];

    /// <summary>
    /// Gets or sets the first contacts that couldn't be reached.
    /// </summary>
    public List<OutboundPreviewFinding> Findings { get; set; } = [];

    /// <summary>
    /// Adds one contact.
    /// </summary>
    /// <param name="contact">The contact.</param>
    /// <param name="result">What the rules say about it.</param>
    public void Add(OutboundPreviewContact contact, OutboundNumberCheckResult result)
    {
        ArgumentNullException.ThrowIfNull(contact);
        ArgumentNullException.ThrowIfNull(result);

        var decision = result.Decision;

        Checked++;

        if (decision.IsAllowed)
        {
            Allowed++;
        }
        else if (decision.Outcome == OutboundOutcome.NotBefore)
        {
            Later++;
        }
        else
        {
            Refused++;
        }

        if (result.FirstAllowedUtc is DateTime firstUtc)
        {
            CountHour(new DateTime(firstUtc.Year, firstUtc.Month, firstUtc.Day, firstUtc.Hour, 0, 0, DateTimeKind.Utc));
        }

        if (decision.IsAllowed)
        {
            return;
        }

        foreach (var (family, jurisdiction, reasonCode) in decision.Results
            .Where(item => item.Outcome != OutboundOutcome.Allowed && item.Enforced)
            .Select(item => (item.Family, item.Jurisdiction, item.ReasonCode))
            .Distinct())
        {
            CountReason(family, jurisdiction, reasonCode);
        }

        if (Findings.Count < MaximumFindings)
        {
            Findings.Add(new OutboundPreviewFinding
            {
                Position = Checked,
                Name = contact.Name,
                Request = contact.Request,
                Outcome = decision.Outcome,
                ReasonCode = decision.ReasonCode,
                FirstAllowedUtc = result.FirstAllowedUtc,
            });
        }
    }

    private void CountHour(DateTime startUtc)
    {
        var hour = Hours.Find(item => item.StartUtc == startUtc);

        if (hour is null)
        {
            Hours.Add(hour = new OutboundPreviewHour { StartUtc = startUtc });
        }

        hour.Count++;
    }

    private void CountReason(string family, string jurisdiction, string reasonCode)
    {
        var reason = Reasons.Find(item => item.Family == family && item.Jurisdiction == jurisdiction && item.ReasonCode == reasonCode);

        if (reason is null)
        {
            Reasons.Add(reason = new OutboundPreviewReason { Family = family, Jurisdiction = jurisdiction, ReasonCode = reasonCode });
        }

        reason.Count++;
    }
}
