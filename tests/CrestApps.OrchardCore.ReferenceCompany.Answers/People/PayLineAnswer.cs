namespace CrestApps.OrchardCore.ReferenceCompany;

/// <summary>
/// What a person earns under one pay code at one rate.
/// </summary>
/// <param name="Code">The pay code, such as REG, OT, HOL, HPAY, PTO, SICK, SAL or COMM.</param>
/// <param name="Hours">The hours, or <see langword="null"/> for a salary or an amount.</param>
/// <param name="Rate">The hourly rate before the code's multiplier, or <see langword="null"/> for a salary or an amount.</param>
/// <param name="Amount">What it comes to.</param>
public sealed record PayLineAnswer(
    string Code,
    decimal? Hours,
    decimal? Rate,
    decimal Amount);
