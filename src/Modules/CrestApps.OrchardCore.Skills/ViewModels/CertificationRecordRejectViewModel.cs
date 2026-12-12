using CrestApps.OrchardCore.Skills.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Skills.ViewModels;

/// <summary>
/// The page that turns down a certificate waiting for a check.
/// </summary>
public class CertificationRecordRejectViewModel
{
    /// <summary>
    /// Gets or sets the certificate's id.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets why it is turned down; the holder is told.
    /// </summary>
    public string Reason { get; set; }

    /// <summary>
    /// Gets or sets the local page to go back to, such as the queue.
    /// </summary>
    public string ReturnUrl { get; set; }

    /// <summary>
    /// Gets or sets the certificate.
    /// </summary>
    [BindNever]
    public CertificationRecord Record { get; set; }

    /// <summary>
    /// Gets or sets the name of its certification.
    /// </summary>
    [BindNever]
    public string CertificationName { get; set; }

    /// <summary>
    /// Gets or sets the address of its copy, or <see langword="null"/> when it has none.
    /// </summary>
    [BindNever]
    public string DocumentUrl { get; set; }
}
