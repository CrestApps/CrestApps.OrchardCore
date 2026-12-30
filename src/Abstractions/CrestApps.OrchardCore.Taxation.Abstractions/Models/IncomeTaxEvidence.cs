namespace CrestApps.OrchardCore.Taxation.Models;

/// <summary>
/// How far the figures of a shipped income tax rule were compared with official publications. It says what was done, not
/// that a result is right for a person; who checked a rule on a site is <see cref="IncomeTaxRule.VerifiedBy"/>.
/// </summary>
public enum IncomeTaxEvidence
{
    /// <summary>
    /// Nothing is said about the figures, as for a rule entered on the site.
    /// </summary>
    None,

    /// <summary>
    /// The figures were typed in from a recorded source and compared with nothing else.
    /// </summary>
    Entered,

    /// <summary>
    /// Every published table cell or worked example matches, or is a listed exception.
    /// </summary>
    Compared,

    /// <summary>
    /// Cases the builder never saw match as well.
    /// </summary>
    Checked,

    /// <summary>
    /// A payroll professional signed the figures off.
    /// </summary>
    Reviewed,
}
