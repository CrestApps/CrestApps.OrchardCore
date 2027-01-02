using CrestApps.OrchardCore.OutboundRules.Data;

namespace CrestApps.OrchardCore.OutboundRules.Core.Models;

/// <summary>
/// A rule as it stands for this site today: what it says, whether somebody reviewed it, and whether it refuses contacts.
/// A place without rules of its own is an entry too, because somebody has to confirm that it has none.
/// </summary>
public sealed class OutboundRuleEntry
{
    /// <summary>
    /// Gets or sets the id: the rule's, or <c>place:</c> and the code of a place without rules of its own.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets the rule, or <see langword="null"/> for a place without rules of its own.
    /// </summary>
    public OutboundRuleDefinition Definition { get; set; }

    /// <summary>
    /// Gets or sets the place.
    /// </summary>
    public OutboundJurisdiction Place { get; set; }

    /// <summary>
    /// Gets or sets the version that counts today, or <see langword="null"/> when the rule doesn't count today.
    /// </summary>
    public OutboundRuleVersion Version { get; set; }

    /// <summary>
    /// Gets or sets the mark of the content, which changes with every change of the rule.
    /// </summary>
    public string Hash { get; set; }

    /// <summary>
    /// Gets or sets the review state.
    /// </summary>
    public OutboundReviewStatus Status { get; set; }

    /// <summary>
    /// Gets or sets the last day the review counts.
    /// </summary>
    public DateOnly ReviewDue { get; set; }

    /// <summary>
    /// Gets or sets the site's own confirmation, or <see langword="null"/>. It no longer counts when the rule changed after it.
    /// </summary>
    public OutboundRuleConfirmation Confirmation { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the rule only writes down what it would refuse.
    /// </summary>
    public bool IsRecordedOnly { get; set; }

    /// <summary>
    /// Gets the sources.
    /// </summary>
    public IReadOnlyList<OutboundRuleSource> Sources => Definition?.Sources ?? Place.Sources;

    /// <summary>
    /// Gets the questions for a lawyer.
    /// </summary>
    public IReadOnlyList<string> Questions => Definition?.Questions ?? Place.Questions;
}
