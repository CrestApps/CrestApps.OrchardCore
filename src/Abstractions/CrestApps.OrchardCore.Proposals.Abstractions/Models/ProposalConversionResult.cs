using CrestApps.OrchardCore.Invoicing.Models;

namespace CrestApps.OrchardCore.Proposals.Models;

/// <summary>
/// What came of converting a signed proposal.
/// </summary>
public sealed class ProposalConversionResult
{
    /// <summary>
    /// The proposal, as it is stored now.
    /// </summary>
    public Estimate Estimate { get; set; }

    /// <summary>
    /// How far the conversion is.
    /// </summary>
    public ProposalConversion Conversion { get; set; }

    /// <summary>
    /// Whether the agreement and the invoice are there.
    /// </summary>
    public bool IsConverted
        => Conversion?.ConvertedUtc is not null;

    /// <summary>
    /// Why it isn't finished.
    /// </summary>
    public string Error { get; set; }
}
