using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.Agreements.Models;

/// <summary>
/// A template of agreements, such as "Managed services, per device": the kind and the terms a new agreement made from it
/// starts with. Changing a type never changes the agreements already made from it.
/// </summary>
public sealed class AgreementType : CatalogItem
{
    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets a description for the people who pick it.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets the agreement kind, one registered with <c>AddAgreementKind</c>, such as
    /// <see cref="AgreementKinds.RecurringService"/>.
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets how many months an agreement made from it runs; empty when it runs until cancelled.
    /// </summary>
    public int? TermMonths { get; set; }

    /// <summary>
    /// Gets or sets what each entry of time is rounded up to, in minutes: 0, 6, 15 or 30.
    /// </summary>
    public int RoundingMinutes { get; set; }

    /// <summary>
    /// Gets or sets the currency of its amounts, such as USD.
    /// </summary>
    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets the entitlements a new agreement starts with.
    /// </summary>
    public List<AgreementEntitlement> Entitlements { get; set; } = [];

    /// <summary>
    /// Gets or sets the coverage rules a new agreement starts with.
    /// </summary>
    public List<CoverageRule> CoverageRules { get; set; } = [];

    /// <summary>
    /// Gets or sets the recurring lines a new agreement starts with.
    /// </summary>
    public List<AgreementAddition> Additions { get; set; } = [];

    /// <summary>
    /// Gets or sets how a new agreement made from it renews.
    /// </summary>
    public AgreementRenewalPolicy RenewalPolicy { get; set; } = new();

    /// <summary>
    /// Gets or sets whether it is offered when making an agreement.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Gets or sets when it was created, in UTC.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when it was last changed, in UTC.
    /// </summary>
    public DateTime? ModifiedUtc { get; set; }
}

/// <summary>
/// The agreement kinds Agreements registers (plan M09 C). Kinds are open strings: a module may register more with
/// <c>AddAgreementKind</c>.
/// </summary>
public static class AgreementKinds
{
    /// <summary>Recurring services billed each period, such as managed services per device.</summary>
    public const string RecurringService = "RecurringService";

    /// <summary>A block of prepaid hours.</summary>
    public const string BlockHours = "BlockHours";

    /// <summary>A retainer: an amount of money each period drawn by the work billed under it.</summary>
    public const string Retainer = "Retainer";

    /// <summary>A number of incidents each period or for the whole agreement.</summary>
    public const string PerIncident = "PerIncident";

    /// <summary>Time and materials billed as they are used.</summary>
    public const string TimeAndMaterials = "TimeAndMaterials";

    /// <summary>A fixed price billed by milestones.</summary>
    public const string FixedPrice = "FixedPrice";

    /// <summary>An umbrella agreement that covers what no other agreement does; it always ranks last.</summary>
    public const string Umbrella = "Umbrella";
}
