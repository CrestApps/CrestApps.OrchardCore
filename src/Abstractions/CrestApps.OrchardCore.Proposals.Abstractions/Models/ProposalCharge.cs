namespace CrestApps.OrchardCore.Proposals.Models;

/// <summary>
/// What a recurring line of a proposal comes to. When the agreement starts on the day the client signs, these are the
/// amounts for signing it on the day it was sent.
/// </summary>
public sealed class ProposalCharge
{
    /// <summary>
    /// The agreement's line.
    /// </summary>
    public string LineId { get; set; }

    /// <summary>
    /// How often it is billed.
    /// </summary>
    public int Count { get; set; }

    /// <summary>
    /// What the first one comes to, with its tax.
    /// </summary>
    public decimal First { get; set; }

    /// <summary>
    /// What the last one comes to, with its tax.
    /// </summary>
    public decimal Last { get; set; }

    /// <summary>
    /// What they come to over the whole term, without tax. Empty when the agreement has no end.
    /// </summary>
    public decimal? Net { get; set; }

    /// <summary>
    /// The tax over the whole term. Empty when the agreement has no end.
    /// </summary>
    public decimal? Tax { get; set; }

    /// <summary>
    /// What they come to over the whole term, with tax. Empty when the agreement has no end.
    /// </summary>
    public decimal? Total { get; set; }
}
