namespace CrestApps.OrchardCore.Taxation.Services;

/// <summary>
/// A tax that may be owed on a payment and was not worked out, such as one whose rule ended before the pay date. It is
/// stronger than a warning: a payroll must not pay the person until it is solved or someone recorded that the tax is
/// worked out elsewhere.
/// </summary>
/// <param name="Code">What went wrong, one of <see cref="IncomeTaxProblemCodes"/>.</param>
/// <param name="TaxCode">The tax's code, or <see langword="null"/> when the problem isn't about one tax.</param>
/// <param name="Jurisdiction">The jurisdiction, such as US or US-MI, or <see langword="null"/>.</param>
/// <param name="Message">What is wrong and how to solve it.</param>
public sealed record IncomeTaxProblem(string Code, string TaxCode, string Jurisdiction, string Message);
