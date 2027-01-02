using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Waivers.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.Waivers.ViewModels;

/// <summary>
/// The general and signing fields of a waiver document's editor.
/// </summary>
public class WaiverDocumentViewModel
{
    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the description.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets whether the document is in use.
    /// </summary>
    public bool IsActive { get; set; }

    /// <summary>
    /// Gets or sets whether people may sign by typing their name.
    /// </summary>
    public bool AllowTyped { get; set; }

    /// <summary>
    /// Gets or sets whether people may sign by drawing their signature.
    /// </summary>
    public bool AllowDrawn { get; set; }

    /// <summary>
    /// Gets or sets whether people may sign by ticking a box.
    /// </summary>
    public bool AllowClick { get; set; }

    /// <summary>
    /// Gets or sets whether only the features that need the document ask for it.
    /// </summary>
    public bool AskOnlyWhereNeeded { get; set; }

    /// <summary>
    /// Gets or sets whether a parent or guardian may sign for someone in their care.
    /// </summary>
    public bool AllowSigningOnBehalf { get; set; }

    /// <summary>
    /// Gets or sets how often the document is signed again.
    /// </summary>
    public WaiverResignIntervalKind IntervalKind { get; set; }

    /// <summary>
    /// Gets or sets the days or months a signature counts for.
    /// </summary>
    public int? IntervalValue { get; set; }

    /// <summary>
    /// Gets or sets the month a season starts in.
    /// </summary>
    public int SeasonStartMonth { get; set; } = 1;

    /// <summary>
    /// Gets or sets the day a season starts on.
    /// </summary>
    public int SeasonStartDay { get; set; } = 1;
}

/// <summary>
/// The text of a waiver document's editor and its published versions.
/// </summary>
public class WaiverDocumentTextViewModel
{
    /// <summary>
    /// Gets or sets the text, as HTML.
    /// </summary>
    public string Body { get; set; }

    /// <summary>
    /// Gets or sets whether everyone who signed an earlier version must sign the new one.
    /// </summary>
    public bool RequiresResign { get; set; } = true;

    /// <summary>
    /// Gets or sets what changed from the current version.
    /// </summary>
    public string ChangeNote { get; set; }

    /// <summary>
    /// Gets or sets the number a changed text is published as.
    /// </summary>
    [BindNever]
    public int NextVersionNumber { get; set; }

    /// <summary>
    /// Gets or sets the published versions, newest first.
    /// </summary>
    [BindNever]
    public IReadOnlyList<WaiverDocumentVersion> Versions { get; set; } = [];
}

/// <summary>
/// The page that lists signatures.
/// </summary>
public class WaiverSignaturesIndexViewModel
{
    /// <summary>
    /// Gets or sets what the list shows.
    /// </summary>
    public WaiverSignaturesListOptions Options { get; set; } = new();

    /// <summary>
    /// Gets or sets the list.
    /// </summary>
    [BindNever]
    public AdminListContext List { get; set; }
}

/// <summary>
/// What the list of signatures shows.
/// </summary>
public class WaiverSignaturesListOptions
{
    /// <summary>
    /// Gets or sets the text to search the names for.
    /// </summary>
    public string Search { get; set; }

    /// <summary>
    /// Gets or sets the document, or empty for every document.
    /// </summary>
    public string DocumentId { get; set; }

    /// <summary>
    /// Gets or sets whether withdrawn signatures are shown.
    /// </summary>
    public bool ShowWithdrawn { get; set; }
}

/// <summary>
/// A signature in the admin list, with where the person stands with the document now.
/// </summary>
public class WaiverSignatureRow
{
    /// <summary>
    /// Gets or sets the signature.
    /// </summary>
    public WaiverSignature Signature { get; set; }

    /// <summary>
    /// Gets or sets the document signed, or <see langword="null"/> when it was deleted.
    /// </summary>
    public WaiverDocument Document { get; set; }

    /// <summary>
    /// Gets or sets where the person stands with the document now, or <see langword="null"/> when it was deleted.
    /// </summary>
    public WaiverStanding Standing { get; set; }
}

/// <summary>
/// The page that shows one signature.
/// </summary>
public class WaiverSignatureDetailsViewModel
{
    /// <summary>
    /// Gets or sets the signature and where the person stands.
    /// </summary>
    public WaiverSignatureRow Row { get; set; }

    /// <summary>
    /// Gets or sets the version signed.
    /// </summary>
    public WaiverDocumentVersion Version { get; set; }

    /// <summary>
    /// Gets or sets the name of the user who withdrew it.
    /// </summary>
    public string WithdrawnByName { get; set; }

