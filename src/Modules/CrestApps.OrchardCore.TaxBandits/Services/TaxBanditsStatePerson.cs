using CrestApps.OrchardCore.Payroll.Core.UnitedStates.WageFiles;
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
    /// Gets or sets what a state's own wage file says of the person, for a return that reports wages.
    /// </summary>
    public StateWagePerson Wage { get; init; }

    /// <summary>
    /// Gets or sets the weeks the state credits the person with, or <see langword="null"/> when its form doesn't say what
    /// counts.
    /// </summary>
    public int? CreditWeeks { get; init; }

    /// <summary>
    /// Gets or sets the person's last hourly rate, or <see langword="null"/> for one paid a salary.
    /// </summary>
    public decimal? HourlyRate { get; init; }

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
