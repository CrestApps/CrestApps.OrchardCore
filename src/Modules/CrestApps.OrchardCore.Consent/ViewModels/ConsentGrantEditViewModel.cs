using CrestApps.OrchardCore.Consent.Grants;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.Consent.ViewModels;

/// <summary>
/// The form that records a consent.
/// </summary>
public class ConsentGrantEditViewModel
{
    /// <summary>
    /// Gets or sets the channel.
    /// </summary>
    public string Channel { get; set; } = ConsentChannels.Phone;

    /// <summary>
    /// Gets or sets the phone number or the e-mail address.
    /// </summary>
    public string Address { get; set; }

    /// <summary>
    /// Gets or sets the kind of the record the person is.
    /// </summary>
    public string ContactKind { get; set; }

    /// <summary>
    /// Gets or sets the id of the record the person is.
    /// </summary>
    public string ContactId { get; set; }

    /// <summary>
    /// Gets or sets how the person agreed.
    /// </summary>
    public ConsentGrantKind Kind { get; set; } = ConsentGrantKind.ExpressWritten;

    /// <summary>
    /// Gets or sets the basis of an implied consent.
    /// </summary>
    public string Basis { get; set; }

    /// <summary>
    /// Gets or sets the purposes.
    /// </summary>
    public string[] Purposes { get; set; } = [];

    /// <summary>
    /// Gets or sets the technologies the wording names.
    /// </summary>
    public string[] Technologies { get; set; } = [];

    /// <summary>
    /// Gets or sets the seller.
    /// </summary>
    public string Seller { get; set; }

    /// <summary>
    /// Gets or sets how it was given.
    /// </summary>
    public string Method { get; set; }

    /// <summary>
    /// Gets or sets the exact wording.
    /// </summary>
    public string Wording { get; set; }

    /// <summary>
    /// Gets or sets where the person agreed.
    /// </summary>
    public string Form { get; set; }

    /// <summary>
    /// Gets or sets where the proof is kept.
    /// </summary>
    public string EvidenceLocation { get; set; }

    /// <summary>
    /// Gets or sets when it was given, in the user's time zone.
    /// </summary>
    public DateTime? Given { get; set; }

    /// <summary>
    /// Gets or sets when it ends, in the user's time zone.
    /// </summary>
    public DateTime? Ends { get; set; }

    /// <summary>
    /// Gets or sets the page to go back to.
    /// </summary>
    public string ReturnUrl { get; set; }

    /// <summary>
    /// Gets or sets the channels to choose from.
    /// </summary>
    [BindNever]
    public IReadOnlyList<SelectListItem> ChannelOptions { get; set; } = [];

    /// <summary>
    /// Gets or sets the kinds to choose from.
    /// </summary>
    [BindNever]
    public IReadOnlyList<SelectListItem> KindOptions { get; set; } = [];

    /// <summary>
    /// Gets or sets the bases to choose from.
    /// </summary>
    [BindNever]
    public IReadOnlyList<SelectListItem> BasisOptions { get; set; } = [];

    /// <summary>
    /// Gets or sets the ways to choose from.
    /// </summary>
    [BindNever]
    public IReadOnlyList<SelectListItem> MethodOptions { get; set; } = [];

    /// <summary>
    /// Gets or sets the purposes to choose from.
    /// </summary>
    [BindNever]
    public IReadOnlyList<SelectListItem> PurposeOptions { get; set; } = [];

    /// <summary>
    /// Gets or sets the technologies to choose from.
    /// </summary>
    [BindNever]
    public IReadOnlyList<SelectListItem> TechnologyOptions { get; set; } = [];

    /// <summary>
    /// Gets or sets the form's editor.
    /// </summary>
    [BindNever]
    public IShape Editor { get; set; }
}