    /// <summary>
    /// Gets or sets whether the current user may withdraw it.
    /// </summary>
    public bool CanWithdraw { get; set; }

    /// <summary>
    /// Gets or sets why it is withdrawn, as entered.
    /// </summary>
    public string Reason { get; set; }
}

/// <summary>
/// The page where the signed-in user sees what they and the people in their care have signed.
/// </summary>
public class MyWaiversViewModel
{
    /// <summary>
    /// Gets or sets where each person stands: the user first, then the people in their care.
    /// </summary>
    public IReadOnlyList<MyWaiversPerson> People { get; set; } = [];

    /// <summary>
    /// Gets or sets the documents a guardian may sign for someone new in their care.
    /// </summary>
    public IReadOnlyList<WaiverDocument> OnBehalfDocuments { get; set; } = [];
}

/// <summary>
/// Where one person stands with the documents in use.
/// </summary>
public class MyWaiversPerson
{
    /// <summary>
    /// Gets or sets the person.
    /// </summary>
    public PartyRef Party { get; set; }

    /// <summary>
    /// Gets or sets the person's name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets whether it is the signed-in user.
    /// </summary>
    public bool IsSelf { get; set; }

    /// <summary>
    /// Gets or sets where the person stands.
    /// </summary>
    public WaiverCompliance Compliance { get; set; }
}

/// <summary>
/// The page where the signed-in user signs a document.
/// </summary>
public class SignWaiverViewModel
{
    /// <summary>
    /// Gets or sets the id of the document.
    /// </summary>
    public string DocumentId { get; set; }

    /// <summary>
    /// Gets or sets the version the user read.
    /// </summary>
    public int VersionNumber { get; set; }

    /// <summary>
    /// Gets or sets the person signed for, as <c>Kind:Id</c>; empty for the user.
    /// </summary>
    public string For { get; set; }

    /// <summary>
    /// Gets or sets the documents still to sign after this one, by id, separated by commas.
    /// </summary>
    public string Documents { get; set; }

    /// <summary>
    /// Gets or sets the local address to go back to once everything is signed.
    /// </summary>
    public string ReturnUrl { get; set; }

    /// <summary>
    /// Gets or sets whether the user signs for someone in their care.
    /// </summary>
    public bool OnBehalf { get; set; }

    /// <summary>
    /// Gets or sets the full name of the person signed for.
    /// </summary>
    public string SignedForName { get; set; }

    /// <summary>
    /// Gets or sets who the user is to the person signed for.
    /// </summary>
    public WaiverSignerRelationship Relationship { get; set; } = WaiverSignerRelationship.Parent;

    /// <summary>
    /// Gets or sets the user's full name.
    /// </summary>
    public string SignerName { get; set; }

    /// <summary>
    /// Gets or sets how the user signs.
    /// </summary>
    public WaiverSignatureMethods Method { get; set; }

    /// <summary>
    /// Gets or sets the name the user typed to sign.
    /// </summary>
    public string TypedSignature { get; set; }

    /// <summary>
    /// Gets or sets the drawn signature, as a PNG data URL.
    /// </summary>
    public string DrawnSignature { get; set; }

    /// <summary>
    /// Gets or sets whether the user agreed to the text.
    /// </summary>
    public bool Agree { get; set; }

    /// <summary>
    /// Gets or sets the document.
    /// </summary>
    [BindNever]
    public WaiverDocument Document { get; set; }

    /// <summary>
    /// Gets or sets the version shown.
    /// </summary>
    [BindNever]
    public WaiverDocumentVersion Version { get; set; }

    /// <summary>
    /// Gets or sets whether the person is fixed by the link (a party another module sent), so it can't be changed.
    /// </summary>
    [BindNever]
    public bool PersonFixed { get; set; }

    /// <summary>
    /// Gets or sets where the person stands with the document before signing.
    /// </summary>
    [BindNever]
    public WaiverStanding Standing { get; set; }

    /// <summary>
    /// Gets or sets the people in the user's care they signed for before.
    /// </summary>
    [BindNever]
    public IReadOnlyList<PartyOption> Dependents { get; set; } = [];
}

/// <summary>
/// The filters in the toolbar of the list of signatures.
/// </summary>
public class WaiverSignaturesFiltersViewModel
{
    /// <summary>
    /// Gets or sets the documents to filter by, with the current one selected.
    /// </summary>
    public IEnumerable<SelectListItem> DocumentOptions { get; set; } = [];

    /// <summary>
    /// Gets or sets the choices of which signatures to show, with the current one selected.
    /// </summary>
    public IEnumerable<SelectListItem> ShowOptions { get; set; } = [];
}
