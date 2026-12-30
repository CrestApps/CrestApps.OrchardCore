namespace CrestApps.OrchardCore.Payroll.Core.UnitedStates.WageFiles;

/// <summary>
/// What a state's wage file of a quarter is written from.
/// </summary>
/// <param name="Year">The year.</param>
/// <param name="Quarter">The quarter, 1 to 4.</param>
/// <param name="CreatedOn">The day the file is made, in the site's time zone.</param>
/// <param name="Employers">The employers, each with its people.</param>
public sealed record StateWageReport(int Year, int Quarter, DateOnly CreatedOn, IReadOnlyList<StateWageEmployer> Employers)
{
    /// <summary>Gets the last month of the quarter.</summary>
    public int LastMonth => Quarter * 3;
}

/// <summary>
/// An employer of a wage file.
/// </summary>
public sealed class StateWageEmployer
{
    /// <summary>Gets or sets the registered name.</summary>
    public string Name { get; set; }

    /// <summary>Gets or sets the federal employer identification number.</summary>
    public string Ein { get; set; }

    /// <summary>Gets or sets the account number the state's agency gave.</summary>
    public string Account { get; set; }

    /// <summary>Gets or sets the street address.</summary>
    public string Street { get; set; }

    /// <summary>Gets or sets the city.</summary>
    public string City { get; set; }

    /// <summary>Gets or sets the state of the address, two letters.</summary>
    public string State { get; set; }

    /// <summary>Gets or sets the ZIP code, with or without its extension.</summary>
    public string Zip { get; set; }

    /// <summary>Gets or sets the name of the person to ask.</summary>
    public string ContactName { get; set; }

    /// <summary>Gets or sets their phone number.</summary>
    public string ContactPhone { get; set; }

    /// <summary>Gets or sets their email address.</summary>
    public string ContactEmail { get; set; }

    /// <summary>Gets or sets the unemployment tax rate the state assigned, as a percent, or <see langword="null"/>.</summary>
    public decimal? Rate { get; set; }

    /// <summary>Gets or sets the industry code (NAICS), six digits.</summary>
    public string Naics { get; set; }

    /// <summary>Gets or sets the code of the county most employees work in, for Texas.</summary>
    public string County { get; set; }

    /// <summary>Gets or sets the number of employees outside that county.</summary>
    public int OutsideCounty { get; set; }

    /// <summary>Gets or sets the people.</summary>
    public IReadOnlyList<StateWagePerson> People { get; set; } = [];
}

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
