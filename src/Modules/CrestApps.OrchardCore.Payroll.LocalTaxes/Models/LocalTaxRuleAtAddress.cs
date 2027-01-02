namespace CrestApps.OrchardCore.Payroll.LocalTaxes.Models;

/// <summary>
/// A tax rule of a city or county one of a person's addresses lies in.
/// </summary>
/// <param name="Jurisdiction">The jurisdiction, such as US-KY-LOUISVILLE.</param>
/// <param name="Name">The rule's name.</param>
/// <param name="IsHome">Whether it is where the person lives, and not where they work.</param>
/// <param name="IsPlace">Whether payroll already has the jurisdiction as a place where the person lives or works.</param>
public sealed record LocalTaxRuleAtAddress(string Jurisdiction, string Name, bool IsHome, bool IsPlace);
