using CrestApps.OrchardCore.Addresses.Models;

namespace CrestApps.OrchardCore.Payroll.LocalTaxes.Models;

/// <summary>
/// The addresses a person's local taxes go by.
/// </summary>
/// <param name="Home">Where they live, or <see langword="null"/>.</param>
/// <param name="Work">Where they work: the address of their work site's team, else the employer's; or <see langword="null"/>.</param>
/// <param name="IsWorkSite">Whether <paramref name="Work"/> is a work site's.</param>
public sealed record LocalTaxAddresses(Address Home, Address Work, bool IsWorkSite);
