namespace CrestApps.OrchardCore.TaxBandits.Models;

/// <summary>
/// The kinds of employer and of payer Form W-3 asks for, as TaxBandits names them.
/// </summary>
public static class TaxBanditsEmployerKinds
{
    /// <summary>The kind of employer of most businesses: none of the others.</summary>
    public const string DefaultEmployer = "NONEAPPLY";

    /// <summary>The kind of payer of most businesses: one that files Form 941.</summary>
    public const string DefaultPayer = "REGULAR941";

    /// <summary>Gets the kinds of employer.</summary>
    public static IReadOnlyList<string> Employers { get; } = [DefaultEmployer, "NONGOVT501C", "STATEORLOCALNON501C", "STATEORLOCAL501C", "FEDERALGOVT"];

    /// <summary>Gets the kinds of payer.</summary>
    public static IReadOnlyList<string> Payers { get; } = [DefaultPayer, "REGULAR944", "AGRICULTURAL943", "HOUSEHOLD", "MILITARY", "MEDICAREQUALGOVEM", "RAILROADFORMCT1"];
}
