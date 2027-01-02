namespace CrestApps.OrchardCore.OutboundRules.Data;

/// <summary>
/// One legal rule of one place, as its data file says it, with every version it had.
/// </summary>
public sealed class OutboundRuleDefinition
{
    /// <summary>
    /// Gets or sets the rule's id, such as <c>us-fl-hours</c>. It is the name of its file and never changes.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets the place: a country (<c>US</c>) or a country with its state or province (<c>US-FL</c>).
    /// </summary>
    public string Jurisdiction { get; set; }

    /// <summary>
    /// Gets or sets the rule's family, one of <see cref="OutboundRuleFamilies"/>.
    /// </summary>
    public string Family { get; set; }

    /// <summary>
    /// Gets or sets what the rule says, in one plain sentence.
    /// </summary>
    public string Statement { get; set; }

    /// <summary>
    /// Gets or sets the contacts it is about.
    /// </summary>
    public OutboundRuleScope AppliesTo { get; set; } = new();

    /// <summary>
    /// Gets or sets the versions, oldest first. Each begins the day after the one before it ends.
    /// </summary>
    public OutboundRuleVersion[] Versions { get; set; } = [];

    /// <summary>
    /// Gets or sets where the rule is written.
    /// </summary>
    public OutboundRuleSource[] Sources { get; set; } = [];

    /// <summary>
    /// Gets or sets whether a lawyer read it.
    /// </summary>
    public OutboundRuleReview Review { get; set; } = new();

    /// <summary>
    /// Gets or sets what the reviewer is asked to decide.
    /// </summary>
    public string[] Questions { get; set; } = [];

    /// <summary>
    /// Gets or sets the hash of what the rule says (its place, family, scope and versions), which a confirmation of a
    /// review names. The loader fills it in; a file doesn't hold it.
    /// </summary>
    public string Hash { get; set; }

    /// <summary>
    /// Returns the version in force on a day, or <see langword="null"/> when none is.
    /// </summary>
    /// <param name="day">The day, at the person's place.</param>
    public OutboundRuleVersion GetVersion(DateOnly day)
    {
        foreach (var version in Versions)
        {
            if (day >= version.EffectiveFrom && (version.EffectiveTo is null || day <= version.EffectiveTo.Value))
            {
                return version;
            }
        }

        return null;
    }
}
