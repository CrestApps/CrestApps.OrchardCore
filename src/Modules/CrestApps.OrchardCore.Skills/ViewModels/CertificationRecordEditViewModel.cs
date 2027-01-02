using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.Skills.ViewModels;

/// <summary>
/// The editor of one person's certificate.
/// </summary>
public class CertificationRecordEditViewModel
{
    /// <summary>
    /// Gets or sets the editor, built by the display drivers of the form.
    /// </summary>
    [BindNever]
    public IShape Editor { get; set; }

    /// <summary>
    /// Gets or sets the record id, or empty for a new record.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets the user who holds the certificate.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets the certification.
    /// </summary>
    public string CertificationId { get; set; }

    /// <summary>
    /// Gets or sets the certificate number.
    /// </summary>
    public string Number { get; set; }

    /// <summary>
    /// Gets or sets the day it was issued.
    /// </summary>
    public DateOnly? IssuedOn { get; set; }

    /// <summary>
    /// Gets or sets the last day it is valid; empty to work it out from the certification.
    /// </summary>
    public DateOnly? ExpiresOn { get; set; }

    /// <summary>
    /// Gets or sets a new copy of the certificate, kept as a private attachment of the certificate.
    /// </summary>
    public IFormFile Document { get; set; }

    /// <summary>
    /// Gets or sets whether to remove the copy of the certificate.
    /// </summary>
    public bool RemoveDocument { get; set; }

    /// <summary>
    /// Gets or sets the id of the attachment that holds the current copy.
    /// </summary>
    [BindNever]
    public string DocumentId { get; set; }

    /// <summary>
    /// Gets or sets the file name of the current copy.
    /// </summary>
    [BindNever]
    public string DocumentFileName { get; set; }

    /// <summary>
    /// Gets or sets the address the current copy is downloaded from.
    /// </summary>
    [BindNever]
    public string DocumentUrl { get; set; }

    /// <summary>
    /// Gets or sets the media library path of a copy recorded before copies were kept private, which could not be
    /// moved, so the page can ask for the file again.
    /// </summary>
    [BindNever]
    public string LegacyDocumentPath { get; set; }

    /// <summary>
    /// Gets or sets who issued it, when it was another system.
    /// </summary>
    [BindNever]
    public string ExternalIssuer { get; set; }

    /// <summary>
    /// Gets or sets the code that system gave it.
    /// </summary>
    [BindNever]
    public string ExternalCode { get; set; }

    /// <summary>
    /// Gets or sets the state.
    /// </summary>
    public string Status { get; set; }

    /// <summary>
    /// Gets or sets a note.
    /// </summary>
    public string Notes { get; set; }

    /// <summary>
    /// Gets or sets whether the holder is a workforce worker, edited from the worker instead.
    /// </summary>
    [BindNever]
    public bool HeldByWorker { get; set; }

    /// <summary>
    /// Gets or sets the holder's name, for a worker's record.
    /// </summary>
    [BindNever]
    public string SubjectName { get; set; }

    /// <summary>
    /// Gets or sets the certifications to choose from.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> CertificationOptions { get; set; } = [];

    /// <summary>
    /// Gets or sets the states to choose from.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> StatusOptions { get; set; } = [];
}
