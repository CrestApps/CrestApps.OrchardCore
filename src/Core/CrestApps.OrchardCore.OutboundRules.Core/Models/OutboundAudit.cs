namespace CrestApps.OrchardCore.OutboundRules.Core.Models;

/// <summary>
/// A check of past decisions: each is made again from what was known then, and the ones that would be different are listed.
/// </summary>
public sealed class OutboundAudit
{
    /// <summary>
    /// The most decisions that are listed one by one. The numbers count them all.
    /// </summary>
    public const int MaximumFindings = 1_000;

    /// <summary>
    /// The most groups of a campaign and a change. What comes after them is only counted.
    /// </summary>
    public const int MaximumGroups = 500;

    /// <summary>
    /// Gets or sets the identifier of the document.
    /// </summary>
    public long Id { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the check.
    /// </summary>
    public string ItemId { get; set; }

    /// <summary>
    /// Gets or sets which rules the decisions are checked with.
    /// </summary>
    public OutboundAuditRules Rules { get; set; }

    /// <summary>
    /// Gets or sets the version of today's rules, when they are the ones used. A check never mixes two versions.
    /// </summary>
    public string RuleSetVersion { get; set; }

    /// <summary>
    /// Gets or sets the first moment of the decisions that are checked.
    /// </summary>
    public DateTime FromUtc { get; set; }

    /// <summary>
    /// Gets or sets the moment before which they were made.
    /// </summary>
    public DateTime ToUtc { get; set; }

    /// <summary>
    /// Gets or sets the only way of contact that is checked, or nothing for all.
    /// </summary>
    public string SourceKey { get; set; }

    /// <summary>
    /// Gets or sets how far the check is.
    /// </summary>
    public OutboundCheckState State { get; set; }

    /// <summary>
    /// Gets or sets why it couldn't be finished.
    /// </summary>
    public string Problem { get; set; }

    /// <summary>
    /// Gets or sets when it was asked for.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets who asked for it.
    /// </summary>
    public string UserName { get; set; }

    /// <summary>
    /// Gets or sets when it ended.
    /// </summary>
    public DateTime? EndedUtc { get; set; }

    /// <summary>
    /// Gets or sets the last decision that was read.
    /// </summary>
    public long Cursor { get; set; }

    /// <summary>
    /// Gets or sets how many decisions were made again.
    /// </summary>
    public int Checked { get; set; }

    /// <summary>
    /// Gets or sets how many of them would be different.
    /// </summary>
    public int Different { get; set; }

    /// <summary>
    /// Gets or sets how many of the different ones were contacts that were made and wouldn't be allowed.
    /// </summary>
    public int MadeAndNotAllowed { get; set; }

    /// <summary>
    /// Gets or sets how many decisions couldn't be made again: the person's data was erased, no rule was asked, or the rules
    /// of that time weren't kept.
    /// </summary>
    public int Skipped { get; set; }

    /// <summary>
    /// Gets or sets the changes by campaign.
    /// </summary>
    public List<OutboundAuditGroup> Groups { get; set; } = [];

    /// <summary>
    /// Gets or sets the first decisions that would be different.
    /// </summary>
    public List<OutboundAuditFinding> Findings { get; set; } = [];

    /// <summary>
    /// Counts a decision that was made again.
    /// </summary>
    /// <param name="record">The decision.</param>
    /// <param name="replay">What came out, or nothing when it couldn't be made again.</param>
    public void Add(OutboundDecisionRecord record, OutboundReplay replay)
    {
        ArgumentNullException.ThrowIfNull(record);

        if (replay is null)
        {
            Skipped++;

            return;
        }

        Checked++;

        if (replay.IsSame)
        {
            return;
        }

        var wasMade = record.AttemptedUtc is not null;

        Different++;

        if (wasMade && replay.Now.Outcome != OutboundRules.Models.OutboundOutcome.Allowed)
        {
            MadeAndNotAllowed++;
        }

        Count(record.Request.CampaignId, replay);

        if (Findings.Count < MaximumFindings)
        {
            Findings.Add(new OutboundAuditFinding
            {
                DecisionId = record.ItemId,
                DecidedUtc = record.DecidedUtc,
                WasMade = wasMade,
                Was = replay.Was,
                Now = replay.Now,
            });
        }
    }

    private void Count(string campaignId, OutboundReplay replay)
    {
        var group = Groups.Find(item => item.CampaignId == campaignId && item.Was == replay.Was && item.Now == replay.Now);

        if (group is null)
        {
            if (Groups.Count == MaximumGroups)
            {
                return;
            }

            Groups.Add(group = new OutboundAuditGroup { CampaignId = campaignId, Was = replay.Was, Now = replay.Now });
        }

        group.Count++;
    }
}
