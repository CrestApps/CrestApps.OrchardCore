using CrestApps.OrchardCore.Consent.Grants;

namespace CrestApps.OrchardCore.Consent.ViewModels;

/// <summary>
/// The card that shows a person's consents on their record.
/// </summary>
public class ConsentGrantsCardViewModel
{
    /// <summary>
    /// Gets or sets the consents, the latest first.
    /// </summary>
    public IReadOnlyList<(ConsentGrant Grant, ConsentGrantState State)> Grants { get; set; } = [];

    /// <summary>
    /// Gets or sets the kind of the record.
    /// </summary>
    public string ContactKind { get; set; }

    /// <summary>
    /// Gets or sets the record's id.
    /// </summary>
    public string ContactId { get; set; }

    /// <summary>
    /// Gets or sets the address a new consent starts with.
    /// </summary>
    public string Address { get; set; }

    /// <summary>
    /// Gets or sets the page to come back to.
    /// </summary>
    public string ReturnUrl { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the user may record consents.
    /// </summary>
    public bool CanManage { get; set; }
}
