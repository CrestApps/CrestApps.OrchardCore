namespace CrestApps.OrchardCore.Signatures.ViewModels;

/// <summary>
/// The editor of the Request Signature workflow task.
/// </summary>
public class RequestSignatureTaskViewModel
{
    /// <summary>
    /// Gets or sets the kind of the record to sign.
    /// </summary>
    public string OwnerKind { get; set; }

    /// <summary>
    /// Gets or sets the id of the record to sign.
    /// </summary>
    public string OwnerId { get; set; }

    /// <summary>
    /// Gets or sets the title of the document.
    /// </summary>
    public string DocumentTitle { get; set; }

    /// <summary>
    /// Gets or sets the text of the document.
    /// </summary>
    public string DocumentText { get; set; }

    /// <summary>
    /// Gets or sets the name of the signer.
    /// </summary>
    public string SignerName { get; set; }

    /// <summary>
    /// Gets or sets the e-mail address of the signer.
    /// </summary>
    public string SignerEmail { get; set; }
}
