using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Signatures.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.PaymentAuthorizations.ViewModels;

/// <summary>
/// The admin page of one payment authorization with its evidence.
/// </summary>
public class PaymentAuthorizationDetailsViewModel
{
    /// <summary>
    /// Gets or sets the authorization, in words.
    /// </summary>
    [BindNever]
    public PaymentAuthorizationRow Row { get; set; }

    /// <summary>
    /// Gets or sets the signature request that holds the evidence, or <see langword="null"/> when it is gone.
    /// </summary>
    [BindNever]
    public SignatureRequest Signature { get; set; }

    /// <summary>
    /// Gets or sets whether the text and the evidence still agree.
    /// </summary>
    [BindNever]
    public bool IsIntact { get; set; }

    /// <summary>
    /// Gets or sets the record the authorization covers, or <see langword="null"/>.
    /// </summary>
    [BindNever]
    public RecordSummary Source { get; set; }

    /// <summary>
    /// Gets or sets the last charges counted.
    /// </summary>
    [BindNever]
    public IReadOnlyList<PaymentAuthorizationUse> Uses { get; set; } = [];

    /// <summary>
    /// Gets or sets the name of the user who revoked it.
    /// </summary>
    [BindNever]
    public string RevokedByName { get; set; }

    /// <summary>
    /// Gets or sets who was shown the signing link besides the signer, by name, and when, in UTC.
    /// </summary>
    [BindNever]
    public IReadOnlyList<(string Name, DateTime ShownUtc)> LinkViews { get; set; } = [];

    /// <summary>
    /// Gets or sets whether the user may revoke it and send its link again.
    /// </summary>
    [BindNever]
    public bool CanManage { get; set; }

    /// <summary>
    /// Gets or sets whether the user may open the signature request.
    /// </summary>
    [BindNever]
    public bool CanViewSignature { get; set; }

    /// <summary>
    /// Gets or sets why it is revoked.
    /// </summary>
    public string Reason { get; set; }
}
