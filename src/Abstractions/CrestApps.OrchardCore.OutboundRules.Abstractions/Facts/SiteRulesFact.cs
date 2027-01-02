namespace CrestApps.OrchardCore.OutboundRules.Facts;

/// <summary>
/// What the site added to the law: its stricter values and its confirmations. It is a fact like the others, so a
/// decision can be judged again with the settings of its time.
/// </summary>
public sealed record SiteRulesFact
{
    /// <summary>
    /// Gets or sets the rules the site's own lawyer reviewed.
    /// </summary>
    public RuleConfirmation[] Confirmations { get; set; } = [];

    /// <summary>
    /// Gets or sets the families that only record what they would refuse.
    /// </summary>
    public string[] RecordOnlyFamilies { get; set; } = [];

    /// <summary>
    /// Gets or sets how many times a person may be contacted in <see cref="AttemptWindowHours"/>, whatever it is
    /// about; <see langword="null"/> for no limit of the site's own.
    /// </summary>
    public int? MaximumAttempts { get; set; }

    /// <summary>
    /// Gets or sets the hours <see cref="MaximumAttempts"/> counts over.
    /// </summary>
    public int AttemptWindowHours { get; set; } = 24;

    /// <summary>
    /// Gets or sets the largest share of answered calls that may reach nobody, as a percentage, when it is less than
    /// the law allows.
    /// </summary>
    public double? MaximumAbandonmentPercent { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether a stop on one channel stops every channel, also where the law doesn't
    /// ask for it.
    /// </summary>
    public bool StopAppliesToEveryChannel { get; set; }

    /// <summary>
    /// Gets or sets how many days a request for a callback counts, when it is fewer than the rule's.
    /// </summary>
    public int? CallbackRequestDays { get; set; }

    /// <summary>
    /// Gets or sets how many days a registry copy may be old, when it is fewer than the law's.
    /// </summary>
    public int? RegistryCopyDays { get; set; }
}
