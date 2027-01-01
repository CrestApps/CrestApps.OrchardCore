namespace CrestApps.OrchardCore.Payroll.Core.UnitedStates;

/// <summary>
/// The layout of the CSV file of Forms 1099-NEC, from the template formatting guidelines the Internal Revenue Service
/// publishes for each tax year.
/// </summary>
public sealed class IrisContractorLayout
{
    /// <summary>Gets or sets the most forms a file holds.</summary>
    public int MaximumForms { get; set; }

    /// <summary>Gets or sets the most characters of each line of a business's name.</summary>
    public int NameLength { get; set; }

    /// <summary>Gets or sets the most characters of each part of a person's name.</summary>
    public int PersonNameLength { get; set; }

    /// <summary>Gets or sets the most characters of each line of an address.</summary>
    public int AddressLength { get; set; }

    /// <summary>Gets or sets the most characters of a city.</summary>
    public int CityLength { get; set; }

    /// <summary>Gets or sets the columns, in order.</summary>
    public IList<IrisContractorColumn> Columns { get; set; } = [];
}
