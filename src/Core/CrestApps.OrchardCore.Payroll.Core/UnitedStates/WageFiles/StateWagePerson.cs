namespace CrestApps.OrchardCore.Payroll.Core.UnitedStates.WageFiles;

/// <summary>
/// A person of a wage file, with the quarter's amounts in the state.
/// </summary>
public sealed class StateWagePerson
{
    /// <summary>Gets or sets how a message names the person: the staff member's id, never a tax id.</summary>
    public string Reference { get; set; }

    /// <summary>Gets or sets the social security number.</summary>
    public string Ssn { get; set; }

    /// <summary>Gets or sets the first name.</summary>
    public string FirstName { get; set; }

    /// <summary>Gets or sets the middle name.</summary>
    public string MiddleName { get; set; }

    /// <summary>Gets or sets the last name.</summary>
    public string LastName { get; set; }

    /// <summary>Gets or sets the suffix, such as Jr.</summary>
    public string Suffix { get; set; }

    /// <summary>Gets or sets the date of birth, for a file that asks for it.</summary>
    public DateOnly? BirthDate { get; set; }

    /// <summary>Gets or sets the wages of the quarter that are subject to the state's tax, before its wage base.</summary>
    public decimal Wages { get; set; }

    /// <summary>Gets or sets the part of the wages under the wage base.</summary>
    public decimal TaxableWages { get; set; }

    /// <summary>Gets or sets the hours paid, or <see langword="null"/> when the statements have none.</summary>
    public decimal? Hours { get; set; }

    /// <summary>Gets or sets whether the pay period with the 12th of the quarter's first month was paid.</summary>
    public bool Month1 { get; set; }

    /// <summary>Gets or sets whether the pay period with the 12th of the quarter's second month was paid.</summary>
    public bool Month2 { get; set; }

    /// <summary>Gets or sets whether the pay period with the 12th of the quarter's third month was paid.</summary>
    public bool Month3 { get; set; }

    /// <summary>Gets or sets the wages subject to the state's income tax.</summary>
    public decimal IncomeTaxWages { get; set; }

    /// <summary>Gets or sets the state income tax withheld.</summary>
    public decimal IncomeTaxWithheld { get; set; }

    /// <summary>Gets or sets the city income taxes withheld that a state's file asks for, by the city's code, such as US-NY-NYC.</summary>
    public IReadOnlyDictionary<string, decimal> CityTaxes { get; set; } = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Gets or sets the wages subject to federal income tax.</summary>
    public decimal FederalWages { get; set; }

    /// <summary>Gets or sets California's wage plan code, or <see langword="null"/> when it can't be told.</summary>
    public string WagePlanCode { get; set; }

    /// <summary>Gets or sets whether the person is exempt from Washington's long-term care program.</summary>
    public bool CareExempt { get; set; }

    /// <summary>Gets or sets the states with unemployment wages of the quarter beside this one.</summary>
    public IReadOnlyList<string> OtherStates { get; set; } = [];

    /// <summary>Gets or sets those wages.</summary>
    public decimal OtherWages { get; set; }

    /// <summary>Gets or sets the states with unemployment wages of the year so far beside this one.</summary>
    public IReadOnlyList<string> OtherStatesOfYear { get; set; } = [];

    /// <summary>Gets or sets those wages.</summary>
    public decimal OtherWagesOfYear { get; set; }

    /// <summary>Gets or sets the part of them under the other states' wage bases.</summary>
    public decimal OtherTaxableWagesOfYear { get; set; }
}
