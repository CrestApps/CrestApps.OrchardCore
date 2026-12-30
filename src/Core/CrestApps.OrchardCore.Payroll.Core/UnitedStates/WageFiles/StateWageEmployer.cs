namespace CrestApps.OrchardCore.Payroll.Core.UnitedStates.WageFiles;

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
