using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Signatures.Core.FollowUps;
using CrestApps.OrchardCore.Signatures.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.Signatures.ViewModels;

/// <summary>
/// The search and filters of the signature requests list.
/// </summary>
public class SignatureRequestsListOptions
{
    /// <summary>
    /// Gets or sets the text to search for.
    /// </summary>
    public string Search { get; set; }

    /// <summary>
    /// Gets or sets the status to list, or <see langword="null"/> for every status.
    /// </summary>
    public SignatureRequestStatus? Status { get; set; }
}

/// <summary>
/// The signature requests list.
/// </summary>
public class SignatureRequestsIndexViewModel
{
    /// <summary>
    /// Gets or sets the search and filters.
    /// </summary>
    public SignatureRequestsListOptions Options { get; set; } = new();

    /// <summary>
    /// Gets or sets the requests of the page.
    /// </summary>
    [BindNever]
    public AdminListContext<SignatureRequest> List { get; set; }
}

/// <summary>
/// The filters of the signature requests list.
/// </summary>
public class SignatureRequestsFiltersViewModel
{
    /// <summary>
    /// Gets or sets the statuses to filter by.
    /// </summary>
    public IList<SelectListItem> StatusOptions { get; set; } = [];
}

/// <summary>
/// A row of the signature requests list.
/// </summary>
public class SignatureRequestRow
{
    /// <summary>
    /// Gets or sets the request.
    /// </summary>
    public SignatureRequest Request { get; set; }

    /// <summary>
    /// Gets or sets where the request stands now.
    /// </summary>
    public SignatureRequestStatus Status { get; set; }
}

/// <summary>
/// The page of one signature request and its evidence.
/// </summary>
public class SignatureRequestDetailsViewModel
{
    /// <summary>
    /// Gets or sets the title and address of the record signed, or <see langword="null"/> when its kind has no source.
    /// </summary>
    [BindNever]
    public RecordSummary Owner { get; set; }

    /// <summary>
    /// Gets or sets the request.
    /// </summary>
    [BindNever]
    public SignatureRequest Request { get; set; }

    /// <summary>
    /// Gets or sets where the request stands now.
    /// </summary>
    [BindNever]
    public SignatureRequestStatus Status { get; set; }

    /// <summary>
    /// Gets or sets whether the request still holds what was sent and signed.
    /// </summary>
    [BindNever]
    public SignatureIntegrity Integrity { get; set; }

    /// <summary>
    /// Gets or sets what has to follow the request's last change and is not done yet.
    /// </summary>
    [BindNever]
    public IReadOnlyList<SignatureWork> Outstanding { get; set; } = [];

    /// <summary>
    /// Gets or sets whether the user may try what is not done yet again.
    /// </summary>
    [BindNever]
    public bool CanRetry { get; set; }

    /// <summary>
    /// Gets or sets how the network address of the evidence reads: the address, or why it can't be shown.
    /// </summary>
    [BindNever]
    public string AddressText { get; set; }

    /// <summary>
    /// Gets or sets the name of the user who revoked the request.
    /// </summary>
    [BindNever]
    public string RevokedByName { get; set; }

    /// <summary>
    /// Gets or sets the name of the user who was signed in on the browser of the signature without being the signer.
    /// </summary>
    [BindNever]
    public string OtherSignedInName { get; set; }

    /// <summary>
    /// Gets or sets whether the user may revoke the request and send its link again.
    /// </summary>
    [BindNever]
    public bool CanManage { get; set; }

    /// <summary>
    /// Gets or sets a new signing link made on this visit, shown once so it can be copied.
    /// </summary>
    [BindNever]
    public string NewSignUrl { get; set; }

    /// <summary>
    /// Gets or sets why the request is revoked.
    /// </summary>
    public string Reason { get; set; }
}
