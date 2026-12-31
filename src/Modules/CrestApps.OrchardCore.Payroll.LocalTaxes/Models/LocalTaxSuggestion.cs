namespace CrestApps.OrchardCore.Payroll.LocalTaxes.Models;

/// <summary>
/// The code an address gives for a field of a state's certificate.
/// </summary>
/// <param name="Jurisdiction">The certificate's state, such as US-OH.</param>
/// <param name="Field">The field: <c>LocalCode</c> or <c>WorkLocalCode</c>.</param>
/// <param name="Place">The place found, or <see langword="null"/>.</param>
/// <param name="Code">The code, or <see langword="null"/> when none can be suggested.</param>
/// <param name="Outcome">Whether the code can be used, or why there is none.</param>
public sealed record LocalTaxSuggestion(string Jurisdiction, string Field, string Place, string Code, LocalTaxOutcome Outcome)
{
    /// <summary>
    /// Gets the code on the person's certificate, or <see langword="null"/>.
    /// </summary>
    public string Current { get; init; }

    /// <summary>
    /// Gets whether the person has a certificate of the state for the code to go on.
    /// </summary>
    public bool HasCertificate { get; init; }

    /// <summary>
    /// Gets whether the certificate already has the code.
    /// </summary>
    public bool IsCurrent
        => Code is not null && string.Equals(Code, Current, StringComparison.OrdinalIgnoreCase);
}
