using CrestApps.OrchardCore.Skills.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Skills.ViewModels;

/// <summary>
/// The signed-in person's own certificates, and the form that adds one for a check.
/// </summary>
public class MyCertificatesViewModel
{
    /// <summary>
    /// Gets or sets the certificates the person holds, waiting ones first.
    /// </summary>
    [BindNever]
    public IList<MyCertificateEntry> Entries { get; set; } = [];

    /// <summary>
    /// Gets or sets whether the person may add a certificate.
    /// </summary>
    [BindNever]
    public bool CanSubmit { get; set; }

    /// <summary>
    /// Gets or sets the person's standing under each required certification that applies to them.
    /// </summary>
    [BindNever]
    public IReadOnlyList<RequiredCertificationStanding> Requirements { get; set; } = [];

    /// <summary>
    /// Gets or sets the certifications a certificate can be added for.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> CertificationOptions { get; set; } = [];

    /// <summary>
    /// Gets or sets the certificate being added.
    /// </summary>
    public MyCertificateForm Form { get; set; } = new();
}

/// <summary>
/// One of the person's certificates.
/// </summary>
public class MyCertificateEntry
{
    /// <summary>
    /// Gets or sets the certificate.
    /// </summary>
    public CertificationRecord Record { get; set; }

    /// <summary>
    /// Gets or sets the name of its certification.
    /// </summary>
    public string CertificationName { get; set; }

    /// <summary>
    /// Gets or sets the address of its private copy, or <see langword="null"/> when it has none.
    /// </summary>
    public string DocumentUrl { get; set; }
}

/// <summary>
/// The certificate a person adds for a check.
/// </summary>
public class MyCertificateForm
{
    /// <summary>
    /// Gets or sets the certification.
    /// </summary>
    public string CertificationId { get; set; }

    /// <summary>
    /// Gets or sets the certificate's number.
    /// </summary>
    public string Number { get; set; }

    /// <summary>
    /// Gets or sets the day it was issued.
    /// </summary>
    public DateOnly? IssuedOn { get; set; }

    /// <summary>
    /// Gets or sets the last day it is valid.
    /// </summary>
    public DateOnly? ExpiresOn { get; set; }

    /// <summary>
    /// Gets or sets a scan or photo of the certificate.
    /// </summary>
    public IFormFile Document { get; set; }
}
