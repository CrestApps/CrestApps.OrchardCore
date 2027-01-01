namespace CrestApps.OrchardCore.ReferenceCompany;

/// <summary>
/// A time a visit can be booked at.
/// </summary>
/// <param name="StartsAt">When it starts, in the company's time zone.</param>
/// <param name="Technicians">The keys of the technicians who are free, in alphabetical order.</param>
public sealed record SlotAnswer(DateTime StartsAt, IReadOnlyList<string> Technicians);
