using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.TaxBandits.Services;

/// <summary>
/// What a state's return says of one person.
/// </summary>
/// <param name="Profile">The person's pay profile.</param>
/// <param name="Name">The person's name.</param>
public sealed record TaxBanditsStatePerson(EmployeePayProfile Profile, string Name)
{
    /// <summary>
    /// Gets or sets the wages the state's unemployment insurance counts.
    /// </summary>
    public decimal InsuredWages { get; init; }

    /// <summary>
    /// Gets or sets the part of them within the wage base.
    /// </summary>
    public decimal TaxableWages { get; init; }

    /// <summary>
    /// Gets or sets the wages for the federal income tax.
    /// </summary>
    public decimal FederalWages { get; init; }

    /// <summary>
    /// Gets or sets the state's income tax withheld.
    /// </summary>
    public decimal Tax { get; init; }

    /// <summary>
    /// Gets or sets New York City's income tax withheld.
    /// </summary>
    public decimal CityTax { get; init; }

    /// <summary>
    /// Gets or sets Yonkers' income tax withheld.
    /// </summary>
    public decimal YonkersTax { get; init; }
}
